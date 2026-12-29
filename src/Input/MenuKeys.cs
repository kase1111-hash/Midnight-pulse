// ============================================================================
// Nightflow - Menu Keys
// What the player asks of the menus in one frame, with the keyboard or a gamepad
// ============================================================================

using UnityEngine;
using Nightflow.Save;

namespace Nightflow.Input
{
    /// <summary>
    /// The keys of the menus in one frame. The arrows, W A S D, Enter, Space and Escape
    /// always count, whatever the player has bound, so nobody gets stuck in a menu.
    /// </summary>
    public struct MenuKeys
    {
        /// <summary>Whether down (1) or up (-1) was pressed.</summary>
        public int Step;

        /// <summary>Whether right (1) or left (-1) was pressed.</summary>
        public int Side;

        /// <summary>Whether right (1) or left (-1) is down, since whenever. 0 is none or both.</summary>
        public int HeldSide;

        public bool Confirm;
        public bool Escape;

        /// <summary>Goes back in menus as well, because browsers keep Escape for leaving full screen.</summary>
        public bool Cancel;
        public bool Pause;

        /// <summary>Since the frame before.</summary>
        public float Seconds;

        public static MenuKeys Read()
        {
            bool right = IsHeld(KeyCode.RightArrow, KeyCode.D, InputAction.MenuRight);
            bool left = IsHeld(KeyCode.LeftArrow, KeyCode.A, InputAction.MenuLeft);
            return new MenuKeys
            {
                Step = WentDown(KeyCode.DownArrow, KeyCode.S, InputAction.MenuDown) ? 1
                    : WentDown(KeyCode.UpArrow, KeyCode.W, InputAction.MenuUp) ? -1 : 0,
                Side = WentDown(KeyCode.RightArrow, KeyCode.D, InputAction.MenuRight) ? 1
                    : WentDown(KeyCode.LeftArrow, KeyCode.A, InputAction.MenuLeft) ? -1 : 0,
                HeldSide = (right ? 1 : 0) - (left ? 1 : 0),
                Confirm = WentDown(KeyCode.Return, KeyCode.Space, InputAction.Confirm) ||
                          UnityEngine.Input.GetKeyDown(KeyCode.KeypadEnter),
                Escape = UnityEngine.Input.GetKeyDown(KeyCode.Escape),
                Cancel = WentDown(InputAction.Cancel),
                Pause = WentDown(InputAction.Pause),
                Seconds = Time.unscaledDeltaTime
            };
        }

        private static bool WentDown(KeyCode key, KeyCode other, InputAction action)
        {
            return UnityEngine.Input.GetKeyDown(key) || UnityEngine.Input.GetKeyDown(other) || WentDown(action);
        }

        private static bool WentDown(InputAction action)
        {
            var bindings = InputBindingManager.Instance;
            return bindings != null && bindings.IsActionDown(action);
        }

        private static bool IsHeld(KeyCode key, KeyCode other, InputAction action)
        {
            var bindings = InputBindingManager.Instance;
            return UnityEngine.Input.GetKey(key) || UnityEngine.Input.GetKey(other) ||
                   (bindings != null && bindings.IsActionPressed(action));
        }
    }
}
