// ============================================================================
// Nightflow - Input Binding Manager
// Handles input rebinding, mode detection, and provides input state queries
// ============================================================================

using System;
using System.Collections.Generic;
using UnityEngine;
using Nightflow.Save;

namespace Nightflow.Input
{
    /// <summary>
    /// Manages input bindings, mode detection, and rebinding workflow.
    /// Singleton MonoBehaviour that bridges SaveManager bindings to runtime input.
    /// </summary>
    public class InputBindingManager : MonoBehaviour
    {
        public static InputBindingManager Instance { get; private set; }

        // Events
        public event Action<InputAction, KeyCode> OnKeyRebound;
        public event Action<InputMode> OnInputModeChanged;
        public event Action OnRebindCancelled;
        public event Action<InputAction> OnRebindStarted;

        // Current state
        private InputMode currentInputMode = InputMode.Auto;
        private InputMode detectedInputMode = InputMode.Keyboard;
        private InputBindingPreset keyboardBindings;
        private InputBindingPreset gamepadBindings;
        private ControlSettings controlSettings;
        private SteeringKeys steeringKeys;
        private MenuStick menuStick;

        /// <summary>The driving buttons on the screen. They do nothing in menus.</summary>
        public TouchControls Touch { get; } = new TouchControls();

        // Rebinding state
        private bool isRebinding;
        private InputAction rebindingAction;
        private bool rebindingPrimary;
        private const float RebindTimeout = 10f;    // seconds
        private const float RebindDelay = 0.3f;
        private float rebindStart;                  // Time.unscaledTime

        // Input detection
        private float lastKeyboardInputTime;
        private float lastGamepadInputTime;
        private float lastTouchInputTime;
        private const float InputModeSwapDelay = 0.5f;
        private const float GamepadAxisThreshold = 0.2f;

        // Keys the default Horizontal and Vertical axes listen to
        private static readonly KeyCode[] AxisKeys =
        {
            KeyCode.W, KeyCode.A, KeyCode.S, KeyCode.D,
            KeyCode.UpArrow, KeyCode.LeftArrow, KeyCode.DownArrow, KeyCode.RightArrow
        };

        // Keys that cannot be rebound
        private static readonly HashSet<KeyCode> ForbiddenKeys = new HashSet<KeyCode>
        {
            KeyCode.None,
            KeyCode.Escape, // Always pause/back
            KeyCode.F1, KeyCode.F2, KeyCode.F3, KeyCode.F4,
            KeyCode.F5, KeyCode.F6, KeyCode.F7, KeyCode.F8,
            KeyCode.F9, KeyCode.F10, KeyCode.F11, KeyCode.F12,
            KeyCode.Print, KeyCode.SysReq,
            KeyCode.LeftWindows, KeyCode.RightWindows,
            KeyCode.LeftCommand, KeyCode.RightCommand
        };

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            DontDestroyOnLoad(gameObject);

            // Fingers would move a mouse as well, which stays where they have been: the button
            // tapped last would look as if the mouse was still over it
            UnityEngine.Input.simulateMouseWithTouches = false;
            if (TouchScreen.IsMainInput)
                detectedInputMode = InputMode.Touch;

            InitializeBindings();
        }

        private void InitializeBindings()
        {
            // Load bindings from SaveManager if available
            if (SaveManager.Instance != null)
            {
                controlSettings = SaveManager.Instance.GetSettings().Controls;
                keyboardBindings = controlSettings.KeyboardBindings ?? InputBindingPreset.CreateDefaultKeyboard();
                gamepadBindings = controlSettings.GamepadBindings ?? InputBindingPreset.CreateDefaultGamepad();
                currentInputMode = controlSettings.PreferredInputMode;
            }
            else
            {
                // Use defaults if SaveManager not ready
                keyboardBindings = InputBindingPreset.CreateDefaultKeyboard();
                gamepadBindings = InputBindingPreset.CreateDefaultGamepad();
                controlSettings = new ControlSettings();
            }
        }

        private void Update()
        {
            GamepadButtons.Poll();
            Touch.Read();
            if (IsKeyboardMovingAxes())
                menuStick.Skip();   // else a stick still pushed would count again once the key is up
            else
                menuStick.Read(LeftStick());

            if (isRebinding)
            {
                UpdateRebinding();
            }
            else
            {
                DetectInputMode();
            }
        }

        #region Input Mode Detection

        private float lastWheelInputTime;

        private void DetectInputMode()
        {
            if (currentInputMode != InputMode.Auto)
            {
                detectedInputMode = currentInputMode;
                return;
            }

            // Check for wheel input first (highest priority when connected)
            if (HasWheelInput())
            {
                lastWheelInputTime = Time.unscaledTime;
            }

            // Check for keyboard input
            if (UnityEngine.Input.anyKeyDown && !IsGamepadInput() && !IsWheelInput())
            {
                lastKeyboardInputTime = Time.unscaledTime;
            }

            // Check for gamepad input
            if (HasGamepadInput() && !IsWheelInput())
            {
                lastGamepadInputTime = Time.unscaledTime;
            }

            // Fingers count once they are lifted: the menus have larger buttons for them, and
            // the one under the finger must not move away before it is let go
            if (UnityEngine.Input.touchCount > 0)
            {
                lastTouchInputTime = Time.unscaledTime;
                return;
            }

            // Nor the one under the mouse
            if (detectedInputMode == InputMode.Touch &&
                (UnityEngine.Input.GetMouseButton(0) || UnityEngine.Input.GetMouseButtonUp(0)))
                return;

            // Switch mode based on most recent input
            InputMode newMode = NewestInput(lastKeyboardInputTime, lastGamepadInputTime, lastWheelInputTime,
                lastTouchInputTime, detectedInputMode);

            if (newMode != detectedInputMode)
            {
                detectedInputMode = newMode;
                OnInputModeChanged?.Invoke(detectedInputMode);
            }
        }

        /// <summary>
        /// What the player uses, from the times at which each was used last. What is in use
        /// stays so until something else has been used clearly later.
        /// </summary>
        public static InputMode NewestInput(float keyboard, float gamepad, float wheel, float touch, InputMode inUse)
        {
            float sinceTouch = Mathf.Max(keyboard, gamepad, wheel) - touch;
            if (sinceTouch < -InputModeSwapDelay || (sinceTouch <= InputModeSwapDelay && inUse == InputMode.Touch))
                return InputMode.Touch;

            // Wheel takes priority when connected and active
            if (wheel > keyboard + InputModeSwapDelay && wheel > gamepad + InputModeSwapDelay)
                return InputMode.Wheel;
            if (gamepad > keyboard + InputModeSwapDelay)
                return InputMode.Gamepad;
            if (keyboard > gamepad + InputModeSwapDelay)
                return InputMode.Keyboard;
            return inUse;
        }

        private bool IsWheelInput()
        {
            var wheelManager = WheelInputManager.Instance;
            return wheelManager != null && wheelManager.IsWheelConnected;
        }

        private bool HasWheelInput()
        {
            var wheelManager = WheelInputManager.Instance;
            if (wheelManager == null || !wheelManager.IsWheelConnected)
                return false;

            // Check for significant wheel input
            return Mathf.Abs(wheelManager.Steering) > 0.1f ||
                   wheelManager.Throttle > 0.1f ||
                   wheelManager.Brake > 0.1f;
        }

        private static bool IsGamepadInput()
        {
            return GamepadButtons.AnyHeld();
        }

        private bool HasGamepadInput()
        {
            Vector2 stick = LeftStick();
            return Mathf.Abs(stick.x) > GamepadAxisThreshold ||
                   Mathf.Abs(stick.y) > GamepadAxisThreshold ||
                   IsGamepadInput();
        }

        /// <summary>
        /// Where the left stick points. The default Horizontal/Vertical axes also
        /// follow WASD and the arrow keys, so they only mean the stick while those
        /// are up, and a steering wheel moves them with its pedals.
        /// </summary>
        private Vector2 LeftStick()
        {
            if (IsKeyboardMovingAxes() || IsWheelInput())
                return Vector2.zero;

            return new Vector2(UnityEngine.Input.GetAxisRaw("Horizontal"), UnityEngine.Input.GetAxisRaw("Vertical"));
        }

        private static bool IsKeyboardMovingAxes()
        {
            foreach (KeyCode key in AxisKeys)
            {
                if (UnityEngine.Input.GetKey(key))
                    return true;
            }
            return false;
        }

        #endregion

        #region Input Queries

        /// <summary>
        /// Check if an action is currently pressed on the keyboard, a gamepad or the
        /// screen. The left stick counts for the menu directions.
        /// </summary>
        public bool IsActionPressed(InputAction action)
        {
            return IsKeyPressed(action) || GamepadButtons.IsHeld(GetGamepadButton(action)) ||
                   menuStick.IsHeld(action) || Touch.IsHeld(action);
        }

        /// <summary>
        /// Check if an action was just pressed this frame. The left stick counts
        /// for the menu directions.
        /// </summary>
        public bool IsActionDown(InputAction action)
        {
            return KeyWentDown(action) || GamepadButtons.WentDown(GetGamepadButton(action)) ||
                   menuStick.WentDown(action);
        }

        /// <summary>
        /// Get axis value for an action (0 or 1 for digital, 0 to 1 for analog).
        /// </summary>
        public float GetActionAxis(InputAction action)
        {
            if (IsKeyPressed(action) || Touch.IsHeld(action))
                return 1f;

            float button = GamepadButtons.Value(GetGamepadButton(action));
            if (button > 0f)
                return button;

            // Analog value, only while a gamepad is in use
            var pad = gamepadBindings?.GetBinding(action);
            if (detectedInputMode != InputMode.Gamepad || pad == null || string.IsNullOrEmpty(pad.GamepadAxis))
                return 0f;

            try
            {
                float axisValue = UnityEngine.Input.GetAxis(pad.GamepadAxis);
                return Mathf.Max(0f, pad.GamepadAxisPositive ? axisValue : -axisValue);
            }
            catch (System.ArgumentException)
            {
                // The project's Input Manager has no axis of that name
                return 0f;
            }
        }

        // Keys a browser cannot identify arrive as None, so None never counts. A
        // tap that is over within one frame counts for that frame
        private static bool IsHeld(KeyCode key) =>
            key != KeyCode.None && (UnityEngine.Input.GetKey(key) || UnityEngine.Input.GetKeyDown(key));

        private static bool WentDown(KeyCode key) => key != KeyCode.None && UnityEngine.Input.GetKeyDown(key);

        private bool IsKeyPressed(InputAction action)
        {
            var keys = keyboardBindings?.GetBinding(action);
            return keys != null &&
                   (IsHeld(keys.GetPrimaryKeyCode()) ||
                    IsHeld(keys.GetAlternateKeyCode()));
        }

        private bool KeyWentDown(InputAction action)
        {
            var keys = keyboardBindings?.GetBinding(action);
            return keys != null &&
                   (WentDown(keys.GetPrimaryKeyCode()) ||
                    WentDown(keys.GetAlternateKeyCode()));
        }

        private string GetGamepadButton(InputAction action)
        {
            return gamepadBindings?.GetBinding(action)?.GamepadButton;
        }

        /// <summary>
        /// Get steering axis (-1 to 1) from SteerLeft and SteerRight actions.
        /// </summary>
        public float GetSteerAxis()
        {
            // Use wheel steering when in wheel mode
            if (detectedInputMode == InputMode.Wheel)
            {
                var wheelManager = WheelInputManager.Instance;
                if (wheelManager != null && wheelManager.IsWheelConnected)
                {
                    return wheelManager.Steering;
                }
            }

            float left = GetActionAxis(InputAction.SteerLeft);
            float right = GetActionAxis(InputAction.SteerRight);

            // Also check raw horizontal axis for analog input
            float analogSteer = 0f;
            if (detectedInputMode != InputMode.Keyboard && detectedInputMode != InputMode.Touch)
            {
                try
                {
                    analogSteer = UnityEngine.Input.GetAxis("Horizontal");
                }
                catch { }
            }

            float digital = steeringKeys.Axis(
                left, KeyWentDown(InputAction.SteerLeft) || Touch.WentDown(InputAction.SteerLeft),
                right, KeyWentDown(InputAction.SteerRight) || Touch.WentDown(InputAction.SteerRight));
            return Mathf.Abs(analogSteer) > Mathf.Abs(digital) ? analogSteer : digital;
        }

        /// <summary>
        /// Get throttle axis from wheel or standard input.
        /// </summary>
        public float GetWheelThrottle()
        {
            if (detectedInputMode == InputMode.Wheel)
            {
                var wheelManager = WheelInputManager.Instance;
                if (wheelManager != null && wheelManager.IsWheelConnected)
                {
                    return wheelManager.Throttle;
                }
            }
            return GetActionAxis(InputAction.Accelerate);
        }

        /// <summary>
        /// Get brake axis from wheel or standard input.
        /// </summary>
        public float GetWheelBrake()
        {
            if (detectedInputMode == InputMode.Wheel)
            {
                var wheelManager = WheelInputManager.Instance;
                if (wheelManager != null && wheelManager.IsWheelConnected)
                {
                    return wheelManager.Brake;
                }
            }
            return GetActionAxis(InputAction.Brake);
        }

        /// <summary>
        /// Get clutch axis from wheel (0 if not using wheel).
        /// </summary>
        public float GetWheelClutch()
        {
            if (detectedInputMode == InputMode.Wheel)
            {
                var wheelManager = WheelInputManager.Instance;
                if (wheelManager != null && wheelManager.IsWheelConnected)
                {
                    return wheelManager.Clutch;
                }
            }
            return 0f;
        }

        #endregion


        #region Rebinding

        /// <summary>
        /// Start rebinding an action. Returns false if already rebinding.
        /// </summary>
        public bool StartRebinding(InputAction action, bool primary = true)
        {
            if (isRebinding) return false;

            isRebinding = true;
            rebindingAction = action;
            rebindingPrimary = primary;
            rebindStart = Time.unscaledTime;

            OnRebindStarted?.Invoke(action);
            return true;
        }

        /// <summary>
        /// Cancel current rebinding operation.
        /// </summary>
        public void CancelRebinding()
        {
            if (!isRebinding) return;

            isRebinding = false;
            OnRebindCancelled?.Invoke();
        }

        private void UpdateRebinding()
        {
            // The finger that asked for a new key is no longer the last thing used: the list of
            // keys has to stay
            if (UnityEngine.Input.anyKeyDown)
                lastTouchInputTime = 0f;

            if (RebindTimeRemaining <= 0f)
            {
                CancelRebinding();
                return;
            }

            // Check for cancel. Also Backspace, because Escape leaves full screen in some
            // browsers, and B: a gamepad has no other key to press
            if (UnityEngine.Input.GetKeyDown(KeyCode.Escape) || IsActionDown(InputAction.Cancel))
            {
                CancelRebinding();
                return;
            }

            // The Enter that has just asked for a new key is not the new key, nor is
            // the second one of whoever pressed it twice. What shows up in this frame
            // can have been pressed as early as the frame before
            float frameBefore = Time.unscaledTime - Time.unscaledDeltaTime;
            if (frameBefore - rebindStart < RebindDelay)
                return;

            // Check for any key press
            if (UnityEngine.Input.anyKeyDown)
            {
                KeyCode pressedKey = DetectPressedKey();
                if (pressedKey != KeyCode.None && !ForbiddenKeys.Contains(pressedKey))
                {
                    ApplyRebinding(pressedKey);
                    return;
                }
            }
        }

        private KeyCode DetectPressedKey()
        {
            // Check all key codes
            foreach (KeyCode key in Enum.GetValues(typeof(KeyCode)))
            {
                // Skip mouse buttons and joystick buttons for keyboard rebinding
                if (key >= KeyCode.Mouse0 && key <= KeyCode.Mouse6)
                    continue;
                if (key >= KeyCode.JoystickButton0)
                    continue;

                if (UnityEngine.Input.GetKeyDown(key))
                    return key;
            }
            return KeyCode.None;
        }

        private void ApplyRebinding(KeyCode newKey)
        {
            // Check for conflicts
            var conflict = FindConflict(newKey, rebindingAction);
            if (conflict.HasValue)
            {
                // Clear the conflicting binding
                ClearBinding(conflict.Value, newKey);
            }

            // Apply the new binding
            var binding = keyboardBindings.GetBinding(rebindingAction);
            if (binding == null)
            {
                binding = new InputBinding { Action = rebindingAction };
                keyboardBindings.SetBinding(binding);
            }

            if (rebindingPrimary)
            {
                binding.SetPrimaryKey(newKey);
            }
            else
            {
                binding.SetAlternateKey(newKey);
            }

            // Save to settings
            SaveBindings();

            isRebinding = false;
            OnKeyRebound?.Invoke(rebindingAction, newKey);
        }

        private InputAction? FindConflict(KeyCode key, InputAction excludeAction)
        {
            foreach (var binding in keyboardBindings.Bindings)
            {
                if (binding.Action == excludeAction)
                    continue;

                if (binding.IsKeyBound(key))
                    return binding.Action;
            }
            return null;
        }

        private void ClearBinding(InputAction action, KeyCode key)
        {
            var binding = keyboardBindings.GetBinding(action);
            if (binding == null) return;

            if (binding.GetPrimaryKeyCode() == key)
                binding.SetPrimaryKey(KeyCode.None);
            if (binding.GetAlternateKeyCode() == key)
                binding.SetAlternateKey(KeyCode.None);
        }

        /// <summary>
        /// Reset all bindings to default.
        /// </summary>
        public void ResetToDefaults()
        {
            keyboardBindings = InputBindingPreset.CreateDefaultKeyboard();
            gamepadBindings = InputBindingPreset.CreateDefaultGamepad();
            SaveBindings();
        }

        #endregion

        #region Persistence

        private void SaveBindings()
        {
            if (SaveManager.Instance == null) return;

            controlSettings.KeyboardBindings = keyboardBindings;
            controlSettings.GamepadBindings = gamepadBindings;
            SaveManager.Instance.MarkDirty();
        }

        /// <summary>
        /// Reload bindings from SaveManager.
        /// </summary>
        public void ReloadBindings()
        {
            InitializeBindings();
        }

        #endregion

        #region Public Accessors

        public InputMode CurrentInputMode => currentInputMode;
        public InputMode DetectedInputMode => detectedInputMode;

        /// <summary>Whether the player uses the screen, not keys or a controller.</summary>
        public static bool IsTouchUsed => Instance != null && Instance.detectedInputMode == InputMode.Touch;
        public bool IsRebinding => isRebinding;
        public InputAction RebindingAction => rebindingAction;
        public float RebindTimeRemaining => rebindStart + RebindTimeout - Time.unscaledTime;

        public void SetInputMode(InputMode mode)
        {
            currentInputMode = mode;
            controlSettings.PreferredInputMode = mode;
            SaveBindings();
            OnInputModeChanged?.Invoke(detectedInputMode);
        }

        private const string NoBinding = "---";

        /// <summary>
        /// Get display name for a key binding.
        /// </summary>
        public string GetBindingDisplayName(InputAction action, bool primary = true)
        {
            var binding = keyboardBindings.GetBinding(action);
            if (binding == null) return NoBinding;

            var key = primary ? binding.GetPrimaryKeyCode() : binding.GetAlternateKeyCode();
            if (key == KeyCode.None) return NoBinding;

            return GetKeyDisplayName(key);
        }

        /// <summary>
        /// What the player has to use for an action on the device in their
        /// hands, or the action's name if nothing is bound to it.
        /// </summary>
        public string GetControlName(InputAction action)
        {
            string key = GetBindingDisplayName(action);
            if (key == NoBinding)
                key = GetBindingDisplayName(action, primary: false);
            if (key == NoBinding)
                key = GetActionDisplayName(action);

            if (detectedInputMode == InputMode.Wheel)
            {
                switch (action)
                {
                    case InputAction.SteerLeft:
                    case InputAction.SteerRight: return "WHEEL";
                    case InputAction.Accelerate: return "THROTTLE PEDAL";
                    case InputAction.Brake: return "BRAKE PEDAL";
                }

                // Wheels do not agree on what their buttons are called
                string button = GetGamepadButton(action);
                if (GamepadButtons.Exists(button))
                    return $"{GamepadButtons.GetDisplayName(button)} OR {key}";
            }
            else if (detectedInputMode == InputMode.Gamepad)
            {
                var pad = gamepadBindings?.GetBinding(action);
                if (GamepadButtons.Exists(pad?.GamepadButton))
                    return GamepadButtons.GetDisplayName(pad.GamepadButton);
                if (pad?.GamepadAxis == "Horizontal")
                    return "LEFT STICK";
                if (pad?.GamepadAxis == "Vertical")
                    return pad.GamepadAxisPositive ? "LEFT STICK UP" : "LEFT STICK DOWN";
            }

            return key;
        }

        /// <summary>
        /// Get human-readable name for a key.
        /// </summary>
        public static string GetKeyDisplayName(KeyCode key)
        {
            return key switch
            {
                KeyCode.UpArrow => "UP",
                KeyCode.DownArrow => "DOWN",
                KeyCode.LeftArrow => "LEFT",
                KeyCode.RightArrow => "RIGHT",
                KeyCode.Space => "SPACE",
                KeyCode.Return => "ENTER",
                KeyCode.Escape => "ESC",
                KeyCode.Backspace => "BACK",
                KeyCode.Tab => "TAB",
                KeyCode.LeftShift => "L-SHIFT",
                KeyCode.RightShift => "R-SHIFT",
                KeyCode.LeftControl => "L-CTRL",
                KeyCode.RightControl => "R-CTRL",
                KeyCode.LeftAlt => "L-ALT",
                KeyCode.RightAlt => "R-ALT",
                _ => key.ToString().ToUpper()
            };
        }

        /// <summary>
        /// Get display name for an input action.
        /// </summary>
        public static string GetActionDisplayName(InputAction action)
        {
            return action switch
            {
                InputAction.Accelerate => "ACCELERATE",
                InputAction.Brake => "BRAKE",
                InputAction.SteerLeft => "STEER LEFT",
                InputAction.SteerRight => "STEER RIGHT",
                InputAction.Handbrake => "HANDBRAKE",
                InputAction.LookBack => "LOOK BACK",
                InputAction.CameraToggle => "CAMERA",
                InputAction.Pause => "PAUSE",
                InputAction.Confirm => "CONFIRM",
                InputAction.Cancel => "CANCEL/BACK",
                InputAction.MenuUp => "MENU UP",
                InputAction.MenuDown => "MENU DOWN",
                InputAction.MenuLeft => "MENU LEFT",
                InputAction.MenuRight => "MENU RIGHT",
                _ => action.ToString().ToUpper()
            };
        }

        #endregion
    }
}
