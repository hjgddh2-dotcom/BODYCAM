using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace Game.Mobile
{
    /// <summary>Starts the touch layer and the phone-side tuning. Does nothing on PC.</summary>
    public static class MobileSettings
    {
        public static int Version;
        static int _res = -1, _fps = -1;
        static void Load()
        {
            if (_res >= 0) return;
            _res = Mathf.Clamp(PlayerPrefs.GetInt("bc_res", 1), 0, 2);
            _fps = Mathf.Clamp(PlayerPrefs.GetInt("bc_fps", 1), 0, 2);
        }
        public static int Res { get { Load(); return _res; } }
        public static int Fps { get { Load(); return _fps; } }
        public static float ResCeil { get { int r = Res; return r == 0 ? 0.5f : (r == 1 ? 0.65f : 0.85f); } }
        public static int FpsTarget { get { int f = Fps; return f == 0 ? 30 : (f == 1 ? 60 : 120); } }
        public static string ResLabel { get { int r = Res; return "RES: " + (r == 0 ? "LOW" : (r == 1 ? "MED" : "HIGH")); } }
        public static string FpsLabel { get { return "FPS: " + FpsTarget; } }
        public static void CycleRes() { Load(); _res = (_res + 1) % 3; PlayerPrefs.SetInt("bc_res", _res); PlayerPrefs.Save(); Version++; }
        public static void CycleFps() { Load(); _fps = (_fps + 1) % 3; PlayerPrefs.SetInt("bc_fps", _fps); PlayerPrefs.Save(); ApplyFps(); Version++; }
        static int _rp = -1;
        static void Load5() { if (_rp >= 0) return; _rp = Mathf.Clamp(PlayerPrefs.GetInt("bc_rp", 0), 0, 100); }
        public static int ResPct { get { Load5(); return _rp; } }
        public static string ResPctText { get { int p = ResPct; return p == 0 ? "AUTO" : p + "%"; } }
        public static string ResPctLabel { get { return "RES: " + ResPctText; } }
        public static void CycleResPct(int dir = 1) { Load5(); int i = _rp / 10; i = ((i + (dir < 0 ? -1 : 1)) % 11 + 11) % 11; _rp = i * 10; PlayerPrefs.SetInt("bc_rp", _rp); PlayerPrefs.Save(); Version++; }
        public static void ApplyFps() { if (!Application.isMobilePlatform) return; Application.targetFrameRate = FpsTarget; }

        static int _sh = -1, _tx = -1;
        static void Load2()
        {
            if (_sh >= 0) return;
            _sh = Mathf.Clamp(PlayerPrefs.GetInt("bc_sh", 2), 0, 2);
            _tx = Mathf.Clamp(PlayerPrefs.GetInt("bc_tx", 0), 0, 1);
        }
        public static int Shadow { get { Load2(); return _sh; } }
        public static int Tex { get { Load2(); return _tx; } }
        public static float ShadowDist { get { int v = Shadow; return v == 0 ? 0.5f : (v == 1 ? 12f : 30f); } }
        public static string ShadowLabel { get { int v = Shadow; return v == 0 ? "OFF" : (v == 1 ? "NEAR" : "FAR"); } }
        public static string TexLabel { get { return Tex == 0 ? "FULL" : "HALF"; } }
        public static void CycleShadow() { Load2(); _sh = (_sh + 1) % 3; PlayerPrefs.SetInt("bc_sh", _sh); PlayerPrefs.Save(); ApplyGfx(); }
        public static void CycleTex() { Load2(); _tx = (_tx + 1) % 2; PlayerPrefs.SetInt("bc_tx", _tx); PlayerPrefs.Save(); ApplyGfx(); }
        static int _ln = -1;
        static void Load3() { if (_ln >= 0) return; _ln = Mathf.Clamp(PlayerPrefs.GetInt("bc_ln", 1), 0, 1); }
        public static bool LensOn { get { Load3(); return _ln == 1; } }
        public static string LensLabel { get { return LensOn ? "FULL" : "OFF"; } }
        public static void CycleLens() { Load3(); _ln = 1 - _ln; PlayerPrefs.SetInt("bc_ln", _ln); PlayerPrefs.Save(); Version++; }

        static int _fx = -1;
        static void Load4() { if (_fx >= 0) return; _fx = Mathf.Clamp(PlayerPrefs.GetInt("bc_fx", 0), 0, 2); }
        public static int Fx { get { Load4(); return _fx; } }
        public static bool NoBloom { get { return Application.isMobilePlatform && Fx >= 1; } }
        public static bool NoBlur { get { return Application.isMobilePlatform && Fx == 2; } }
        public static string FxLabel { get { int v = Fx; return v == 0 ? "FULL" : (v == 1 ? "NO BLOOM" : "NO BLOOM+BLUR"); } }
        public static void CycleFx() { Load4(); _fx = (_fx + 1) % 3; PlayerPrefs.SetInt("bc_fx", _fx); PlayerPrefs.Save(); Version++; }

        // presets: res, fps, shadow, tex, lens, fx
        static readonly int[][] Presets = { new[] { 0, 1, 0, 1, 0, 2 }, new[] { 1, 1, 1, 0, 1, 0 }, new[] { 2, 2, 2, 0, 1, 0 } };
        public static int PresetIndex
        {
            get
            {
                Load(); Load2(); Load3(); Load4(); Load5();
                for (int p = 0; p < Presets.Length; p++)
                {
                    var v = Presets[p];
                    if (_rp == 0 && _res == v[0] && _fps == v[1] && _sh == v[2] && _tx == v[3] && _ln == v[4] && _fx == v[5]) return p;
                }
                return -1;
            }
        }
        public static string PresetLabel { get { int p = PresetIndex; return p < 0 ? "CUSTOM" : (p == 0 ? "LOW" : (p == 1 ? "MEDIUM" : "HIGH")); } }
        public static void CyclePreset()
        {
            int p = (PresetIndex + 1) % Presets.Length;
            var v = Presets[p];
            _res = v[0]; _fps = v[1]; _sh = v[2]; _tx = v[3]; _ln = v[4]; _fx = v[5]; Load5(); _rp = 0; PlayerPrefs.SetInt("bc_rp", 0);
            PlayerPrefs.SetInt("bc_res", _res); PlayerPrefs.SetInt("bc_fps", _fps);
            PlayerPrefs.SetInt("bc_sh", _sh); PlayerPrefs.SetInt("bc_tx", _tx); PlayerPrefs.SetInt("bc_ln", _ln); PlayerPrefs.SetInt("bc_fx", _fx);
            PlayerPrefs.Save();
            ApplyFps(); ApplyGfx(); Version++;
        }

        public static void ApplyGfx()
        {
            if (!Application.isMobilePlatform) return;
            var rp = UnityEngine.Rendering.Universal.UniversalRenderPipeline.asset;
            if (rp != null) rp.shadowDistance = ShadowDist;
            QualitySettings.globalTextureMipmapLimit = Tex;
        }
    }

    public static class PerfProbe
    {
        public static long OpUpd, OpLate, Bot, Span, Phys, Gui, SpanStart, FixEnd; public static int FixSteps;
        public static long Now() { return System.Diagnostics.Stopwatch.GetTimestamp(); }
    }
    [DefaultExecutionOrder(-32000)]
    public sealed class ProbeFirst : MonoBehaviour
    {
        void Update() { long t = PerfProbe.Now(); if (PerfProbe.FixEnd != 0) { PerfProbe.Phys += t - PerfProbe.FixEnd; PerfProbe.FixEnd = 0; } PerfProbe.SpanStart = t; }
    }
    [DefaultExecutionOrder(32000)]
    public sealed class ProbeLast : MonoBehaviour
    {
        void FixedUpdate() { PerfProbe.FixEnd = PerfProbe.Now(); PerfProbe.FixSteps++; }
        void LateUpdate() { PerfProbe.Span += PerfProbe.Now() - PerfProbe.SpanStart; }
    }
    public sealed class PerfOverlay : MonoBehaviour
    {
        readonly FrameTiming[] _ft = new FrameTiming[1];
        float _acc, _fps, _next; int _n;
        string _txt = "";
        string _scene = "";
        int _frames, _tick;
        Unity.Profiling.ProfilerRecorder _dc, _sp, _tri;
        void OnEnable()
        {
            _dc = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Render, "Draw Calls Count");
            _sp = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Render, "SetPass Calls Count");
            _tri = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Render, "Triangles Count");
        }
        void OnDisable() { _dc.Dispose(); _sp.Dispose(); _tri.Dispose(); }
        static long V(Unity.Profiling.ProfilerRecorder r) { return r.Valid ? r.LastValue : -1; }
        string Probe(double main)
        {
            double k = 1000.0 / System.Diagnostics.Stopwatch.Frequency / System.Math.Max(1, _frames);
            double a = PerfProbe.OpUpd * k, b = PerfProbe.OpLate * k, c = PerfProbe.Bot * k;
            PerfProbe.OpUpd = 0; PerfProbe.OpLate = 0; PerfProbe.Bot = 0;
            return "opU " + a.ToString("0.0") + "  opL " + b.ToString("0.0") + "  bot " + c.ToString("0.0") + "  oth " + (main - a - b - c).ToString("0.0")
                + "  dc " + V(_dc) + "  sp " + V(_sp) + "  tri " + (V(_tri) / 1000) + "k";
        }
        string Probe2()
        {
            double k = 1000.0 / System.Diagnostics.Stopwatch.Frequency / System.Math.Max(1, _frames);
            double span = PerfProbe.Span * k, ph = PerfProbe.Phys * k, gui = PerfProbe.Gui * k;
            double steps = PerfProbe.FixSteps / (double)System.Math.Max(1, _frames);
            PerfProbe.Span = 0; PerfProbe.Phys = 0; PerfProbe.Gui = 0; PerfProbe.FixSteps = 0;
            return "span " + span.ToString("0.0") + "  phys " + ph.ToString("0.0") + "  gui " + gui.ToString("0.0") + "  fix/fr " + steps.ToString("0.0") + "  dt " + (Time.unscaledDeltaTime * 1000f).ToString("0");
        }
        string SceneStats()
        {
            int nb = Object.FindObjectsByType<Game.AI.BotController>(FindObjectsSortMode.None).Length;
            int lon = 0, lrt = 0, lsh = 0;
            foreach (var l in Object.FindObjectsByType<UnityEngine.Light>(FindObjectsSortMode.None))
            {
                if (l == null || !l.enabled || !l.gameObject.activeInHierarchy || l.type == UnityEngine.LightType.Directional) continue;
                lon++;
                if (l.bakingOutput.lightmapBakeType != UnityEngine.LightmapBakeType.Baked) { lrt++; if (l.shadows != UnityEngine.LightShadows.None) lsh++; }
            }
            int sa = 0, sv = 0;
            foreach (var s in Object.FindObjectsByType<UnityEngine.SkinnedMeshRenderer>(FindObjectsSortMode.None)) { sa++; if (s.isVisible) sv++; }
            int ra = 0, rv = 0;
            foreach (var r in Object.FindObjectsByType<UnityEngine.Renderer>(FindObjectsSortMode.None)) { ra++; if (r.isVisible) rv++; }
            return "bots " + nb + "  lights " + lon + " rt " + lrt + " sh " + lsh + "  smr " + sv + "/" + sa + "  rend " + rv + "/" + ra + "  skinW " + QualitySettings.skinWeights;
        }
        GUIStyle _st;

        void Update()
        {
            _acc += Time.unscaledDeltaTime; _n++;
            if (Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + 0.5f;
            _frames = _n; if ((_tick++ & 3) == 0) _scene = SceneStats(); _fps = _n / Mathf.Max(_acc, 0.0001f); _acc = 0f; _n = 0;
            FrameTimingManager.CaptureFrameTimings();
            uint got = FrameTimingManager.GetLatestTimings(1, _ft);
            var rp = UniversalRenderPipeline.asset;
            float rs = rp != null ? rp.renderScale : -1f;
            string l1 = "FPS " + _fps.ToString("0.0") + "  " + SystemInfo.graphicsDeviceType + "  RS " + rs.ToString("0.00")
                + " (" + Mathf.RoundToInt(Screen.width * rs) + "x" + Mathf.RoundToInt(Screen.height * rs) + ")  tgt " + Application.targetFrameRate;
            string l2 = got > 0
                ? "cpu " + _ft[0].cpuFrameTime.ToString("0") + "  main " + _ft[0].cpuMainThreadFrameTime.ToString("0")
                  + "  rt " + _ft[0].cpuRenderThreadFrameTime.ToString("0") + "  gpu " + _ft[0].gpuFrameTime.ToString("0") + " ms"
                : "timings: n/a";
            _txt = l1 + "\n" + l2 + "\n" + Probe(got > 0 ? _ft[0].cpuMainThreadFrameTime : 0.0) + "\n" + _scene + "\n" + Probe2();
        }

        void OnGUI()
        {
            if (_st == null)
            {
                _st = new GUIStyle(GUI.skin.label);
                _st.fontSize = Mathf.Max(16, Screen.height / 45);
                _st.normal.textColor = Color.yellow;
                _st.wordWrap = false;
            }
            GUI.Label(new Rect(Screen.width * 0.27f, 4f, Screen.width * 0.45f, _st.fontSize * 6f), _txt, _st);
        }
    }

    public static class MobileBootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Init()
        {
            if (!Application.isMobilePlatform) return;

            // Android runs at 30 fps unless asked otherwise
            float hz = 60f;
            foreach (var res in Screen.resolutions) hz = Mathf.Max(hz, (float)res.refreshRateRatio.value);
            MobileSettings.ApplyFps();
            MobileSettings.ApplyGfx();
            QualitySettings.vSyncCount = 0;
            Time.fixedDeltaTime = 1f / 30f;     // phone: fewer physics steps
            Time.maximumDeltaTime = 0.1f;       // never catch up more than ~3 steps in one frame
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
            go.AddComponent<PerfOverlay>(); go.AddComponent<ProbeFirst>(); go.AddComponent<ProbeLast>();
        }
    }

    /// <summary>
    /// Keeps the frame rate up by moving the URP render scale: lower when frames run long, back up when there is room.
    /// Only in a built player, so it never rewrites the asset in the editor.
    /// </summary>
    public sealed class AdaptiveResolution : MonoBehaviour
    {
        const float Min = 0.5f, Step = 0.05f;
        static float Max { get { return MobileSettings.ResCeil; } }
        static float TargetMs { get { return 1000f / MobileSettings.FpsTarget; } }

        float _avgMs = TargetMs;
        float _nextCheck;
        int _roomy;
        float _ceil = Max;
        int _cfgVer;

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
            if (MobileSettings.ResPct > 0) { float fp = MobileSettings.ResPct / 100f; if (Mathf.Abs(rp.renderScale - fp) > 0.001f) rp.renderScale = fp; return; } if (_cfgVer != MobileSettings.Version) { _cfgVer = MobileSettings.Version; _ceil = Max; _roomy = 0; _avgMs = TargetMs; _nextCheck = Time.unscaledTime + 2f; rp.renderScale = MobileSettings.ResPct > 0 ? MobileSettings.ResPct / 100f : Max; }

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
