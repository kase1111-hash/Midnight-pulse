// ============================================================================
// Nightflow - Input Bootstrap
// Ensures InputBindingManager, gamepad vibration and wheel support are created at game start
// ============================================================================

using UnityEngine;
using Nightflow.Save;
using Nightflow.Utilities;

namespace Nightflow.Input
{
    /// <summary>
    /// Bootstrap component that ensures InputBindingManager and wheel support exist.
    /// Add this to a scene object or it will self-instantiate via RuntimeInitializeOnLoadMethod.
    /// </summary>
    public class InputBootstrap : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Initialize()
        {
            // Check if InputBindingManager already exists
            if (InputBindingManager.Instance != null) return;

            // Wait for SaveManager to exist, then create input managers
            if (SaveManager.Instance != null)
            {
                CreateInputManagers();
            }
            else
            {
                // Create a temporary object to wait for SaveManager
                var waitObj = new GameObject("[InputBootstrapWait]");
                waitObj.AddComponent<InputBootstrapWait>();
            }
        }

        private static void CreateInputManagers()
        {
            // Create InputBindingManager
            if (InputBindingManager.Instance == null)
            {
                var bindingGo = new GameObject("[InputBindingManager]");
                bindingGo.AddComponent<InputBindingManager>();
                Log.System("InputBootstrap", "Created InputBindingManager");
            }

            // Create GamepadRumble for the vibration of gamepads
            if (GamepadRumble.Instance == null)
            {
                var rumbleGo = new GameObject("[GamepadRumble]");
                rumbleGo.AddComponent<GamepadRumble>();
                Log.System("InputBootstrap", "Created GamepadRumble");
            }

            #if !UNITY_WEBGL || UNITY_EDITOR
            // Racing wheels need axes that browsers do not expose; there a wheel
            // would only take the pedals away from the keyboard
            // Create WheelInputManager for Logitech G920/G29 support
            if (WheelInputManager.Instance == null)
            {
                var wheelGo = new GameObject("[WheelInputManager]");
                wheelGo.AddComponent<WheelInputManager>();
                Log.System("InputBootstrap", "Created WheelInputManager");
            }

            // Create ForceFeedbackController for wheel force feedback effects
            if (ForceFeedbackController.Instance == null)
            {
                var ffbGo = new GameObject("[ForceFeedbackController]");
                ffbGo.AddComponent<ForceFeedbackController>();
                Log.System("InputBootstrap", "Created ForceFeedbackController");
            }
            #endif
        }

        /// <summary>
        /// Helper component that waits for SaveManager then creates input managers.
        /// </summary>
        private class InputBootstrapWait : MonoBehaviour
        {
            private void Update()
            {
                if (SaveManager.Instance != null)
                {
                    CreateInputManagers();
                    Destroy(gameObject);
                }
            }
        }
    }
}
