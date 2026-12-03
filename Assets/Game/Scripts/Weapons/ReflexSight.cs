using UnityEngine;

namespace Game.Weapons
{
    /// <summary>
    /// A collimated red dot. The dot is not painted on the glass: it sits where the line from the camera along
    /// the bore crosses the lens, so it shows where the barrel points whatever the angle the sight is seen from,
    /// and it disappears when the eye is off the tube, exactly like the real thing.
    /// </summary>
    [DefaultExecutionOrder(150)]
    public sealed class ReflexSight : MonoBehaviour
    {
        public Transform weapon;        // bore axis: weapon forward
        public Renderer dot;
        public Vector3 lensCentre;      // in weapon space
        public Vector2 aperture = new Vector2(0.011f, 0.011f);
        public float angularSize = 0.0032f;     // dot diameter per metre of eye distance

        Camera _cam;

        void LateUpdate()
        {
            if (dot == null || weapon == null) return;
            if (_cam == null || !_cam.isActiveAndEnabled) _cam = Camera.main;
            if (_cam == null) { dot.enabled = false; return; }

            Vector3 n = weapon.forward;
            Vector3 eye = _cam.transform.position;
            Vector3 centre = weapon.TransformPoint(lensCentre);
            float t = Vector3.Dot(centre - eye, n);
            if (t < 0.03f || t > 1.2f) { dot.enabled = false; return; }
            Vector3 p = eye + n * t;
            Vector3 local = weapon.InverseTransformPoint(p) - lensCentre;
            float ex = local.x / aperture.x, ey = local.y / aperture.y;
            if (ex * ex + ey * ey > 1f) { dot.enabled = false; return; }
            dot.enabled = true;
            dot.transform.SetPositionAndRotation(p - n * 0.0006f, Quaternion.LookRotation(n, weapon.up));
            float s = Mathf.Max(0.0006f, t * angularSize);
            Vector3 ls = weapon.lossyScale;
            dot.transform.localScale = new Vector3(s / ls.x, s / ls.y, s / ls.z);
        }
    }
}
