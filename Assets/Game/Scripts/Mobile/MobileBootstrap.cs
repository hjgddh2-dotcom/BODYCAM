using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace Game.Mobile
{
    /// <summary>Starts the touch layer and the phone-side tuning. Does nothing on PC.</summary>
    public static class MobileBootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Init()
        {
            if (!Application.isMobilePlatform) return;

            // Android runs at 30 fps unless asked otherwise
            float hz = 60f;
            foreach (var res in Screen.resolutions) hz = Mathf.Max(hz, (float)res.refreshRateRatio.value);
            Application.targetFrameRate = Mathf.Clamp(Mathf.RoundToInt(hz), 60, 120);
            QualitySettings.vSyncCount = 0;
            Screen.sleepTimeout = SleepTimeout.NeverSleep;
            Screen.autorotateToPortrait = false;
            Screen.autorotateToPortraitUpsideDown = false;
            Screen.autorotateToLandscapeLeft = true;
            Screen.autorotateToLandscapeRight = true;
            Screen.orientation = ScreenOrientation.AutoRotation;

            var go = new GameObject("MobileLayer");
            Object.DontDestroyOnLoad(go);
            go.AddComponent<TouchControls>();
            go.AddComponent<AdaptiveResolution>();
        }
    }

    /// <summary>
    /// Keeps the frame rate up by moving the URP render scale: lower when frames run long, back up when there is room.
    /// Only in a built player, so it never rewrites the asset in the editor.
    /// </summary>
    public sealed class AdaptiveResolution : MonoBehaviour
    {
        const float Min = 0.5f, Max = 0.85f, Step = 0.05f;
        const float TargetMs = 1000f / 60f;

        float _avgMs = TargetMs;
        float _nextCheck;
        int _roomy;
        float _ceil = Max;

        void OnEnable() => SceneManager.sceneLoaded += OnLoaded;
        void OnDisable() => SceneManager.sceneLoaded -= OnLoaded;

        // a scene load is a long frame: do not let it count
        void OnLoaded(Scene s, LoadSceneMode mode)
        {
            _avgMs = TargetMs;
            _roomy = 0;
            _nextCheck = Time.unscaledTime + 4f;
        }

        void Update()
        {
            if (Application.isEditor) return;
            var rp = UniversalRenderPipeline.asset;
            if (rp == null) return;

            float ms = Time.unscaledDeltaTime * 1000f;
            if (ms > 250f) return;                          // hitch, not load
            _avgMs = Mathf.Lerp(_avgMs, ms, 0.05f);
            if (Time.unscaledTime < _nextCheck) return;
            _nextCheck = Time.unscaledTime + 1.5f;

            float scale = rp.renderScale;
            if (_avgMs > TargetMs * 1.15f)
            {
                _roomy = 0;
                if (scale > Min + 0.001f)
                {
                    // the level we just left did not hold: do not climb back to it
                    _ceil = Mathf.Max(Min, scale - Step);
                    rp.renderScale = _ceil;
                }
            }
            else if (_avgMs < TargetMs * 1.05f)
            {
                // the frame is capped at 60, so "room" means holding 60 for a good while
                if (++_roomy >= 8 && scale < _ceil - 0.001f) { rp.renderScale = Mathf.Min(_ceil, scale + Step); _roomy = 0; }
            }
            else _roomy = 0;
        }
    }
}
