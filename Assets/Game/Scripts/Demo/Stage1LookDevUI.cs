using Game.Rendering;
using Game.UI;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Game.Demo
{
    /// <summary>Stage 1 showcase: every ingredient of the body camera look can be toggled live.</summary>
    public sealed class Stage1LookDevUI : MonoBehaviour
    {
        public BodycamLens lens;
        public AutoExposure exposure;
        public DemoWalker walker;
        public Volume volume;

        Bloom _bloom;
        MotionBlur _motionBlur;
        bool _showHelp = true;
        bool _split;

        void Start()
        {
            volume.profile.TryGet(out _bloom);
            volume.profile.TryGet(out _motionBlur);
        }

        void Update()
        {
            var kb = Keyboard.current;
            if (kb == null) return;
            if (kb.digit1Key.wasPressedThisFrame) lens.fisheye = !lens.fisheye;
            if (kb.digit2Key.wasPressedThisFrame) lens.chromatic = !lens.chromatic;
            if (kb.digit3Key.wasPressedThisFrame) lens.vignette = !lens.vignette;
            if (kb.digit4Key.wasPressedThisFrame) exposure.enabled = !exposure.enabled;
            if (kb.digit5Key.wasPressedThisFrame && _bloom != null) _bloom.active = !_bloom.active;
            if (kb.digit6Key.wasPressedThisFrame) lens.grain = !lens.grain;
            if (kb.digit7Key.wasPressedThisFrame) lens.compression = !lens.compression;
            if (kb.digit8Key.wasPressedThisFrame && _motionBlur != null) _motionBlur.active = !_motionBlur.active;
            if (kb.digit9Key.wasPressedThisFrame) walker.sway = !walker.sway;
            if (kb.digit0Key.wasPressedThisFrame) SetAll(!AnyOn());
            if (kb.tabKey.wasPressedThisFrame) _split = !_split;
            if (kb.hKey.wasPressedThisFrame) _showHelp = !_showHelp;
            lens.split = Mathf.MoveTowards(lens.split, _split ? 0.5f : 0f, Time.unscaledDeltaTime * 2.5f);
        }

        bool AnyOn() => lens.fisheye || lens.chromatic || lens.vignette || exposure.enabled || lens.grain ||
                        lens.compression || walker.sway || (_bloom != null && _bloom.active);

        void SetAll(bool on)
        {
            lens.fisheye = lens.chromatic = lens.vignette = lens.grain = lens.compression = on;
            exposure.enabled = on;
            walker.sway = on;
            if (_bloom != null) _bloom.active = on;
            if (_motionBlur != null) _motionBlur.active = on;
        }

        void OnGUI()
        {
            float w = Osd.Width;
            bool blink = Time.unscaledTime % 1f < 0.6f;
            Osd.Label(new Rect(w - 260, 46, 200, 40), "REC", Osd.White, 40, TextAnchor.UpperRight);
            if (blink) Osd.Box(new Rect(w - 52, 58, 20, 20), Osd.Red);
            Osd.Label(new Rect(60, 46, 600, 40), "CAM 01  " + Osd.Timecode(Time.time), Osd.White, 30);
            Osd.Label(new Rect(60, 86, 800, 30), $"EV {exposure.CurrentEV:+0.0;-0.0}   LUM {exposure.MeasuredLuminance:0.000}", Osd.Green, 22);

            if (lens.split > 0.01f)
            {
                Osd.Label(new Rect(w * lens.split - 420, 1000, 400, 30), "RAW RENDER", Osd.White, 24, TextAnchor.UpperRight);
                Osd.Label(new Rect(w * lens.split + 20, 1000, 400, 30), "BODYCAM LENS", Osd.Green, 24);
            }

            if (!_showHelp)
            {
                Osd.Label(new Rect(60, 1010, 400, 30), "[H] MENU", Osd.Dim, 20);
                return;
            }

            float y = 700;
            Row(ref y, "1", "FISHEYE", lens.fisheye);
            Row(ref y, "2", "CHROMATIC ABERRATION", lens.chromatic);
            Row(ref y, "3", "LENS VIGNETTE", lens.vignette);
            Row(ref y, "4", "AUTO EXPOSURE", exposure.enabled);
            Row(ref y, "5", "BLOOM / HALATION", _bloom != null && _bloom.active);
            Row(ref y, "6", "SENSOR NOISE", lens.grain);
            Row(ref y, "7", "CODEC + SHARPENING", lens.compression);
            Row(ref y, "8", "MOTION BLUR", _motionBlur != null && _motionBlur.active);
            Row(ref y, "9", "CAMERA SWAY", walker.sway);
            y += 8;
            Osd.Label(new Rect(60, y, 900, 28), "[0] ALL   [TAB] SPLIT RAW/LENS   [WASD] MOVE   [SHIFT] RUN   [H] HIDE", Osd.Dim, 20);
        }

        static void Row(ref float y, string key, string name, bool on)
        {
            Osd.Label(new Rect(60, y, 60, 28), $"[{key}]", Osd.Dim, 22);
            Osd.Label(new Rect(116, y, 420, 28), name, on ? Osd.White : Osd.Dim, 22);
            Osd.Label(new Rect(470, y, 80, 28), on ? "ON" : "OFF", on ? Osd.Green : Osd.Dim, 22);
            y += 30;
        }
    }
}
