using UnityEngine;

namespace Game.UI
{
    /// <summary>Camera-firmware style on-screen display: monospaced text, white and terminal green, no panels.</summary>
    public static class Osd
    {
        public static readonly Color Green = new Color(0.30f, 1f, 0.38f);
        public static readonly Color White = new Color(0.96f, 0.96f, 0.96f);
        public static readonly Color Dim = new Color(0.96f, 0.96f, 0.96f, 0.55f);
        public static readonly Color Red = new Color(1f, 0.22f, 0.2f);

        static Font _font;
        static GUIStyle _style;
        static Texture2D _white;

        /// <summary>UI scale so the layout is authored for 1080p.</summary>
        public static float Scale => Screen.height / 1080f;

        public static Texture2D WhiteTex
        {
            get
            {
                if (_white == null)
                {
                    _white = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
                    _white.SetPixel(0, 0, Color.white);
                    _white.Apply();
                }
                return _white;
            }
        }

        static GUIStyle Style(int size, TextAnchor anchor)
        {
            if (_font == null)
                _font = Font.CreateDynamicFontFromOSFont(new[] { "Consolas", "Lucida Console", "Courier New" }, 32);
            _style ??= new GUIStyle { richText = true, wordWrap = false };
            _style.font = _font;
            _style.fontSize = Mathf.Max(8, Mathf.RoundToInt(size * Scale));
            _style.alignment = anchor;
            _style.fontStyle = FontStyle.Bold;
            return _style;
        }

        /// <summary>Text in 1080p reference pixels with a hard drop shadow, like burned-in camera text.</summary>
        public static void Label(Rect r, string text, Color color, int size = 26, TextAnchor anchor = TextAnchor.UpperLeft)
        {
            float s = Scale;
            var px = new Rect(r.x * s, r.y * s, r.width * s, r.height * s);
            var style = Style(size, anchor);
            float o = Mathf.Max(1f, 2f * s);
            style.normal.textColor = new Color(0f, 0f, 0f, 0.75f * color.a);
            GUI.Label(new Rect(px.x + o, px.y + o, px.width, px.height), text, style);
            style.normal.textColor = color;
            GUI.Label(px, text, style);
        }

        public static void Box(Rect r, Color color)
        {
            float s = Scale;
            var old = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(new Rect(r.x * s, r.y * s, r.width * s, r.height * s), WhiteTex);
            GUI.color = old;
        }

        /// <summary>Thin rectangular outline (the "detector frame").</summary>
        public static void Frame(Rect r, Color color, float thickness = 2f)
        {
            Box(new Rect(r.x, r.y, r.width, thickness), color);
            Box(new Rect(r.x, r.yMax - thickness, r.width, thickness), color);
            Box(new Rect(r.x, r.y, thickness, r.height), color);
            Box(new Rect(r.xMax - thickness, r.y, thickness, r.height), color);
        }

        /// <summary>Reference-space width of the screen (height is always 1080).</summary>
        public static float Width => Screen.width / Scale;

        public static string Timecode(float seconds)
        {
            int t = Mathf.FloorToInt(seconds);
            int f = Mathf.FloorToInt((seconds - t) * 30f);
            return $"{t / 3600:00}:{t / 60 % 60:00}:{t % 60:00}:{f:00}";
        }
    }
}
