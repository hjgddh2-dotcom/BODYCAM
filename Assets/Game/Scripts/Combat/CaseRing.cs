using UnityEngine;

namespace Game.Combat
{
    /// <summary>A spent case rings once or twice when it lands.</summary>
    public sealed class CaseRing : MonoBehaviour
    {
        int _hits;
        bool _shell;

        public void Arm(bool shell) { _hits = 0; _shell = shell; }

        void OnCollisionEnter(Collision c)
        {
            if (_hits >= 2 || c.relativeVelocity.sqrMagnitude < 0.6f) return;
            _hits++;
            Sfx.Play(_shell ? "shell_drop" : "brass", transform.position, _hits == 1 ? 0.55f : 0.3f, 0.12f, 0.6f, 14f);
        }
    }
}
