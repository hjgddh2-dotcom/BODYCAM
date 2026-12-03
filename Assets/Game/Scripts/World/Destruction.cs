using System.Collections.Generic;
using Game.Combat;
using UnityEngine;
using UnityEngine.Rendering;

namespace Game.World
{
    public enum SheetHit { None, Open, Solid, Frame }

    /// <summary>Loose pieces: splinters and broken planks. Pooled; the oldest are reused, so the litter stays where it fell.</summary>
    public static class Debris
    {
        const int Max = 240;
        static readonly List<GameObject> Pool = new List<GameObject>();
        static readonly int St = Shader.PropertyToID("_BaseMap_ST");
        static Mesh _cube;
        static Transform _root;
        static int _next;
        static MaterialPropertyBlock _block;

        public static void Spawn(Vector3 position, Quaternion rotation, Vector3 size, Material material, Vector3 velocity)
        {
            if (_root == null)
            {
                _root = new GameObject("Debris").transform;
                Pool.Clear();
                var prim = GameObject.CreatePrimitive(PrimitiveType.Cube);
                _cube = prim.GetComponent<MeshFilter>().sharedMesh;
                Object.Destroy(prim);
                _block = new MaterialPropertyBlock();
            }
            GameObject go;
            if (Pool.Count < Max)
            {
                go = new GameObject("Splinter") { layer = Layers.Debris };
                go.transform.SetParent(_root, false);
                go.AddComponent<MeshFilter>().sharedMesh = _cube;
                var mr = go.AddComponent<MeshRenderer>();
                mr.lightProbeUsage = LightProbeUsage.BlendProbes;
                go.AddComponent<BoxCollider>();
                var body = go.AddComponent<Rigidbody>();
                body.angularDamping = 0.6f;
                Pool.Add(go);
            }
            else
            {
                _next = (_next + 1) % Pool.Count;
                go = Pool[_next];
            }
            go.SetActive(true);
            go.transform.SetPositionAndRotation(position, rotation);
            go.transform.localScale = size;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = material;
            // show a patch of the material the size of the piece, not the whole sheet squeezed onto it
            float scale = Mathf.Max(size.x, size.y, size.z) / 1.22f;
            _block.SetVector(St, new Vector4(scale, scale, Random.value, Random.value));
            r.SetPropertyBlock(_block);
            var rb = go.GetComponent<Rigidbody>();
            rb.mass = Mathf.Max(0.02f, size.x * size.y * size.z * 620f);
            rb.linearVelocity = velocity;
            rb.angularVelocity = Random.insideUnitSphere * 14f;
        }

        public static void Clear()
        {
            foreach (var g in Pool) if (g != null) g.SetActive(false);
        }
    }

    /// <summary>Line of sight that knows about holes: a gap shot in a panel can be seen through.</summary>
    public static class Sight
    {
        public static bool Blocked(Vector3 from, Vector3 to)
        {
            Vector3 d = to - from;
            float left = d.magnitude;
            if (left < 1e-3f) return false;
            d /= left;
            for (int guard = 0; guard < 6; guard++)
            {
                if (!Physics.Raycast(from, d, out var hit, left, Layers.World, QueryTriggerInteraction.Ignore)) return false;
                var wall = hit.collider.GetComponent<DestructibleWall>();
                if (wall == null || !wall.Broken || wall.Classify(hit.point) != SheetHit.Open) return true;
                float step = hit.distance + wall.PassDistance(d);
                from += d * step;
                left -= step;
                if (left <= 0f) return false;
            }
            return true;
        }
    }
}
