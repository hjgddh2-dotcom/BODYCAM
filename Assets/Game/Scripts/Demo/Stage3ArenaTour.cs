using System;
using Game.Rendering;
using Game.UI;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Game.Demo
{
    /// <summary>Stage 3 showcase: fly through the arena, drop into a walking body camera, jump between viewpoints,
    /// toggle the lens and a top-down plan of the level.</summary>
    public sealed class Stage3ArenaTour : MonoBehaviour
    {
        [Serializable]
        public class Viewpoint
        {
            public string title;
            public Vector3 position;
            public float yaw, pitch;
        }

        public FlyCamera fly;
        public Camera flyCamera;
        public BodycamLens flyLens;
        public GameObject walker;            // DemoWalker rig with its own body camera
        public Camera mapCamera;             // orthographic, looks straight down
        public Viewpoint[] viewpoints;
        public string mapTitle = "HANGAR 7";
        public string mapInfo = "";

        RenderTexture _mapRT;
        bool _walking, _help = true, _showMap = true;
        int _view = -1;

        void Start()
        {
            _mapRT = new RenderTexture(1024, 512, 16) { name = "ArenaPlan" };
            mapCamera.targetTexture = _mapRT;
            StartCoroutine(RenderPlan());
            SetWalking(false);
            LockCursor(true);
            Jump(0);
        }

        // The plan is static: let the camera draw a few frames into its texture, then switch it off.
        System.Collections.IEnumerator RenderPlan()
        {
            // Drawn with the baked light only: the realtime sun has no shadows this far from an orthographic camera.
            var sun = RenderSettings.sun;
            if (sun != null) sun.enabled = false;
            mapCamera.enabled = true;
            for (int i = 0; i < 4; i++) yield return null;
            mapCamera.enabled = false;
            if (sun != null) sun.enabled = true;
        }

        static void LockCursor(bool on)
        {
            Cursor.lockState = on ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !on;
        }

        public void SetWalking(bool on)
        {
            _walking = on;
            if (on)
            {
                // Drop the walker under the flying camera.
                Vector3 p = fly.transform.position;
                if (Physics.Raycast(p, Vector3.down, out var hit, 30f)) p = hit.point + Vector3.up * 0.05f;
                var cc = walker.GetComponent<CharacterController>();
                cc.enabled = false;
                walker.transform.SetPositionAndRotation(p, Quaternion.Euler(0f, fly.transform.eulerAngles.y, 0f));
                cc.enabled = true;
            }
            walker.SetActive(on);
            fly.gameObject.SetActive(!on);
            if (Application.isPlaying) LockCursor(true);
        }

        public void Jump(int index)
        {
            if (viewpoints == null || viewpoints.Length == 0) return;
            _view = (index + viewpoints.Length) % viewpoints.Length;
            var v = viewpoints[_view];
            if (_walking) SetWalking(false);
            fly.Teleport(v.position, v.yaw, v.pitch);
        }

        void Update()
        {
            var kb = Keyboard.current;
            var mouse = Mouse.current;
            if (kb == null) return;
            if (kb.escapeKey.wasPressedThisFrame) LockCursor(false);
            if (mouse != null && mouse.leftButton.wasPressedThisFrame) LockCursor(true);
            if (kb.fKey.wasPressedThisFrame) SetWalking(!_walking);
            if (kb.bKey.wasPressedThisFrame) flyLens.enabled = !flyLens.enabled;
            if (kb.mKey.wasPressedThisFrame) _showMap = !_showMap;
            if (kb.hKey.wasPressedThisFrame) _help = !_help;
            if (kb.rightBracketKey.wasPressedThisFrame) Jump(_view + 1);
            if (kb.leftBracketKey.wasPressedThisFrame) Jump(_view - 1);
            for (int i = 0; viewpoints != null && i < viewpoints.Length && i < 9; i++)
                if (kb[Key.Digit1 + i].wasPressedThisFrame) Jump(i);
        }

        void OnGUI()
        {
            float w = Osd.Width;
            Osd.Label(new Rect(60, 44, 900, 30), "MAP  5 V 5", Osd.Green, 22);
            Osd.Label(new Rect(60, 72, 1200, 60), mapTitle, Osd.White, 50);
            Osd.Label(new Rect(60, 132, 1400, 30), mapInfo, Osd.Dim, 22);
            string mode = _walking ? "BODYCAM WALK" : "FREE FLIGHT" + (flyLens.enabled ? "  LENS ON" : "");
            Osd.Label(new Rect(w - 660, 44, 600, 30), mode, Osd.White, 24, TextAnchor.UpperRight);
            if (!_walking && _view >= 0)
                Osd.Label(new Rect(w - 660, 76, 600, 30), $"VIEW {_view + 1:00}/{viewpoints.Length:00}  {viewpoints[_view].title}", Osd.Dim, 22, TextAnchor.UpperRight);

            if (_showMap)
            {
                const float mw = 560f, mh = 280f;
                var r = new Rect(w - mw - 60, 1080 - mh - 60, mw, mh);
                float s = Osd.Scale;
                GUI.DrawTexture(new Rect(r.x * s, r.y * s, r.width * s, r.height * s), _mapRT, ScaleMode.StretchToFill, false);
                Osd.Frame(r, Osd.Green, 2f);
                // Marker for the current camera position.
                Transform t = _walking ? walker.transform : fly.transform;
                Vector3 vp = mapCamera.WorldToViewportPoint(t.position);
                var dot = new Rect(r.x + vp.x * mw - 5, r.y + (1 - vp.y) * mh - 5, 10, 10);
                Osd.Box(dot, Osd.Red);
                Osd.Label(new Rect(r.x, r.y - 30, 300, 28), "PLAN  [M]", Osd.Dim, 20);
            }

            if (!_help)
            {
                Osd.Label(new Rect(60, 1010, 400, 30), "[H] CONTROLS", Osd.Dim, 20);
                return;
            }
            string[] lines =
            {
                "[WASD]    MOVE     [Q][E] DOWN / UP",
                "[SHIFT]   FAST     [CTRL] SLOW     WHEEL SPEED",
                "[1..9]    VIEWPOINTS     [ [ ] ] PREV / NEXT",
                "[F]       DROP IN AS BODYCAM / BACK TO FLIGHT",
                "[B]       LENS IN FLIGHT     [M] PLAN     [H] HIDE",
            };
            float y = 1030 - lines.Length * 28;
            foreach (var l in lines) { Osd.Label(new Rect(60, y, 1000, 28), l, Osd.Dim, 20); y += 28; }
        }

        void OnDestroy()
        {
            if (_mapRT != null) _mapRT.Release();
        }
    }
}
