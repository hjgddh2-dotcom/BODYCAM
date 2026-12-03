using System.Collections;
using Game.Characters;
using Game.Combat;
using Game.World;
using UnityEngine;
using UnityEngine.Rendering;

namespace Game.Match
{
    public enum BombState { Carried, Dropped, Planted, Defused, Exploded }

    /// <summary>
    /// The charge. It rides on its carrier's back, lies where he fell, or sits armed on a site counting down:
    /// a beep that gets faster, a red lamp, and at the end a blast that takes the woodwork around it apart.
    /// </summary>
    public sealed class Bomb : MonoBehaviour
    {
        public BombState state = BombState.Dropped;
        public Operator carrier;
        public int site = -1;
        public float plantedAt, fuse = 40f, droppedAt;

        public float Left => state == BombState.Planted ? Mathf.Max(0f, fuse - (Time.time - plantedAt)) : fuse;

        Light _led;
        float _nextBeep;
        GameObject _scorch;

        public static Bomb Create(GameObject prefab)
        {
            GameObject go;
            if (prefab != null) go = Instantiate(prefab);
            else
            {
                go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Destroy(go.GetComponent<Collider>());
                go.transform.localScale = new Vector3(0.34f, 0.2f, 0.24f);
            }
            go.name = "Charge";
            foreach (var c in go.GetComponentsInChildren<Collider>()) Destroy(c);
            var b = go.AddComponent<Bomb>();
            var lamp = new GameObject("Lamp");
            lamp.transform.SetParent(go.transform, false);
            lamp.transform.localPosition = new Vector3(0f, 0.28f, 0f);
            b._led = lamp.AddComponent<Light>();
            b._led.type = LightType.Point;
            b._led.color = new Color(1f, 0.12f, 0.06f);
            b._led.range = 3.2f;
            b._led.intensity = 0f;
            b._led.shadows = LightShadows.None;
            return b;
        }

        public void Attach(Operator op)
        {
            carrier = op;
            state = BombState.Carried;
            // strapped across the back of the plate carrier
            transform.SetParent(op.rig.chest, true);
            transform.SetPositionAndRotation(op.transform.TransformPoint(0f, 1.24f, -0.2f), Quaternion.LookRotation(-op.transform.up, -op.transform.forward));
            _led.intensity = 0f;
        }

        public void Drop(Vector3 from)
        {
            carrier = null;
            state = BombState.Dropped;
            droppedAt = Time.time;
            transform.SetParent(null, true);
            Vector3 p = from;
            if (Physics.Raycast(from + Vector3.up * 0.6f, Vector3.down, out var hit, 6f, Layers.World, QueryTriggerInteraction.Ignore)) p = hit.point;
            if (UnityEngine.AI.NavMesh.SamplePosition(p, out var walk, 2.5f, UnityEngine.AI.NavMesh.AllAreas) && (walk.position - p).sqrMagnitude > 0.5f * 0.5f) p = walk.position;
            transform.SetPositionAndRotation(p, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
        }

        public void Plant(Vector3 at, float yaw, int siteIndex, float fuseSeconds)
        {
            carrier = null;
            site = siteIndex;
            fuse = fuseSeconds;
            state = BombState.Planted;
            plantedAt = Time.time;
            transform.SetParent(null, true);
            Vector3 p = at;
            if (Physics.Raycast(at + Vector3.up * 0.8f, Vector3.down, out var hit, 4f, Layers.World, QueryTriggerInteraction.Ignore)) p = hit.point;
            transform.SetPositionAndRotation(p, Quaternion.Euler(0f, yaw, 0f));
            _nextBeep = Time.time + 1f;
            Sfx.Play("bomb_plant", p + Vector3.up * 0.2f, 1f, 0f, 3f, 45f, 40);
        }

        public void MakeSafe()
        {
            state = BombState.Defused;
            _led.intensity = 0f;
            Sfx.Play("bomb_defuse", transform.position + Vector3.up * 0.2f, 1f, 0f, 3f, 40f, 40);
        }

        void Update()
        {
            if (state == BombState.Dropped)
            {
                // a slow tell-tale so it can be found again
                _led.intensity = Mathf.Repeat(Time.time, 1.6f) < 0.08f ? 1.2f : 0f;
                return;
            }
            if (state != BombState.Planted) return;
            float left = Left;
            if (Time.time >= _nextBeep)
            {
                // the gap closes as the fuse runs down
                float gap = Mathf.Lerp(0.11f, 1.0f, Mathf.Pow(Mathf.Clamp01(left / fuse), 0.8f));
                _nextBeep = Time.time + gap;
                Sfx.Play("bomb_beep", transform.position + Vector3.up * 0.2f, 0.9f, 0f, 2.5f, 42f, 60);
                _led.intensity = 4f;
            }
            _led.intensity = Mathf.MoveTowards(_led.intensity, 0f, Time.deltaTime * 30f);
        }

        /// <summary>The charge goes off. Everything made of boards near it comes apart, loose things are thrown, people close by die.</summary>
        public void Explode()
        {
            if (state == BombState.Exploded) return;
            state = BombState.Exploded;
            Vector3 c = transform.position + Vector3.up * 0.25f;
            foreach (var r in GetComponentsInChildren<Renderer>()) r.enabled = false;
            _led.intensity = 0f;
            Sfx.Play("explosion", c, 1f, 0.03f, 16f, 220f, 0);

            var fx = ImpactFx.Ensure();
            fx.Explosion(c);
            StartCoroutine(Flash(c));

            // boards: every sheet in reach is hit across its face, harder the nearer it is
            foreach (var wall in FindObjectsByType<DestructibleWall>(FindObjectsInactive.Exclude))
            {
                var rend = wall.GetComponent<Renderer>();
                if (rend != null && rend.bounds.SqrDistance(c) < 12f * 12f) wall.Blast(c, 12f, 330f);
            }
            foreach (var prop in FindObjectsByType<BreakableProp>(FindObjectsInactive.Exclude))
            {
                Vector3 p = prop.transform.position + Vector3.up * 0.4f;
                float d = Vector3.Distance(p, c);
                if (d < 10f) prop.Shot(p, (p - c).normalized, Mathf.Lerp(2400f, 150f, d / 10f));
            }
            foreach (var prop in FindObjectsByType<PhysicalProp>(FindObjectsInactive.Exclude))
            {
                if (!prop.enabled) continue;
                Vector3 p = prop.transform.position + Vector3.up * 0.4f;
                float d = Vector3.Distance(p, c);
                if (d < 14f) prop.Shot(p, ((p - c).normalized + Vector3.up * 0.5f).normalized, Mathf.Lerp(90f, 12f, d / 14f));
            }
            foreach (var lamp in FindObjectsByType<ShootableLamp>(FindObjectsInactive.Exclude))
                if (Vector3.Distance(lamp.transform.position, c) < 14f) lamp.Shot(lamp.transform.position, (lamp.transform.position - c).normalized, 100f);
            foreach (var door in FindObjectsByType<SwingDoor>(FindObjectsInactive.Exclude))
            {
                Vector3 p = door.transform.TransformPoint(door.width * 0.7f, 1.2f, 0f);
                float d = Vector3.Distance(p, c);
                if (d < 16f) door.Push(p, (p - c).normalized, Mathf.Lerp(30f, 3f, d / 16f));
            }

            // people: certain death close in, wounds further out, less behind something solid
            var match = MatchManager.Instance;
            if (match != null)
            {
                foreach (var op in match.Operators)
                {
                    if (op == null || !op.Alive) continue;
                    Vector3 chest = op.ChestPosition;
                    float d = Vector3.Distance(chest, c);
                    if (d < 40f) op.Suppress(Mathf.Clamp01(1.3f - d / 40f), c);
                    if (d > 18f) continue;
                    float dmg = d < 5f ? 500f : Mathf.Lerp(500f, 0f, (d - 5f) / 13f);
                    if (Sight.Blocked(c + Vector3.up * 0.3f, chest)) dmg *= 0.3f;
                    if (dmg < 1f) continue;
                    op.TakeHit(new HitInfo { shooter = null, weapon = null, zone = BodyZone.Abdomen, point = chest, direction = (chest - c).normalized, damage = dmg });
                }
            }

            // what it leaves on the ground
            _scorch = GameObject.CreatePrimitive(PrimitiveType.Quad);
            _scorch.name = "Scorch";
            Destroy(_scorch.GetComponent<Collider>());
            _scorch.transform.SetPositionAndRotation(transform.position + Vector3.up * 0.025f, Quaternion.Euler(90f, Random.Range(0f, 360f), 0f));
            _scorch.transform.localScale = new Vector3(7f, 7f, 1f);
            var mr = _scorch.GetComponent<MeshRenderer>();
            mr.sharedMaterial = ScorchMaterial();
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
        }

        IEnumerator Flash(Vector3 c)
        {
            var go = new GameObject("Blast");
            go.transform.position = c + Vector3.up * 0.8f;
            var l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = new Color(1f, 0.72f, 0.38f);
            l.range = 38f;
            l.shadows = LightShadows.None;
            var ball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(ball.GetComponent<Collider>());
            ball.transform.SetParent(go.transform, false);
            var mat = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit"));
            mat.SetColor("_BaseColor", new Color(9f, 5f, 2f, 1f));
            var br = ball.GetComponent<MeshRenderer>();
            br.sharedMaterial = mat;
            br.shadowCastingMode = ShadowCastingMode.Off;
            float t = 0f;
            while (t < 0.9f)
            {
                t += Time.deltaTime;
                float k = t / 0.9f;
                l.intensity = Mathf.Lerp(2600f, 0f, Mathf.Pow(k, 0.35f));
                float s = Mathf.Lerp(1f, 11f, Mathf.Sqrt(Mathf.Clamp01(t / 0.2f)));
                ball.transform.localScale = new Vector3(s, s * 0.8f, s);
                mat.SetColor("_BaseColor", new Color(14f, 7f, 2.4f, 1f) * Mathf.Clamp01(1f - t / 0.26f));
                br.enabled = t < 0.26f;
                yield return null;
            }
            Destroy(mat);
            Destroy(go);
        }

        static Material _scorchMat;

        static Material ScorchMaterial()
        {
            if (_scorchMat != null) return _scorchMat;
            const int n = 128;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f;
                    float r = Mathf.Sqrt(dx * dx + dy * dy), a = Mathf.Atan2(dy, dx);
                    // a burnt core with streaks thrown outwards
                    float rays = 0.75f + 0.25f * Mathf.Sin(a * 13f + Mathf.Sin(a * 5f) * 2f) + 0.12f * Mathf.PerlinNoise(x * 0.11f, y * 0.11f);
                    float v = Mathf.Clamp01(1.25f - r / Mathf.Max(0.2f, rays));
                    v = v * v * (0.75f + 0.25f * Mathf.PerlinNoise(x * 0.3f, y * 0.3f));
                    px[y * n + x] = new Color(0.03f, 0.028f, 0.026f, Mathf.Clamp01(v * 0.92f));
                }
            tex.SetPixels32(px);
            tex.Apply();
            _scorchMat = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit"));
            _scorchMat.SetFloat("_Surface", 1f);
            _scorchMat.SetFloat("_Blend", 0f);
            _scorchMat.SetOverrideTag("RenderType", "Transparent");
            _scorchMat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            _scorchMat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            _scorchMat.SetFloat("_ZWrite", 0f);
            _scorchMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            _scorchMat.renderQueue = 2990;
            _scorchMat.SetTexture("_BaseMap", tex);
            _scorchMat.SetColor("_BaseColor", Color.white);
            return _scorchMat;
        }

        void OnDestroy()
        {
            if (_scorch != null) Destroy(_scorch);
        }
    }
}
