using System;
using UnityEngine;

namespace Game.Characters
{
    /// <summary>
    /// Gait. A foot that is on the ground stays exactly where it landed until it is lifted again, so nothing
    /// slides; a foot in the air travels to where the body will need it. Cadence, stride, time on the ground,
    /// pelvis bob, sway and rotation all follow from the actual speed over the ground, in any direction.
    /// Standing still, a foot only moves when the body has turned or drifted too far from it.
    /// </summary>
    public sealed class Locomotion
    {
        public sealed class Foot
        {
            public float sign;                  // +1 right, -1 left
            public Vector3 pos, from, to;       // sole contact point, world
            public float yaw, fromYaw, toYaw;   // world heading of the foot
            public float pitch;                 // degrees, positive = toes down
            public bool swing, timed;
            public float s;                     // progress of the current swing
        }

        public readonly Foot R = new Foot { sign = 1f }, L = new Foot { sign = -1f };
        public float phase;                     // one full stride (two steps) per unit
        public float amp;                       // 0 standing, 1 moving
        public float bob, lateral, pelvisYaw, pelvisRoll;
        public float speed, runK;
        /// <summary>Raised when a foot comes down: the foot and the speed at that moment.</summary>
        public Action<Foot, float> Footfall;

        const float Width = 0.115f;
        float _duty = 0.62f;
        bool _moving;

        public void Reset(Vector3 root, float yaw)
        {
            var rot = Quaternion.Euler(0f, yaw, 0f);
            foreach (var f in new[] { R, L })
            {
                f.pos = f.from = f.to = Ground(Home(f, root, rot, 0f), root.y);
                f.yaw = f.fromYaw = f.toYaw = yaw + f.sign * 7f;
                f.swing = f.timed = false;
                f.pitch = 0f;
            }
            phase = 0f; amp = 0f; _moving = false;
        }

        // A right-handed shooter stands with the left foot leading.
        static Vector3 Home(Foot f, Vector3 root, Quaternion rot, float crouch) =>
            root + rot * new Vector3(f.sign * (Width + 0.06f * crouch), 0f, f.sign > 0f ? -0.10f - 0.08f * crouch : 0.08f + 0.06f * crouch);

        static Vector3 Ground(Vector3 p, float fallback)
        {
            if (Physics.Raycast(p + Vector3.up * 0.6f, Vector3.down, out var hit, 1.5f, Layers.World, QueryTriggerInteraction.Ignore)) p.y = hit.point.y;
            else p.y = fallback;
            return p;
        }

        bool _air;

        public void Tick(float dt, Vector3 root, float yaw, Vector3 velocity, float crouch, float limp, bool airborne = false)
        {
            velocity.y = 0f;
            speed = velocity.magnitude;
            var rot = Quaternion.Euler(0f, yaw, 0f);
            if (airborne)
            {
                // off the ground the legs are carried: knees up a little, toes down, ready to take the landing
                foreach (var f in new[] { R, L })
                {
                    Vector3 tuck = root + rot * new Vector3(f.sign * Width, 0.10f + (f.sign > 0f ? 0.07f : 0f), f.sign > 0f ? -0.14f : 0.12f) + velocity * 0.03f;
                    f.pos = Vector3.Lerp(f.pos, tuck, 1f - Mathf.Exp(-16f * dt));
                    f.yaw = Mathf.LerpAngle(f.yaw, yaw + f.sign * 5f, 1f - Mathf.Exp(-10f * dt));
                    f.pitch = Mathf.Lerp(f.pitch, 24f, 1f - Mathf.Exp(-10f * dt));
                    f.swing = f.timed = false;
                }
                amp = Mathf.MoveTowards(amp, 0f, dt * 6f);
                bob = Mathf.Lerp(bob, 0f, 0.3f); lateral = pelvisYaw = pelvisRoll = 0f;
                _air = true; _moving = false;
                return;
            }
            if (_air)
            {
                _air = false;
                foreach (var f in new[] { R, L })
                {
                    f.to = Ground(new Vector3(f.pos.x, root.y, f.pos.z), root.y);
                    f.toYaw = f.yaw;
                    Land(f, Mathf.Max(speed, 3.5f));
                }
            }
            float walkK = Mathf.InverseLerp(0.5f, 2.6f, speed);
            runK = Mathf.InverseLerp(2.9f, 4.9f, speed);
            float stepLen = Mathf.Lerp(Mathf.Lerp(0.40f, 0.74f, walkK), 1.32f, runK) * Mathf.Lerp(1f, 0.78f, crouch) * Mathf.Lerp(1f, 0.8f, limp);
            bool moving = speed > 0.35f;

            if (moving)
            {
                float strideTime = 2f * stepLen / speed;
                _duty = Mathf.Lerp(Mathf.Lerp(0.66f, 0.60f, walkK), 0.40f, runK);
                if (!_moving)
                {
                    // Setting off: the foot that is further behind goes first.
                    Vector3 dir = velocity / speed;
                    bool rightBehind = Vector3.Dot(R.pos - root, dir) < Vector3.Dot(L.pos - root, dir);
                    phase = rightBehind ? _duty : Mathf.Repeat(_duty + 0.5f, 1f);
                    R.timed = L.timed = false;
                    R.swing = L.swing = false;
                }
                phase = Mathf.Repeat(phase + dt / strideTime, 1f);
                Stride(R, phase, strideTime, root, rot, yaw, velocity, crouch, walkK);
                Stride(L, Mathf.Repeat(phase + 0.5f, 1f), strideTime, root, rot, yaw, velocity, crouch, walkK);
            }
            else
            {
                Settle(R, L, dt, root, rot, yaw, crouch);
                Settle(L, R, dt, root, rot, yaw, crouch);
            }
            _moving = moving;
            amp = Mathf.MoveTowards(amp, moving ? 1f : 0f, dt * 4f);

            // Pelvis: highest over the standing leg when walking, lowest under it when running;
            // shifted towards the standing leg; turned with the leg that swings forward; dropped on the swinging side.
            float c = (phase - _duty * 0.5f) * Mathf.PI * 2f;
            float walkBob = 0.022f * (-0.5f + 0.5f * Mathf.Cos(2f * c));
            float runBob = 0.045f * (-0.5f - 0.5f * Mathf.Cos(2f * c));
            bob = Mathf.Lerp(walkBob, runBob, runK) * amp * (1f + limp * 0.8f * Mathf.Max(0f, Mathf.Cos(c)));
            lateral = Mathf.Lerp(0.022f, 0.008f, runK) * Mathf.Cos(c) * amp;
            pelvisYaw = -Mathf.Lerp(4f, 8f, runK) * Mathf.Cos(phase * Mathf.PI * 2f) * amp * Mathf.Lerp(0.5f, 1f, walkK);
            pelvisRoll = Mathf.Lerp(2f, 3.2f, runK) * Mathf.Cos(c) * amp;
        }

        void Stride(Foot f, float psi, float strideTime, Vector3 root, Quaternion rot, float yaw, Vector3 velocity, float crouch, float walkK)
        {
            float toeOff = Mathf.Lerp(34f, 58f, runK), heel = Mathf.Lerp(-15f, -5f, runK);
            if (psi >= _duty)
            {
                if (!f.swing) { f.swing = true; f.from = f.pos; f.fromYaw = f.yaw; }
                float s = (psi - _duty) / (1f - _duty);
                f.s = s;
                // Land where the hip will be at the middle of the next stance.
                float airLeft = (1f - s) * (1f - _duty) * strideTime;
                Vector3 target = root + velocity * (airLeft + _duty * strideTime * 0.5f) + rot * new Vector3(f.sign * (Width + 0.05f * crouch), 0f, 0f);
                f.to = Ground(target, root.y);
                f.toYaw = yaw + f.sign * 7f;
                float e = s * s * (3f - 2f * s);
                Vector3 p = Vector3.Lerp(f.from, f.to, e);
                float height = Mathf.Lerp(Mathf.Lerp(0.035f, 0.07f, walkK), 0.19f, runK);
                p.y += height * Mathf.Sin(Mathf.PI * Mathf.Pow(s, 0.8f));
                f.pos = p;
                f.yaw = Mathf.LerpAngle(f.fromYaw, f.toYaw, e);
                f.pitch = toeOff * Mathf.Clamp01(1f - s * 2.4f) + heel * Mathf.Clamp01((s - 0.62f) / 0.38f);
            }
            else
            {
                if (f.swing) Land(f, speed);
                float st = psi / _duty;
                float rise = Mathf.Clamp01((st - 0.7f) / 0.3f);
                f.pitch = heel * Mathf.Clamp01(1f - st * 7f) + toeOff * 0.7f * rise * rise;
            }
        }

        void Settle(Foot f, Foot other, float dt, Vector3 root, Quaternion rot, float yaw, float crouch)
        {
            Vector3 home = Ground(Home(f, root, rot, crouch), root.y);
            float homeYaw = yaw + f.sign * 7f;
            if (f.swing && !f.timed)
            {
                // caught in the air by a stop: finish the step onto the stance position
                f.timed = true; f.from = f.pos; f.fromYaw = f.yaw; f.s = 0f;
            }
            if (f.timed)
            {
                f.to = home; f.toYaw = homeYaw;
                f.s = Mathf.Min(1f, f.s + dt / 0.28f);
                float e = f.s * f.s * (3f - 2f * f.s);
                Vector3 p = Vector3.Lerp(f.from, f.to, e);
                p.y += 0.045f * Mathf.Sin(Mathf.PI * f.s);
                f.pos = p;
                f.yaw = Mathf.LerpAngle(f.fromYaw, f.toYaw, e);
                f.pitch = 14f * Mathf.Sin(Mathf.PI * f.s) * (1f - f.s);
                f.swing = true;
                if (f.s >= 1f) { f.timed = false; Land(f, 0.6f); }
                return;
            }
            f.pitch = Mathf.MoveTowards(f.pitch, 0f, dt * 120f);
            if (other.timed) return;
            Vector3 d = f.pos - home;
            d.y = 0f;
            if (d.magnitude > 0.17f || Mathf.Abs(Mathf.DeltaAngle(f.yaw, homeYaw)) > 32f)
            {
                f.timed = true; f.swing = true; f.from = f.pos; f.fromYaw = f.yaw; f.s = 0f;
            }
        }

        void Land(Foot f, float atSpeed)
        {
            f.swing = false;
            f.pos = f.to;
            f.yaw = f.toYaw;
            Footfall?.Invoke(f, atSpeed);
        }
    }
}
