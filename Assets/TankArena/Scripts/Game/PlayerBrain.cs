using TankArena.Sim;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TankArena.Game
{
    /// <summary>
    /// Drives a tank from the keyboard and mouse or a gamepad (twin-stick). Whichever aim device
    /// moved last wins, so a player can switch mid-round.
    /// </summary>
    public sealed class PlayerBrain : ITankBrain
    {
        private readonly Camera _camera;
        private bool _aimWithMouse = true;
        private Vector2 _lastMouse;
        private float _padAim;

        /// <summary>Set by the game for a frame after it consumed a click (e.g. taking over a tank).</summary>
        public bool SuppressFire;

        /// <summary>True while the pointer is over a HUD button, so clicking a button doesn't fire.</summary>
        public System.Func<bool> PointerOverHud = () => false;

        public PlayerBrain(Camera camera)
        {
            _camera = camera;
        }

        public TankInput Think(World world, Tank me)
        {
            var input = new TankInput();
            Keyboard kb = Keyboard.current;
            Mouse mouse = Mouse.current;
            Gamepad pad = Gamepad.current;

            Vector2 move = Vector2.zero;
            if (kb != null)
            {
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed) move.y += 1f;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed) move.y -= 1f;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) move.x += 1f;
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) move.x -= 1f;
            }
            if (pad != null)
            {
                Vector2 stick = pad.leftStick.ReadValue();
                if (stick.sqrMagnitude > 0.04f && stick.sqrMagnitude > move.sqrMagnitude) move = stick;
                Vector2 aim = pad.rightStick.ReadValue();
                if (aim.sqrMagnitude > 0.12f)
                {
                    _padAim = Mathf.Atan2(aim.y, aim.x);
                    _aimWithMouse = false;
                }
            }
            input.Move = Vector2.ClampMagnitude(move, 1f).ToVec2();

            if (mouse != null)
            {
                Vector2 mp = mouse.position.ReadValue();
                if ((mp - _lastMouse).sqrMagnitude > 4f) _aimWithMouse = true;
                _lastMouse = mp;
            }

            input.HasAim = true;
            if (_aimWithMouse && mouse != null && _camera != null)
            {
                Vector3 world3 = _camera.ScreenToWorldPoint(new Vector3(_lastMouse.x, _lastMouse.y, -_camera.transform.position.z));
                input.AimAngle = (world3.ToVec2() - me.Pos).Angle;
            }
            else
            {
                input.AimAngle = _padAim;
            }

            bool fire = (mouse != null && mouse.leftButton.isPressed && !PointerOverHud())
                        || (kb != null && kb.spaceKey.isPressed)
                        || (pad != null && (pad.rightTrigger.ReadValue() > 0.5f || pad.rightShoulder.isPressed || pad.buttonSouth.isPressed));
            input.Fire = fire && !SuppressFire;
            return input;
        }
    }
}
