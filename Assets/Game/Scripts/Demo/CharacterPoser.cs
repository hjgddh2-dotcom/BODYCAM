using System.Collections.Generic;
using UnityEngine;

namespace Game.Demo
{
    /// <summary>Puts the T-posed operator rig into a relaxed standing pose and freezes every skinned part into a
    /// static mesh, so the showcase can pull the outfit apart piece by piece.</summary>
    public static class CharacterPoser
    {
        static Transform Find(Transform root, string name)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (t.name == name) return t;
            return null;
        }

        // Swing a bone so the direction to its child moves towards 'toward' by the factor t.
        static void Bend(Transform root, string bone, string child, Vector3 toward, float t)
        {
            Transform b = Find(root, bone), c = Find(root, child);
            if (b == null || c == null) return;
            Vector3 dir = (c.position - b.position).normalized;
            Vector3 goal = Vector3.Slerp(dir, toward.normalized, t);
            b.rotation = Quaternion.FromToRotation(dir, goal) * b.rotation;
        }

        public static void RelaxedPose(Transform root)
        {
            foreach (var (s, sx) in new[] { ("R", 1f), ("L", -1f) })
            {
                Transform hand = Find(root, "Hand_" + s);
                Quaternion hand0 = hand.rotation;
                Bend(root, "Shoulder_" + s, "UpperArm_" + s, new Vector3(sx, -0.35f, 0.05f), 0.5f);
                Bend(root, "UpperArm_" + s, "LowerArm_" + s, new Vector3(sx * 0.30f, -1f, 0.02f), 1f);
                Bend(root, "LowerArm_" + s, "Hand_" + s, new Vector3(sx * 0.12f, -1f, 0.42f), 1f);
                Bend(root, "Hand_" + s, "Middle1_" + s, new Vector3(sx * 0.05f, -1f, 0.5f), 0.6f);
                Vector3 palm = (hand.rotation * Quaternion.Inverse(hand0)) * Vector3.down;
                foreach (var f in new[] { "Index", "Middle", "Ring", "Pinky" })
                {
                    Bend(root, f + "1_" + s, f + "2_" + s, palm, 0.22f);
                    Bend(root, f + "2_" + s, f + "3_" + s, palm, 0.30f);
                }
                Bend(root, "UpperLeg_" + s, "LowerLeg_" + s, new Vector3(sx * 0.10f, -1f, sx * 0.04f), 1f);
                Bend(root, "LowerLeg_" + s, "Foot_" + s, new Vector3(sx * 0.10f, -1f, -0.03f), 1f);
                Bend(root, "Foot_" + s, "Toe_" + s, new Vector3(sx * 0.22f, -0.55f, 1f), 0.9f);
            }
            Bend(root, "Neck", "Head", new Vector3(0.04f, 1f, 0.06f), 1f);
        }

        /// <summary>Replace every SkinnedMeshRenderer under root with a static MeshRenderer holding the posed mesh.</summary>
        public static List<GameObject> BakeToStatic(Transform root)
        {
            var result = new List<GameObject>();
            foreach (var smr in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (!smr.gameObject.activeInHierarchy) continue;
                var mesh = new Mesh { name = smr.name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
                smr.BakeMesh(mesh, true);
                mesh.RecalculateBounds();
                var go = new GameObject(smr.name);
                go.transform.SetPositionAndRotation(smr.transform.position, smr.transform.rotation);
                go.transform.SetParent(root, true);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                go.AddComponent<MeshRenderer>().sharedMaterials = smr.sharedMaterials;
                result.Add(go);
            }
            foreach (var smr in root.GetComponentsInChildren<SkinnedMeshRenderer>(true)) Object.Destroy(smr.gameObject);
            return result;
        }
    }
}
