using System;
using System.Collections.Generic;
using Game.Rendering;
using Game.UI;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Game.Demo
{
    /// <summary>Stage 2 showcase: orbit every model, pull it apart, inspect single parts and the texture channels.</summary>
    public sealed class ModelViewer : MonoBehaviour
    {
        [Serializable]
        public class Entry
        {
            public string title;
            public string type;
            public string spec;
            public GameObject prefab;
            public bool character;
            public string[] hidden;
        }

        sealed class Part
        {
            public string name;
            public Transform t;
            public Renderer r;
            public Vector3 rest, vec;
            public int tris;
            public int[] slotSet;
        }

        public Entry[] entries;
        public OrbitCamera orbit;
        public BodycamLens lens;
        public GameObject studioRig;
        public GameObject warehouseRig;
        public ReflectionProbe probe;
        public Vector3 weaponStand = new Vector3(0f, 1.2f, 0f);

        static readonly string[] Channels = { "LIT", "BASE COLOR", "NORMAL (RG)", "MASK  R-METAL  G-AO" };
        static readonly int Emission = Shader.PropertyToID("_EmissionColor");

        readonly List<Part> _parts = new List<Part>();
        readonly List<Material[]> _sets = new List<Material[]>();   // per source material: one material per channel
        readonly List<Material> _sources = new List<Material>();
        MaterialPropertyBlock _mpb;
        GameObject _root;
        Bounds _bounds;
        int _index, _channel, _hover = -1, _isolated = -1, _totalTris;
        float _explode, _explodeGoal;
        bool _help = true, _warehouse;

        void Start()
        {
            _mpb = new MaterialPropertyBlock();
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            SetLighting(false);
            Show(0);
        }

        // ------------------------------------------------------------------ model lifecycle
        public void Show(int index)
        {
            _index = (index + entries.Length) % entries.Length;
            if (_root != null) Destroy(_root);
            foreach (var set in _sets) foreach (var m in set) Destroy(m);
            _parts.Clear(); _sets.Clear(); _sources.Clear();
            _hover = _isolated = -1;
            _explode = _explodeGoal = 0f;

            var e = entries[_index];
            _root = new GameObject("Model");
            var inst = Instantiate(e.prefab, _root.transform);
            var renderers = new List<Renderer>();
            if (e.character)
            {
                if (e.hidden != null)
                    foreach (var h in e.hidden)
                        foreach (var t in inst.GetComponentsInChildren<Transform>(true))
                            if (t.name == h) t.gameObject.SetActive(false);
                CharacterPoser.RelaxedPose(inst.transform);
                foreach (var go in CharacterPoser.BakeToStatic(inst.transform)) renderers.Add(go.GetComponent<Renderer>());
            }
            else
            {
                _root.transform.position = weaponStand;
                renderers.AddRange(inst.GetComponentsInChildren<MeshRenderer>(true));
            }

            // Every part becomes a direct child of the model root so it can travel on its own.
            foreach (var r in renderers) r.transform.SetParent(_root.transform, true);
            _bounds = renderers[0].bounds;
            foreach (var r in renderers) _bounds.Encapsulate(r.bounds);
            if (e.character)
            {
                _root.transform.position -= Vector3.up * _bounds.min.y;
                _bounds.center -= Vector3.up * _bounds.min.y;
            }

            _totalTris = 0;
            float size = _bounds.size.magnitude;
            foreach (var r in renderers)
            {
                var mesh = r.GetComponent<MeshFilter>().sharedMesh;
                int tris = 0;
                for (int s = 0; s < mesh.subMeshCount; s++) tris += (int)mesh.GetIndexCount(s) / 3;
                _totalTris += tris;
                var col = r.gameObject.AddComponent<MeshCollider>();
                col.sharedMesh = mesh;

                var src = r.sharedMaterials;
                var slots = new int[src.Length];
                for (int i = 0; i < src.Length; i++) slots[i] = SetIndex(src[i]);

                Vector3 v = r.bounds.center - _bounds.center;
                Vector3 dir = v.sqrMagnitude > 1e-6f ? v.normalized : Vector3.up;
                _parts.Add(new Part
                {
                    name = r.name.Replace('_', ' ').ToUpperInvariant(), t = r.transform, r = r, rest = r.transform.position,
                    vec = (e.character ? new Vector3(v.x * 1.5f, v.y * 0.45f, v.z * 2.2f) : v * 0.6f) + dir * size * 0.05f,
                    tris = tris, slotSet = slots,
                });
            }
            if (e.character)
            {
                // Keep the exploded outfit above the floor.
                float low = 0f;
                foreach (var p in _parts) low = Mathf.Min(low, p.r.bounds.min.y + p.vec.y);
                foreach (var p in _parts) p.vec += Vector3.up * (0.03f - low);
            }
            _parts.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
            ApplyChannel();
            orbit.yaw = e.character ? 205f : 60f;
            orbit.pitch = e.character ? 6f : 12f;
            Refocus(true);
        }

        int SetIndex(Material source)
        {
            int i = _sources.IndexOf(source);
            if (i >= 0) return i;
            var lit = new Material(source);
            lit.EnableKeyword("_EMISSION");
            lit.SetColor(Emission, Color.black);
            var unlit = Shader.Find("Universal Render Pipeline/Unlit");
            Material Flat(string tex)
            {
                var m = new Material(unlit);
                m.SetTexture("_BaseMap", source.GetTexture(tex));
                m.SetColor("_BaseColor", Color.white);
                return m;
            }
            _sources.Add(source);
            _sets.Add(new[] { lit, Flat("_BaseMap"), Flat("_BumpMap"), Flat("_MetallicGlossMap") });
            return _sources.Count - 1;
        }

        public void SetExploded(bool on)
        {
            _explodeGoal = on ? 1f : 0f;
            if (_isolated < 0) Refocus(false);
        }

        public void SetChannel(int channel)
        {
            _channel = Mathf.Clamp(channel, 0, Channels.Length - 1);
            ApplyChannel();
        }

        void ApplyChannel()
        {
            foreach (var p in _parts)
            {
                var mats = new Material[p.slotSet.Length];
                for (int i = 0; i < mats.Length; i++) mats[i] = _sets[p.slotSet[i]][_channel];
                p.r.sharedMaterials = mats;
            }
        }

        Bounds CurrentBounds()
        {
            if (_isolated >= 0) return _parts[_isolated].r.bounds;
            var b = new Bounds(_bounds.center, _bounds.size);
            if (_explodeGoal > 0.5f)
                foreach (var p in _parts) b.Encapsulate(p.r.bounds.center - (p.t.position - p.rest) + p.vec);
            return b;
        }

        void Refocus(bool snap)
        {
            orbit.Focus(CurrentBounds(), _isolated >= 0 ? 1.7f : 1.15f);
            if (snap) orbit.Snap();
        }

        public void Isolate(int part)
        {
            _isolated = part;
            for (int i = 0; i < _parts.Count; i++) _parts[i].r.enabled = part < 0 || i == part;
            Refocus(false);
        }

        public void SetLighting(bool warehouse)
        {
            _warehouse = warehouse;
            studioRig.SetActive(!warehouse);
            warehouseRig.SetActive(warehouse);
            RenderSettings.ambientLight = warehouse ? new Color(0.075f, 0.075f, 0.08f) : new Color(0.16f, 0.165f, 0.175f);
            if (probe != null) probe.RenderProbe();
        }

        // ------------------------------------------------------------------ input
        void Update()
        {
            var kb = Keyboard.current;
            var mouse = Mouse.current;
            if (kb == null || mouse == null) return;

            if (kb.rightArrowKey.wasPressedThisFrame || kb.dKey.wasPressedThisFrame) Show(_index + 1);
            if (kb.leftArrowKey.wasPressedThisFrame || kb.aKey.wasPressedThisFrame) Show(_index - 1);
            for (int i = 0; i < entries.Length && i < 9; i++)
                if (kb[Key.Digit1 + i].wasPressedThisFrame) Show(i);

            if (kb.spaceKey.wasPressedThisFrame || kb.eKey.wasPressedThisFrame) SetExploded(_explodeGoal < 0.5f);
            if (kb.rKey.wasPressedThisFrame) orbit.autoRotate = !orbit.autoRotate;
            if (kb.mKey.wasPressedThisFrame) SetChannel((_channel + 1) % Channels.Length);
            if (kb.lKey.wasPressedThisFrame) SetLighting(!_warehouse);
            if (kb.bKey.wasPressedThisFrame) lens.enabled = !lens.enabled;
            if (kb.fKey.wasPressedThisFrame) Refocus(false);
            if (kb.hKey.wasPressedThisFrame) _help = !_help;
            if (kb.escapeKey.wasPressedThisFrame) Isolate(-1);
            if (kb.downArrowKey.wasPressedThisFrame) Isolate((_isolated + 1) % _parts.Count);
            if (kb.upArrowKey.wasPressedThisFrame) Isolate((_isolated - 1 + _parts.Count) % _parts.Count);

            _explode = Mathf.MoveTowards(_explode, _explodeGoal, Time.deltaTime * 1.4f);
            float k = Mathf.SmoothStep(0f, 1f, _explode);
            foreach (var p in _parts) p.t.position = p.rest + p.vec * k;

            // Hover and click-to-isolate.
            int hover = -1;
            var cam = orbit.GetComponent<Camera>();
            if (!mouse.leftButton.isPressed && !mouse.rightButton.isPressed)
            {
                Physics.SyncTransforms();
                if (Physics.Raycast(cam.ScreenPointToRay(mouse.position.ReadValue()), out var hit, 50f))
                    hover = _parts.FindIndex(p => p.t == hit.transform);
            }
            else hover = _hover;
            if (hover != _hover)
            {
                _hover = hover;
                for (int i = 0; i < _parts.Count; i++)
                {
                    _mpb.SetColor(Emission, i == _hover && _channel == 0 ? new Color(0.03f, 0.22f, 0.06f) : Color.black);
                    _parts[i].r.SetPropertyBlock(_mpb);
                }
            }
            if (mouse.leftButton.wasReleasedThisFrame && !orbit.Dragged)
                Isolate(_hover >= 0 && _hover != _isolated ? _hover : -1);
        }

        // ------------------------------------------------------------------ overlay
        void OnGUI()
        {
            var e = entries[_index];
            float w = Osd.Width;
            Osd.Label(new Rect(60, 44, 900, 30), $"ASSET {_index + 1:00}/{entries.Length:00}   {e.type}", Osd.Green, 22);
            Osd.Label(new Rect(60, 72, 1200, 60), e.title, Osd.White, 50);
            Osd.Label(new Rect(60, 132, 1200, 30), e.spec, Osd.Dim, 22);

            Osd.Label(new Rect(w - 660, 44, 600, 30), $"TRIS {_totalTris:N0}   PARTS {_parts.Count}", Osd.White, 24, TextAnchor.UpperRight);
            Osd.Label(new Rect(w - 660, 76, 600, 30), "VIEW  " + Channels[_channel], _channel == 0 ? Osd.Dim : Osd.Green, 22, TextAnchor.UpperRight);
            Osd.Label(new Rect(w - 660, 104, 600, 30), "LIGHT " + (_warehouse ? "WAREHOUSE" : "STUDIO") + (lens.enabled ? "   LENS ON" : ""),
                Osd.Dim, 22, TextAnchor.UpperRight);

            int shown = _isolated >= 0 ? _isolated : _hover;
            if (shown >= 0)
            {
                var p = _parts[shown];
                Osd.Label(new Rect(w - 760, 930, 700, 40), p.name, Osd.Green, 38, TextAnchor.UpperRight);
                Osd.Label(new Rect(w - 760, 976, 700, 30), $"PART {shown + 1:00}/{_parts.Count:00}   {p.tris:N0} TRIS" + (_isolated >= 0 ? "   ISOLATED" : ""),
                    Osd.White, 22, TextAnchor.UpperRight);
            }

            if (!_help)
            {
                Osd.Label(new Rect(60, 1010, 400, 30), "[H] CONTROLS", Osd.Dim, 20);
                return;
            }
            string[] lines =
            {
                "[A][D]    PREV / NEXT ASSET",
                "[SPACE]   EXPLODED VIEW",
                "[CLICK]   ISOLATE PART    [UP][DOWN] STEP    [ESC] ALL",
                "[M]       TEXTURE CHANNEL",
                "[L]       LIGHTING        [B] BODYCAM LENS",
                "[R]       AUTO ROTATE     [F] FRAME",
                "DRAG ORBIT   RMB PAN   WHEEL ZOOM   [H] HIDE",
            };
            float y = 1030 - lines.Length * 28;
            foreach (var l in lines) { Osd.Label(new Rect(60, y, 1000, 28), l, Osd.Dim, 20); y += 28; }
        }
    }
}
