using UnityEngine;

namespace Game.Rendering
{
    /// <summary>Per-camera settings of the body camera lens. Each group can be switched off on its own.</summary>
    [RequireComponent(typeof(Camera))]
    [ExecuteAlways]
    public sealed class BodycamLens : MonoBehaviour
    {
        [Header("Optics")]
        public bool fisheye = true;
        [Range(0f, 1.3f)] public float fisheyeAmount = 1.02f;
        public bool chromatic = true;
        [Range(0f, 0.03f)] public float chromaticAmount = 0.011f;
        public bool vignette = true;
        [Range(0f, 1f)] public float vignetteAmount = 0.97f;
        [Range(0.6f, 1.3f)] public float vignetteRadius = 1.0f;
        [Range(0f, 1f)] public float falloff = 0.55f;
        public Color edgeTint = new Color(0.10f, 0.18f, 0.42f);

        [Header("Sensor and codec")]
        public bool grain = true;
        [Range(0f, 0.2f)] public float grainAmount = 0.055f;
        public bool compression = true;
        [Range(0f, 1f)] public float compressionAmount = 0.7f;
        [Range(0f, 1.5f)] public float sharpen = 0.55f;
        [Range(0f, 1.5f)] public float saturation = 0.88f;

        [Header("Comparison")]
        [Range(0f, 1f)] public float split;

        static readonly int Fisheye = Shader.PropertyToID("_Fisheye");
        static readonly int Chromatic = Shader.PropertyToID("_Chromatic");
        static readonly int Vignette = Shader.PropertyToID("_Vignette");
        static readonly int VignetteRadius = Shader.PropertyToID("_VignetteRadius");
        static readonly int Falloff = Shader.PropertyToID("_Falloff");
        static readonly int Grain = Shader.PropertyToID("_Grain");
        static readonly int Compression = Shader.PropertyToID("_Compression");
        static readonly int Sharpen = Shader.PropertyToID("_Sharpen");
        static readonly int Saturation = Shader.PropertyToID("_Saturation");
        static readonly int Split = Shader.PropertyToID("_Split");
        static readonly int NoiseTime = Shader.PropertyToID("_NoiseTime");
        static readonly int EdgeTint = Shader.PropertyToID("_EdgeTint");

        public void Apply(Material m)
        {
            m.SetFloat(Fisheye, fisheye ? fisheyeAmount : 0f);
            m.SetFloat(Chromatic, chromatic ? chromaticAmount : 0f);
            m.SetFloat(Vignette, vignette ? vignetteAmount : 0f);
            m.SetFloat(VignetteRadius, vignetteRadius);
            m.SetFloat(Falloff, vignette ? falloff : 0f);
            m.SetFloat(Grain, grain ? grainAmount : 0f);
            m.SetFloat(Compression, compression ? compressionAmount : 0f);
            m.SetFloat(Sharpen, compression ? sharpen : 0f);
            m.SetFloat(Saturation, compression ? saturation : 1f);
            m.SetFloat(Split, split);
            m.SetFloat(NoiseTime, Application.isPlaying ? Time.unscaledTime % 64f : 0f);
            m.SetColor(EdgeTint, edgeTint);
        }
    }
}

