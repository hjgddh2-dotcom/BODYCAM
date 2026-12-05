using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Game.Combat
{
    /// <summary>Bullet holes, debris puffs, muzzle flashes and spent cases. Everything is pooled and built in code.</summary>
    public sealed class ImpactFx : MonoBehaviour
    {
        public static ImpactFx Instance { get; private set; }

        const int MaxDecals = 100, MaxCases = 60;
        readonly Queue<GameObject> _decals = new Queue<GameObject>();
        readonly Queue<GameObject> _cases = new Queue<GameObject>();
        Material _holeWood, _holeHard, _dust, _flashMat, _brass;
        ParticleSystem _puffs, _chips, _sparks;
        Mesh _quad, _flashMesh, _caseMesh;

        public static ImpactFx Ensure()
        {
            if (Instance == null) Instance = new GameObject("ImpactFx").AddComponent<ImpactFx>();
            return Instance;
        }

        void Awake()
        {
            Instance = this;
            _quad = QuadMesh(1f);
            _holeWood = Unlit(HoleTexture(true), false);
            _holeHard = Unlit(HoleTexture(false), false);
            _dust = Unlit(SoftTexture(), false);
            _flashMat = Unlit(FlashTexture(), true);
            _brass = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            _brass.SetColor("_BaseColor", new Color(0.78f, 0.58f, 0.26f));
            _brass.SetFloat("_Metallic", 1f);
            _brass.SetFloat("_Smoothness", 0.7f);
            _flashMesh = FlashMesh();
            var cyl = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            _caseMesh = cyl.GetComponent<MeshFilter>().sharedMesh;
            Destroy(cyl);

            _puffs = Particles("Puffs", _dust, 0.7f, 0.25f, 0.9f, -0.05f, 1.6f);
            _chips = Particles("Chips", _dust, 0.9f, 0.012f, 0.03f, 1.0f, 0f);
            _sparks = Particles("Sparks", _flashMat, 0.25f, 0.01f, 0.025f, 0.6f, 0f);
        }

        // ------------------------------------------------------------------ construction helpers
        static Mesh QuadMesh(float s)
        {
            var m = new Mesh();
            m.vertices = new[] { new Vector3(-s, -s, 0) * 0.5f, new Vector3(s, -s, 0) * 0.5f, new Vector3(s, s, 0) * 0.5f, new Vector3(-s, s, 0) * 0.5f };
            m.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) };
            m.triangles = new[] { 0, 2, 1, 0, 3, 2, 0, 1, 2, 0, 2, 3 };
            m.RecalculateNormals();
            return m;
        }

        static Mesh FlashMesh()
        {
            // Three crossed planes along +z plus one facing the viewer down the barrel.
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
            void Plane(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
            {
                int i = v.Count;
                v.AddRange(new[] { a, b, c, d });
                uv.AddRange(new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) });
                t.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3, i, i + 2, i + 1, i, i + 3, i + 2 });
            }
            for (int k = 0; k < 3; k++)
            {
                Vector3 side = Quaternion.Euler(0, 0, k * 60f) * Vector3.right * 0.5f;
                Plane(-side, side, side + Vector3.forward, -side + Vector3.forward);
            }
            Plane(new Vector3(-0.4f, -0.4f, 0.1f), new Vector3(0.4f, -0.4f, 0.1f), new Vector3(0.4f, 0.4f, 0.1f), new Vector3(-0.4f, 0.4f, 0.1f));
            var m = new Mesh();
            m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(t, 0);
            return m;
        }

        static Material Unlit(Texture2D tex, bool additive)
        {
            var m = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit"));
            m.SetTexture("_BaseMap", tex);
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", additive ? 2f : 0f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.SetFloat("_SrcBlend", (float)(additive ? BlendMode.SrcAlpha : BlendMode.SrcAlpha));
            m.SetFloat("_DstBlend", (float)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
            m.SetFloat("_ZWrite", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = 3000;
            if (additive) m.SetColor("_BaseColor", new Color(3f, 2.3f, 1.3f, 1f));
            return m;
        }

        static Texture2D Make(int size, System.Func<float, float, Color> f)
        {
            var t = new Texture2D(size, size, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                    t.SetPixel(x, y, f((x + 0.5f) / size * 2f - 1f, (y + 0.5f) / size * 2f - 1f));
            t.Apply();
            return t;
        }

        static Texture2D HoleTexture(bool wood) => Make(64, (x, y) =>
        {
            float a = Mathf.Atan2(y, x);
            float r = Mathf.Sqrt(x * x + y * y) * (1f + 0.22f * Mathf.Sin(a * 7f + 1.3f) + 0.12f * Mathf.Sin(a * 13f));
            float hole = 1f - Mathf.SmoothStep(0.16f, 0.26f, r);
            float rim = (1f - Mathf.SmoothStep(0.3f, wood ? 0.85f : 0.6f, r)) * (wood ? 0.55f : 0.4f);
            Color c = wood ? Color.Lerp(new Color(0.86f, 0.74f, 0.52f), new Color(0.05f, 0.035f, 0.02f), hole)
                           : Color.Lerp(new Color(0.55f, 0.55f, 0.55f), new Color(0.03f, 0.03f, 0.03f), hole);
            c.a = Mathf.Max(hole, rim);
            return c;
        });

        static Texture2D SoftTexture() => Make(32, (x, y) =>
        {
            float r = Mathf.Sqrt(x * x + y * y);
            return new Color(1, 1, 1, Mathf.Pow(Mathf.Clamp01(1f - r), 1.6f));
        });

        static Texture2D FlashTexture() => Make(64, (x, y) =>
        {
            float a = Mathf.Atan2(y, x);
            float r = Mathf.Sqrt(x * x + y * y) / (0.55f + 0.35f * Mathf.Abs(Mathf.Sin(a * 3f)));
            float v = Mathf.Pow(Mathf.Clamp01(1f - r), 1.4f);
            return new Color(1f, 0.85f, 0.6f, v);
        });

        ParticleSystem Particles(string name, Material mat, float life, float sizeMin, float sizeMax, float gravity, float grow)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = false;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = life;
            main.startSize = new ParticleSystem.MinMaxCurve(sizeMin, sizeMax);
            main.gravityModifier = gravity;
            main.maxParticles = 600;
            var em = ps.emission; em.enabled = false;
            var sh = ps.shape; sh.enabled = false;
            var col = ps.colorOverLifetime; col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(0.85f, 0f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            if (grow > 0f)
            {
                var sol = ps.sizeOverLifetime; sol.enabled = true;
                sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.4f, 1f, grow));
                var lim = ps.limitVelocityOverLifetime; lim.enabled = true; lim.dampen = 0.2f; lim.limit = 0.6f;
            }
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            ps.Play();
            return ps;
        }

        // ------------------------------------------------------------------ runtime
        static void Burst(ParticleSystem ps, Vector3 pos, Vector3 dir, int count, float speed, float spreadAngle, Color color)
        {
            var p = new ParticleSystem.EmitParams { position = pos, startColor = color };
            for (int i = 0; i < count; i++)
            {
                Vector3 d = Quaternion.AngleAxis(Random.Range(0f, spreadAngle), Random.onUnitSphere) * dir;
                p.velocity = d * speed * Random.Range(0.3f, 1f);
                ps.Emit(p, 1);
            }
        }

        public void Impact(Vector3 point, Vector3 normal, Surface surface, Transform attachTo, bool exit = false)
        {
            if (surface != Surface.Body)
            {
                var decal = _decals.Count >= MaxDecals ? _decals.Dequeue() : NewDecal();
                if (decal == null) decal = NewDecal();
                bool wood = surface == Surface.Wood;
                decal.GetComponent<MeshRenderer>().sharedMaterial = wood ? _holeWood : _holeHard;
                decal.transform.SetParent(null, true);
                decal.transform.SetPositionAndRotation(point + normal * 0.004f, Quaternion.LookRotation(-normal) * Quaternion.Euler(0, 0, Random.Range(0f, 360f)));
                decal.transform.localScale = Vector3.one * Random.Range(wood ? 0.05f : 0.035f, wood ? 0.075f : 0.055f) * (exit ? 1.5f : 1f);
                decal.SetActive(true);
                _decals.Enqueue(decal); { var dl = decal.GetComponent<DecalLife>(); if (dl == null) dl = decal.AddComponent<DecalLife>(); dl.dieAt = Time.time + 5f; }
            }
            switch (surface)
            {
                case Surface.Wood:
                    Burst(_chips, point, normal, exit ? 16 : 9, 3.2f, 55f, new Color(0.80f, 0.66f, 0.42f));
                    Burst(_puffs, point, normal, 2, 0.6f, 40f, new Color(0.75f, 0.66f, 0.5f, 0.35f));
                    Sfx.Play("impact_wood", point, 0.8f, 0.1f, 1f, 30f);
                    break;
                case Surface.Metal:
                    Burst(_sparks, point, normal, 10, 5f, 50f, new Color(1f, 0.8f, 0.4f));
                    Sfx.Play("impact_metal", point, 0.9f, 0.1f, 1.5f, 40f);
                    break;
                case Surface.Body:
                    Burst(_puffs, point, normal, 3, 0.9f, 45f, new Color(0.22f, 0.02f, 0.02f, 0.5f));
                    Burst(_chips, point, normal, 4, 1.6f, 60f, new Color(0.08f, 0.08f, 0.09f));
                    Sfx.Play("impact_body", point, 0.9f, 0.08f, 1f, 25f);
                    break;
                default:
                    Burst(_puffs, point, normal, 3, 0.8f, 40f, new Color(0.62f, 0.6f, 0.56f, 0.45f));
                    Burst(_chips, point, normal, 6, 2.6f, 60f, new Color(0.5f, 0.49f, 0.46f));
                    Sfx.Play(surface == Surface.Concrete ? "impact_concrete" : "impact_wood", point, 0.8f, 0.1f, 1f, 30f);
                    break;
            }
        }

        // ------------------------------------------------------------------ destruction
        /// <summary>A piece of board has been knocked out: splinters, a burst of dust, the crack of it.</summary>
        public void WoodBreak(Vector3 point, Vector3 direction, float size = 1f)
        {
            Burst(_chips, point, direction, Mathf.RoundToInt(14 * size), 4.2f, 65f, new Color(0.82f, 0.68f, 0.44f));
            Burst(_chips, point, -direction, Mathf.RoundToInt(5 * size), 2.2f, 70f, new Color(0.76f, 0.62f, 0.4f));
            Burst(_puffs, point, direction, Mathf.RoundToInt(3 * size), 0.9f, 50f, new Color(0.78f, 0.68f, 0.52f, 0.4f));
            Sfx.Play("wood_break", point, Mathf.Min(1f, 0.75f * size), 0.12f, 1.2f, 36f);
        }

        ParticleSystem _smoke;

        /// <summary>A charge going off: a ball of dust thrown out along the ground and up, which then hangs and drifts for seconds.</summary>
        public void Explosion(Vector3 point)
        {
            if (_smoke == null)
            {
                _smoke = Particles("Smoke", _dust, 6f, 2.4f, 5.2f, -0.012f, 1.9f);
                var main = _smoke.main;
                main.startLifetime = new ParticleSystem.MinMaxCurve(4.5f, 9f);
                main.startRotation = new ParticleSystem.MinMaxCurve(0f, 6.28f);
                main.maxParticles = 400;
                var lim = _smoke.limitVelocityOverLifetime; lim.enabled = true; lim.dampen = 0.09f; lim.limit = 0.5f;
                var col = _smoke.colorOverLifetime;
                var g = new Gradient();
                g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                          new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.8f, 0.04f), new GradientAlphaKey(0.45f, 0.45f), new GradientAlphaKey(0f, 1f) });
                col.color = g;
                var rot = _smoke.rotationOverLifetime; rot.enabled = true; rot.z = new ParticleSystem.MinMaxCurve(-0.25f, 0.25f);
            }
            var p = new ParticleSystem.EmitParams();
            // the ring along the ground
            for (int i = 0; i < 46; i++)
            {
                Vector3 d = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f) * Vector3.forward;
                p.position = point + d * Random.Range(0.3f, 1.5f) + Vector3.up * Random.Range(0.1f, 0.8f);
                p.velocity = d * Random.Range(9f, 30f) + Vector3.up * Random.Range(0.5f, 4f);
                float v = Random.Range(0.52f, 0.72f);
                p.startColor = new Color(v, v * 0.9f, v * 0.74f, 1f);
                _smoke.Emit(p, 1);
            }
            // the column
            for (int i = 0; i < 44; i++)
            {
                Vector3 d = Quaternion.Euler(Random.Range(-90f, -25f), Random.Range(0f, 360f), 0f) * Vector3.forward;
                p.position = point + d * Random.Range(0.2f, 1.2f);
                p.velocity = d * Random.Range(8f, 34f);
                float v = Random.Range(0.16f, 0.5f);
                p.startColor = new Color(v, v * 0.94f, v * 0.86f, 1f);
                _smoke.Emit(p, 1);
            }
            for (int k = 0; k < 12; k++)
            {
                Vector3 dir = Quaternion.Euler(Random.Range(-75f, -5f), k * 30f + Random.Range(-15f, 15f), 0f) * Vector3.forward;
                Burst(_chips, point, dir, 26, 17f, 35f, new Color(0.5f, 0.42f, 0.32f));
                Burst(_sparks, point, dir, 14, 22f, 30f, new Color(1f, 0.8f, 0.45f));
            }
        }

        public void Dust(Vector3 point, Vector3 direction, int count, Color color)
        {
            Burst(_puffs, point, direction, count, 1.1f, 80f, color);
        }

        public void Sparks(Vector3 point, Vector3 direction, int count)
        {
            Burst(_sparks, point, direction, count, 5f, 70f, new Color(1f, 0.85f, 0.5f));
        }

        /// <summary>Hide bullet-hole decals around a point (the material they were on is gone).</summary>
        public void ClearNear(Vector3 point, float radius)
        {
            float r2 = radius * radius;
            foreach (var d in _decals)
                if (d != null && d.activeSelf && (d.transform.position - point).sqrMagnitude < r2) d.SetActive(false);
        }

        public void ClearAll()
        {
            foreach (var d in _decals) if (d != null) d.SetActive(false);
            foreach (var d in _bloodDecals) if (d != null) d.SetActive(false);
            StopAllCoroutines();
        }

        // ------------------------------------------------------------------ blood
        const int MaxBlood = 90;
        readonly Queue<GameObject> _bloodDecals = new Queue<GameObject>();
        Material _bloodMat, _poolMat;

        static Texture2D SplatTexture(int seed, bool pool)
        {
            var rnd = new System.Random(seed);
            int n = pool ? 9 : 16;
            var blobs = new Vector3[n];
            for (int i = 0; i < n; i++)
            {
                float a = (float)rnd.NextDouble() * 6.283f, d = pool ? (float)rnd.NextDouble() * 0.28f : Mathf.Pow((float)rnd.NextDouble(), 0.7f) * 0.75f;
                blobs[i] = new Vector3(Mathf.Cos(a) * d, Mathf.Sin(a) * d, pool ? 0.35f + (float)rnd.NextDouble() * 0.3f : 0.05f + (float)rnd.NextDouble() * (i < 3 ? 0.3f : 0.12f));
            }
            return Make(128, (x, y) =>
            {
                float v = 0f;
                foreach (var b in blobs)
                {
                    float dx = x - b.x, dy = y - b.y;
                    v += Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy) / b.z) * 1.6f;
                }
                float alpha = Mathf.SmoothStep(0.35f, 0.6f, v);
                return new Color(1f, 1f, 1f, alpha * (pool ? 0.92f : 0.85f));
            });
        }

        void EnsureBlood()
        {
            if (_bloodMat != null) return;
            _bloodMat = Unlit(SplatTexture(11, false), false);
            _bloodMat.SetColor("_BaseColor", new Color(0.20f, 0.012f, 0.012f, 1f));
            _poolMat = Unlit(SplatTexture(29, true), false);
            _poolMat.SetColor("_BaseColor", new Color(0.13f, 0.008f, 0.008f, 1f));
        }

        GameObject BloodDecal(Vector3 point, Vector3 normal, float size, Material mat)
        {
            EnsureBlood();
            GameObject go = _bloodDecals.Count >= MaxBlood ? _bloodDecals.Dequeue() : null;
            if (go == null) go = NewDecal();
            go.name = "Blood";
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            go.transform.SetParent(transform, true);
            go.transform.SetPositionAndRotation(point + normal * 0.006f, Quaternion.LookRotation(-normal) * Quaternion.Euler(0, 0, Random.Range(0f, 360f)));
            go.transform.localScale = Vector3.one * size;
            go.SetActive(true);
            _bloodDecals.Enqueue(go);
            return go;
        }

        /// <summary>A wound sprays on whatever is behind it and drips on the floor under it.</summary>
        public void Blood(Vector3 point, Vector3 direction, bool lethal)
        {
            EnsureBlood();
            if (Physics.Raycast(point + direction * 0.3f, direction, out var hit, lethal ? 3.2f : 2.2f, Layers.World, QueryTriggerInteraction.Ignore))
                BloodDecal(hit.point, hit.normal, Random.Range(0.22f, 0.5f) * (lethal ? 1.35f : 1f) * Mathf.Lerp(1f, 0.6f, hit.distance / 3.2f), _bloodMat);
            if (Random.value < (lethal ? 1f : 0.55f) && Physics.Raycast(point, Vector3.down, out var floor, 2.3f, Layers.World, QueryTriggerInteraction.Ignore))
            {
                Vector2 o = Random.insideUnitCircle * 0.3f;
                Vector3 p = floor.point + new Vector3(o.x, 0f, o.y) + new Vector3(direction.x, 0f, direction.z) * 0.35f;
                BloodDecal(p, floor.normal, Random.Range(0.14f, 0.34f), _bloodMat);
            }
        }

        /// <summary>Once a body has come to rest, blood collects under it.</summary>
        public void BloodPool(Transform body, float size)
        {
            StartCoroutine(Pool(body, size));
        }

        System.Collections.IEnumerator Pool(Transform body, float size)
        {
            yield return new WaitForSeconds(2.2f);
            if (body == null) yield break;
            if (!Physics.Raycast(body.position + Vector3.up * 0.3f, Vector3.down, out var hit, 1.2f, Layers.World, QueryTriggerInteraction.Ignore)) yield break;
            EnsureBlood();
            var go = BloodDecal(hit.point, hit.normal, 0.12f, _poolMat);
            float t = 0f;
            while (t < 1f && go != null && go.activeSelf && go.name == "Blood")
            {
                t += Time.deltaTime / 16f;
                go.transform.localScale = Vector3.one * Mathf.Lerp(0.12f, size, 1f - (1f - t) * (1f - t));
                yield return null;
            }
        }

        GameObject NewDecal()
        {
            var go = new GameObject("BulletHole");
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = _quad;
            var r = go.AddComponent<MeshRenderer>();
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            return go;
        }

        /// <summary>Flash geometry for one or two frames plus a light that reaches the walls.</summary>
        public void MuzzleFlash(Transform muzzle, float size)
        {
            StartCoroutine(Flash(muzzle, size));
            Burst(_puffs, muzzle.position + muzzle.forward * 0.1f, muzzle.forward, 2, 1.5f, 25f, new Color(0.7f, 0.7f, 0.7f, 0.18f));
        }

        System.Collections.IEnumerator Flash(Transform muzzle, float size)
        {
            var go = new GameObject("Flash");
            go.transform.SetPositionAndRotation(muzzle.position, muzzle.rotation * Quaternion.Euler(0, 0, Random.Range(0f, 360f)));
            go.transform.localScale = new Vector3(size * 0.6f, size * 0.6f, size) * Random.Range(0.7f, 1.2f);
            go.AddComponent<MeshFilter>().sharedMesh = _flashMesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = _flashMat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            var l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = new Color(1f, 0.78f, 0.5f);
            l.intensity = 14f * size / 0.3f;
            l.range = 9f;
            l.shadows = LightShadows.None;
            yield return null;
            r.enabled = false;
            l.intensity *= 0.4f;
            yield return null;
            Destroy(go);
        }

        /// <summary>Throw a spent case out of the ejection port; it bounces and rings on the floor.</summary>
        public void EjectCase(Transform port, Vector3 inheritVelocity, bool shell)
        {
            GameObject go;
            if (_cases.Count >= MaxCases) { go = _cases.Dequeue(); if (go == null) go = NewCase(); }
            else go = NewCase();
            float r = shell ? 0.0105f : 0.005f, h = shell ? 0.029f : 0.012f;
            go.transform.localScale = new Vector3(r * 2f, h, r * 2f);
            go.transform.SetPositionAndRotation(port.position, port.rotation * Quaternion.Euler(90f, 0f, 0f));
            go.GetComponent<MeshRenderer>().sharedMaterial.SetColor("_BaseColor", shell ? new Color(0.5f, 0.06f, 0.05f) : new Color(0.78f, 0.58f, 0.26f));
            go.SetActive(true);
            var rb = go.GetComponent<Rigidbody>();
            rb.linearVelocity = inheritVelocity + port.right * Random.Range(1.8f, 2.8f) + port.up * Random.Range(0.8f, 1.6f) - port.forward * Random.Range(0.1f, 0.7f);
            rb.angularVelocity = Random.insideUnitSphere * 40f;
            go.GetComponent<CaseRing>().Arm(shell);
            _cases.Enqueue(go);
        }

        GameObject NewCase()
        {
            var go = new GameObject("Case") { layer = Layers.Debris };
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = _caseMesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = new Material(_brass);
            var c = go.AddComponent<CapsuleCollider>();
            c.radius = 0.5f; c.height = 2f;
            var rb = go.AddComponent<Rigidbody>();
            rb.mass = 0.012f;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            go.AddComponent<CaseRing>();
            return go;
        }
    }
}
