// ============================================================================
// Nightflow - Unity DOTS Components: Signaling & Presentation
// ============================================================================

using Unity.Entities;
using Unity.Mathematics;

namespace Nightflow.Components
{
    /// <summary>
    /// Light emitter for dynamic lighting effects.
    /// </summary>
    public struct LightEmitter : IComponentData
    {
        /// <summary>Light color (RGB, 0-1 range).</summary>
        public float3 Color;

        /// <summary>Light intensity multiplier.</summary>
        public float Intensity;

        /// <summary>Light radius/range (m).</summary>
        public float Radius;

        /// <summary>Whether light strobes on/off.</summary>
        public bool Strobe;

        /// <summary>Strobe rate (Hz). Increases with urgency for emergencies.</summary>
        public float StrobeRate;

        /// <summary>Current strobe phase [0, 1].</summary>
        public float StrobePhase;
    }

    /// <summary>
    /// Off-screen threat indicator signal.
    /// </summary>
    public struct OffscreenSignal : IComponentData
    {
        /// <summary>Screen-space direction to threat (normalized).</summary>
        public float2 Direction;

        /// <summary>Urgency level [0, 1]. Affects intensity and strobe rate.</summary>
        public float Urgency;

        /// <summary>Type of threat being signaled.</summary>
        public OffscreenSignalType Type;

        /// <summary>Whether signal is currently active.</summary>
        public bool Active;

        /// <summary>Distance to threat (m).</summary>
        public float Distance;

        /// <summary>Screen-space position for UI rendering.</summary>
        public float2 ScreenPosition;

        /// <summary>Current pulse animation phase [0, 1].</summary>
        public float PulsePhase;

        /// <summary>Signal color (RGBA).</summary>
        public float4 Color;
    }

    /// <summary>
    /// Types of off-screen threats.
    /// </summary>
    public enum OffscreenSignalType : byte
    {
        None = 0,
        CrashedVehicleAhead = 1,    // Red/blue strobe
        EmergencyBehind = 2          // Red/white strobe
    }

    /// <summary>
    /// Simple replay recording/playback state for signaling.
    /// Note: Full replay state is in ReplayComponents.cs
    /// </summary>
    public struct SignalingReplayState : IComponentData
    {
        /// <summary>Whether currently recording.</summary>
        public bool Recording;

        /// <summary>Whether currently playing back.</summary>
        public bool Playing;

        /// <summary>Current timestamp in replay (seconds).</summary>
        public float Timestamp;

        /// <summary>Total replay duration (seconds).</summary>
        public float Duration;

        /// <summary>Global seed used for this run (for deterministic replay).</summary>
        public uint GlobalSeed;
    }

    /// <summary>
    /// Camera rig state for chase camera.
    /// Contains world-space position/rotation and follow parameters.
    /// Updated by CameraSystem, read by CameraSyncBridge.
    /// </summary>
    public struct CameraState : IComponentData
    {
        /// <summary>Current camera world position.</summary>
        public float3 Position;

        /// <summary>Current camera rotation.</summary>
        public quaternion Rotation;

        /// <summary>Current field of view (degrees).</summary>
        public float FOV;

        /// <summary>Current follow distance behind vehicle (m).</summary>
        public float FollowDistance;

        /// <summary>Current follow height above vehicle (m).</summary>
        public float FollowHeight;

        /// <summary>Current lateral offset from vehicle center (m).</summary>
        public float LateralOffset;

        /// <summary>Current camera roll angle (radians).</summary>
        public float Roll;

        /// <summary>Current camera mode (Follow, Drift, Crash, Replay).</summary>
        public CameraMode Mode;

        /// <summary>
        /// Extra follow distance requested by environment systems (fork pull-back).
        /// Applied and decayed toward zero by CameraSystem every frame.
        /// </summary>
        public float DistanceOffset;

        /// <summary>
        /// Extra world-space positional offset (overpass elevation follow).
        /// Written by OverpassSystem, applied by CameraSystem.
        /// </summary>
        public float3 TargetOffset;

        /// <summary>
        /// FOV adjustment (degrees, negative = squeeze) requested this frame
        /// by environment systems (tunnel entry). Consumed and cleared by CameraSystem.
        /// </summary>
        public float FOVOffset;

        /// <summary>
        /// Camera yaw relative to the vehicle heading (radians), e.g. drift whip.
        /// Written by CameraSystem for screen-space signaling.
        /// </summary>
        public float YawOffset;
    }

    /// <summary>
    /// The player's camera settings, written by SaveManager and read by
    /// CameraSystem.
    /// </summary>
    public struct CameraSettings : IComponentData
    {
        /// <summary>Strength of everything that shakes the picture: 0 (off) to 1.</summary>
        public float ShakeScale;
    }

    /// <summary>
    /// Camera behavior modes.
    /// </summary>
    public enum CameraMode : byte
    {
        Follow = 0,
        Drift = 1,
        Crash = 2,
        Replay = 3
    }

    /// <summary>
    /// Hazard entity definition.
    /// </summary>
    public struct Hazard : IComponentData
    {
        /// <summary>Hazard type.</summary>
        public HazardType Type;

        /// <summary>Severity [0, 1]. Affects damage and impulse.</summary>
        public float Severity;

        /// <summary>Mass factor [0, 1]. Affects impulse calculations.</summary>
        public float MassFactor;

        /// <summary>Whether this hazard has been hit.</summary>
        public bool Hit;

        /// <summary>
        /// Lane the hazard sits in (0 = leftmost). Stored at spawn because the
        /// road curves away from world x, so it can't be recovered from position.
        /// </summary>
        public int Lane;

        /// <summary>Where it lies across the road (m from the centre line, + = right).</summary>
        public float LateralOffset;

        /// <summary>Half the room it takes up across and along the road, the way it lies (m).</summary>
        public float2 HalfSize;
    }

    /// <summary>
    /// Types of road hazards.
    /// </summary>
    public enum HazardType : byte
    {
        LooseTire = 0,      // Severity 0.2, Cosmetic
        Debris = 1,          // Severity 0.4, Mechanical
        Cone = 2,            // Severity 0.3, Cosmetic
        Barrier = 3,         // Severity 0.9, Lethal
        CrashedCar = 4       // Severity 1.0, Lethal
    }

    /// <summary>
    /// Damage type classification for hazards.
    /// </summary>
    public enum DamageType : byte
    {
        Cosmetic = 0,    // Visual only, minor handling effect
        Mechanical = 1,  // Handling degradation
        Lethal = 2       // Can cause immediate crash at speed
    }
}
