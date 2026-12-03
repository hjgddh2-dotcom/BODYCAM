using System.Collections.Generic;
using Game.Combat;
using Game.Match;
using UnityEngine;

namespace Game.World
{
    /// <summary>
    /// A door leaf on its hinges. Nobody opens it with a button: a body walking into it shoulders it out of the
    /// way, a round through it shoves it, and it swings on until friction stops it.
    /// </summary>
    public sealed class SwingDoor : MonoBehaviour
    {
        public float closedYaw;         // world heading of the leaf when it is shut
        public float limit = 112f;
        public float width = 0.84f;     // hinge to free edge
        public float weight = 1f;       // a heavy gate answers a shove more slowly

        static readonly List<SwingDoor> All = new List<SwingDoor>();
        float _angle, _start, _vel, _lastKnock;

        void Awake()
        {
            _start = _angle = Mathf.DeltaAngle(closedYaw, transform.eulerAngles.y);
            var rb = GetComponent<Rigidbody>();
            if (rb == null) rb = gameObject.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            All.Add(this);
        }

        void OnDestroy() => All.Remove(this);

        /// <summary>Something hit the leaf at a point, travelling in a direction.</summary>
        public void Push(Vector3 point, Vector3 direction, float strength)
        {
            float lever = Mathf.Clamp01(transform.InverseTransformPoint(point).x / width);
            _vel += -Mathf.Sign(Vector3.Dot(direction, transform.forward)) * strength * lever * 40f / weight;
        }

        void Update()
        {
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            var match = MatchManager.Instance;
            if (match != null)
            {
                foreach (var op in match.Operators)
                {
                    if (op == null || !op.Alive) continue;
                    Vector3 d = op.transform.position - transform.position;
                    if (d.sqrMagnitude > (width + 0.65f) * (width + 0.65f)) continue;
                    Vector3 local = transform.InverseTransformPoint(op.transform.position + Vector3.up);
                    if (local.x < 0.05f || local.x > width + 0.2f || Mathf.Abs(local.z) > 0.5f) continue;
                    // the nearer the body, the harder it leans on the leaf; further from the hinge has more leverage
                    float press = (0.5f - Mathf.Abs(local.z)) * 2f;
                    _vel += Mathf.Sign(local.z) * press * 520f * Mathf.Clamp(local.x / Mathf.Max(width, 1f), 0.4f, 1f) * dt / weight;
                }
            }
            if (Mathf.Abs(_vel) < 0.02f) return;
            _vel *= Mathf.Exp(-2.2f * dt);
            _angle += _vel * dt;
            if (Mathf.Abs(_angle) > limit)
            {
                _angle = Mathf.Sign(_angle) * limit;
                if (Mathf.Abs(_vel) > 60f && Time.time - _lastKnock > 0.3f)
                {
                    _lastKnock = Time.time;
                    Sfx.Play("wood_slab", transform.position + Vector3.up, Mathf.Clamp01(Mathf.Abs(_vel) / 300f) * 0.7f, 0.15f, 1f, 22f);
                }
                _vel *= -0.25f;
            }
            transform.rotation = Quaternion.Euler(0f, closedYaw + _angle, 0f);
        }

        public static void RestoreAll()
        {
            foreach (var d in All)
            {
                if (d == null) continue;
                d._angle = d._start; d._vel = 0f;
                d.transform.rotation = Quaternion.Euler(0f, d.closedYaw + d._start, 0f);
            }
        }
    }
}
