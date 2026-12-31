// ============================================================================
// Nightflow - Impact Shake
// How hard a hit shakes the camera, and how that dies away
// ============================================================================

using Unity.Mathematics;

namespace Nightflow.Systems
{
    /// <summary>
    /// Camera shake of a collision or crash. From spec 05: the strength follows
    /// the damage energy of the hit, S = clamp(E_d / E_ref, 0, 1), here with a
    /// floor so that every contact is felt.
    /// </summary>
    public static class ImpactShake
    {
        /// <summary>How far the camera moves at full strength (m).</summary>
        public const float Distance = 0.5f;

        /// <summary>How far it rolls at full strength (rad).</summary>
        public const float Roll = 0.035f;

        /// <summary>How long a hit shakes the camera (s).</summary>
        public const float Duration = 0.3f;

        /// <summary>
        /// How long the end of a run does (s of game time): the slow-motion
        /// impact and the shake phase that follows it.
        /// </summary>
        public const float CrashDuration = Config.GameConstants.CrashImpactDuration
            + Config.GameConstants.CrashShakeDuration;

        private const float DamageScale = 0.04f;       // k_d, as in DamageSystem
        private const float ReferenceEnergy = 40f;     // E_ref: a barrier at ~120 km/h
        private const float MinStrength = 0.25f;

        /// <summary>Strength of a hit (0 to 1).</summary>
        /// <param name="impactSpeed">Closing speed (m/s).</param>
        /// <param name="severity">Severity of what was hit.</param>
        public static float Strength(float impactSpeed, float severity)
        {
            float v = math.max(impactSpeed, 0f);
            float energy = DamageScale * v * v * math.max(severity, 0f);
            return math.lerp(MinStrength, 1f, math.saturate(energy / ReferenceEnergy));
        }

        /// <summary>Share of the strength left (1 at the hit, 0 once it is over).</summary>
        /// <param name="timeLeft">Time left (s).</param>
        /// <param name="duration">How long the shake lasts in all (s).</param>
        public static float Envelope(float timeLeft, float duration)
        {
            float share = math.saturate(timeLeft / math.max(duration, 0.001f));
            return share * share;
        }

        /// <summary>Where the shake is at this time: x and y in -1 to 1, z the roll in -1 to 1.</summary>
        public static float3 Wave(float time)
        {
            return new float3(
                math.sin(time * 91f) * 0.6f + math.sin(time * 57f + 1.3f) * 0.4f,
                math.sin(time * 103f + 0.7f) * 0.6f + math.sin(time * 67f + 2.1f) * 0.4f,
                math.sin(time * 73f + 0.4f));
        }
    }
}
