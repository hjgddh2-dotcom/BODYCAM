using UnityEngine;
using UnityEngine.InputSystem;

namespace Game.Demo
{
    /// <summary>Turntable camera: left drag orbits, right/middle drag pans, wheel zooms. All motion is smoothed.</summary>
    public sealed class OrbitCamera : MonoBehaviour
    {
        public Vector3 target = Vector3.up;
        public float distance = 1.5f;
        public float yaw = 35f;
        public float pitch = 12f;
        public float minDistance = 0.08f;
        public float maxDistance = 8f;
        public bool autoRotate;
        public float autoRotateSpeed = 14f;

        Vector3 _target;
        float _distance, _yaw, _pitch;

        /// <summary>True while the pointer is being dragged, so a release is not treated as a click.</summary>
        public bool Dragged { get; private set; }
        Vector2 _downPos;

        void Start() => Snap();

        public void Snap()
        {
            _target = target; _distance = distance; _yaw = yaw; _pitch = pitch;
            Apply();
        }

        public void Focus(Bounds b, float fill = 1.25f)
        {
            target = b.center;
            float fov = GetComponent<Camera>().fieldOfView * Mathf.Deg2Rad;
            distance = Mathf.Clamp(b.extents.magnitude * fill / Mathf.Tan(fov * 0.5f), minDistance, maxDistance);
        }

        void Update()
        {
            var mouse = Mouse.current;
            if (mouse != null)
            {
                Vector2 delta = mouse.delta.ReadValue();
                if (mouse.leftButton.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame)
                {
                    _downPos = mouse.position.ReadValue();
                    Dragged = false;
                }
                bool any = mouse.leftButton.isPressed || mouse.rightButton.isPressed || mouse.middleButton.isPressed;
                if (any && (mouse.position.ReadValue() - _downPos).sqrMagnitude > 36f) Dragged = true;

                if (mouse.leftButton.isPressed && Dragged)
                {
                    yaw += delta.x * 0.22f;
                    pitch = Mathf.Clamp(pitch - delta.y * 0.22f, -85f, 85f);
                }
                else if (mouse.rightButton.isPressed || mouse.middleButton.isPressed)
                {
                    float k = distance * 0.0011f;
                    target -= (transform.right * delta.x + transform.up * delta.y) * k;
                }
                float scroll = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(scroll) > 0.01f)
                    distance = Mathf.Clamp(distance * Mathf.Exp(-Mathf.Sign(scroll) * 0.12f), minDistance, maxDistance);
            }
            if (autoRotate && (mouse == null || !mouse.leftButton.isPressed)) yaw += autoRotateSpeed * Time.deltaTime;

            float t = 1f - Mathf.Exp(-9f * Time.deltaTime);
            _target = Vector3.Lerp(_target, target, t);
            _distance = Mathf.Lerp(_distance, distance, t);
            _yaw = Mathf.Lerp(_yaw, yaw, t);
            _pitch = Mathf.Lerp(_pitch, pitch, t);
            Apply();
        }

        void Apply()
        {
            var rot = Quaternion.Euler(_pitch, _yaw, 0f);
            transform.SetPositionAndRotation(_target - rot * Vector3.forward * _distance, rot);
        }
    }
}
