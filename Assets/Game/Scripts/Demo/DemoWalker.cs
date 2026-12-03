using UnityEngine;
using UnityEngine.InputSystem;

namespace Game.Demo
{
    /// <summary>Minimal first-person walker for the stage demo scenes. The camera is mounted on the chest and sways with the steps.</summary>
    [RequireComponent(typeof(CharacterController))]
    public sealed class DemoWalker : MonoBehaviour
    {
        public Transform cameraMount;
        public float walkSpeed = 2.4f;
        public float runSpeed = 4.6f;
        public float sensitivity = 0.09f;
        public bool sway = true;

        CharacterController _cc;
        float _yaw, _pitch, _bobPhase, _vy;
        Vector3 _vel, _mountRest;
        Vector2 _lookVel;

        void Awake()
        {
            _cc = GetComponent<CharacterController>();
            _yaw = transform.eulerAngles.y;
            _mountRest = cameraMount.localPosition;
        }

        void OnEnable() => SetCursor(true);
        void OnDisable() => SetCursor(false);

        static void SetCursor(bool locked)
        {
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }

        void Update()
        {
            var kb = Keyboard.current;
            var mouse = Mouse.current;
            if (kb == null || mouse == null) return;

            if (kb.escapeKey.wasPressedThisFrame) SetCursor(false);
            if (mouse.leftButton.wasPressedThisFrame) SetCursor(true);

            Vector2 look = Cursor.lockState == CursorLockMode.Locked ? mouse.delta.ReadValue() * sensitivity : Vector2.zero;
            _yaw += look.x;
            _pitch = Mathf.Clamp(_pitch - look.y, -80f, 80f);

            Vector2 move = Vector2.zero;
            if (kb.wKey.isPressed) move.y += 1;
            if (kb.sKey.isPressed) move.y -= 1;
            if (kb.dKey.isPressed) move.x += 1;
            if (kb.aKey.isPressed) move.x -= 1;
            move = Vector2.ClampMagnitude(move, 1f);
            float speed = kb.leftShiftKey.isPressed ? runSpeed : walkSpeed;

            transform.rotation = Quaternion.Euler(0f, _yaw, 0f);
            Vector3 wish = transform.TransformDirection(new Vector3(move.x, 0f, move.y)) * speed;
            _vel = Vector3.Lerp(_vel, wish, 1f - Mathf.Exp(-10f * Time.deltaTime));
            _vy = _cc.isGrounded ? -1f : _vy - 9.81f * Time.deltaTime;
            _cc.Move((_vel + Vector3.up * _vy) * Time.deltaTime);

            // Chest-mounted camera: step bob, lateral roll into turns, breathing and hand-held jitter.
            float planar = new Vector3(_vel.x, 0f, _vel.z).magnitude;
            _bobPhase += planar * Time.deltaTime * 2.6f;
            _lookVel = Vector2.Lerp(_lookVel, look / Mathf.Max(Time.deltaTime, 1e-4f), 1f - Mathf.Exp(-8f * Time.deltaTime));

            Vector3 pos = _mountRest;
            Vector3 rot = new Vector3(_pitch, 0f, 0f);
            if (sway)
            {
                float k = Mathf.Clamp01(planar / runSpeed);
                float t = Time.time;
                pos.y += Mathf.Sin(_bobPhase * 2f) * 0.035f * k + Mathf.Sin(t * 1.4f) * 0.004f;
                pos.x += Mathf.Cos(_bobPhase) * 0.03f * k;
                rot.z += Mathf.Cos(_bobPhase) * 1.8f * k - Mathf.Clamp(_lookVel.x * 0.012f, -5f, 5f);
                rot.x += Mathf.Sin(_bobPhase * 2f + 0.6f) * 1.3f * k;
                rot.x += (Mathf.PerlinNoise(t * 0.9f, 0.3f) - 0.5f) * 1.4f;
                rot.y += (Mathf.PerlinNoise(0.7f, t * 0.8f) - 0.5f) * 1.4f;
                rot.z += (Mathf.PerlinNoise(t * 0.6f, 4.1f) - 0.5f) * 1.6f;
            }
            cameraMount.localPosition = pos;
            cameraMount.localRotation = Quaternion.Euler(rot);
        }
    }
}
