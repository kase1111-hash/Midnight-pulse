// Nightflow - Game Constants
// Centralized constants to avoid magic numbers and duplicated values

using Unity.Mathematics;

namespace Nightflow.Config
{
    /// <summary>
    /// Centralized game constants used across multiple systems.
    /// This ensures consistency and makes tuning easier.
    /// </summary>
    public static class GameConstants
    {
        #region Lane & Road Geometry

        /// <summary>
        /// Width of each lane in meters.
        /// Used by: TrackGeneration, Traffic, Steering, LaneMagnetism, Hazards, etc.
        /// </summary>
        public const float LaneWidth = 3.6f;

        /// <summary>
        /// Default number of lanes on the freeway.
        /// </summary>
        public const int DefaultNumLanes = 4;

        /// <summary>
        /// Total road width (LaneWidth * DefaultNumLanes).
        /// </summary>
        public const float RoadWidth = LaneWidth * DefaultNumLanes;

        #endregion

        #region Vehicle Physics

        /// <summary>
        /// Minimum forward speed in m/s.
        /// CRITICAL: Spins never stall the run - forward velocity is always maintained.
        /// </summary>
        public const float MinForwardSpeed = 8f;

        /// <summary>
        /// Reference "fast" speed in m/s (~290 km/h). This is NOT a cap: there
        /// is no top speed in any mode, the run's momentum keeps building until
        /// the driver loses control (see VehicleDynamics). Spawn fairness and
        /// traffic tuning use it as their floor so early-run tuning is unchanged.
        /// </summary>
        public const float MaxForwardSpeed = 80f;

        /// <summary>
        /// Sanity bound for recorded speeds (m/s, ~1440 km/h). Far beyond any
        /// survivable run (grip halves at 140 m/s), used only to reject corrupt
        /// or tampered save data.
        /// </summary>
        public const float MaxPlausibleSpeed = 400f;

        /// <summary>
        /// Maximum vehicle damage before crash.
        /// </summary>
        public const float MaxDamage = 100f;

        #endregion

        #region Track Generation

        /// <summary>
        /// Unit for stretches of road, in meters: how much of it there is (below)
        /// and how long a perfect one is. The pieces it is built of are shorter,
        /// see RoadPlan.
        /// </summary>
        public const float SegmentLength = 200f;

        /// <summary>
        /// Road there always is ahead of the player, in SegmentLength.
        /// </summary>
        public const int SegmentsAhead = 5;

        /// <summary>
        /// Road that is kept behind the player, in SegmentLength.
        /// </summary>
        public const int SegmentsBehind = 2;

        #endregion

        #region Unit Conversions

        /// <summary>
        /// Conversion factor from m/s to km/h.
        /// </summary>
        public const float MsToKmh = 3.6f;

        /// <summary>
        /// Conversion factor from m/s to mph.
        /// </summary>
        public const float MsToMph = 2.237f;

        /// <summary>
        /// Conversion factor from km/h to m/s.
        /// </summary>
        public const float KmhToMs = 1f / 3.6f;

        #endregion

        #region Damage System

        /// <summary>
        /// Default severity for damage calculations.
        /// </summary>
        public const float DefaultDamageSeverity = 0.3f;

        /// <summary>
        /// Fallback severity when no specific value is provided.
        /// </summary>
        public const float FallbackDamageSeverity = 0.25f;

        /// <summary>
        /// Default mass factor for impulse calculations.
        /// </summary>
        public const float DefaultMassFactor = 0.3f;

        #endregion

        #region Risk & Impulse

        /// <summary>
        /// Base risk multiplier cap.
        /// </summary>
        public const float BaseRiskCap = 2f;

        /// <summary>
        /// Minimum risk multiplier cap.
        /// </summary>
        public const float MinRiskCap = 0.5f;

        /// <summary>
        /// Minimum rebuild rate after damage.
        /// </summary>
        public const float MinRebuildRate = 0.3f;

        #endregion

        #region UI Parameters

        /// <summary>
        /// Score display smoothing factor.
        /// </summary>
        public const float ScoreDisplaySmoothing = 8f;

        /// <summary>
        /// Warning flash rate in Hz.
        /// </summary>
        public const float WarningFlashRate = 4f;

        #endregion

        #region Crash System Timing

        /// <summary>
        /// Time in seconds after crash before autopilot engages.
        /// </summary>
        public const float CrashFadeToAutopilotTime = 1.5f;

        /// <summary>
        /// Default autopilot target speed after crash (m/s).
        /// </summary>
        public const float AutopilotRecoverySpeed = 20f;

        /// <summary>
        /// Flash-in duration in seconds.
        /// </summary>
        public const float CrashFlashInDuration = 0.05f;

        /// <summary>
        /// Flash hold duration in seconds.
        /// </summary>
        public const float CrashFlashHoldDuration = 0.08f;

        /// <summary>
        /// Flash fade-out duration in seconds.
        /// </summary>
        public const float CrashFlashFadeOutDuration = 0.4f;

        #endregion

        #region Game Flow (Pilot Handoff, Crash Flow, Menus)

        /// <summary>
        /// Seconds without any control input before the autopilot takes the
        /// wheel back and the run is suspended (attract mode). Long enough that
        /// a player riding the momentum down a clear straight (the pace carries
        /// the car and lane magnetism holds the lane, so no input is needed)
        /// isn't mistaken for one who walked away.
        /// </summary>
        public const float IdleTimeoutForAutopilot = 15f;

        /// <summary>
        /// Minimum processed input magnitude (after deadzone) that counts as the
        /// player "moving the controls" and taking over from the autopilot.
        /// </summary>
        public const float AutopilotTakeoverThreshold = 0.05f;

        /// <summary>
        /// Deceleration applied to a crashed vehicle while the crash sequence
        /// plays (1/s, exponential). The car coasts; it never stops.
        /// </summary>
        public const float CrashCoastDrag = 0.6f;

        /// <summary>Crash flow: impact slow-motion phase length (s).</summary>
        public const float CrashImpactDuration = 0.3f;

        /// <summary>Crash flow: extended screen-shake phase length (s).</summary>
        public const float CrashShakeDuration = 0.5f;

        /// <summary>Crash flow: fade-to-black length (s).</summary>
        public const float CrashFadeOutDuration = 0.8f;

        /// <summary>Crash flow: minimum time the score summary stays up (s).</summary>
        public const float CrashSummaryMinDuration = 2f;

        /// <summary>Crash flow: summary auto-dismisses after this long (s).</summary>
        public const float CrashSummaryAutoDismissDuration = 7f;

        /// <summary>Crash flow: vehicle reset phase length (s).</summary>
        public const float CrashResetDuration = 0.3f;

        /// <summary>Crash flow: fade-back-in length (s).</summary>
        public const float CrashFadeInDuration = 0.5f;

        /// <summary>Slow-motion time scale during the impact phase (applied by TimeScaleDriver).</summary>
        public const float CrashSlowMotionScale = 0.3f;

        /// <summary>Seconds after unpausing before the game can be paused again.</summary>
        public const float PauseCooldownDuration = 5f;

        /// <summary>Default lane magnetism strength for the player vehicle.</summary>
        public const float DefaultMagnetStrength = 1f;

        #endregion

        #region Helper Methods

        /// <summary>
        /// Converts speed from m/s to km/h.
        /// </summary>
        public static float ToKmh(float metersPerSecond)
        {
            return metersPerSecond * MsToKmh;
        }

        /// <summary>
        /// Converts speed from m/s to mph.
        /// </summary>
        public static float ToMph(float metersPerSecond)
        {
            return metersPerSecond * MsToMph;
        }

        /// <summary>
        /// Converts speed from km/h to m/s.
        /// </summary>
        public static float FromKmh(float kmh)
        {
            return kmh * KmhToMs;
        }

        /// <summary>
        /// Gets the center X position for a lane (0-indexed).
        /// </summary>
        public static float GetLaneCenterX(int laneIndex, int numLanes = DefaultNumLanes)
        {
            float roadCenter = 0f;
            float leftEdge = roadCenter - (numLanes * LaneWidth * 0.5f);
            return leftEdge + (laneIndex + 0.5f) * LaneWidth;
        }

        #endregion
    }
}
