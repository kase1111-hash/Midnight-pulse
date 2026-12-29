// ============================================================================
// Nightflow - Menu Stick
// Lets the left stick of a gamepad work the menus
// ============================================================================

using UnityEngine;
using Nightflow.Save;

namespace Nightflow.Input
{
    /// <summary>
    /// The left stick as a D-pad: one press for each push. A stick still pushed
    /// from driving when a menu opens presses nothing there until it is let go.
    /// </summary>
    public struct MenuStick
    {
        // How far it has to be pushed, like a trigger, and how far back it has to
        // come before a push counts again: no thumb holds it quite still
        private const float PressPoint = 0.5f;
        private const float LetGoPoint = 0.3f;

        // On each axis -1, 0 (let go) or 1
        private Vector2 _held;
        // The same, but only for a push that began this frame
        private Vector2 _pressed;

        /// <summary>Where the stick points (-1 to 1, + = right and up). Call once a frame, menu or not.</summary>
        public void Read(Vector2 stick)
        {
            Vector2 before = _held;
            _held = new Vector2(Pushed(stick.x, before.x), Pushed(stick.y, before.y));
            _pressed = new Vector2(_held.x == before.x ? 0f : _held.x, _held.y == before.y ? 0f : _held.y);

            // A push is one direction, the first it took. No thumb goes quite straight,
            // and in the settings down leads to the next row, but right changes it
            if (_held.x != 0f && _held.y != 0f)
            {
                bool bothNew = _pressed.x != 0f && _pressed.y != 0f;
                bool sideways = Mathf.Abs(stick.x) > Mathf.Abs(stick.y);
                _pressed = !bothNew ? Vector2.zero
                    : sideways ? new Vector2(_pressed.x, 0f)
                    : new Vector2(0f, _pressed.y);
            }
        }

        /// <summary>To be called in place of Read in a frame that cannot tell where the stick is: it stays where it was.</summary>
        public void Skip()
        {
            _pressed = Vector2.zero;
        }

        /// <summary>Whether it was pushed this frame, in the direction of a menu action.</summary>
        public bool WentDown(InputAction action)
        {
            return Towards(action, _pressed) > 0f;
        }

        /// <summary>Whether it is pushed in the direction of a menu action, since whenever.</summary>
        public bool IsHeld(InputAction action)
        {
            return Towards(action, _held) > 0f;
        }

        private static float Pushed(float place, float before)
        {
            float point = place * before > 0f ? LetGoPoint : PressPoint;
            return Mathf.Abs(place) >= point ? Mathf.Sign(place) : 0f;
        }

        private static float Towards(InputAction action, Vector2 stick)
        {
            return action switch
            {
                InputAction.MenuUp => stick.y,
                InputAction.MenuDown => -stick.y,
                InputAction.MenuLeft => -stick.x,
                InputAction.MenuRight => stick.x,
                _ => 0f
            };
        }
    }
}
