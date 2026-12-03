using System.Collections.Generic;
using UnityEngine;

namespace Game.Characters
{
    public enum BodyZone { Head, Chest, Abdomen, Arm, Leg }

    /// <summary>
    /// Physics skeleton built on the bones at spawn. While the operator is alive the bodies are kinematic and
    /// only serve as hit zones; on death they take over, so the body falls from exactly the pose it was hit in.
    /// </summary>
    public sealed class Ragdoll
    {
        public readonly List<Rigidbody> bodies = new List<Rigidbody>();
        public readonly List<CharacterJoint> joints = new List<CharacterJoint>();
        public Rigidbody hips, chest, head;
        float _stiffUntil;

        struct Part
        {
            public string bone, child, parent;
            public float radius, mass;
            public BodyZone zone;
            public Part(string bone, string child, string parent, float radius, float mass, BodyZone zone)
            { this.bone = bone; this.child = child; this.parent = parent; this.radius = radius; this.mass = mass; this.zone = zone; }
        }

        static readonly Part[] Parts =
        {
            new Part("Hips", "Spine", null, 0.15f, 13f, BodyZone.Abdomen),
            new Part("Spine", "Chest", "Hips", 0.145f, 11f, BodyZone.Abdomen),
            new Part("Chest", "Neck", "Spine", 0.165f, 15f, BodyZone.Chest),
            new Part("Head", null, "Chest", 0.105f, 5f, BodyZone.Head),
            new Part("UpperArm_R", "LowerArm_R", "Chest", 0.052f, 2.6f, BodyZone.Arm),
            new Part("LowerArm_R", "Hand_R", "UpperArm_R", 0.044f, 1.9f, BodyZone.Arm),
            new Part("UpperArm_L", "LowerArm_L", "Chest", 0.052f, 2.6f, BodyZone.Arm),
            new Part("LowerArm_L", "Hand_L", "UpperArm_L", 0.044f, 1.9f, BodyZone.Arm),
            new Part("UpperLeg_R", "LowerLeg_R", "Hips", 0.085f, 9f, BodyZone.Leg),
            new Part("LowerLeg_R", "Foot_R", "UpperLeg_R", 0.058f, 4.5f, BodyZone.Leg),
            new Part("UpperLeg_L", "LowerLeg_L", "Hips", 0.085f, 9f, BodyZone.Leg),
            new Part("LowerLeg_L", "Foot_L", "UpperLeg_L", 0.058f, 4.5f, BodyZone.Leg),
        };

        public static Ragdoll Build(Operator owner, OperatorRig rig)
        {
            var rd = new Ragdoll();
            var map = new Dictionary<string, Rigidbody>();
            foreach (var p in Parts)
            {
                Transform bone = rig.Get(p.bone);
                bone.gameObject.layer = Layers.Hitbox;
                var rb = bone.gameObject.AddComponent<Rigidbody>();
                rb.mass = p.mass;
                rb.isKinematic = true;
                rb.interpolation = RigidbodyInterpolation.None;
                rb.collisionDetectionMode = CollisionDetectionMode.Discrete;
                rb.linearDamping = 0.15f;
                rb.angularDamping = 1.2f;

                if (p.child == null)
                {
                    var s = bone.gameObject.AddComponent<SphereCollider>();
                    Vector3 up = bone.InverseTransformDirection(owner.transform.up);
                    s.center = up * 0.12f;
                    s.radius = p.radius;
                }
                else
                {
                    Vector3 c = bone.InverseTransformPoint(rig.Get(p.child).position);
                    int axis = Mathf.Abs(c.x) > Mathf.Abs(c.y) ? (Mathf.Abs(c.x) > Mathf.Abs(c.z) ? 0 : 2) : (Mathf.Abs(c.y) > Mathf.Abs(c.z) ? 1 : 2);
                    var cap = bone.gameObject.AddComponent<CapsuleCollider>();
                    cap.direction = axis;
                    cap.center = c * 0.5f;
                    cap.radius = p.radius;
                    cap.height = c.magnitude + p.radius * 1.4f;
                }

                var hb = bone.gameObject.AddComponent<Hitbox>();
                hb.owner = owner; hb.zone = p.zone; hb.body = rb;
                map[p.bone] = rb;
                rd.bodies.Add(rb);

                if (p.parent != null)
                {
                    var j = bone.gameObject.AddComponent<CharacterJoint>();
                    j.connectedBody = map[p.parent];
                    j.enableProjection = true;
                    bool hinge = p.bone.StartsWith("Lower");
                    j.lowTwistLimit = new SoftJointLimit { limit = hinge ? -5f : -35f };
                    j.highTwistLimit = new SoftJointLimit { limit = hinge ? 5f : 35f };
                    j.swing1Limit = new SoftJointLimit { limit = hinge ? 70f : p.zone == BodyZone.Head ? 35f : 50f };
                    j.swing2Limit = new SoftJointLimit { limit = hinge ? 10f : 40f };
                    rd.joints.Add(j);
                }
            }
            rd.hips = map["Hips"]; rd.chest = map["Chest"]; rd.head = map["Head"];
            return rd;
        }

        /// <summary>Hand the body over to physics. Muscles do not let go at once: joints stay springy for a moment.</summary>
        public void Activate(Vector3 velocity, float tension)
        {
            foreach (var rb in bodies)
            {
                rb.isKinematic = false;
                rb.linearVelocity = velocity;
                rb.collisionDetectionMode = CollisionDetectionMode.Continuous;
            }
            // Muscle tone fades over a moment instead of vanishing: heavy angular damping first, limp afterwards.
            foreach (var rb in bodies) rb.angularDamping = 5f * tension;
            _stiffUntil = Time.time + 0.35f * tension;

            // People who are shot do not fly backwards: the legs give way and the body comes straight down,
            // then topples whichever way it was leaning. Unlock the knees and take the weight off them.
            Vector3 fwd = hips.transform.parent != null ? hips.transform.root.forward : Vector3.forward;
            Vector3 lean = (Random.insideUnitSphere + fwd * Random.Range(-0.6f, 0.9f));
            lean.y = 0f;
            foreach (var rb in bodies)
            {
                string n = rb.name;
                if (n.StartsWith("UpperLeg"))
                    rb.AddForceAtPosition(fwd * Random.Range(9f, 16f), rb.transform.TransformPoint(rb.GetComponent<CapsuleCollider>().center * 2f), ForceMode.Impulse);
                else if (n.StartsWith("LowerLeg"))
                    rb.AddForceAtPosition(-fwd * Random.Range(5f, 9f), rb.transform.TransformPoint(rb.GetComponent<CapsuleCollider>().center * 2f), ForceMode.Impulse);
            }
            hips.AddForce(Vector3.down * 26f + lean * 9f, ForceMode.Impulse);
            chest.AddForce(lean * 7f, ForceMode.Impulse);
        }

        public void Tick()
        {
            if (_stiffUntil > 0f && Time.time > _stiffUntil)
            {
                _stiffUntil = 0f;
                foreach (var rb in bodies) if (rb != null) rb.angularDamping = 1.2f;
            }
        }
    }
}
