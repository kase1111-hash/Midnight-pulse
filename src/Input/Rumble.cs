// ============================================================================
// Nightflow - Rumble
// What a gamepad's motors do for what happens to the car
// ============================================================================

using Unity.Mathematics;
using Nightflow.Systems;

namespace Nightflow.Input
{
    /// <summary>
    /// Mixes the vibration of a gamepad: a jolt for every hit, a long one when
    /// the run ends, and a buzz as the tyres near their grip limit, so that the
    /// edge can be felt before the car lets go.
    ///
    /// A pad has two motors: a strong, slow one for blows and a weak, fast one
    /// for texture.
    /// </summary>
    public struct Rumble
    {
        private const float HitSeconds = 0.25f;
        private const float CrashSeconds = 0.9f;

        // Tyre usage (1 = at the limit) where the buzz begins and where it is full
        private const float TyresStart = 0.85f;
        private const float TyresFull = 1.4f;
        private const float TyresWeak = 0.6f;
        private const float TyresStrong = 0.25f;
        private const float DriftWeak = 0.35f;

        private float _jolt;
        private float _joltLeft;
        private float _joltSeconds;

        /// <summary>The strong, slow motor (0 to 1).</summary>
        public float Strong { get; private set; }

        /// <summary>The weak, fast motor (0 to 1).</summary>
        public float Weak { get; private set; }

        /// <summary>A hit (0 to 1, see ImpactShake.Strength).</summary>
        public void Hit(float strength)
        {
            StartJolt(math.saturate(strength), HitSeconds);
        }

        /// <summary>The end of the run.</summary>
        public void Crash()
        {
            StartJolt(1f, CrashSeconds);
        }

        /// <summary>Stand still.</summary>
        public void Stop()
        {
            this = default;
        }

        /// <summary>One frame.</summary>
        /// <param name="tyreUsage">Load on the tyres (1 = at the grip limit).</param>
        /// <param name="drifting">Whether the car is in a handbrake drift.</param>
        /// <param name="intensity">The player's setting (0 to 1).</param>
        /// <param name="deltaTime">Real time since the last frame (s).</param>
        public void Step(float tyreUsage, bool drifting, float intensity, float deltaTime)
        {
            float jolt = _jolt * ImpactShake.Envelope(_joltLeft, _joltSeconds);
            _joltLeft = math.max(0f, _joltLeft - math.max(deltaTime, 0f));

            float edge = math.saturate((tyreUsage - TyresStart) / (TyresFull - TyresStart));
            float weak = math.max(edge * TyresWeak, drifting ? DriftWeak : 0f);

            float scale = math.saturate(intensity);
            Strong = math.saturate(math.max(jolt, edge * TyresStrong)) * scale;
            Weak = math.saturate(math.max(jolt * 0.7f, weak)) * scale;
        }

        // A weaker blow never cuts a stronger one short
        private void StartJolt(float strength, float seconds)
        {
            if (strength <= _jolt * ImpactShake.Envelope(_joltLeft, _joltSeconds))
                return;
            _jolt = strength;
            _joltSeconds = seconds;
            _joltLeft = seconds;
        }
    }
}
