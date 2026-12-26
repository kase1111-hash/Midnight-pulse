// ============================================================================
// Nightflow - Gamepad Buttons
// Maps the button names used in bindings to joystick key codes
// ============================================================================

using UnityEngine;

namespace Nightflow.Input
{
    /// <summary>
    /// Resolves binding names such as "ButtonA" to the joystick button that a
    /// platform reports for it. Reading key codes needs no Input Manager setup,
    /// unlike Input.GetButton, which throws for names the project lacks.
    /// </summary>
    public static class GamepadButtons
    {
        /// <summary>
        /// Key code for a button name, or None when the platform reports that
        /// control as an axis or the name is unknown.
        /// </summary>
        public static KeyCode Resolve(string name)
        {
            #if UNITY_WEBGL && !UNITY_EDITOR
            return ResolveBrowser(name);
            #else
            return ResolveXInput(name);
            #endif
        }

        /// <summary>
        /// Button order of the W3C Gamepad API standard mapping.
        /// </summary>
        public static KeyCode ResolveBrowser(string name)
        {
            return name switch
            {
                "ButtonA" => KeyCode.JoystickButton0,
                "ButtonB" => KeyCode.JoystickButton1,
                "ButtonX" => KeyCode.JoystickButton2,
                "ButtonY" => KeyCode.JoystickButton3,
                "LeftBumper" => KeyCode.JoystickButton4,
                "RightBumper" => KeyCode.JoystickButton5,
                "LeftTrigger" => KeyCode.JoystickButton6,
                "RightTrigger" => KeyCode.JoystickButton7,
                "Back" => KeyCode.JoystickButton8,
                "Start" => KeyCode.JoystickButton9,
                "LeftStickClick" => KeyCode.JoystickButton10,
                "RightStickClick" => KeyCode.JoystickButton11,
                "DPadUp" => KeyCode.JoystickButton12,
                "DPadDown" => KeyCode.JoystickButton13,
                "DPadLeft" => KeyCode.JoystickButton14,
                "DPadRight" => KeyCode.JoystickButton15,
                _ => KeyCode.None
            };
        }

        /// <summary>
        /// Button order of XInput pads on Windows, where the triggers and the
        /// D-pad are axes.
        /// </summary>
        public static KeyCode ResolveXInput(string name)
        {
            return name switch
            {
                "ButtonA" => KeyCode.JoystickButton0,
                "ButtonB" => KeyCode.JoystickButton1,
                "ButtonX" => KeyCode.JoystickButton2,
                "ButtonY" => KeyCode.JoystickButton3,
                "LeftBumper" => KeyCode.JoystickButton4,
                "RightBumper" => KeyCode.JoystickButton5,
                "Back" => KeyCode.JoystickButton6,
                "Start" => KeyCode.JoystickButton7,
                "LeftStickClick" => KeyCode.JoystickButton8,
                "RightStickClick" => KeyCode.JoystickButton9,
                _ => KeyCode.None
            };
        }
    }
}
