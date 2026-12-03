using Game.Characters;
using UnityEngine;

namespace Game.Weapons
{
    public enum WeaponKind { Pistol, Smg, Carbine, Shotgun }
    public enum FireMode { Semi, Auto, Pump }

    /// <summary>Where a hand sits on a weapon, in weapon space: grip centre, wrist-to-knuckles direction, palm facing.</summary>
    public sealed class Grip
    {
        public Vector3 pos, dir, palm;
        public FingerPose fingers;
        public string part;     // optional moving part the grip rides on (pump forend)
        public Grip(Vector3 pos, Vector3 dir, Vector3 palm, FingerPose fingers, string part = null)
        { this.pos = pos; this.dir = dir.normalized; this.palm = palm.normalized; this.fingers = fingers; this.part = part; }
    }

    /// <summary>A weapon pose relative to the shooter's chest anchor, in the frame of the aim direction.</summary>
    public struct Pose
    {
        public Vector3 pos, euler;
        public Pose(float x, float y, float z, float pitch = 0, float yaw = 0, float roll = 0)
        { pos = new Vector3(x, y, z); euler = new Vector3(pitch, yaw, roll); }
        public static Pose Lerp(Pose a, Pose b, float t) => new Pose
        {
            pos = Vector3.Lerp(a.pos, b.pos, t),
            euler = new Vector3(Mathf.LerpAngle(a.euler.x, b.euler.x, t), Mathf.LerpAngle(a.euler.y, b.euler.y, t), Mathf.LerpAngle(a.euler.z, b.euler.z, t)),
        };
        public Quaternion Rot => Quaternion.Euler(euler);
    }

    /// <summary>Everything that makes one weapon behave like itself. Values are in metres, degrees and seconds.</summary>
    public sealed class WeaponSpec
    {
        public WeaponKind kind;
        public string title, prefab;
        public FireMode[] modes;
        public float rpm, damage, spread, penetration = 1f, length;
        public int pellets = 1, magSize, spareMags;

        // handling
        public Pose hip, ads, low, blocked;
        public float inertia;                   // how quickly the weapon follows the aim (rad/s)
        public float adsTime;
        public Grip right, left;

        // recoil
        public float kickPitch, kickYaw, kickRoll, kickBack, recover, camKick, climb;

        // moving parts
        public string slidePart, magPart = "Magazine", roundPart = "Round", triggerPart = "Trigger", pumpPart;
        public float slideTravel, pumpTravel;
        public Vector3 magEject;                // direction the magazine leaves, weapon space
        public Vector3 magGrab;                 // where the support hand takes the magazine, weapon space

        public string fireSound;

        static readonly FingerPose Wrap = new FingerPose(0.3f, 0.92f, 0.7f);
        static readonly FingerPose Cradle = new FingerPose(0.62f, 0.68f, 0.6f);
        static readonly FingerPose Support = new FingerPose(0.85f, 0.85f, 0.55f);

        static WeaponSpec _pistol, _smg, _carbine, _shotgun;

        public static WeaponSpec Get(WeaponKind kind)
        {
            switch (kind)
            {
                case WeaponKind.Pistol: return _pistol ??= new WeaponSpec
                {
                    kind = kind, title = "P9-C", prefab = "WPN_Pistol", modes = new[] { FireMode.Semi },
                    rpm = 420, damage = 27, spread = 0.28f, penetration = 0.8f, length = 0.30f, magSize = 17, spareMags = 3,
                    hip = new Pose(0.05f, -0.165f, 0.40f, 0, 0, -3), ads = new Pose(0f, -0.034f, 0.47f),
                    low = new Pose(0.06f, -0.22f, 0.30f, 38, -16, 0), blocked = new Pose(0.05f, -0.10f, 0.22f, -52, 0, 0),
                    inertia = 30f, adsTime = 0.16f,
                    right = new Grip(new Vector3(0f, -0.068f, 0.022f), new Vector3(0f, -0.33f, 0.94f), Vector3.left, Wrap),
                    left = new Grip(new Vector3(-0.012f, -0.080f, 0.032f), new Vector3(0.30f, -0.42f, 0.86f), new Vector3(0.96f, 0.1f, -0.25f), Support),
                    kickPitch = 3.4f, kickYaw = 1.0f, kickRoll = 2.0f, kickBack = 0.016f, recover = 13f, camKick = 0.7f, climb = 0.5f,
                    slidePart = "Slide", slideTravel = 0.042f, magEject = new Vector3(0f, -0.96f, -0.27f), magGrab = new Vector3(0f, -0.125f, -0.002f),
                    fireSound = "fire_pistol",
                };
                case WeaponKind.Smg: return _smg ??= new WeaponSpec
                {
                    kind = kind, title = "MK-9", prefab = "WPN_SMG", modes = new[] { FireMode.Auto, FireMode.Semi },
                    rpm = 900, damage = 24, spread = 0.32f, penetration = 0.8f, length = 0.50f, magSize = 32, spareMags = 4,
                    hip = new Pose(0.10f, -0.15f, 0.29f, 1, -2, -4), ads = new Pose(0f, -0.073f, 0.36f),
                    low = new Pose(0.09f, -0.185f, 0.25f, 30, -28, -10), blocked = new Pose(0.08f, -0.10f, 0.14f, -55, 0, 0),
                    inertia = 25f, adsTime = 0.2f,
                    right = new Grip(new Vector3(0f, -0.078f, 0.115f), new Vector3(0f, -0.22f, 0.975f), Vector3.left, Wrap),
                    left = new Grip(new Vector3(0f, -0.045f, 0.205f), new Vector3(0.45f, 0.08f, 0.89f), new Vector3(0.2f, 0.98f, 0f), Cradle),
                    kickPitch = 1.25f, kickYaw = 0.8f, kickRoll = 1.0f, kickBack = 0.018f, recover = 12f, camKick = 0.45f, climb = 0.32f,
                    slidePart = "Bolt", slideTravel = 0.05f, magEject = new Vector3(0f, -1f, -0.06f), magGrab = new Vector3(0f, -0.19f, 0.112f),
                    fireSound = "fire_smg",
                };
                case WeaponKind.Carbine: return _carbine ??= new WeaponSpec
                {
                    kind = kind, title = "CR-556", prefab = "WPN_Carbine", modes = new[] { FireMode.Auto, FireMode.Semi },
                    rpm = 780, damage = 40, spread = 0.12f, penetration = 1f, length = 0.78f, magSize = 30, spareMags = 4,
                    hip = new Pose(0.15f, -0.125f, 0.23f, 2, -3, -5), ads = new Pose(0.02f, -0.062f, 0.27f),
                    low = new Pose(0.10f, -0.165f, 0.22f, 30, -34, -12), blocked = new Pose(0.10f, -0.10f, 0.12f, -56, -4, 0),
                    inertia = 19f, adsTime = 0.24f,
                    right = new Grip(new Vector3(0f, -0.085f, 0.035f), new Vector3(0f, -0.28f, 0.96f), Vector3.left, Wrap),
                    left = new Grip(new Vector3(0f, -0.034f, 0.285f), new Vector3(0.42f, 0.10f, 0.90f), new Vector3(0.2f, 0.98f, 0f), Cradle),
                    kickPitch = 1.9f, kickYaw = 0.7f, kickRoll = 1.2f, kickBack = 0.028f, recover = 11f, camKick = 0.9f, climb = 0.42f,
                    slidePart = "Bolt", slideTravel = 0.075f, magEject = new Vector3(0f, -1f, 0.08f), magGrab = new Vector3(0f, -0.115f, 0.166f),
                    fireSound = "fire_carbine",
                };
                default: return _shotgun ??= new WeaponSpec
                {
                    kind = kind, title = "M12", prefab = "WPN_Shotgun", modes = new[] { FireMode.Pump },
                    rpm = 75, damage = 15, pellets = 8, spread = 2.4f, penetration = 0.55f, length = 0.98f, magSize = 5, spareMags = 20,
                    hip = new Pose(0.15f, -0.13f, 0.33f, 2, -3, -4), ads = new Pose(0.03f, -0.036f, 0.36f),
                    low = new Pose(0.10f, -0.165f, 0.28f, 30, -32, -10), blocked = new Pose(0.10f, -0.10f, 0.20f, -58, 0, 0),
                    inertia = 16f, adsTime = 0.28f,
                    right = new Grip(new Vector3(0f, -0.058f, -0.045f), new Vector3(0f, -0.42f, 0.91f), Vector3.left, Wrap),
                    left = new Grip(new Vector3(0f, -0.054f, 0.36f), new Vector3(0.38f, 0.05f, 0.92f), new Vector3(0.2f, 0.98f, 0f), Cradle, "Forend"),
                    kickPitch = 7.5f, kickYaw = 1.6f, kickRoll = 3.0f, kickBack = 0.05f, recover = 7f, camKick = 2.2f, climb = 0.6f,
                    slidePart = "Bolt", slideTravel = 0.08f, pumpPart = "Forend", pumpTravel = 0.085f, magEject = Vector3.down,
                    magGrab = new Vector3(0f, -0.06f, 0.11f), magPart = null, roundPart = "Shell",
                    fireSound = "fire_shotgun",
                };
            }
        }
    }
}
