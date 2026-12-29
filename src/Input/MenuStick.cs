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
        private Vector2 _now;
        private Vector2 _before;

        /// <summary>Where the stick points (-1 to 1, + = right and up). Call once a frame, menu or not.</summary>
        public void Read(Vector2 stick)
        {
            _before = _now;
            _now = new Vector2(Pushed(stick.x, _before.x), Pushed(stick.y, _before.y));
        }

        /// <summary>To be called in place of Read in a frame that cannot tell where the stick is: it stays where it was.</summary>
        public void Skip()
        {
            _before = _now;
        }

        /// <summary>Whether it was pushed this frame, in the direction of a menu action.</summary>
        public bool WentDown(InputAction action)
        {
            return Towards(action, _now) > 0f && Towards(action, _before) <= 0f;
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
