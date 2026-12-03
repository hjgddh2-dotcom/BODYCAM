using System.Collections.Generic;
using UnityEngine;

namespace Game.Weapons
{
    /// <summary>Which frame a support-hand key is expressed in.</summary>
    public enum HandSpace { Grip, Weapon, Chest, Belt }

    public enum HandlingAction { MagOut, MagDrop, MagStow, MagFresh, MagIn, BoltHome, ShellShow, ShellIn, PumpBack, PumpForward, Report, Sound }

    public struct HandKey
    {
        public float t;
        public HandSpace space;
        public Vector3 pos, dir, palm;
        public float curl;
    }

    public struct GunKey { public float t; public Pose pose; }

    public struct ActionKey { public float t; public HandlingAction action; public string arg; }

    /// <summary>
    /// A weapon manipulation written as keyframes: where the support hand goes, how the weapon is turned towards
    /// the shooter, and what happens to the parts along the way. The operator's IK plays it, so the same data
    /// drives the first-person view and every other character on the map.
    /// </summary>
    public sealed class HandlingSequence
    {
        public string name;
        public float duration;
        public bool blocksFire = true;
        public readonly List<HandKey> hand = new List<HandKey>();
        public readonly List<GunKey> gun = new List<GunKey>();
        public readonly List<ActionKey> actions = new List<ActionKey>();
        public readonly List<Vector2> slide = new List<Vector2>(), pump = new List<Vector2>();

        public HandlingSequence(string name, float duration) { this.name = name; this.duration = duration; }

        public HandlingSequence Hand(float t, HandSpace space, Vector3 pos, Vector3 dir, Vector3 palm, float curl = 0.7f)
        {
            hand.Add(new HandKey { t = t, space = space, pos = pos, dir = dir.normalized, palm = palm.normalized, curl = curl });
            return this;
        }

        public HandlingSequence Grip(float t) { hand.Add(new HandKey { t = t, space = HandSpace.Grip }); return this; }

        public HandlingSequence Gun(float t, float x, float y, float z, float pitch, float yaw, float roll)
        {
            gun.Add(new GunKey { t = t, pose = new Pose(x, y, z, pitch, yaw, roll) });
            return this;
        }

        public HandlingSequence Do(float t, HandlingAction a, string arg = null)
        {
            actions.Add(new ActionKey { t = t, action = a, arg = arg });
            return this;
        }

        /// <summary>Curl of the firing hand's index finger over time (magazine release, trigger discipline during handling).</summary>
        public readonly List<Vector2> index = new List<Vector2>();
        public HandlingSequence Index(float t, float v) { index.Add(new Vector2(t, v)); return this; }

        /// <summary>The key before, the two keys around time t, the key after, and the eased blend between the middle two.</summary>
        public bool HandSpan(float t, out HandKey p, out HandKey a, out HandKey b, out HandKey n, out float k)
        {
            p = a = b = n = default; k = 0f;
            int count = hand.Count;
            if (count == 0) return false;
            int i = 1;
            while (i < count && t > hand[i].t) i++;
            if (t <= hand[0].t) i = 0;
            int ia = Mathf.Clamp(i - 1, 0, count - 1), ib = Mathf.Clamp(i, 0, count - 1);
            if (i == 0) ia = ib = 0;
            a = hand[ia]; b = hand[ib];
            p = hand[Mathf.Max(0, ia - 1)]; n = hand[Mathf.Min(count - 1, ib + 1)];
            // half eased, half even: the hand slows into a contact without stopping dead at every waypoint
            float u = ia == ib ? 0f : Mathf.InverseLerp(a.t, b.t, t);
            k = Mathf.Lerp(u, Ease(u), 0.55f);
            return true;
        }

        public HandlingSequence Slide(float t, float v) { slide.Add(new Vector2(t, v)); return this; }
        public HandlingSequence Pump(float t, float v) { pump.Add(new Vector2(t, v)); return this; }

        static float Ease(float k) => k * k * (3f - 2f * k);

        public Pose GunAt(float t)
        {
            if (gun.Count == 0) return default;
            if (t <= gun[0].t) return gun[0].pose;
            for (int i = 1; i < gun.Count; i++)
                if (t <= gun[i].t) return Pose.Lerp(gun[i - 1].pose, gun[i].pose, Ease(Mathf.InverseLerp(gun[i - 1].t, gun[i].t, t)));
            return gun[gun.Count - 1].pose;
        }

        public static float Curve(List<Vector2> c, float t)
        {
            if (c.Count == 0) return 0f;
            if (t <= c[0].x) return c[0].y;
            for (int i = 1; i < c.Count; i++)
                if (t <= c[i].x) return Mathf.Lerp(c[i - 1].y, c[i].y, Ease(Mathf.InverseLerp(c[i - 1].x, c[i].x, t)));
            return c[c.Count - 1].y;
        }

        /// <summary>The two hand keys around time t and the blend between them.</summary>
        public bool HandAt(float t, out HandKey a, out HandKey b, out float k)
        {
            a = b = default; k = 0f;
            if (hand.Count == 0) return false;
            if (t <= hand[0].t) { a = b = hand[0]; return true; }
            for (int i = 1; i < hand.Count; i++)
            {
                if (t > hand[i].t) continue;
                a = hand[i - 1]; b = hand[i];
                k = Ease(Mathf.InverseLerp(a.t, b.t, t));
                return true;
            }
            a = b = hand[hand.Count - 1];
            return true;
        }
    }

    /// <summary>The manipulations of each weapon. Each one is written for that weapon's own layout.</summary>
    public static class Handling
    {
        // Hand orientations reused across weapons.
        static readonly Vector3 HoldDir = new Vector3(0.15f, 0.8f, 0.58f), HoldPalm = new Vector3(0.95f, -0.1f, -0.25f);   // around a magazine from the left
        static readonly Vector3 PouchDir = new Vector3(0.25f, -0.9f, 0.3f), PouchPalm = new Vector3(0f, -0.2f, -0.98f);
        static readonly Vector3 BeltDir = new Vector3(0.1f, -0.95f, 0.2f), BeltPalm = new Vector3(0.9f, 0f, -0.4f);
        static readonly Vector3 SlapDir = new Vector3(0.2f, 0.6f, 0.77f), SlapPalm = Vector3.right;

        public static HandlingSequence Reload(WeaponSpec w, bool empty)
        {
            switch (w.kind)
            {
                case WeaponKind.Carbine: return CarbineReload(w, empty);
                case WeaponKind.Smg: return SmgReload(w, empty);
                case WeaponKind.Pistol: return PistolReload(w, empty);
                default: return null;
            }
        }

        static HandlingSequence CarbineReload(WeaponSpec w, bool empty)
        {
            float T = empty ? 3.15f : 2.75f;
            Vector3 g = w.magGrab, down = new Vector3(-0.01f, -0.14f, -0.01f);
            var s = new HandlingSequence(empty ? "RELOAD (EMPTY)" : "RELOAD", T)
                .Gun(0f, 0, 0, 0, 0, 0, 0).Gun(0.32f, -0.09f, 0.065f, 0.0f, -28, -10, -38).Gun(T - 0.45f, -0.09f, 0.065f, 0.0f, -28, -10, -38).Gun(T, 0, 0, 0, 0, 0, 0)
                .Grip(0f)
                .Hand(0.42f, HandSpace.Weapon, g, HoldDir, HoldPalm, 0.85f).Index(0.30f, 0.1f).Index(0.44f, 0.5f).Index(0.56f, 0.5f).Index(0.72f, 0.1f).Do(0.50f, HandlingAction.MagOut)
                .Hand(0.78f, HandSpace.Weapon, g + down, HoldDir, HoldPalm, 0.85f);
            if (empty) s.Do(0.80f, HandlingAction.MagDrop);
            s.Hand(1.22f, HandSpace.Chest, new Vector3(-0.07f, 0f, 0.02f), PouchDir, PouchPalm, 0.75f);
            if (!empty) s.Do(1.22f, HandlingAction.MagStow);
            s.Do(1.42f, HandlingAction.MagFresh)
                .Hand(1.50f, HandSpace.Chest, new Vector3(-0.07f, 0.01f, 0.03f), PouchDir, PouchPalm, 0.85f)
                .Hand(1.95f, HandSpace.Weapon, g + down, HoldDir, HoldPalm, 0.85f)
                .Hand(2.18f, HandSpace.Weapon, g, HoldDir, HoldPalm, 0.85f).Do(2.20f, HandlingAction.MagIn)
                .Hand(2.32f, HandSpace.Weapon, g + new Vector3(0f, -0.012f, 0f), HoldDir, HoldPalm, 0.85f);
            if (empty)
                s.Hand(2.62f, HandSpace.Weapon, new Vector3(-0.036f, -0.014f, 0.124f), SlapDir, SlapPalm, 0.3f).Do(2.70f, HandlingAction.BoltHome);
            return s.Grip(T);
        }

        static HandlingSequence SmgReload(WeaponSpec w, bool empty)
        {
            float T = empty ? 2.95f : 2.5f;
            Vector3 g = w.magGrab, down = new Vector3(0f, -0.16f, -0.01f);
            var s = new HandlingSequence(empty ? "RELOAD (EMPTY)" : "RELOAD", T)
                .Gun(0f, 0, 0, 0, 0, 0, 0).Gun(0.3f, -0.07f, 0.07f, 0.0f, -24, -10, -38).Gun(T - 0.42f, -0.07f, 0.07f, 0.0f, -24, -10, -38).Gun(T, 0, 0, 0, 0, 0, 0)
                .Grip(0f)
                .Hand(0.40f, HandSpace.Weapon, g, HoldDir, HoldPalm, 0.85f).Index(0.28f, 0.1f).Index(0.42f, 0.5f).Index(0.52f, 0.5f).Index(0.68f, 0.1f).Do(0.46f, HandlingAction.MagOut)
                .Hand(0.72f, HandSpace.Weapon, g + down, HoldDir, HoldPalm, 0.85f);
            if (empty) s.Do(0.74f, HandlingAction.MagDrop);
            s.Hand(1.15f, HandSpace.Chest, new Vector3(0.0f, 0f, 0.02f), PouchDir, PouchPalm, 0.75f);
            if (!empty) s.Do(1.15f, HandlingAction.MagStow);
            s.Do(1.34f, HandlingAction.MagFresh)
                .Hand(1.42f, HandSpace.Chest, new Vector3(0.0f, 0.01f, 0.03f), PouchDir, PouchPalm, 0.85f)
                .Hand(1.85f, HandSpace.Weapon, g + down, HoldDir, HoldPalm, 0.85f)
                .Hand(2.05f, HandSpace.Weapon, g, HoldDir, HoldPalm, 0.85f).Do(2.07f, HandlingAction.MagIn);
            if (empty)
                s.Hand(2.42f, HandSpace.Weapon, new Vector3(-0.045f, 0.008f, 0.128f), new Vector3(0.3f, 0.2f, 0.93f), Vector3.right, 0.6f)
                 .Slide(2.42f, 1f).Slide(2.52f, 1f).Do(2.56f, HandlingAction.BoltHome);
            return s.Grip(T);
        }

        static HandlingSequence PistolReload(WeaponSpec w, bool empty)
        {
            float T = empty ? 2.45f : 2.05f;
            Vector3 g = w.magGrab, down = new Vector3(0f, -0.07f, -0.02f);
            var s = new HandlingSequence(empty ? "RELOAD (EMPTY)" : "RELOAD", T)
                .Gun(0f, 0, 0, 0, 0, 0, 0).Gun(0.28f, -0.05f, 0.075f, -0.12f, -32, -12, -42).Gun(T - 0.4f, -0.05f, 0.075f, -0.12f, -32, -12, -42).Gun(T, 0, 0, 0, 0, 0, 0)
                .Grip(0f)
                .Hand(0.30f, HandSpace.Weapon, g + down, HoldDir, HoldPalm, 0.8f).Do(0.26f, HandlingAction.MagOut);
            if (empty) s.Do(0.34f, HandlingAction.MagDrop);
            s.Hand(0.80f, HandSpace.Belt, new Vector3(0f, 0f, 0.02f), BeltDir, BeltPalm, 0.75f);
            if (!empty) s.Do(0.80f, HandlingAction.MagStow);
            s.Do(0.98f, HandlingAction.MagFresh)
                .Hand(1.05f, HandSpace.Belt, new Vector3(0f, 0.01f, 0.03f), BeltDir, BeltPalm, 0.85f)
                .Hand(1.48f, HandSpace.Weapon, g + down, HoldDir, HoldPalm, 0.8f)
                .Hand(1.66f, HandSpace.Weapon, g, HoldDir, HoldPalm, 0.8f).Do(1.67f, HandlingAction.MagIn);
            if (empty)
                s.Hand(1.98f, HandSpace.Weapon, new Vector3(-0.004f, 0.022f, 0.03f), new Vector3(0.75f, -0.1f, 0.6f), Vector3.down, 0.8f)
                 .Hand(2.10f, HandSpace.Weapon, new Vector3(-0.004f, 0.022f, 0.0f), new Vector3(0.75f, -0.1f, 0.6f), Vector3.down, 0.8f)
                 .Do(2.12f, HandlingAction.BoltHome);
            return s.Grip(T);
        }

        /// <summary>Pull the magazine half out, look at it, push it back. Reports a rough fill level, never a number.</summary>
        public static HandlingSequence Check(WeaponSpec w)
        {
            if (w.kind == WeaponKind.Shotgun)
                return new HandlingSequence("CHECK", 1.1f).Gun(0f, 0, 0, 0, 0, 0, 0).Gun(0.3f, 0f, 0.03f, -0.04f, -16, -6, -70)
                    .Gun(0.8f, 0f, 0.03f, -0.04f, -16, -6, -70).Gun(1.1f, 0, 0, 0, 0, 0, 0).Do(0.5f, HandlingAction.Report);
            Vector3 g = w.magGrab, down = new Vector3(-0.02f, -0.10f, -0.02f);
            return new HandlingSequence("CHECK", 1.9f)
                .Gun(0f, 0, 0, 0, 0, 0, 0).Gun(0.3f, -0.08f, 0.075f, -0.03f, -26, -10, -48).Gun(1.5f, -0.08f, 0.075f, -0.03f, -26, -10, -48).Gun(1.9f, 0, 0, 0, 0, 0, 0)
                .Grip(0f).Hand(0.38f, HandSpace.Weapon, g, HoldDir, HoldPalm, 0.85f).Do(0.45f, HandlingAction.MagOut)
                .Hand(0.70f, HandSpace.Weapon, g + down, HoldDir, HoldPalm, 0.85f).Do(0.95f, HandlingAction.Report)
                .Hand(1.25f, HandSpace.Weapon, g + down, HoldDir, HoldPalm, 0.85f)
                .Hand(1.50f, HandSpace.Weapon, g, HoldDir, HoldPalm, 0.85f).Do(1.52f, HandlingAction.MagIn)
                .Grip(1.9f);
        }

        /// <summary>Turn the weapon over to look at both sides.</summary>
        public static HandlingSequence Inspect(WeaponSpec w)
        {
            return new HandlingSequence("INSPECT", 3.0f)
                .Gun(0f, 0, 0, 0, 0, 0, 0).Gun(0.5f, 0f, 0.05f, -0.02f, -10, 52, -25).Gun(1.3f, 0f, 0.05f, -0.02f, -10, 52, -25)
                .Gun(1.9f, 0f, 0.05f, -0.02f, -8, -48, 30).Gun(2.5f, 0f, 0.05f, -0.02f, -8, -48, 30).Gun(3.0f, 0, 0, 0, 0, 0, 0);
        }

        // ---------------------------------------------------------------- pump shotgun: shells go in one at a time
        static readonly Vector3 Saddle = new Vector3(-0.047f, -0.012f, 0.137f);
        const float SgPitch = -22f, SgYaw = -6f, SgRoll = -72f;

        public static HandlingSequence ShotgunStart() =>
            new HandlingSequence("LOAD", 0.38f).Gun(0f, 0, 0, 0, 0, 0, 0).Gun(0.38f, 0f, 0.03f, -0.06f, SgPitch, SgYaw, SgRoll)
                .Grip(0f).Hand(0.38f, HandSpace.Weapon, Saddle, new Vector3(0.2f, 0.3f, 0.93f), Vector3.right, 0.6f);

        public static HandlingSequence ShotgunShell() =>
            new HandlingSequence("LOAD", 0.62f).Gun(0f, 0f, 0.03f, -0.06f, SgPitch, SgYaw, SgRoll).Gun(0.62f, 0f, 0.03f, -0.06f, SgPitch, SgYaw, SgRoll)
                .Hand(0f, HandSpace.Weapon, Saddle, new Vector3(0.2f, 0.3f, 0.93f), Vector3.right, 0.6f).Do(0.10f, HandlingAction.ShellShow)
                .Hand(0.34f, HandSpace.Weapon, new Vector3(0f, -0.064f, 0.10f), new Vector3(0.1f, 0.35f, 0.93f), new Vector3(0.3f, 0.95f, 0f), 0.75f)
                .Hand(0.50f, HandSpace.Weapon, new Vector3(0f, -0.056f, 0.155f), new Vector3(0.1f, 0.35f, 0.93f), new Vector3(0.3f, 0.95f, 0f), 0.75f)
                .Do(0.50f, HandlingAction.ShellIn)
                .Hand(0.62f, HandSpace.Weapon, Saddle, new Vector3(0.2f, 0.3f, 0.93f), Vector3.right, 0.6f);

        public static HandlingSequence ShotgunEnd() =>
            new HandlingSequence("LOAD", 0.4f).Gun(0f, 0f, 0.03f, -0.06f, SgPitch, SgYaw, SgRoll).Gun(0.4f, 0, 0, 0, 0, 0, 0)
                .Hand(0f, HandSpace.Weapon, Saddle, new Vector3(0.2f, 0.3f, 0.93f), Vector3.right, 0.6f).Grip(0.4f);

        /// <summary>Work the action: the support hand rides the forend back and forward.</summary>
        public static HandlingSequence PumpAction() =>
            new HandlingSequence("PUMP", 0.46f) { blocksFire = true }
                .Gun(0f, 0, 0, 0, 0, 0, 0).Gun(0.17f, 0f, -0.006f, -0.018f, 4, 0, 2).Gun(0.46f, 0, 0, 0, 0, 0, 0)
                .Pump(0f, 0f).Pump(0.17f, 1f).Pump(0.21f, 1f).Pump(0.38f, 0f)
                .Do(0.15f, HandlingAction.PumpBack).Do(0.36f, HandlingAction.PumpForward);
    }
}
