// ============================================================================
// Nightflow - Input System
// Execution Order: 1 (Simulation Group)
// ============================================================================

using Unity.Entities;
using Unity.Mathematics;
using Nightflow.Components;
using Nightflow.Tags;
using Nightflow.Input;
using Nightflow.Save;
using UnityEngine;

namespace Nightflow.Systems
{
    /// <summary>
    /// Reads hardware input and writes to PlayerInput component.
    /// Uses InputBindingManager for rebindable controls.
    ///
    /// While the autopilot drives, PlayerInput is zeroed here (AutopilotSystem
    /// fills it in later in the frame) and the raw human intent is reported on
    /// Autopilot.HumanInputDetected. GameStateSystem decides whether that intent
    /// hands the wheel back (it never does while a menu is open or the crash
    /// sequence is playing).
    /// </summary>
    [UpdateInGroup(typeof(SimulationSystemGroup), OrderFirst = true)]
    public partial struct InputSystem : ISystem
    {
        // Input configuration - loaded from settings
        private float steerDeadzone;
        private float triggerDeadzone;
        private float steerSensitivity;
        private float steerExponent;
        private bool invertSteering;

        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<PlayerVehicleTag>();
            steerDeadzone = 0.1f;
            triggerDeadzone = 0.05f;
            steerSensitivity = 1.0f;
            steerExponent = 1.5f;
            invertSteering = false;
        }

        public void OnUpdate(ref SystemState state)
        {
            // Read every frame: the settings screen changes these mid-session,
            // and the player expects to feel a new sensitivity straight away
            LoadSettings();

            // Skip if InputBindingManager is rebinding (no driving input while
            // a key is being captured; make sure no stale intent lingers)
            var bindingManager = InputBindingManager.Instance;
            if (bindingManager != null && bindingManager.IsRebinding)
            {
                foreach (var autopilot in SystemAPI.Query<RefRW<Autopilot>>().WithAll<PlayerVehicleTag>())
                {
                    autopilot.ValueRW.HumanInputDetected = false;
                    autopilot.ValueRW.HumanThrottle = 0f;
                }
                return;
            }

            // The setting is for sticks and wheels: on the screen everybody sees which arrow is which
            bool invert = invertSteering && !InputBindingManager.IsTouchUsed;

            // Read input from binding manager or fallback to legacy
            float rawSteer = GetSteerInput(bindingManager);
            float rawThrottle = GetThrottleInput(bindingManager);
            float rawBrake = GetBrakeInput(bindingManager);
            bool handbrake = GetHandbrakeInput(bindingManager);

            // Apply deadzone and sensitivity curves
            // TODO: Add per-device deadzone profiles — DualSense triggers have different feel than Xbox
            float processedSteer = ShapeSteer(invert ? -rawSteer : rawSteer,
                steerDeadzone, steerExponent, steerSensitivity);
            float processedThrottle = ApplyDeadzone(rawThrottle, triggerDeadzone);
            float processedBrake = ApplyDeadzone(rawBrake, triggerDeadzone);

            // Did the human move a control this frame? (takeover intent)
            bool hasPlayerInput = GameFlowLogic.IsHumanInput(
                processedSteer, processedThrottle, processedBrake, handbrake);

            foreach (var (input, autopilot) in
                SystemAPI.Query<RefRW<PlayerInput>, RefRW<Autopilot>>()
                    .WithAll<PlayerVehicleTag>())
            {
                autopilot.ValueRW.HumanInputDetected = hasPlayerInput;
                autopilot.ValueRW.HumanSteer = processedSteer;
                autopilot.ValueRW.HumanThrottle = processedThrottle;

                if (autopilot.ValueRO.Enabled)
                {
                    // Autopilot has the wheel: clear human input; AutopilotSystem
                    // writes its own control values later this frame. The handoff
                    // decision belongs to GameStateSystem.
                    input.ValueRW.Steer = 0f;
                    input.ValueRW.SteerSensitivity = 1f;
                    input.ValueRW.Throttle = 0f;
                    input.ValueRW.Brake = 0f;
                    input.ValueRW.Handbrake = false;
                }
                else
                {
                    // Normal player control mode
                    input.ValueRW.Steer = processedSteer;
                    input.ValueRW.SteerSensitivity = steerSensitivity;
                    input.ValueRW.Throttle = processedThrottle;
                    input.ValueRW.Brake = processedBrake;
                    input.ValueRW.Handbrake = handbrake;
                }
            }
        }

        private void LoadSettings()
        {
            var saveManager = SaveManager.Instance;
            if (saveManager == null) return;

            var settings = saveManager.GetSettings();
            if (settings?.Controls != null)
            {
                steerDeadzone = settings.Controls.SteeringDeadzone;
                steerSensitivity = settings.Controls.SteeringSensitivity;
                invertSteering = settings.Controls.InvertSteering;
            }
        }

        /// <summary>
        /// Gets steering input using InputBindingManager or legacy fallback.
        /// </summary>
        private float GetSteerInput(InputBindingManager bindingManager)
        {
            if (bindingManager != null)
            {
                return bindingManager.GetSteerAxis();
            }

            // Legacy fallback
            return UnityEngine.Input.GetAxis("Horizontal");
        }

        /// <summary>
        /// Gets throttle input using InputBindingManager or legacy fallback.
        /// Supports wheel pedals when in wheel mode.
        /// </summary>
        private float GetThrottleInput(InputBindingManager bindingManager)
        {
            if (bindingManager != null)
            {
                // Use wheel-aware throttle method
                return bindingManager.GetWheelThrottle();
            }

            // Legacy fallback
            float keyboardThrottle = 0f;
            if (UnityEngine.Input.GetKey(KeyCode.W) || UnityEngine.Input.GetKey(KeyCode.UpArrow))
            {
                keyboardThrottle = 1f;
            }

            float gamepadThrottle = math.max(0f, UnityEngine.Input.GetAxis("Vertical"));
            return math.max(keyboardThrottle, gamepadThrottle);
        }

        /// <summary>
        /// Gets brake input using InputBindingManager or legacy fallback.
        /// Supports wheel pedals when in wheel mode.
        /// </summary>
        private float GetBrakeInput(InputBindingManager bindingManager)
        {
            if (bindingManager != null)
            {
                // Use wheel-aware brake method
                return bindingManager.GetWheelBrake();
            }

            // Legacy fallback
            float keyboardBrake = 0f;
            if (UnityEngine.Input.GetKey(KeyCode.S) || UnityEngine.Input.GetKey(KeyCode.DownArrow))
            {
                keyboardBrake = 1f;
            }

            float gamepadBrake = math.max(0f, -UnityEngine.Input.GetAxis("Vertical"));
            return math.max(keyboardBrake, gamepadBrake);
        }

        /// <summary>
        /// Gets handbrake input using InputBindingManager or legacy fallback.
        /// </summary>
        private bool GetHandbrakeInput(InputBindingManager bindingManager)
        {
            if (bindingManager != null)
            {
                return bindingManager.IsActionPressed(InputAction.Handbrake);
            }

            // Legacy fallback
            return UnityEngine.Input.GetButton("Jump") || UnityEngine.Input.GetKey(KeyCode.Space);
        }

        /// <summary>
        /// Processes steering input with deadzone and non-linear sensitivity curve.
        /// Uses exponential curve for fine control at low deflections.
        /// </summary>
        /// <param name="raw">Stick, wheel or key (-1 to 1).</param>
        public static float ShapeSteer(float raw, float deadzone, float exponent, float sensitivity)
        {
            // Apply deadzone
            float deadzoned = ApplyDeadzone(raw, deadzone);

            // Apply non-linear sensitivity curve: sign(x) * |x|^exponent
            // This gives fine control at small deflections, aggressive at full throw
            float curved = math.pow(math.abs(deadzoned), exponent) * sensitivity;

            return math.sign(deadzoned) * math.min(curved, 1f);
        }

        /// <summary>
        /// Applies deadzone to an input value, remapping the remaining range to [0, 1].
        /// </summary>
        private static float ApplyDeadzone(float value, float deadzone)
        {
            float sign = math.sign(value);
            float magnitude = math.abs(value);

            if (magnitude < deadzone)
            {
                return 0f;
            }

            // Remap from [deadzone, 1] to [0, 1]
            float remapped = (magnitude - deadzone) / (1f - deadzone);
            return sign * math.clamp(remapped, 0f, 1f);
        }
    }
}
