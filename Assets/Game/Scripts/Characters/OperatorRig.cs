using System.Collections.Generic;
using UnityEngine;

namespace Game.Characters
{
    /// <summary>How far each finger group is curled, 0 = open hand, 1 = fist.</summary>
    public struct FingerPose
    {
        public float index, grip, thumb;
        public FingerPose(float index, float grip, float thumb) { this.index = index; this.grip = grip; this.thumb = thumb; }
        public static FingerPose Lerp(FingerPose a, FingerPose b, float t) =>
            new FingerPose(Mathf.Lerp(a.index, b.index, t), Mathf.Lerp(a.grip, b.grip, t), Mathf.Lerp(a.thumb, b.thumb, t));
        public static readonly FingerPose Relaxed = new FingerPose(0.25f, 0.3f, 0.2f);
    }

    /// <summary>
    /// Bone access and inverse kinematics for the operator skeleton. The skeleton has no authored clips:
    /// every frame the pose is rebuilt from the rest pose, so everything here is expressed in world space
    /// and never depends on how the bones' local axes happen to be oriented.
    /// </summary>
    public sealed class OperatorRig
    {
        public sealed class Finger
        {
            public Transform[] bones;
            public Quaternion[] rest;
            public Vector3[] axis;      // local curl axis per bone
        }

        public sealed class Arm
        {
            public Transform shoulder, upper, lower, hand;
            public Quaternion handCorrection;
            public Vector3 palmInLower;     // where the palm faces at rest, seen from the forearm
            public Finger[] fingers;    // index, middle, ring, pinky, thumb
            public float sign;          // +1 right, -1 left
        }

        public sealed class Leg
        {
            public Transform upper, lower, foot, toe;
            public Vector3 footRestRoot;        // ankle position in operator space at rest
            public Quaternion footRestRel;      // foot rotation relative to the operator root at rest
            public Quaternion toeRest;
            public float sign, length;
        }

        public readonly Transform root;
        public Transform hips, spine, chest, neck, head;
        public readonly Arm R = new Arm { sign = 1f }, L = new Arm { sign = -1f };
        public readonly Leg legR = new Leg { sign = 1f }, legL = new Leg { sign = -1f };
        public Vector3 hipsRestRoot;
        public Quaternion chestRestRel, neckRestRel, headRestRel;

        readonly Dictionary<string, Transform> _byName = new Dictionary<string, Transform>();
        readonly List<Transform> _bones = new List<Transform>();
        Quaternion[] _rest;
        Vector3 _hipsRestLocal;

        static readonly Vector3 CurlMax = new Vector3(62f, 85f, 55f);

        public OperatorRig(Transform operatorRoot, Transform model)
        {
            root = operatorRoot;
            foreach (var t in model.GetComponentsInChildren<Transform>(true)) _byName[t.name] = t;
            hips = Get("Hips"); spine = Get("Spine"); chest = Get("Chest"); neck = Get("Neck"); head = Get("Head");
            SetupArm(R, "R");
            SetupArm(L, "L");
            SetupLeg(legR, "R");
            SetupLeg(legL, "L");

            // Everything that is a bone: the hips and all of their descendants.
            foreach (var t in hips.GetComponentsInChildren<Transform>(true)) _bones.Add(t);
            _rest = new Quaternion[_bones.Count];
            for (int i = 0; i < _bones.Count; i++) _rest[i] = _bones[i].localRotation;
            _hipsRestLocal = hips.localPosition;
            hipsRestRoot = root.InverseTransformPoint(hips.position);
            chestRestRel = Quaternion.Inverse(root.rotation) * chest.rotation;
            neckRestRel = Quaternion.Inverse(root.rotation) * neck.rotation;
            headRestRel = Quaternion.Inverse(root.rotation) * head.rotation;
        }

        public Transform Get(string name) => _byName.TryGetValue(name, out var t) ? t : null;

        void SetupArm(Arm a, string s)
        {
            a.shoulder = Get("Shoulder_" + s); a.upper = Get("UpperArm_" + s); a.lower = Get("LowerArm_" + s); a.hand = Get("Hand_" + s);
            Transform i1 = Get("Index1_" + s), m1 = Get("Middle1_" + s), p1 = Get("Pinky1_" + s);
            Vector3 fwd = (m1.position - a.hand.position).normalized;
            Vector3 lat = (i1.position - p1.position).normalized;
            // Which way the palm faces follows from handedness: fingers forward and index-side known, the palm is fixed.
            Vector3 palm = Vector3.Cross(fwd, lat).normalized * a.sign;
            a.handCorrection = Quaternion.Inverse(Quaternion.LookRotation(fwd, -palm)) * a.hand.rotation;
            a.palmInLower = Quaternion.Inverse(a.lower.rotation) * palm;

            var names = new[] { "Index", "Middle", "Ring", "Pinky", "Thumb" };
            a.fingers = new Finger[5];
            Vector3 palmCentre = a.hand.position + fwd * 0.075f + palm * 0.03f;
            for (int f = 0; f < 5; f++)
            {
                var fin = new Finger { bones = new Transform[3], rest = new Quaternion[3], axis = new Vector3[3] };
                for (int k = 0; k < 3; k++) fin.bones[k] = Get($"{names[f]}{k + 1}_{s}");
                for (int k = 0; k < 3; k++)
                {
                    Transform b = fin.bones[k];
                    Vector3 dir = k < 2 ? (fin.bones[k + 1].position - b.position).normalized : (b.position - fin.bones[k - 1].position).normalized;
                    Vector3 toward = f < 4 ? palm : (palmCentre - b.position).normalized;
                    Vector3 ax = Vector3.Cross(dir, toward).normalized;
                    if (Vector3.Dot(Quaternion.AngleAxis(10f, ax) * dir, toward) < Vector3.Dot(dir, toward)) ax = -ax;
                    fin.rest[k] = b.localRotation;
                    fin.axis[k] = b.InverseTransformDirection(ax);
                }
                a.fingers[f] = fin;
            }
        }

        void SetupLeg(Leg l, string s)
        {
            l.upper = Get("UpperLeg_" + s); l.lower = Get("LowerLeg_" + s); l.foot = Get("Foot_" + s); l.toe = Get("Toe_" + s);
            l.footRestRoot = root.InverseTransformPoint(l.foot.position);
            l.footRestRel = Quaternion.Inverse(root.rotation) * l.foot.rotation;
            l.length = Vector3.Distance(l.upper.position, l.lower.position) + Vector3.Distance(l.lower.position, l.foot.position);
            if (l.toe != null) l.toeRest = l.toe.localRotation;
        }

        /// <summary>Turn neck and head to a world-space facing; the neck takes part of the turn.</summary>
        public void LookHead(Quaternion facing, float neckShare = 0.45f)
        {
            neck.rotation = Quaternion.Slerp(neck.rotation, facing * neckRestRel, neckShare);
            head.rotation = facing * headRestRel;
        }

        /// <summary>Back to the bind pose; called first thing every frame.</summary>
        public void ResetPose()
        {
            for (int i = 0; i < _bones.Count; i++) _bones[i].localRotation = _rest[i];
            hips.localPosition = _hipsRestLocal;
        }

        /// <summary>Rotate a bone about a world axis through its own pivot.</summary>
        public static void Twist(Transform bone, Vector3 worldAxis, float degrees)
        {
            bone.rotation = Quaternion.AngleAxis(degrees, worldAxis) * bone.rotation;
        }

        /// <summary>Two-bone IK with a pole direction. Bones may stretch a little so a grip is never missed.</summary>
        public static void TwoBone(Transform upper, Transform lower, Transform end, Vector3 target, Vector3 pole, float maxStretch = 1.08f)
        {
            Vector3 a = upper.position;
            float lab = Vector3.Distance(a, lower.position);
            float lcb = Vector3.Distance(lower.position, end.position);
            Vector3 to = target - a;
            float dist = Mathf.Max(to.magnitude, 1e-4f);
            float reach = lab + lcb;
            float stretch = Mathf.Clamp(dist / (reach * 0.999f), 1f, maxStretch);
            lab *= stretch; lcb *= stretch;
            dist = Mathf.Min(dist, (lab + lcb) * 0.999f);
            Vector3 n = to.normalized;
            float cosA = Mathf.Clamp((lab * lab + dist * dist - lcb * lcb) / (2f * lab * dist), -1f, 1f);
            float h = lab * Mathf.Sqrt(1f - cosA * cosA);
            Vector3 side = pole - n * Vector3.Dot(pole, n);
            side = side.sqrMagnitude > 1e-6f ? side.normalized : Vector3.Cross(n, Vector3.up).normalized;
            Vector3 elbow = a + n * (lab * cosA) + side * h;

            upper.rotation = Quaternion.FromToRotation(lower.position - a, elbow - a) * upper.rotation;
            if (stretch > 1.0001f) lower.position = elbow;
            Vector3 endTarget = a + n * dist;
            lower.rotation = Quaternion.FromToRotation(end.position - lower.position, endTarget - lower.position) * lower.rotation;
            if (stretch > 1.0001f) end.position = endTarget;
        }

        /// <summary>Place a hand: wrist position, direction from wrist to knuckles, and where the palm faces.</summary>
        public void SolveArm(Arm a, Vector3 wrist, Vector3 handDir, Vector3 palmNormal, Vector3 pole, float shoulderAssist = 0.3f)
        {
            // The collarbone goes with the reach: the shoulder rolls forward and up before the arm does the rest.
            if (a.shoulder != null && shoulderAssist > 0f)
            {
                Vector3 bone = a.upper.position - a.shoulder.position;
                Vector3 reach = wrist - a.upper.position;
                if (reach.sqrMagnitude > 1e-4f)
                {
                    Vector3 moved = bone + reach.normalized * (bone.magnitude * shoulderAssist);
                    a.shoulder.rotation = Quaternion.FromToRotation(bone, moved) * a.shoulder.rotation;
                }
            }
            TwoBone(a.upper, a.lower, a.hand, wrist, pole);
            // A wrist only bends so far: past that the hand follows the forearm.
            Vector3 fore = (a.hand.position - a.lower.position).normalized;
            float bend = Vector3.Angle(fore, handDir);
            if (bend > 72f) handDir = Vector3.Slerp(fore, handDir, 72f / bend);
            // Turning the hand turns the forearm: half of the roll is taken up between elbow and wrist,
            // otherwise the sleeve wrings like a towel at the cuff.
            Vector3 now = Vector3.ProjectOnPlane(a.lower.rotation * a.palmInLower, fore), want = Vector3.ProjectOnPlane(palmNormal, fore);
            if (now.sqrMagnitude > 1e-4f && want.sqrMagnitude > 1e-4f)
                a.lower.rotation = Quaternion.AngleAxis(Vector3.SignedAngle(now, want, fore) * 0.5f, fore) * a.lower.rotation;
            a.hand.rotation = Quaternion.LookRotation(handDir, -palmNormal) * a.handCorrection;
        }

        public void SolveLeg(Leg l, Vector3 ankle, Vector3 pole, Quaternion footRotation, float toeBend = 0f)
        {
            TwoBone(l.upper, l.lower, l.foot, ankle, pole, 1.02f);
            l.foot.rotation = footRotation * l.footRestRel;
            if (l.toe != null && toeBend != 0f)
                l.toe.rotation = Quaternion.AngleAxis(-toeBend, footRotation * Vector3.right) * l.toe.rotation;
        }

        // Fingers never curl as one block: the little finger closes most, and each joint a bit differently.
        static readonly float[] FingerBias = { 0f, 0.02f, 0.07f, 0.13f, 0f };

        public void SetFingers(Arm a, FingerPose p)
        {
            for (int f = 0; f < 5; f++)
            {
                float c = f == 0 ? p.index : f == 4 ? p.thumb : Mathf.Clamp01(p.grip + FingerBias[f] * p.grip);
                var fin = a.fingers[f];
                for (int k = 0; k < 3; k++)
                {
                    float deg = c * (f == 4 ? CurlMax[k] * 0.55f : CurlMax[k]);
                    fin.bones[k].localRotation = fin.rest[k] * Quaternion.AngleAxis(deg, fin.axis[k]);
                }
            }
        }
    }
}
