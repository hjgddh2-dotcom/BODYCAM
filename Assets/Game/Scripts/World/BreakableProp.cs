using System.Collections;
using System.Collections.Generic;
using Game.Combat;
using UnityEngine;
using UnityEngine.Rendering;

namespace Game.World
{
    /// <summary>A crate or pallet: it takes rounds for a while, then it is kindling.</summary>
    public sealed class BreakableProp : MonoBehaviour, IShootable
    {
        public float strength = 260f;
        public int pieces = 11;
        public string breakSound = "wood_slab";
        public bool wood = true;        // splinters and planks, or shards of whatever it is made of

        static readonly List<BreakableProp> All = new List<BreakableProp>();
        float _hp;
        Renderer _renderer;
        Collider _collider;

        void Awake()
        {
            _hp = strength;
            _renderer = GetComponent<Renderer>();
            _collider = GetComponent<Collider>();
            All.Add(this);
        }

        void OnDestroy() => All.Remove(this);

        public void Shot(Vector3 point, Vector3 direction, float damage)
        {
            if (_hp <= 0f) return;
            _hp -= damage;
            if (_hp > 0f) return;
            Bounds b = _renderer.bounds;
            _renderer.enabled = false;
            _collider.enabled = false;
            var fx = ImpactFx.Ensure();
            var mat = _renderer.sharedMaterial;
            float longest = Mathf.Max(b.size.x, b.size.z);
            for (int i = 0; i < pieces; i++)
            {
                Vector3 p = new Vector3(Random.Range(b.min.x, b.max.x), Random.Range(b.min.y, b.max.y), Random.Range(b.min.z, b.max.z));
                Vector3 size = wood ? new Vector3(longest * Random.Range(0.35f, 0.9f), Random.Range(0.07f, 0.14f), Random.Range(0.016f, 0.024f))
                                    : new Vector3(Random.Range(0.06f, 0.16f), Random.Range(0.05f, 0.12f), Random.Range(0.012f, 0.02f));
                Vector3 v = (p - b.center).normalized * Random.Range(0.6f, 2.4f) + direction * Random.Range(0.5f, 2.5f) + Vector3.up * Random.Range(0.3f, 1.8f);
                Debris.Spawn(p, Random.rotation, size, mat, v);
            }
            if (wood) fx.WoodBreak(b.center, direction, 2.5f);
            fx.Dust(b.center, Vector3.up, 6, new Color(0.74f, 0.66f, 0.52f, 0.4f));
            Sfx.Play(breakSound, b.center, 1f, 0.1f, 1.5f, 40f);
            fx.ClearNear(b.center, b.extents.magnitude + 0.1f);
            PhysicalProp.WakeAbove(b);
        }

        public static void RestoreAll()
        {
            foreach (var p in All)
            {
                if (p == null) continue;
                p._hp = p.strength;
                p._renderer.enabled = true;
                p._collider.enabled = true;
            }
        }
    }
}
