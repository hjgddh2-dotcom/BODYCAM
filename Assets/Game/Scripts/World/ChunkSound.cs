using System.Collections.Generic;
using Game.Combat;
using UnityEngine;
using UnityEngine.Rendering;

namespace Game.World
{
    /// <summary>A slab of board coming down makes itself heard.</summary>
    public sealed class ChunkSound : MonoBehaviour
    {
        public float size = 0.5f;
        int _hits;

        void OnCollisionEnter(Collision c)
        {
            if (_hits >= 3 || c.relativeVelocity.sqrMagnitude < 1.2f) return;
            _hits++;
            Vector3 p = c.contactCount > 0 ? c.GetContact(0).point : transform.position;
            Sfx.Play("wood_slab", p, Mathf.Lerp(0.35f, 1f, size) / _hits, 0.12f, 1.2f, 34f);
            if (_hits == 1) ImpactFx.Ensure().Dust(p, Vector3.up, 2 + Mathf.RoundToInt(size * 4f), new Color(0.72f, 0.66f, 0.55f, 0.35f));
        }
    }
}
