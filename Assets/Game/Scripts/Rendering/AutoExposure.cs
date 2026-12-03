using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Game.Rendering
{
    /// <summary>
    /// Action-camera auto exposure: a tiny metering camera measures scene luminance, the exposure
    /// chases it with a lag. Bright lamps clip, and stepping out of a dark room blinds for a moment.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public sealed class AutoExposure : MonoBehaviour
    {
        public Volume volume;
        [Tooltip("Scene luminance the camera tries to hold.")]
        public float targetLuminance = 0.17f;
        public float minEV = -3.5f;
        public float maxEV = 3.0f;
        [Tooltip("Stops per second when the scene gets brighter.")]
        public float speedDown = 2.2f;
        [Tooltip("Stops per second when the scene gets darker.")]
        public float speedUp = 1.1f;
        [Tooltip("Centre-weighted metering strength.")]
        [Range(0f, 1f)] public float centerWeight = 0.6f;

        public float CurrentEV { get; private set; }
        public float MeasuredLuminance { get; private set; } = 0.18f;

        const int W = 48, H = 27;
        Camera _main, _meter;
        RenderTexture _rt;
        ColorAdjustments _adjust;
        bool _pending;
        float _targetEV;

        void OnEnable()
        {
            _main = GetComponent<Camera>();
            _rt = new RenderTexture(W, H, 16, RenderTextureFormat.ARGBHalf) { name = "ExposureMeter" };

            var go = new GameObject("Exposure Meter") { hideFlags = HideFlags.HideAndDontSave };
            go.transform.SetParent(transform, false);
            _meter = go.AddComponent<Camera>();
            _meter.CopyFrom(_main);
            _meter.targetTexture = _rt;
            _meter.depth = _main.depth - 10;
            _meter.allowMSAA = false;
            var data = go.AddComponent<UniversalAdditionalCameraData>();
            data.renderPostProcessing = false;
            data.renderShadows = true;
            data.antialiasing = AntialiasingMode.None;

            if (volume != null && volume.profile.TryGet(out _adjust))
            {
                _adjust.postExposure.overrideState = true;
                CurrentEV = _adjust.postExposure.value;
            }
        }

        void OnDisable()
        {
            if (_meter != null) Destroy(_meter.gameObject);
            if (_rt != null) _rt.Release();
            if (_adjust != null) _adjust.postExposure.value = 0f;
        }

        void LateUpdate()
        {
            if (_meter == null) return;
            _meter.fieldOfView = _main.fieldOfView;

            if (!_pending && Time.frameCount % 3 == 0)
            {
                _pending = true;
                AsyncGPUReadback.Request(_rt, 0, TextureFormat.RGBAHalf, OnReadback);
            }

            float speed = _targetEV < CurrentEV ? speedDown : speedUp;
            CurrentEV = Mathf.MoveTowards(CurrentEV, _targetEV, speed * Time.deltaTime);
            if (_adjust != null) _adjust.postExposure.value = CurrentEV;
        }

        void OnReadback(AsyncGPUReadbackRequest req)
        {
            _pending = false;
            if (req.hasError || this == null) return;
            NativeArray<ushort> px = req.GetData<ushort>();
            double sum = 0, wsum = 0;
            for (int y = 0; y < H; y++)
            {
                for (int x = 0; x < W; x++)
                {
                    int i = (y * W + x) * 4;
                    float r = Mathf.HalfToFloat(px[i]);
                    float g = Mathf.HalfToFloat(px[i + 1]);
                    float b = Mathf.HalfToFloat(px[i + 2]);
                    float lum = Mathf.Clamp(0.2126f * r + 0.7152f * g + 0.0722f * b, 0f, 16f);
                    float dx = (x + 0.5f) / W - 0.5f, dy = (y + 0.5f) / H - 0.5f;
                    float w = Mathf.Lerp(1f, Mathf.Exp(-(dx * dx + dy * dy) * 8f), centerWeight);
                    sum += Mathf.Sqrt(lum) * w;
                    wsum += w;
                }
            }
            float mean = (float)(sum / wsum); MeasuredLuminance = Mathf.Max(mean * mean, 1e-4f);
            _targetEV = Mathf.Clamp(Mathf.Log(targetLuminance / MeasuredLuminance, 2f), minEV, maxEV);
        }
    }
}

