using Game.Characters;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Game.Player
{
    /// <summary>Keyboard and mouse for the operator the player wears. It only fills in the operator's input.</summary>
    [DefaultExecutionOrder(-50)]
    public sealed class PlayerController : MonoBehaviour
    {
        public Operator op;
        public float sensitivity = 0.075f;      // degrees per mouse count
        /// <summary>The player's own multiplier, set in the menu and remembered.</summary>
        public static float SensitivityScale = 1f;
        public bool inputEnabled = true;

        /// <summary>Scripted input for demos and automated tests; used instead of the devices while set.</summary>
        public bool scripted;
        public OperatorInput script;

        bool _crouch;
        float _reloadHeld = -1f;

        void Update()
        {
            if (op == null || !op.Alive) return;
            if (scripted)
            {
                op.input = script;
                script.firePressed = script.reload = script.check = script.inspect = script.mode = script.jump = false;
                script.select = 0;
                script.look = Vector2.zero;
                return;
            }

            var kb = Keyboard.current;
            var mouse = Mouse.current;
            var i = new OperatorInput();
            bool touch = Game.Mobile.TouchControls.Active;      // phones have no pointer lock
            if (kb == null || mouse == null || !inputEnabled || (!touch && Cursor.lockState != CursorLockMode.Locked))
            {
                op.input = i;
                return;
            }

            i.move = new Vector2((kb.dKey.isPressed ? 1f : 0f) - (kb.aKey.isPressed ? 1f : 0f), (kb.wKey.isPressed ? 1f : 0f) - (kb.sKey.isPressed ? 1f : 0f));
            if (touch && Game.Mobile.TouchControls.Move.sqrMagnitude > 0.0025f) i.move = Game.Mobile.TouchControls.Move;
            Vector2 d = mouse.delta.ReadValue();
            if (touch) d *= Game.Mobile.TouchControls.LookScale;
            float slow = Mathf.Lerp(1f, 0.6f, op.AdsAmount);
            i.look = new Vector2(d.x, d.y) * (sensitivity * SensitivityScale * slow);
            i.sprint = kb.leftShiftKey.isPressed || (touch && Game.Mobile.TouchControls.Sprint);
            if (kb.cKey.wasPressedThisFrame) _crouch = !_crouch;
            if (i.sprint && i.move.y > 0.5f) _crouch = false;
            i.crouch = _crouch || kb.leftCtrlKey.isPressed;
            i.ads = mouse.rightButton.isPressed;
            i.fire = mouse.leftButton.isPressed;
            i.firePressed = mouse.leftButton.wasPressedThisFrame;
            i.leanLeft = kb.qKey.isPressed;
            i.leanRight = kb.eKey.isPressed;
            i.mode = kb.vKey.wasPressedThisFrame;
            i.jump = kb.spaceKey.wasPressedThisFrame;
            i.inspect = kb.tKey.wasPressedThisFrame;
            i.use = kb.fKey.isPressed;
            // with the buy list open the number keys buy
            var match = Game.Match.MatchManager.Instance;
            bool buying = match != null && match.BuyOpen;
            if (!buying && kb.digit1Key.wasPressedThisFrame) i.select = 1;
            if (!buying && kb.digit2Key.wasPressedThisFrame) i.select = 2;

            // R: a tap changes the magazine, holding it pulls the magazine to look at what is left.
            if (kb.rKey.wasPressedThisFrame) _reloadHeld = 0f;
            if (_reloadHeld >= 0f)
            {
                _reloadHeld += Time.deltaTime;
                if (_reloadHeld > 0.32f) { i.check = true; _reloadHeld = -1f; }
                else if (kb.rKey.wasReleasedThisFrame) { i.reload = true; _reloadHeld = -1f; }
            }
            op.input = i;
        }
    }
}
