using UnityEngine;
using UnityEngine.InputSystem;

namespace Game.UI
{
    /// <summary>
    /// The stage menu: one screen from which every stage of the project opens. Arrow keys or the mouse pick a
    /// stage, Enter or a click opens it; the picture behind is a still of the stage under the cursor.
    /// </summary>
    public sealed class StageMenu : MonoBehaviour
    {
        const float RowX = 100f, RowY = 300f, RowH = 96f, RowW = 1240f;

        Texture2D[] _stills;
        int _index;
        float _fade;
        int _shown = -1;

        static Rect Row(int i) => new Rect(RowX, RowY + i * RowH, RowW, RowH - 10f);

        void Start()
        {
            _stills = new Texture2D[StageHub.Stages.Length];
            for (int i = 0; i < _stills.Length; i++) _stills[i] = Resources.Load<Texture2D>("Menu/" + StageHub.Stages[i].scene);
            _index = Mathf.Clamp(PlayerPrefs.GetInt("stage_last", 0), 0, _stills.Length - 1);
            Time.timeScale = 1f;
            InSettings = false;
            AudioListener.pause = false;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        void Update()
        {
            if (InSettings) { UpdateSettings(); return; }
            var kb = Keyboard.current;
            var mouse = Mouse.current;
            int n = StageHub.Stages.Length;
            if (kb != null)
            {
                if (kb.downArrowKey.wasPressedThisFrame || kb.sKey.wasPressedThisFrame) Step(1);
                if (kb.upArrowKey.wasPressedThisFrame || kb.wKey.wasPressedThisFrame) Step(-1);
                for (int i = 0; i < n && i < 9; i++)
                    if (kb[Key.Digit1 + i].wasPressedThisFrame) { StageHub.Open(i); return; }
                if (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame) { Open(); return; }
                if (kb.escapeKey.wasPressedThisFrame) Application.Quit();
            }
            if (mouse != null)
            {
                Vector2 p = mouse.position.ReadValue();
                var at = new Vector2(p.x / Osd.Scale, (Screen.height - p.y) / Osd.Scale);
                if (Point(at, mouse.delta.ReadValue().sqrMagnitude > 0.01f, mouse.leftButton.wasPressedThisFrame)) return;
            }
            if (_shown != _index) { _shown = _index; _fade = 0f; }
            _fade = Mathf.MoveTowards(_fade, 1f, Time.unscaledDeltaTime * 3.5f);
        }

        public int Index => InSettings ? _sel : _index;

        /// <summary>Move the selection up or down, wrapping.</summary>
        public void Step(int by)
        {
            int n = StageHub.Stages.Length;
            if (InSettings) { _sel = ((_sel + by) % 8 + 8) % 8; return; }
            _index = ((_index + by) % n + n) % n;
        }

        public void Open() { if (InSettings) { Activate(_sel, 1); return; } StageHub.Open(_index); }

        /// <summary>The pointer at a place on screen (1080p reference units): selects the row under it, opens it on a click.</summary>
        public bool Point(Vector2 at, bool moved, bool click)
        {
            if (InSettings) return PointSettings(at, moved, click);
            return PointStages(at, moved, click);
        }

        bool PointStages(Vector2 at, bool moved, bool click)
        {
            for (int i = 0; i < StageHub.Stages.Length; i++)
            {
                if (!Row(i).Contains(at)) continue;
                if (moved || click) _index = i;
                if (click) { StageHub.Open(i); return true; }
            }
            return false;
        }

        public static Rect RowRect(int i) => Row(i);

        // ------------------------------------------------------------------ settings screen (phone tuning)
        public static bool InSettings;
        int _sel;
        static readonly string[] ResNames = { "LOW", "MEDIUM", "HIGH" };

        void Activate(int row, int dir)
        {
            if (row == 7) { InSettings = false; return; }
            int times = dir < 0 ? 2 : 1;
            for (int k = 0; k < times; k++)
            {
                if (row == 0) Game.Mobile.MobileSettings.CyclePreset(); else if (row == 1) { if (k == 0) Game.Mobile.MobileSettings.CycleResPct(dir); } else if (row == 2) Game.Mobile.MobileSettings.CycleFps(); else if (row == 3) Game.Mobile.MobileSettings.CycleShadow(); else if (row == 6) Game.Mobile.MobileSettings.CycleFx(); else if (k == 0) { if (row == 4) Game.Mobile.MobileSettings.CycleTex(); else Game.Mobile.MobileSettings.CycleLens(); }
            }
        }

        bool PointSettings(Vector2 at, bool moved, bool click)
        {
            for (int i = 0; i < 8; i++)
            {
                if (!Row(i).Contains(at)) continue;
                if (moved || click) _sel = i;
                if (click) { Activate(i, 1); return true; }
            }
            return false;
        }

        void UpdateSettings()
        {
            var kbd = Keyboard.current;
            var ms = Mouse.current;
            if (kbd != null)
            {
                if (kbd.downArrowKey.wasPressedThisFrame || kbd.sKey.wasPressedThisFrame) Step(1);
                if (kbd.upArrowKey.wasPressedThisFrame || kbd.wKey.wasPressedThisFrame) Step(-1);
                if (kbd.leftArrowKey.wasPressedThisFrame || kbd.aKey.wasPressedThisFrame) Activate(_sel, -1);
                if (kbd.rightArrowKey.wasPressedThisFrame || kbd.dKey.wasPressedThisFrame) Activate(_sel, 1);
                if (kbd.enterKey.wasPressedThisFrame || kbd.numpadEnterKey.wasPressedThisFrame || kbd.spaceKey.wasPressedThisFrame) Activate(_sel, 1);
                if (kbd.escapeKey.wasPressedThisFrame) InSettings = false;
            }
            if (ms != null)
            {
                Vector2 pp = ms.position.ReadValue();
                var pt = new Vector2(pp.x / Osd.Scale, (Screen.height - pp.y) / Osd.Scale);
                PointSettings(pt, ms.delta.ReadValue().sqrMagnitude > 0.01f, ms.leftButton.wasPressedThisFrame);
            }
        }

        void DrawSettings()
        {
            float w = Osd.Width;
            Osd.Box(new Rect(0, 0, w, 1080), Color.black);
            Osd.Box(new Rect(0, 0, w, 1080), new Color(0.05f, 0.09f, 0.05f, 0.6f));
            if (Time.unscaledTime % 1f < 0.6f) Osd.Box(new Rect(104, 86, 16, 16), Osd.Red);
            Osd.Label(new Rect(132, 78, 900, 30), "HX-7 UNIT CAM   //   SETTINGS", Osd.Dim, 22);
            Osd.Label(new Rect(100, 118, 1400, 110), "SETTINGS", Osd.White, 96);
            Osd.Label(new Rect(104, 232, 1400, 30), "TAP A ROW OR PRESS OK TO CHANGE IT. SAVED AUTOMATICALLY.", Osd.Green, 24);
            int res = Game.Mobile.MobileSettings.Res;
            string[] tags = { "PRESET", "DISPLAY", "DISPLAY", "GRAPHICS", "GRAPHICS", "GRAPHICS", "GRAPHICS", "MENU" };
            string[] titles = { "PRESET: " + Game.Mobile.MobileSettings.PresetLabel, "RESOLUTION: " + Game.Mobile.MobileSettings.ResPctText, "MAX FPS: " + Game.Mobile.MobileSettings.FpsTarget, "SHADOWS: " + Game.Mobile.MobileSettings.ShadowLabel, "TEXTURES: " + Game.Mobile.MobileSettings.TexLabel, "LENS: " + Game.Mobile.MobileSettings.LensLabel, "EFFECTS: " + Game.Mobile.MobileSettings.FxLabel, "BACK" };
            string[] lines =
            {
                "LOW   //   MEDIUM   //   HIGH   SETS EVERYTHING BELOW AT ONCE",
                "AUTO   //   10-100%   LESS = FASTER BUT BLURRIER   //   AUTO HOLDS THE FPS",
                "30   //   60   //   120   THE GAME LOWERS THE PICTURE TO HOLD IT",
                "OFF   //   NEAR 12 M   //   FAR 30 M   SHADOWS COST A LOT ON A PHONE",
                "FULL   //   HALF   HALF-SIZE TEXTURES, LESS MEMORY AND LOAD",
                "FULL   //   OFF   THE CAMERA LENS EFFECT, OFF = CLEAN PICTURE, FASTER",
                "FULL   //   NO BLOOM   //   NO BLOOM+BLUR   GLOW AND MOTION SMEAR COST GPU",
                "TO THE STAGE LIST"
            };
            for (int i = 0; i < 8; i++)
            {
                var r = Row(i);
                bool sel = i == _sel;
                if (sel)
                {
                    Osd.Box(r, new Color(1f, 1f, 1f, 0.07f));
                    Osd.Box(new Rect(r.x, r.y, 6f, r.height), Osd.Green);
                }
                Osd.Label(new Rect(r.x + 30, r.y + 8, 300, 28), "[" + (i + 1) + "]  " + tags[i], sel ? Osd.Green : Osd.Dim, 22);
                Osd.Label(new Rect(r.x + 300, r.y + 2, 900, 60), titles[i], sel ? Osd.White : Osd.Dim, 52);
                Osd.Label(new Rect(r.x + 302, r.y + 64, 940, 28), lines[i], sel ? Osd.White : new Color(1f, 1f, 1f, 0.32f), 20);
            }
        }

        void OnGUI()
        {
            if (InSettings) { DrawSettings(); return; }
            float w = Osd.Width, s = Osd.Scale;
            var still = _stills != null && _index < _stills.Length ? _stills[_index] : null;
            Osd.Box(new Rect(0, 0, w, 1080), Color.black);
            if (still != null)
            {
                var old = GUI.color;
                GUI.color = new Color(1f, 1f, 1f, _fade);
                GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), still, ScaleMode.ScaleAndCrop, false);
                GUI.color = old;
            }
            // the list is read against a darkened left side; the right of the picture stays clear
            Osd.Box(new Rect(0, 0, w, 1080), new Color(0f, 0f, 0f, 0.28f));
            for (int k = 0; k < 8; k++) Osd.Box(new Rect(0, 0, (RowX + RowW + 80f) * (1f - k / 10f), 1080), new Color(0f, 0f, 0f, 0.09f));

            bool blink = Time.unscaledTime % 1f < 0.6f;
            if (blink) Osd.Box(new Rect(104, 86, 16, 16), Osd.Red);
            Osd.Label(new Rect(132, 78, 900, 30), "HX-7 UNIT CAM   //   PROJECT LOG", Osd.Dim, 22);
            Osd.Label(new Rect(100, 118, 1400, 110), "STAGES", Osd.White, 96);
            Osd.Label(new Rect(104, 232, 1400, 30), "ONE GAME, BUILT IN FIVE STEPS. PICK ONE TO OPEN IT.", Osd.Green, 24);

            for (int i = 0; i < StageHub.Stages.Length; i++)
            {
                var st = StageHub.Stages[i];
                var r = Row(i);
                bool sel = i == _index;
                bool extra = st.tag == "EXTRA";
                if (sel)
                {
                    Osd.Box(r, new Color(1f, 1f, 1f, 0.07f));
                    Osd.Box(new Rect(r.x, r.y, 6f, r.height), Osd.Green);
                }
                Osd.Label(new Rect(r.x + 30, r.y + 8, 300, 28), $"[{i + 1}]  {st.tag}", sel ? Osd.Green : Osd.Dim, 22);
                Osd.Label(new Rect(r.x + 300, r.y + 2, 900, 60), st.title, sel ? Osd.White : Osd.Dim, extra ? 40 : 52);
                Osd.Label(new Rect(r.x + 302, r.y + 64, 940, 28), st.line, sel ? Osd.White : new Color(1f, 1f, 1f, 0.32f), 20);
            }

            Osd.Label(new Rect(104, 900, 1500, 28), "[UP] [DOWN] OR MOUSE   SELECT          [ENTER] OR CLICK   OPEN          [1]-[5]   OPEN DIRECTLY", Osd.White, 22);
            Osd.Label(new Rect(104, 936, 1500, 28), "[F1]   BACK TO THIS MENU FROM ANY STAGE          [ESC]   QUIT", Osd.Dim, 22);
            if (still == null) Osd.Label(new Rect(w - 660, 1010, 600, 26), "NO STILL FOR THIS STAGE YET", Osd.Dim, 18, TextAnchor.UpperRight);
        }
    }
}
