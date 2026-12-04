using System.Collections.Generic;
using Game.Match;
using Game.UI;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.EnhancedTouch;
using UnityEngine.InputSystem.LowLevel;
using ETouch = UnityEngine.InputSystem.EnhancedTouch.Touch;

namespace Game.Mobile
{
    /// <summary>
    /// Touch controls for phones. Instead of rewriting every script that reads Keyboard/Mouse, this creates a virtual
    /// mouse and keyboard and feeds them from the screen: menus, pause and spectate keep working as they are.
    /// In a match: floating stick (left), look by dragging (right), buttons. Elsewhere: a finger is the mouse.
    /// </summary>
    public sealed class TouchControls : MonoBehaviour
    {
        public static bool Active { get; private set; }
        /// <summary>Stick, -1..1 on both axes. Read by PlayerController.</summary>
        public static Vector2 Move;
        public static bool Sprint;
        /// <summary>Extra multiplier on look drags (pixels to mouse counts).</summary>
        public static float LookScale = 1.25f;

        enum Vis { Game, Defuse, Buy, Ui, Paused }
        enum Role { None, Stick, Look, Button, Pointer }

        sealed class Btn
        {
            public string label;
            public Key key;
            public bool fire, ads;
            public int setting; public bool wasDown;
            public Vis vis;
            public bool right, bottom;      // anchored to the right / bottom edge
            public float ox, oy;            // offset from that edge, in 1080p units
            public float r;                 // radius (circle) ...
            public Vector2 half;            // ... or half size (rectangle) when half.x > 0
            public int fontSize = 22;
            public bool down;               // a finger is on it
            public int holdUntil;           // keeps a very short tap alive for a couple of frames
            public Vector2 center;          // resolved each frame
            public bool Pressed => down || Time.frameCount <= holdUntil;
        }

        sealed class Finger
        {
            public Role role;
            public Btn btn;
            public Vector2 origin;          // stick centre, screen px
            public Vector2 pos;             // screen px
            public bool lookToo;            // a finger on FIRE that also aims
        }

        readonly List<Btn> _btns = new List<Btn>();
        readonly Dictionary<int, Finger> _fingers = new Dictionary<int, Finger>();
        readonly List<int> _gone = new List<int>();

        Mouse _mouse;
        Keyboard _kb;
        Texture2D _circle;
        bool _wasGame, _wasUi, _wasPaused;
        bool _sprintLatch;
        Vector2 _look;                      // drag this frame, px
        Vector2 _ptrPos, _ptrDelta;
        bool _left, _right, _ptrDown;
        int _enterUntil;
        bool _lastLeft, _lastRight, _kbWasDown;
        Vector2 _lastPos;
        float W, L, R, T, B, S;

        // ------------------------------------------------------------------ setup
        void Awake()
        {
            Active = true;
            _mouse = InputSystem.AddDevice<Mouse>("TouchMouse");
            _kb = InputSystem.AddDevice<Keyboard>("TouchKeyboard");
            _mouse.MakeCurrent();
            _kb.MakeCurrent();
            _ptrPos = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
            BuildButtons();
            BuildCircle();
        }

        void OnEnable() { EnhancedTouchSupport.Enable(); }
        void OnDisable() { EnhancedTouchSupport.Disable(); }

        void OnDestroy()
        {
            Active = false;
            Move = Vector2.zero;
            Sprint = false;
            if (_mouse != null) InputSystem.RemoveDevice(_mouse);
            if (_kb != null) InputSystem.RemoveDevice(_kb);
        }

        void BuildCircle()
        {
            const int n = 128;
            _circle = new Texture2D(n, n, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01((1f - d) * 24f);
                    // thin brighter ring at the rim so the button reads on any background
                    float ring = Mathf.Clamp01(1f - Mathf.Abs(d - 0.93f) * 28f) * 0.5f;
                    byte v = (byte)(Mathf.Clamp01(a * 0.55f + ring * a) * 255f);
                    px[y * n + x] = new Color32(255, 255, 255, v);
                }
            _circle.SetPixels32(px);
            _circle.Apply();
        }

        void Add(string label, Key key, Vis vis, bool right, bool bottom, float ox, float oy, float r, int font = 22, bool fire = false, bool ads = false)
        {
            _btns.Add(new Btn { label = label, key = key, vis = vis, right = right, bottom = bottom, ox = ox, oy = oy, r = r, fontSize = font, fire = fire, ads = ads });
        }

        void AddRect(string label, Key key, Vis vis, float ox, float oy, float hw, float hh, int font = 26)
        {
            // ox is an offset from the horizontal centre of the screen
            _btns.Add(new Btn { label = label, key = key, vis = vis, ox = ox, oy = oy, half = new Vector2(hw, hh), fontSize = font, bottom = true });
        }

        void BuildButtons()
        {
            // --- in a match (right thumb)
            Add("FIRE", Key.None, Vis.Game, true, true, 210, 300, 118, 28, fire: true);
            Add("ADS", Key.None, Vis.Game, true, true, 450, 430, 84, 24, ads: true);
            Add("JUMP", Key.Space, Vis.Game, true, true, 200, 575, 74);
            Add("RELOAD", Key.R, Vis.Game, true, true, 470, 190, 72, 20);
            Add("CROUCH", Key.C, Vis.Game, true, true, 700, 270, 62, 18);
            // --- in a match (left thumb, above the stick area)
            Add("<", Key.Q, Vis.Game, false, true, 120, 650, 48, 32);
            Add(">", Key.E, Vis.Game, false, true, 280, 650, 48, 32);
            // --- top row
            Add("II", Key.Escape, Vis.Game, true, false, 70, 70, 46, 28);
            Add("TAB", Key.Tab, Vis.Game, true, false, 200, 70, 46, 20);
            Add("1", Key.Digit1, Vis.Game, true, false, 330, 70, 46, 28);
            Add("2", Key.Digit2, Vis.Game, true, false, 450, 70, 46, 28);
            Add("MODE", Key.V, Vis.Game, true, false, 570, 70, 46, 18);
            Add("LOOK", Key.T, Vis.Game, true, false, 690, 70, 46, 18);
            // --- CHARGE mode
            Add("USE", Key.F, Vis.Defuse, true, true, 700, 440, 80, 28);
            Add("BUY", Key.B, Vis.Defuse, true, false, 810, 70, 46, 20);
            for (int i = 0; i < 6; i++)
                Add((i + 1).ToString(), Key.Digit1 + i, Vis.Buy, false, true, 0, 80, 54, 30);   // x set in Layout
            // --- everywhere outside a match, and the pause screen
            Add("MENU", Key.F1, Vis.Ui, false, false, 90, 70, 46, 18);
            // --- menu navigation for a phone (arrows + Enter, the menu already reads these)
            Add("OK", Key.Enter, Vis.Ui, true, true, 190, 200, 105, 34);
            Add("UP", Key.UpArrow, Vis.Ui, true, true, 450, 330, 66, 26);
            Add("DOWN", Key.DownArrow, Vis.Ui, true, true, 450, 130, 66, 22);
            Add("<", Key.LeftArrow, Vis.Ui, true, true, 650, 130, 60, 32);
            Add(">", Key.RightArrow, Vis.Ui, true, true, 800, 130, 60, 32);
            AddRect(MobileSettings.ResLabel, Key.None, Vis.Ui, -640, 120, 170, 50, 22); _btns[_btns.Count - 1].setting = 1;
            AddRect(MobileSettings.FpsLabel, Key.None, Vis.Ui, -640, 230, 170, 50, 22); _btns[_btns.Count - 1].setting = 2;
            AddRect("MATCH MENU", Key.Backspace, Vis.Paused, -260, 240, 210, 62);
            AddRect("STAGE MENU", Key.F1, Vis.Paused, 260, 240, 210, 62);
        }

        // ------------------------------------------------------------------ layout
        void Layout()
        {
            S = Osd.Scale;
            W = Osd.Width;
            var sa = Screen.safeArea;
            float li = sa.x / S, ri = (Screen.width - sa.xMax) / S, ti = (Screen.height - sa.yMax) / S, bi = sa.y / S;
            L = li + 30f; R = W - ri - 30f; T = ti + 30f; B = 1080f - bi - 30f;
            int buy = 0;
            foreach (var b in _btns)
            {
                if (b.half.x > 0f)
                {
                    b.center = new Vector2(W * 0.5f + b.ox, B - b.oy);
                    continue;
                }
                float x = b.right ? R - b.ox : L + b.ox;
                float y = b.bottom ? B - b.oy : T + b.oy;
                if (b.vis == Vis.Buy) { x = W * 0.5f + (buy - 2.5f) * 130f; buy++; }
                b.center = new Vector2(x, y);
            }
        }

        Vector2 ToRef(Vector2 screenPx) => new Vector2(screenPx.x / S, (Screen.height - screenPx.y) / S);

        bool Hit(Btn b, Vector2 refPos)
        {
            if (b.half.x > 0f) return Mathf.Abs(refPos.x - b.center.x) <= b.half.x && Mathf.Abs(refPos.y - b.center.y) <= b.half.y;
            float r = b.r + 14f;   // a little forgiving
            return (refPos - b.center).sqrMagnitude <= r * r;
        }

        // ------------------------------------------------------------------ state
        bool Visible(Btn b, bool game, bool ui, bool paused, MatchManager m)
        {
            switch (b.vis)
            {
                case Vis.Game: return game;
                case Vis.Defuse: return game && m != null && m.mode == GameMode.Defuse;
                case Vis.Buy: return game && m != null && m.BuyOpen;
                case Vis.Ui: return ui && !paused;
                case Vis.Paused: return paused;
            }
            return false;
        }

        void Update()
        {
            Layout();
            var m = MatchManager.Instance;
            bool paused = m != null && m.Paused;
            bool game = m != null && !paused && (m.State == MatchState.Briefing || m.State == MatchState.Live || m.State == MatchState.RoundEnd);
            bool ui = !game;

            // a change of screen drops every finger: nothing may stay pressed across it
            if (game != _wasGame || paused != _wasPaused)
            {
                ReleaseAll();
                _wasGame = game;
                _wasPaused = paused;
            }

            _look = Vector2.zero;
            _ptrDelta = Vector2.zero;
            _ptrDown = false;

            _gone.Clear();
            foreach (var t in ETouch.activeTouches)
            {
                int id = t.touchId;
                Vector2 p = t.screenPosition;
                _fingers.TryGetValue(id, out var f);

                if (f == null && t.began)
                {
                    f = Begin(p, game, ui, paused, m);
                    if (f != null) _fingers[id] = f;
                }
                if (f == null) continue;

                f.pos = p;
                if (!t.inProgress) { _gone.Add(id); continue; }
                Apply(f, t.delta, game);
            }

            // fingers that vanished without an "ended" touch
            foreach (var kv in _fingers)
            {
                bool found = false;
                foreach (var t in ETouch.activeTouches) if (t.touchId == kv.Key && t.inProgress) { found = true; break; }
                if (!found && !_gone.Contains(kv.Key)) _gone.Add(kv.Key);
            }
            foreach (int id in _gone) Release(id);

            ComposeOutputs(game);
            Flush(game, m);
        }

        Finger Begin(Vector2 p, bool game, bool ui, bool paused, MatchManager m)
        {
            Vector2 r = ToRef(p);
            // buttons first
            foreach (var b in _btns)
            {
                if (!Visible(b, game, ui, paused, m) || !Hit(b, r)) continue;
                b.down = true;
                b.holdUntil = Time.frameCount + 2;
                return new Finger { role = Role.Button, btn = b, pos = p, lookToo = b.fire };
            }
            if (game)
            {
                if (r.x < W * 0.45f) return new Finger { role = Role.Stick, origin = p, pos = p };
                return new Finger { role = Role.Look, pos = p };
            }
            // outside a match a finger is a mouse; on the result screen any tap is Enter
            if (m != null && m.State == MatchState.MatchEnd) _enterUntil = Time.frameCount + 2;
            return new Finger { role = Role.Pointer, pos = p };
        }

        void Apply(Finger f, Vector2 delta, bool game)
        {
            switch (f.role)
            {
                case Role.Look:
                    _look += delta;
                    break;
                case Role.Button:
                    if (f.lookToo) _look += delta;        // aim while the thumb stays on FIRE
                    break;
                case Role.Pointer:
                    _ptrDelta += delta;
                    _ptrPos = f.pos;
                    _ptrDown = true;
                    break;
            }
        }

        void Release(int id)
        {
            if (_fingers.TryGetValue(id, out var f))
            {
                if (f.role == Role.Button && f.btn != null) f.btn.down = false;
                if (f.role == Role.Pointer) _ptrPos = f.pos;
                _fingers.Remove(id);
            }
        }

        void ReleaseAll()
        {
            foreach (var b in _btns) { b.down = false; b.holdUntil = 0; }
            _fingers.Clear();
            _sprintLatch = false;
        }

        void ComposeOutputs(bool game)
        {
            Move = Vector2.zero;
            foreach (var f in _fingers.Values)
            {
                if (f.role != Role.Stick) continue;
                float radius = 130f * S;
                Vector2 v = (f.pos - f.origin) / radius;
                if (v.magnitude > 1f) v.Normalize();
                if (v.magnitude < 0.12f) v = Vector2.zero;        // dead zone
                Move = v;
            }
            // push the stick all the way forward to run; it stays on until the stick comes back
            if (Move.magnitude > 0.97f && Move.y > 0.6f) _sprintLatch = true;
            if (Move.magnitude < 0.5f) _sprintLatch = false;
            Sprint = game && _sprintLatch;
        }

        // ------------------------------------------------------------------ to the virtual devices
        void Flush(bool game, MatchManager m)
        {
            HandleSettings();
            // what the "mouse" does
            bool left, right;
            Vector2 delta;
            Vector2 pos = _ptrPos;
            if (game)
            {
                left = FireDown();
                right = AdsDown();
                delta = _look;
                pos = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
            }
            else
            {
                left = _ptrDown; _adsOn = false; _adsPrev = false;
                right = false;
                delta = _ptrDelta;
            }

            if (_mouse != null && (left != _lastLeft || right != _lastRight || pos != _lastPos || delta.sqrMagnitude > 0f))
            {
                using (StateEvent.From(_mouse, out var ev))
                {
                    _mouse.position.WriteValueIntoEvent(pos, ev);
                    _mouse.delta.WriteValueIntoEvent(delta, ev);
                    _mouse.leftButton.WriteValueIntoEvent(left ? 1f : 0f, ev);
                    _mouse.rightButton.WriteValueIntoEvent(right ? 1f : 0f, ev);
                    InputSystem.QueueEvent(ev);
                }
                _lastLeft = left; _lastRight = right; _lastPos = pos;
            }

            // what the "keyboard" does
            bool any = Time.frameCount <= _enterUntil;
            foreach (var b in _btns)
                if (b.key != Key.None && b.Pressed) { any = true; break; }
            if (_kb != null && (any || _kbWasDown))
            {
                using (StateEvent.From(_kb, out var ev))
                {
                    foreach (var b in _btns)
                        if (b.key != Key.None && b.Pressed) _kb[b.key].WriteValueIntoEvent(1f, ev);
                    if (Time.frameCount <= _enterUntil) _kb[Key.Enter].WriteValueIntoEvent(1f, ev);
                    InputSystem.QueueEvent(ev);
                }
                _kbWasDown = any;
            }
        }

        void HandleSettings()
        {
            foreach (var b in _btns)
            {
                if (b.setting == 0) continue;
                bool p = b.Pressed;
                if (p && !b.wasDown)
                {
                    if (b.setting == 1) MobileSettings.CycleRes(); else MobileSettings.CycleFps();
                }
                b.wasDown = p;
                b.label = b.setting == 1 ? MobileSettings.ResLabel : MobileSettings.FpsLabel;
            }
        }

        bool FireDown() { foreach (var b in _btns) if (b.fire && b.Pressed) return true; return false; }
        bool _adsOn, _adsPrev;
        bool AdsDown()
        {
            bool p = false;
            foreach (var b in _btns) if (b.ads && b.Pressed) p = true;
            if (p && !_adsPrev) _adsOn = !_adsOn;   // tap = toggle
            _adsPrev = p;
            return _adsOn;
        }

        // ------------------------------------------------------------------ drawing
        void Circle(Vector2 c, float r, Color col)
        {
            var old = GUI.color;
            GUI.color = col;
            GUI.DrawTexture(new Rect((c.x - r) * S, (c.y - r) * S, r * 2f * S, r * 2f * S), _circle);
            GUI.color = old;
        }

        void OnGUI()
        {
            if (Event.current.type != EventType.Repaint || _circle == null) return;
            GUI.depth = -100;
            var m = MatchManager.Instance;
            bool paused = m != null && m.Paused;
            bool game = m != null && !paused && (m.State == MatchState.Briefing || m.State == MatchState.Live || m.State == MatchState.RoundEnd);
            bool ui = !game;

            if (game)
            {
                // the stick: where the thumb landed, or a faint hint where it will
                Finger stick = null;
                foreach (var f in _fingers.Values) if (f.role == Role.Stick) stick = f;
                if (stick != null)
                {
                    Vector2 o = ToRef(stick.origin);
                    Vector2 d = (stick.pos - stick.origin) / S;
                    if (d.magnitude > 130f) d = d.normalized * 130f;
                    d.y = -d.y;
                    Circle(o, 150f, new Color(1f, 1f, 1f, 0.22f));
                    Circle(o + d, 62f, new Color(1f, 1f, 1f, _sprintLatch ? 0.6f : 0.4f));
                }
                else Circle(new Vector2(L + 330f, B - 310f), 150f, new Color(1f, 1f, 1f, 0.07f));
            }

            foreach (var b in _btns)
            {
                if (!Visible(b, game, ui, paused, m)) continue;
                bool on = b.Pressed;
                var col = new Color(1f, 1f, 1f, on ? 0.6f : 0.3f);
                if (b.fire) col = new Color(1f, 0.35f, 0.3f, on ? 0.7f : 0.4f);
                if (b.half.x > 0f)
                {
                    var rc = new Rect(b.center.x - b.half.x, b.center.y - b.half.y, b.half.x * 2f, b.half.y * 2f);
                    Osd.Box(rc, new Color(0f, 0f, 0f, on ? 0.7f : 0.5f));
                    Osd.Frame(rc, Osd.Green, 3f);
                }
                else Circle(b.center, b.r, col);
                Osd.Label(new Rect(b.center.x - 140f, b.center.y - 20f, 280f, 40f), b.label, Osd.White, b.fontSize, TextAnchor.MiddleCenter);
            }
        }
    }
}
