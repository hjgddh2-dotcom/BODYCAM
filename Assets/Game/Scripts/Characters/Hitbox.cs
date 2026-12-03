using UnityEngine;

namespace Game.Characters
{
    /// <summary>One body part: a hit zone while the operator lives, a ragdoll link once it dies.</summary>
    public sealed class Hitbox : MonoBehaviour
    {
        public Operator owner;
        public BodyZone zone;
        public Rigidbody body;
    }
}
