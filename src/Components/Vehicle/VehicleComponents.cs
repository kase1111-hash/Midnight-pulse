// ============================================================================
// Nightflow - Unity DOTS Components: Vehicle Control
// ============================================================================

using Unity.Entities;
using Unity.Mathematics;

namespace Nightflow.Components
{
    /// <summary>
    /// Vehicle velocity in world space.
    /// </summary>
    public struct VehicleVelocity : IComponentData
    {
        public float3 Linear;
        public float3 Angular;
    }

    /// <summary>
    /// Raw player input state. Written by InputSystem, read by vehicle systems.
    /// Disabled when Autopilot.Enabled = true.
    /// </summary>
    public struct PlayerInput : IComponentData
    {
        /// <summary>Steering input [-1, 1]. Negative = left, positive = right.</summary>
        public float Steer;

        /// <summary>
        /// The steering sensitivity setting [0.5, 2], already part of Steer. A
        /// key is always at full lock, so what a setting above 1 does for a
        /// keyboard is VehicleDynamics.SteerQuickness. 0 counts as 1.
        /// </summary>
        public float SteerSensitivity;

        /// <summary>Throttle input [0, 1]. Controls acceleration.</summary>
        public float Throttle;

        /// <summary>Brake input [0, 1]. Slows vehicle, ends scoring when > 0.</summary>
        public float Brake;

        /// <summary>Handbrake engaged. Enables drift mechanics, reduces rear traction.</summary>
        public bool Handbrake;
    }

    /// <summary>
    /// Why the autopilot is currently (or was last) engaged.
    /// </summary>
    public enum AutopilotReason : byte
    {
        /// <summary>Autopilot is not engaged.</summary>
        None = 0,

        /// <summary>Attract mode at boot, before the player ever takes the wheel.</summary>
        Boot = 1,

        /// <summary>Engaged by the crash flow after the vehicle reset.</summary>
        Crash = 2,

        /// <summary>Player released all controls for longer than the idle timeout.</summary>
        Idle = 3,

        /// <summary>A menu (main, pause, settings, ...) is open; the car keeps flowing underneath.</summary>
        Menu = 4
    }

    /// <summary>
    /// Autopilot state. When enabled, AutopilotSystem writes PlayerInput so the
    /// vehicle drives itself through the exact same steering/movement pipeline
    /// as the player. Engaged at boot, after crashes, while menus are open, and
    /// after the idle timeout; any control input hands the wheel back.
    /// </summary>
    public struct Autopilot : IComponentData
    {
        /// <summary>Whether autopilot is currently controlling the vehicle.</summary>
        public bool Enabled;

        /// <summary>Target forward speed for autopilot (m/s).</summary>
        public float TargetSpeed;

        /// <summary>
        /// Speed a resumed run still has to get back to (m/s, 0 = none): the one
        /// it was paused at, which the autopilot could not hold in traffic.
        /// </summary>
        public float ResumeSpeed;

        /// <summary>Preferred lane index. -1 = any lane.</summary>
        public int LanePreference;

        /// <summary>Why the autopilot is engaged (None while the player drives).</summary>
        public AutopilotReason Reason;

        /// <summary>
        /// Set by InputSystem every frame: the human moved a control (steer,
        /// throttle, brake or handbrake) above the takeover threshold.
        /// Read by GameStateSystem to hand control back to the player.
        /// </summary>
        public bool HumanInputDetected;

        /// <summary>
        /// The human's steering in that frame (-1 to 1), so that the tap that
        /// takes the wheel already steers.
        /// </summary>
        public float HumanSteer;

        /// <summary>
        /// The human's gas in that frame (0 to 1). It also leads on from the
        /// crash summary to the next run.
        /// </summary>
        public float HumanThrottle;
    }

    /// <summary>
    /// Smoothed steering state. Prevents jerky movement.
    /// Also tracks lane change progress for both player and AI.
    /// </summary>
    public struct SteeringState : IComponentData
    {
        /// <summary>Current actual steering angle (rad).</summary>
        public float CurrentAngle;

        /// <summary>Target steering angle from input (rad).</summary>
        public float TargetAngle;

        /// <summary>Smoothing factor [0, 1]. Higher = slower response.</summary>
        public float Smoothness;

        /// <summary>Whether a lane change is in progress.</summary>
        public bool ChangingLanes;

        /// <summary>Timer for lane change progress.</summary>
        public float LaneChangeTimer;

        /// <summary>Duration of lane change (speed-dependent).</summary>
        public float LaneChangeDuration;

        /// <summary>Direction of lane change: -1 = left, +1 = right.</summary>
        public int LaneChangeDir;

        /// <summary>
        /// Programmatic lane change request (set by AutopilotSystem).
        /// Consumed by SteeringSystem the next time it runs, which starts it
        /// unless somebody is in the way (WayThrough.BlocksChange) and gives it
        /// the autopilot's lane-change time; a refused request is simply made
        /// again by AutopilotSystem the next frame.
        /// </summary>
        public bool LaneChangeRequested;

        /// <summary>Requested lane change direction: -1 = left, +1 = right.</summary>
        public int LaneChangeDirection;

        /// <summary>
        /// True while the car is on its way back to CurrentLane, because the
        /// driver has steered the other way. That alone never changes
        /// CurrentLane/TargetLane, so lane-based logic (risk events, traffic,
        /// forks) never sees a lane the car didn't reach.
        /// </summary>
        public bool LaneChangeAborting;

        /// <summary>
        /// The player steers this lane change (PlayerSteering): the wheel moves
        /// the car, not LaneChangeTimer and LaneChangeDuration.
        /// </summary>
        public bool Steered;

        /// <summary>
        /// Lane a steered change ends in, or the car waits to get to; may be
        /// further on than TargetLane.
        /// </summary>
        public int GoalLane;

        /// <summary>Way the player holds the wheel past the lane-change threshold: -1, 0, +1.</summary>
        public int WheelDirection;

        /// <summary>
        /// Way the player wants to go while no lane change is under way: held on,
        /// or waiting for room. -1, 0, +1.
        /// </summary>
        public int WishDirection;

        /// <summary>How much longer the player's last press waits for its lane change (s).</summary>
        public float PressLeft;

        /// <summary>Furthest the wheel was turned in that press (0 to 1).</summary>
        public float PressStrength;

        /// <summary>Time since the player's last press (s).</summary>
        public float SincePress;

        /// <summary>Time since the car last had to wait for room on the way the player wants (s).</summary>
        public float SinceWait;

        /// <summary>
        /// How much of the road on the left and on the right others take up (m,
        /// from PlayerSteering.MaxRoadOffset inwards). The car stops short of it.
        /// </summary>
        public float2 Taken;

        /// <summary>
        /// How far beside the middle of its lane the car rests, to make room for
        /// an emergency vehicle (m, + = right). Set by LaneMagnetismSystem.
        /// </summary>
        public float Yield;
    }

    /// <summary>
    /// Active lane change transition state.
    /// Uses smoothstep interpolation: λ(t) = 3t² - 2t³
    /// </summary>
    public struct LaneTransition : IComponentData
    {
        /// <summary>Whether a lane change is in progress.</summary>
        public bool Active;

        /// <summary>Entity reference to source lane.</summary>
        public Entity FromLane;

        /// <summary>Entity reference to target lane.</summary>
        public Entity ToLane;

        /// <summary>Transition progress [0, 1]. 0 = at FromLane, 1 = at ToLane.</summary>
        public float Progress;

        /// <summary>Total duration of transition (seconds). Speed-dependent.</summary>
        public float Duration;

        /// <summary>Direction of change. -1 = left, +1 = right.</summary>
        public int Direction;
    }

    /// <summary>
    /// Drift and yaw state for handbrake mechanics.
    /// </summary>
    public struct DriftState : IComponentData
    {
        /// <summary>Current yaw offset from lane direction (rad).</summary>
        public float YawOffset;

        /// <summary>Current yaw rate (rad/s).</summary>
        public float YawRate;

        /// <summary>Current slip angle (rad). β = ψ - arctan(v_l/v_f)</summary>
        public float SlipAngle;

        /// <summary>Whether currently in drift state (handbrake recently used).</summary>
        public bool IsDrifting;
    }

    /// <summary>
    /// How hard the player car's tyres are working. Written by
    /// LaneMagnetismSystem every frame; read by VehicleMovementSystem (the rear
    /// steps out past the limit), the camera (shake), audio (squeal) and the
    /// HUD (traction warning). See VehicleDynamics for the model.
    /// </summary>
    public struct TractionState : IComponentData
    {
        /// <summary>Smoothed tyre load / grip: 0 cruising, 1 at the limit, above 1 sliding.</summary>
        public float Usage;

        /// <summary>Grip available this frame (m/s^2); falls as the car goes faster.</summary>
        public float Grip;

        /// <summary>What following the road's curve asks of the tyres (m/s^2, + = right), see VehicleDynamics.CurveAcceleration.</summary>
        public float CurveAccel;

        /// <summary>Direction of the lateral load (-1 left, 0, +1 right): the way the rear steps out.</summary>
        public float LoadDirection;

        /// <summary>Seconds the tyres have been continuously past the limit.</summary>
        public float SlideTime;

        /// <summary>True while Usage is above 1.</summary>
        public bool Sliding;
    }

    /// <summary>
    /// Speed tier for scoring and visual effects.
    /// </summary>
    public struct SpeedTier : IComponentData
    {
        /// <summary>Current tier: 0 = Cruise (1x), 1 = Fast (1.5x), 2 = Boosted (2.5x)</summary>
        public int Tier;

        /// <summary>Current speed multiplier based on tier.</summary>
        public float Multiplier;
    }
}
