// ============================================================================
// Nightflow - Gamepad Buttons
// Reads the buttons that bindings name, on every platform
// ============================================================================

using UnityEngine;
#if UNITY_WEBGL && !UNITY_EDITOR
using System.Runtime.InteropServices;
#endif

namespace Nightflow.Input
{
    /// <summary>
    /// Reads gamepad buttons by the names used in bindings, such as "ButtonA".
    ///
    /// In a browser they come straight from it (NightflowGamepad.jslib), with
    /// the triggers and the D-pad, which Unity leaves out there. Elsewhere they
    /// are joystick key codes, which need no Input Manager setup, unlike
    /// Input.GetButton, which throws for names the project lacks.
    /// </summary>
    public static class GamepadButtons
    {
        // How far a trigger has to be pulled to count as a button
        private const float PressPoint = 0.5f;

        /// <summary>Whether this platform reports a button of that name.</summary>
        public static bool Exists(string name)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return BrowserIndex(name) >= 0;
#else
            return ResolveXInput(name) != KeyCode.None;
#endif
        }

        /// <summary>How far a button is pressed: 0 to 1 for triggers in a browser, else 0 or 1.</summary>
        public static float Value(string name)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            int index = BrowserIndex(name);
            if (index < 0) return 0f;
            Read();
            return _values[index];
#else
            KeyCode key = ResolveXInput(name);
            return key != KeyCode.None && UnityEngine.Input.GetKey(key) ? 1f : 0f;
#endif
        }

        public static bool IsHeld(string name)
        {
            return Value(name) >= PressPoint;
        }

        /// <summary>Whether a button was pressed this frame.</summary>
        public static bool WentDown(string name)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            int index = BrowserIndex(name);
            if (index < 0) return false;
            Read();
            return _values[index] >= PressPoint && _before[index] < PressPoint;
#else
            KeyCode key = ResolveXInput(name);
            return key != KeyCode.None && UnityEngine.Input.GetKeyDown(key);
#endif
        }

        /// <summary>
        /// Look at the gamepads. To be called every frame: a press is only
        /// noticed against the frame before.
        /// </summary>
        public static void Poll()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            Read();
#endif
        }

        /// <summary>Whether any button of any gamepad is held.</summary>
        public static bool AnyHeld()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            Read();
            foreach (float value in _values)
            {
                if (value >= PressPoint) return true;
            }
            return false;
#else
            for (int i = 0; i <= 19; i++)
            {
                if (UnityEngine.Input.GetKey(KeyCode.JoystickButton0 + i)) return true;
            }
            return false;
#endif
        }

        /// <summary>
        /// What to call a button on screen.
        /// </summary>
        public static string GetDisplayName(string name)
        {
            return name switch
            {
                "ButtonA" => "A",
                "ButtonB" => "B",
                "ButtonX" => "X",
                "ButtonY" => "Y",
                "LeftBumper" => "LEFT BUMPER",
                "RightBumper" => "RIGHT BUMPER",
                "LeftTrigger" => "LEFT TRIGGER",
                "RightTrigger" => "RIGHT TRIGGER",
                "LeftStickClick" => "LEFT STICK CLICK",
                "RightStickClick" => "RIGHT STICK CLICK",
                _ => name.ToUpperInvariant()
            };
        }

        /// <summary>
        /// Place of a button in the W3C Gamepad API standard mapping, or -1 for
        /// an unknown name.
        /// </summary>
        public static int BrowserIndex(string name)
        {
            return name switch
            {
                "ButtonA" => 0,
                "ButtonB" => 1,
                "ButtonX" => 2,
                "ButtonY" => 3,
                "LeftBumper" => 4,
                "RightBumper" => 5,
                "LeftTrigger" => 6,
                "RightTrigger" => 7,
                "Back" => 8,
                "Start" => 9,
                "LeftStickClick" => 10,
                "RightStickClick" => 11,
                "DPadUp" => 12,
                "DPadDown" => 13,
                "DPadLeft" => 14,
                "DPadRight" => 15,
                _ => -1
            };
        }

        /// <summary>
        /// Key code of a button in the order of XInput pads on Windows, where
        /// the triggers and the D-pad are axes. None if there is no such button.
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

#if UNITY_WEBGL && !UNITY_EDITOR
        private const int BrowserButtons = 16;

        [DllImport("__Internal")] private static extern void NightflowGamepad_Read([In, Out] float[] values, int count);

        private static float[] _values = new float[BrowserButtons];
        private static float[] _before = new float[BrowserButtons];
        private static int _readFrame = -1;

        // Once a frame, so that everyone sees the same press
        private static void Read()
        {
            if (_readFrame == Time.frameCount) return;
            _readFrame = Time.frameCount;

            (_values, _before) = (_before, _values);
            NightflowGamepad_Read(_values, BrowserButtons);
        }
#endif
    }
}
