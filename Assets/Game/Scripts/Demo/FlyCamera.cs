using UnityEngine;
using UnityEngine.InputSystem;

namespace Game.Demo
{
    /// <summary>Free-fly camera for touring a level: WASD + mouse, Q/E down/up, Shift fast, Ctrl slow, wheel changes speed.</summary>
    public sealed class FlyCamera : MonoBehaviour
    {
        public float speed = 6f;
        public float sensitivity = 0.09f;
        public float smoothing = 10f;

        float _yaw, _pitch;
        Vector3 _vel;

        void OnEnable()
        {
            var e = transform.eulerAngles;
            _yaw = e.y;
            _pitch = e.x > 180f ? e.x - 360f : e.x;
            _vel = Vector3.zero;
        }

        public void Teleport(Vector3 position, float yaw, float pitch)
        {
            transform.position = position;
            _yaw = yaw;
            _pitch = pitch;
            _vel = Vector3.zero;
            transform.rotation = Quaternion.Euler(_pitch, _yaw, 0f);
        }

        void Update()
        {
            var kb = Keyboard.current;
            var mouse = Mouse.current;
            if (kb == null || mouse == null) return;

            if (Cursor.lockState == CursorLockMode.Locked)
            {
                Vector2 look = mouse.delta.ReadValue() * sensitivity;
                _yaw += look.x;
                _pitch = Mathf.Clamp(_pitch - look.y, -89f, 89f);
            }
            float scroll = mouse.scroll.ReadValue().y;
            if (Mathf.Abs(scroll) > 0.01f) speed = Mathf.Clamp(speed * (scroll > 0 ? 1.2f : 0.83f), 0.5f, 40f);

            Vector3 wish = Vector3.zero;
            if (kb.wKey.isPressed) wish.z += 1;
            if (kb.sKey.isPressed) wish.z -= 1;
            if (kb.dKey.isPressed) wish.x += 1;
            if (kb.aKey.isPressed) wish.x -= 1;
            if (kb.eKey.isPressed) wish.y += 1;
            if (kb.qKey.isPressed) wish.y -= 1;
            float k = kb.leftShiftKey.isPressed ? 3f : kb.leftCtrlKey.isPressed ? 0.3f : 1f;

            transform.rotation = Quaternion.Euler(_pitch, _yaw, 0f);
            Vector3 target = (transform.right * wish.x + transform.forward * wish.z + Vector3.up * wish.y).normalized * speed * k;
            _vel = Vector3.Lerp(_vel, target, 1f - Mathf.Exp(-smoothing * Time.unscaledDeltaTime));
            transform.position += _vel * Time.unscaledDeltaTime;
        }
    }
}
