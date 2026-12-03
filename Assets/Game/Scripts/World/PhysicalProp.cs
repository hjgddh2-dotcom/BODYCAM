using System.Collections;
using System.Collections.Generic;
using Game.Combat;
using UnityEngine;
using UnityEngine.Rendering;

namespace Game.World
{
    /// <summary>
    /// A loose object (a plastic drum, or a pallet whose support has gone). It sits still until something
    /// disturbs it; then it is an ordinary rigid body that rounds knock about and people shoulder aside.
    /// </summary>
    public sealed class PhysicalProp : MonoBehaviour, IShootable
    {
        public float mass = 9f;
        public string hitSound = "drum_hit";

        static readonly List<PhysicalProp> All = new List<PhysicalProp>();
        Rigidbody _rb;
        Vector3 _pos; Quaternion _rot;
        Collider _replaced;
        BoxCollider _box;
        float _lastSound;

        void Awake()
        {
            _pos = transform.position; _rot = transform.rotation;
            _rb = GetComponent<Rigidbody>();
            if (_rb == null) _rb = gameObject.AddComponent<Rigidbody>();
            _rb.mass = mass;
            _rb.isKinematic = true;
            _rb.angularDamping = 0.4f;
            All.Add(this);
        }

        void OnDestroy() => All.Remove(this);

        public void Wake()
        {
            if (!_rb.isKinematic) return;
            // a rigid body cannot carry a concave collider: stand in a box for it
            var mc = GetComponent<MeshCollider>();
            if (mc != null && !mc.convex)
            {
                var mf = GetComponent<MeshFilter>();
                mc.enabled = false; _replaced = mc;
                _box = gameObject.AddComponent<BoxCollider>();
                if (mf != null) { _box.center = mf.sharedMesh.bounds.center; _box.size = mf.sharedMesh.bounds.size; }
            }
            _rb.isKinematic = false;
            _rb.collisionDetectionMode = CollisionDetectionMode.Continuous;
        }

        public void Shot(Vector3 point, Vector3 direction, float damage)
        {
            Wake();
            _rb.AddForceAtPosition(direction * Mathf.Clamp(damage * 0.12f, 1.5f, 7f), point, ForceMode.Impulse);
            if (Time.time - _lastSound > 0.06f) { Sfx.Play(hitSound, point, 0.8f, 0.12f, 1f, 28f); _lastSound = Time.time; }
        }

        void OnCollisionEnter(Collision c)
        {
            if (_rb.isKinematic || c.relativeVelocity.sqrMagnitude < 2.5f || Time.time - _lastSound < 0.15f) return;
            _lastSound = Time.time;
            Sfx.Play(hitSound, transform.position, Mathf.Clamp01(c.relativeVelocity.magnitude / 6f), 0.15f, 1f, 24f);
        }

        void Restore()
        {
            _rb.isKinematic = true;
            transform.SetPositionAndRotation(_pos, _rot);
            if (_box != null) { Destroy(_box); _box = null; }
            if (_replaced != null) { _replaced.enabled = true; _replaced = null; }
        }

        public static void RestoreAll()
        {
            foreach (var p in All) if (p != null) p.Restore();
        }

        /// <summary>Whatever was resting on a thing that no longer exists comes down.</summary>
        public static void WakeAbove(Bounds gone)
        {
            foreach (var p in All)
            {
                if (p == null || !p.gameObject.activeInHierarchy) continue;
                Vector3 c = p.transform.position;
                if (c.y > gone.min.y && c.y < gone.max.y + 1.6f && Mathf.Abs(c.x - gone.center.x) < gone.extents.x + 0.3f && Mathf.Abs(c.z - gone.center.z) < gone.extents.z + 0.3f)
                    p.Wake();
            }
        }
    }
}
