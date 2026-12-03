using UnityEngine;

namespace Game
{
    /// <summary>
    /// Damped springs integrated in small fixed steps, so a slow frame never makes them explode.
    /// Everything that has weight in the game (weapon, camera, torso, slung rifle) settles through one of these.
    /// </summary>
    public struct Spring
    {
        public float x, v;
        const float H = 0.004f;

        public float Step(float target, float omega, float zeta, float dt)
        {
            for (float left = Mathf.Min(dt, 0.1f); left > 0f; left -= H)
            {
                float h = Mathf.Min(H, left);
                v += (omega * omega * (target - x) - 2f * zeta * omega * v) * h;
                x += v * h;
            }
            return x;
        }
    }

    public struct Spring3
    {
        public Vector3 x, v;
        const float H = 0.004f;

        public Vector3 Step(Vector3 target, float omega, float zeta, float dt)
        {
            for (float left = Mathf.Min(dt, 0.1f); left > 0f; left -= H)
            {
                float h = Mathf.Min(H, left);
                v += (omega * omega * (target - x) - 2f * zeta * omega * v) * h;
                x += v * h;
            }
            return x;
        }

        public void Snap(Vector3 value) { x = value; v = Vector3.zero; }
    }
}
