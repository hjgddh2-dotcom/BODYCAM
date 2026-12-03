using UnityEngine;

namespace Game.Weapons
{
    /// <summary>Remembers the imported optic mesh so the lens patch can be rebuilt from it.</summary>
    public sealed class OpticSource : MonoBehaviour
    {
        public Mesh mesh;
    }
}
