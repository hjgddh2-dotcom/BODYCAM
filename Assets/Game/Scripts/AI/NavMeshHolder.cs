using UnityEngine;
using UnityEngine.AI;

namespace Game.AI
{
    /// <summary>Loads the walkable mesh that was built for this scene.</summary>
    [DefaultExecutionOrder(-200)]
    public sealed class NavMeshHolder : MonoBehaviour
    {
        public NavMeshData data;
        NavMeshDataInstance _instance;

        void OnEnable()
        {
            if (data != null) _instance = NavMesh.AddNavMeshData(data);
        }

        void OnDisable()
        {
            _instance.Remove();
        }
    }
}
