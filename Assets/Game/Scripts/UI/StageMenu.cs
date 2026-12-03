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
        const float RowX = 100f, RowY = 300f, RowH = 112f, RowW = 1240f;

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
            AudioListener.pause = false;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        void Update()
        {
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

        public int Index => _index;

        /// <summary>Move the selection up or down, wrapping.</summary>
        public void Step(int by)
        {
            int n = StageHub.Stages.Length;
            _index = ((_index + by) % n + n) % n;
        }

        public void Open() => StageHub.Open(_index);

        /// <summary>The pointer at a place on screen (1080p reference units): selects the row under it, opens it on a click.</summary>
        public bool Point(Vector2 at, bool moved, bool click)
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

        void OnGUI()
        {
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
