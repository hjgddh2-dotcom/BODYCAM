using System.Collections.Generic;
using Game.Combat;
using UnityEngine;
using UnityEngine.Rendering;

namespace Game.World
{
    /// <summary>
    /// A chipboard panel that comes apart. On the first damaging hit the sheet is cut into a few hundred
    /// irregular shards, each with its own strength. Bullets knock shards out; a shard that goes takes its
    /// neighbours' strength with it; whatever is no longer connected to the timber frame falls off in one piece
    /// under gravity. Holes are real: rounds, light and sight pass through them, the frame behind does not move.
    /// </summary>
    public sealed class DestructibleWall : MonoBehaviour
    {
        public SheetProfile profile;

        public static readonly List<DestructibleWall> Damaged = new List<DestructibleWall>();
        static readonly List<GameObject> Chunks = new List<GameObject>();
        const float Cell = 0.062f;
        const int MaxChunks = 26;

        float[] _xs, _ys;
        bool[] _fixedX, _fixedY;
        int _nx, _ny, _alive;
        Vector2[] _v;
        bool[] _diag, _present, _support;
        float[] _hp;
        byte[] _mark;
        int[] _queue;
        Mesh _mesh, _original;
        GameObject _sheet;
        MeshFilter _filter;
        SwingDoor _door;
        readonly List<Transform> _marks = new List<Transform>();
        bool _dirty;

        public bool Broken => _hp != null;
        public float Remaining => _hp == null ? 1f : (float)_alive / Mathf.Max(1, _total);
        int _total;

        /// <summary>How far along a ray the sheet is passed.</summary>
        public float PassDistance(Vector3 worldDir)
        {
            float c = Mathf.Abs(Vector3.Dot(transform.forward, worldDir));
            return (Mathf.Abs(profile.front - profile.back) + 0.008f) / Mathf.Max(c, 0.15f);
        }

        static bool In(Rect[] rects, Vector2 p, float grow = 0f)
        {
            foreach (var r in rects)
                if (p.x >= r.xMin - grow && p.x <= r.xMax + grow && p.y >= r.yMin - grow && p.y <= r.yMax + grow) return true;
            return false;
        }

        /// <summary>What a ray that hit this module's collider at a point has actually met.</summary>
        public SheetHit Classify(Vector3 world)
        {
            Vector3 p = transform.InverseTransformPoint(world);
            float lo = Mathf.Min(profile.front, profile.back) - 0.005f, hi = Mathf.Max(profile.front, profile.back) + 0.005f;
            var uv = new Vector2(p.x, p.y);
            if (p.z < lo || p.z > hi || !In(profile.pieces, uv, 0.002f)) return SheetHit.None;
            if (_hp == null) return SheetHit.Solid;
            int s = ShardAt(uv);
            if (s >= 0 && _hp[s] > 0f) return SheetHit.Solid;
            return In(profile.supports, uv) ? SheetHit.Frame : SheetHit.Open;
        }

        public bool BackedByFrame(Vector3 world)
        {
            Vector3 p = transform.InverseTransformPoint(world);
            return In(profile.supports, new Vector2(p.x, p.y));
        }

        // ------------------------------------------------------------------ the grid of shards
        static float[] Lines(List<float> marks, out bool[] isFixed)
        {
            marks.Sort();
            var edges = new List<float>();
            foreach (float m in marks) if (edges.Count == 0 || m - edges[edges.Count - 1] > 0.004f) edges.Add(m);
            var lines = new List<float>();
            var fix = new List<bool>();
            for (int i = 0; i < edges.Count - 1; i++)
            {
                int n = Mathf.Max(1, Mathf.CeilToInt((edges[i + 1] - edges[i]) / Cell - 0.2f));
                for (int k = 0; k < n; k++) { lines.Add(Mathf.Lerp(edges[i], edges[i + 1], (float)k / n)); fix.Add(k == 0); }
            }
            lines.Add(edges[edges.Count - 1]); fix.Add(true);
            isFixed = fix.ToArray();
            return lines.ToArray();
        }

        void Build()
        {
            var mx = new List<float>(); var my = new List<float>();
            foreach (var r in profile.pieces) { mx.Add(r.xMin); mx.Add(r.xMax); my.Add(r.yMin); my.Add(r.yMax); }
            _xs = Lines(mx, out _fixedX); _ys = Lines(my, out _fixedY);
            _nx = _xs.Length - 1; _ny = _ys.Length - 1;
            var rnd = new System.Random(Mathf.RoundToInt(transform.position.x * 131f + transform.position.z * 977f + transform.position.y * 53f));
            float R() => (float)rnd.NextDouble();

            _v = new Vector2[(_nx + 1) * (_ny + 1)];
            for (int j = 0; j <= _ny; j++)
                for (int i = 0; i <= _nx; i++)
                {
                    float x = _xs[i], y = _ys[j];
                    // inner corners are pushed about so no two shards are the same shape
                    if (!_fixedX[i]) x += (R() - 0.5f) * 0.62f * Mathf.Min(_xs[i] - _xs[i - 1], _xs[i + 1] - _xs[i]);
                    if (!_fixedY[j]) y += (R() - 0.5f) * 0.62f * Mathf.Min(_ys[j] - _ys[j - 1], _ys[j + 1] - _ys[j]);
                    _v[j * (_nx + 1) + i] = new Vector2(x, y);
                }

            int cells = _nx * _ny, shards = cells * 2;
            _diag = new bool[cells]; _present = new bool[cells];
            _hp = new float[shards]; _support = new bool[shards];
            _mark = new byte[shards]; _queue = new int[shards];
            _alive = 0;
            for (int j = 0; j < _ny; j++)
                for (int i = 0; i < _nx; i++)
                {
                    int c = j * _nx + i;
                    var mid = new Vector2((_xs[i] + _xs[i + 1]) * 0.5f, (_ys[j] + _ys[j + 1]) * 0.5f);
                    _diag[c] = R() < 0.5f;
                    _present[c] = In(profile.pieces, mid);
                    if (!_present[c]) continue;
                    bool held = false;
                    foreach (var s in profile.supports)
                        if (_xs[i] < s.xMax + 0.004f && _xs[i + 1] > s.xMin - 0.004f && _ys[j] < s.yMax + 0.004f && _ys[j + 1] > s.yMin - 0.004f) { held = true; break; }
                    for (int k = 0; k < 2; k++)
                    {
                        _hp[c * 2 + k] = (35f + R() * 55f) * profile.toughness;       // board is not uniform: some of it lets go sooner
                        _support[c * 2 + k] = held;
                        _alive++;
                    }
                }
            _total = _alive;

            // The sheet becomes its own object; the module keeps only its frame.
            _door = GetComponent<SwingDoor>();
            // paper and paint on the panel go with the board they are on
            foreach (Transform child in transform) if (child.name.StartsWith("Decal")) _marks.Add(child);
            _filter = GetComponent<MeshFilter>();
            _original = _filter.sharedMesh;
            _filter.sharedMesh = profile.frameMesh;
            var parent = GetComponent<MeshRenderer>();
            _sheet = new GameObject("Sheet");
            _sheet.transform.SetParent(transform, false);
            _mesh = new Mesh { name = "Sheet" };
            _mesh.MarkDynamic();
            _sheet.AddComponent<MeshFilter>().sharedMesh = _mesh;
            var r2 = _sheet.AddComponent<MeshRenderer>();
            r2.sharedMaterial = profile.sheetMaterial;
            r2.shadowCastingMode = ShadowCastingMode.On;
            r2.lightProbeUsage = LightProbeUsage.BlendProbes;
            r2.reflectionProbeUsage = parent.reflectionProbeUsage;
            Damaged.Add(this);
            _dirty = true;
            enabled = true;
        }

        void Tri(int s, out int a, out int b, out int c)
        {
            int cell = s >> 1, i = cell % _nx, j = cell / _nx, w = _nx + 1;
            int v00 = j * w + i, v10 = v00 + 1, v01 = v00 + w, v11 = v01 + 1;
            if (_diag[cell]) { if ((s & 1) == 0) { a = v00; b = v10; c = v11; } else { a = v00; b = v11; c = v01; } }
            else { if ((s & 1) == 0) { a = v00; b = v10; c = v01; } else { a = v10; b = v11; c = v01; } }
        }

        int Shard(int i, int j, int k) => i < 0 || j < 0 || i >= _nx || j >= _ny || !_present[j * _nx + i] ? -1 : (j * _nx + i) * 2 + k;
        int LeftOf(int i, int j) => i < 0 || j < 0 || i >= _nx || j >= _ny ? -1 : Shard(i, j, _diag[j * _nx + i] ? 1 : 0);
        int RightOf(int i, int j) => i < 0 || j < 0 || i >= _nx || j >= _ny ? -1 : Shard(i, j, _diag[j * _nx + i] ? 0 : 1);

        /// <summary>The shard on the other side of edge e (a-b, b-c, c-a), or -1.</summary>
        int Neighbour(int s, int e)
        {
            int cell = s >> 1, i = cell % _nx, j = cell / _nx, k = s & 1;
            if (_diag[cell])
            {
                if (k == 0) return e == 0 ? Shard(i, j - 1, 1) : e == 1 ? LeftOf(i + 1, j) : s + 1;
                return e == 0 ? s - 1 : e == 1 ? Shard(i, j + 1, 0) : RightOf(i - 1, j);
            }
            if (k == 0) return e == 0 ? Shard(i, j - 1, 1) : e == 1 ? s + 1 : RightOf(i - 1, j);
            return e == 0 ? LeftOf(i + 1, j) : e == 1 ? Shard(i, j + 1, 0) : s - 1;
        }

        static int Find(float[] lines, float x)
        {
            int lo = 0, hi = lines.Length - 2;
            if (x <= lines[0]) return 0;
            if (x >= lines[lines.Length - 1]) return hi;
            while (lo < hi)
            {
                int mid = (lo + hi + 1) >> 1;
                if (lines[mid] <= x) lo = mid; else hi = mid - 1;
            }
            return lo;
        }

        static float Hash(int n)
        {
            unchecked
            {
                uint h = (uint)n * 2654435761u;
                h ^= h >> 15; h *= 2246822519u; h ^= h >> 13;
                return (h & 0xFFFFFF) / 16777216f;
            }
        }

        static float Side(Vector2 p, Vector2 a, Vector2 b) => (b.x - a.x) * (p.y - a.y) - (b.y - a.y) * (p.x - a.x);

        int ShardAt(Vector2 p)
        {
            int i = Find(_xs, p.x), j = Find(_ys, p.y), cell = j * _nx + i;
            if (!_present[cell]) return -1;
            Tri(cell * 2, out int a, out int b, out int c);
            float d0 = Side(p, _v[a], _v[b]), d1 = Side(p, _v[b], _v[c]), d2 = Side(p, _v[c], _v[a]);
            bool inFirst = (d0 >= 0f && d1 >= 0f && d2 >= 0f) || (d0 <= 0f && d1 <= 0f && d2 <= 0f);
            return cell * 2 + (inFirst ? 0 : 1);
        }

        Vector3 Centre(int s)
        {
            Tri(s, out int a, out int b, out int c);
            Vector2 m = (_v[a] + _v[b] + _v[c]) / 3f;
            return transform.TransformPoint(new Vector3(m.x, m.y, (profile.front + profile.back) * 0.5f));
        }

        // ------------------------------------------------------------------ damage
        /// <summary>A round goes into the sheet. Returns true if it knocked board out rather than drilling a hole.</summary>
        public bool Damage(Vector3 world, Vector3 direction, float amount)
        {
            if (_hp == null) Build();
            if (_door != null) _door.Push(world, direction, amount * 0.03f);
            Vector3 p = transform.InverseTransformPoint(world);
            int s = ShardAt(new Vector2(p.x, p.y));
            if (s < 0 || _hp[s] <= 0f) return false;
            bool broke = false;
            _hp[s] -= amount;
            for (int e = 0; e < 3; e++)
            {
                int n = Neighbour(s, e);
                if (n < 0 || _hp[n] <= 0f) continue;
                _hp[n] -= amount * 0.3f;           // the blow splinters outwards
                if (_hp[n] <= 0f) { Knock(n, direction); broke = true; }
            }
            if (_hp[s] <= 0f)
            {
                Knock(s, direction); broke = true;
                // board does not break along neat lines: a piece that goes usually tears its neighbours out with it
                float tear = Mathf.Clamp(amount / 110f, 0.25f, 0.7f);
                for (int e = 0; e < 3; e++)
                {
                    int n = Neighbour(s, e);
                    if (n < 0 || _hp[n] <= 0f || Random.value > tear) continue;
                    Knock(n, direction);
                    int far = Neighbour(n, Random.Range(0, 3));
                    if (far >= 0 && _hp[far] > 0f && Random.value < tear * 0.5f) Knock(far, direction);
                }
            }
            if (!broke) return false;
            ImpactFx.Ensure().WoodBreak(world + direction * 0.02f, direction, 1f);
            Collapse(direction);
            _dirty = true;
            return true;
        }

        /// <summary>A blast near the sheet: every piece of it takes a blow that falls off with distance.</summary>
        public void Blast(Vector3 origin, float radius, float power)
        {
            if (_hp == null) Build();
            bool broke = false;
            int thrown = 0;
            Vector3 away = (transform.position + Vector3.up - origin).normalized;
            for (int s = 0; s < _hp.Length; s++)
            {
                if (_hp[s] <= 0f) continue;
                Vector3 c = Centre(s);
                float d = Vector3.Distance(c, origin);
                if (d > radius) continue;
                _hp[s] -= power * (1f - d / radius) * Random.Range(0.55f, 1.25f);
                if (_hp[s] > 0f) continue;
                broke = true;
                // only some of it is seen flying: the rest is dust
                if (thrown < 40 && Random.value < 0.2f) { Knock(s, ((c - origin).normalized + Vector3.up * 0.3f).normalized); thrown++; }
                else { _hp[s] = 0f; _alive--; }
            }
            if (_door != null) _door.Push(transform.TransformPoint(_door.width * 0.7f, 1f, 0f), away, power * 0.05f);
            if (!broke) return;
            ImpactFx.Ensure().WoodBreak(transform.position + Vector3.up, away, 3f);
            Collapse(away);
            _dirty = true;
        }

        void Knock(int s, Vector3 direction)
        {
            _hp[s] = 0f;
            _alive--;
            Vector3 c = Centre(s);
            ImpactFx.Ensure().ClearNear(c, Cell * 0.95f);
            foreach (var mark in _marks)
            {
                if (!mark.gameObject.activeSelf) continue;
                Vector3 l = mark.InverseTransformPoint(c);
                if (Mathf.Abs(l.x) < 0.5f && Mathf.Abs(l.y) < 0.5f) mark.gameObject.SetActive(false);
            }
            // the piece itself leaves through the far side, tumbling
            Vector3 v = direction * Random.Range(1.5f, 5f) + Random.insideUnitSphere * 1.2f + Vector3.up * Random.Range(0f, 1.2f);
            float thick = Mathf.Abs(profile.front - profile.back);
            Debris.Spawn(c + direction * 0.03f, Random.rotation, new Vector3(Random.Range(0.03f, 0.075f), Random.Range(0.02f, 0.055f), thick * Random.Range(0.5f, 1f)), profile.sheetMaterial, v);
            if (Random.value < 0.5f)
                Debris.Spawn(c + direction * 0.03f, Random.rotation, new Vector3(Random.Range(0.015f, 0.04f), Random.Range(0.01f, 0.03f), thick * 0.5f), profile.sheetMaterial, v * Random.Range(0.4f, 1.2f) + Random.insideUnitSphere);
        }

        // Anything no longer joined, shard to shard, to a part of the sheet that is backed by timber comes away.
        void Collapse(Vector3 direction)
        {
            int n = _hp.Length, head = 0, tail = 0;
            System.Array.Clear(_mark, 0, n);
            for (int s = 0; s < n; s++)
                if (_hp[s] > 0f && _support[s]) { _mark[s] = 1; _queue[tail++] = s; }
            while (head < tail)
            {
                int s = _queue[head++];
                for (int e = 0; e < 3; e++)
                {
                    int m = Neighbour(s, e);
                    if (m >= 0 && _hp[m] > 0f && _mark[m] == 0) { _mark[m] = 1; _queue[tail++] = m; }
                }
            }
            if (tail == _alive) return;
            var island = new List<int>();
            for (int s0 = 0; s0 < n; s0++)
            {
                if (_hp[s0] <= 0f || _mark[s0] != 0) continue;
                island.Clear();
                head = tail = 0;
                _mark[s0] = 2; _queue[tail++] = s0;
                while (head < tail)
                {
                    int s = _queue[head++];
                    island.Add(s);
                    for (int e = 0; e < 3; e++)
                    {
                        int m = Neighbour(s, e);
                        if (m >= 0 && _hp[m] > 0f && _mark[m] == 0) { _mark[m] = 2; _queue[tail++] = m; }
                    }
                }
                if (island.Count <= 3) foreach (int s in island) Knock(s, direction);
                else Detach(island, direction);
            }
        }

        void Detach(List<int> island, Vector3 direction)
        {
            var set = new HashSet<int>(island);
            var mesh = new Mesh { name = "Chunk" };
            float area = Fill(mesh, s => set.Contains(s));
            foreach (int s in island) { _hp[s] = 0f; _alive--; }
            var go = new GameObject("Chunk") { layer = Layers.Debris };
            go.transform.SetPositionAndRotation(transform.position, transform.rotation);
            go.transform.localScale = transform.lossyScale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = profile.sheetMaterial;
            r.lightProbeUsage = LightProbeUsage.BlendProbes;
            var box = go.AddComponent<BoxCollider>();
            box.center = mesh.bounds.center;
            box.size = Vector3.Max(mesh.bounds.size, new Vector3(0.03f, 0.03f, 0.018f));
            var rb = go.AddComponent<Rigidbody>();
            rb.mass = Mathf.Max(0.15f, area * 11f);          // 18 mm board weighs about 11 kg a square metre
            rb.linearVelocity = direction * 0.9f + Random.insideUnitSphere * 0.3f;
            rb.angularVelocity = Random.insideUnitSphere * 1.5f;
            rb.collisionDetectionMode = CollisionDetectionMode.Continuous;
            go.AddComponent<ChunkSound>().size = Mathf.Clamp01(area / 0.5f);
            ImpactFx.Ensure().ClearNear(go.transform.TransformPoint(mesh.bounds.center), mesh.bounds.extents.magnitude);
            Chunks.Add(go);
            if (Chunks.Count > MaxChunks) { if (Chunks[0] != null) Destroy(Chunks[0]); Chunks.RemoveAt(0); }
            Sfx.Play("wood_break", go.transform.TransformPoint(mesh.bounds.center), 1f, 0.1f, 1.5f, 40f);
        }

        void LateUpdate()
        {
            if (!_dirty) return;
            _dirty = false;
            Fill(_mesh, s => _hp[s] > 0f);
        }

        // ------------------------------------------------------------------ geometry
        static readonly List<Vector3> V = new List<Vector3>(), N = new List<Vector3>();
        static readonly List<Vector4> T = new List<Vector4>();
        static readonly List<Vector2> U = new List<Vector2>();
        static readonly List<int> I = new List<int>();

        /// <summary>Both faces and the broken edges of a set of shards. Returns the area of one face.</summary>
        float Fill(Mesh mesh, System.Predicate<int> include)
        {
            V.Clear(); N.Clear(); T.Clear(); U.Clear(); I.Clear();
            float zf = profile.front, zb = profile.back, face = Mathf.Sign(zf - zb), area = 0f;
            Vector3 nf = new Vector3(0, 0, face);
            // tangent: the direction in which U grows
            float det = profile.uvU.x * profile.uvV.y - profile.uvU.y * profile.uvV.x;
            Vector3 tan = Mathf.Abs(det) > 1e-6f ? new Vector3(profile.uvV.y / det, -profile.uvV.x / det, 0f).normalized : Vector3.right;
            Vector3 bit = Mathf.Abs(det) > 1e-6f ? new Vector3(-profile.uvU.y / det, profile.uvU.x / det, 0f).normalized : Vector3.up;
            float hand = Mathf.Sign(Vector3.Dot(Vector3.Cross(nf, tan), bit));
            Vector2 Uv(Vector2 p) => new Vector2(profile.uvU.x * p.x + profile.uvU.y * p.y + profile.uvU.z, profile.uvV.x * p.x + profile.uvV.y * p.y + profile.uvV.z);

            void Face(Vector2 a, Vector2 b, Vector2 c, float z, Vector3 n, float h)
            {
                if (Side(c, a, b) * n.z < 0f) { var tmp = b; b = c; c = tmp; }
                // the face normal Unity derives is cross(b - a, c - a), which now points along n
                int at = V.Count;
                V.Add(new Vector3(a.x, a.y, z)); V.Add(new Vector3(b.x, b.y, z)); V.Add(new Vector3(c.x, c.y, z));
                U.Add(Uv(a)); U.Add(Uv(b)); U.Add(Uv(c));
                for (int k = 0; k < 3; k++) { N.Add(n); T.Add(new Vector4(tan.x, tan.y, tan.z, h)); }
                I.Add(at); I.Add(at + 1); I.Add(at + 2);
            }

            void Rim(Vector2 p, Vector2 q, Vector2 inside)
            {
                Vector2 e = q - p;
                Vector3 n = new Vector3(e.y, -e.x, 0f).normalized;
                if (Vector2.Dot(new Vector2(n.x, n.y), inside - p) > 0f) n = -n;
                int at = V.Count;
                V.Add(new Vector3(p.x, p.y, zf)); V.Add(new Vector3(q.x, q.y, zf)); V.Add(new Vector3(q.x, q.y, zb)); V.Add(new Vector3(p.x, p.y, zb));
                Vector2 up = Uv(p), uq = Uv(q);
                U.Add(up); U.Add(uq); U.Add(uq + new Vector2(0.015f, 0.01f)); U.Add(up + new Vector2(0.015f, 0.01f));
                for (int k = 0; k < 4; k++) { N.Add(n); T.Add(new Vector4(0, 0, 1, 1)); }
                bool outward = Vector3.Dot(Vector3.Cross(V[at + 1] - V[at], V[at + 2] - V[at]), n) > 0f;
                if (outward) { I.Add(at); I.Add(at + 1); I.Add(at + 2); I.Add(at); I.Add(at + 2); I.Add(at + 3); }
                else { I.Add(at); I.Add(at + 2); I.Add(at + 1); I.Add(at); I.Add(at + 3); I.Add(at + 2); }
            }

            int count = _hp.Length;
            for (int s = 0; s < count; s++)
            {
                if (!_present[s >> 1] || !include(s)) continue;
                Tri(s, out int ia, out int ib, out int ic);
                Vector2 a = _v[ia], b = _v[ib], c = _v[ic];
                area += Mathf.Abs(Side(c, a, b)) * 0.5f;
                Face(a, b, c, zf, nf, hand);
                Face(a, b, c, zb, -nf, -hand);
                Vector2 mid = (a + b + c) / 3f;
                for (int e = 0; e < 3; e++)
                {
                    int m = Neighbour(s, e);
                    if (m >= 0 && include(m)) continue;
                    Vector2 p = e == 0 ? a : e == 1 ? b : c, q = e == 0 ? b : e == 1 ? c : a;
                    Rim(p, q, mid);
                    // a broken edge of strand board is fibrous: splinters stand out of it into the hole
                    if (m < 0) continue;            // the factory edge of the sheet stays clean
                    Vector2 along = q - p;
                    float len = along.magnitude;
                    if (len < 0.02f) continue;
                    Vector2 outward = new Vector2(along.y, -along.x) / len;
                    if (Vector2.Dot(outward, mid - p) > 0f) outward = -outward;
                    int teeth = 1 + (int)(Hash(s * 7 + e) * 2.99f);
                    for (int k = 0; k < teeth; k++)
                    {
                        float at = (k + 0.2f + 0.6f * Hash(s * 31 + e * 5 + k)) / teeth;
                        float half = Mathf.Min(0.004f + 0.007f * Hash(s * 13 + e + k * 3), len * 0.5f / teeth);
                        Vector2 foot = p + along * at, side = along / len * half;
                        Vector2 tip = foot + outward * (0.008f + 0.02f * Hash(s * 17 + e * 11 + k)) + side * (Hash(s * 19 + k) - 0.5f) * 2f;
                        Vector2 heart = (foot - side + foot + side + tip) / 3f;
                        Face(foot - side, foot + side, tip, zf, nf, hand);
                        Face(foot - side, foot + side, tip, zb, -nf, -hand);
                        Rim(foot - side, tip, heart);
                        Rim(tip, foot + side, heart);
                    }
                }
            }
            mesh.Clear();
            mesh.indexFormat = V.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            mesh.SetVertices(V); mesh.SetNormals(N); mesh.SetTangents(T); mesh.SetUVs(0, U); mesh.SetTriangles(I, 0);
            mesh.RecalculateBounds();
            return area;
        }

        // ------------------------------------------------------------------ reset
        void Restore()
        {
            if (_hp == null) return;
            if (_filter != null) _filter.sharedMesh = _original;
            if (_sheet != null) Destroy(_sheet);
            foreach (var mark in _marks) if (mark != null) mark.gameObject.SetActive(true);
            _marks.Clear();
            if (_mesh != null) Destroy(_mesh);
            _hp = null; _sheet = null; _mesh = null; _dirty = false;
        }

        /// <summary>Put the arena back together (between matches).</summary>
        public static void RestoreAll()
        {
            foreach (var w in Damaged) if (w != null) w.Restore();
            Damaged.Clear();
            foreach (var c in Chunks) if (c != null) Destroy(c);
            Chunks.Clear();
            Debris.Clear();
        }
    }
}
