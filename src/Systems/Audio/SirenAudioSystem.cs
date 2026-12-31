// ============================================================================
// Nightflow - Siren Audio System
// Emergency vehicle sirens with doppler effect
// ============================================================================

using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;
using Nightflow.Components;
using Nightflow.Tags;

namespace Nightflow.Systems.Audio
{
    /// <summary>
    /// Loudness and pitch of every siren. The wail itself is in the recording;
    /// here it only gets the Doppler shift, exaggerated so that a siren going by
    /// really drops.
    /// </summary>
    [BurstCompile]
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    [UpdateAfter(typeof(AudioListenerSystem))]
    public partial struct SirenAudioSystem : ISystem
    {
        // Used if the audio config leaves them at zero
        private const float DefaultMaxDistance = 300f;    // m
        private const float DefaultSpeedOfSound = 343f;   // m/s
        private const float DefaultDopplerScale = 2f;

        // The siren is down to a third at this distance (m)
        private const float HalfwayDistance = 25f;
        private const float FadeDistance = 80f;

        private const float PitchSmoothing = 8f;          // 1/s

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            if (!SystemAPI.TryGetSingleton(out AudioListener listener) ||
                !SystemAPI.TryGetSingleton(out AudioConfig config))
                return;

            float maxDistance = config.MaxDistance > 0f ? config.MaxDistance : DefaultMaxDistance;
            float speedOfSound = config.SpeedOfSound > 0f ? config.SpeedOfSound : DefaultSpeedOfSound;
            float dopplerScale = config.DopplerScale > 0f ? config.DopplerScale : DefaultDopplerScale;
            float blend = VehicleDynamics.Damp(PitchSmoothing, SystemAPI.Time.DeltaTime);

            foreach (var (siren, transform, velocity) in
                SystemAPI.Query<RefRW<SirenAudio>, RefRO<WorldTransform>, RefRO<Velocity>>()
                    .WithAll<EmergencyVehicleTag>())
            {
                bool fresh = siren.ValueRO.DopplerShift <= 0f;

                float3 position = transform.ValueRO.Position;
                float3 toListener = listener.Position - position;
                float distance = math.length(toListener);
                float3 motion = math.mul(transform.ValueRO.Rotation,
                    new float3(velocity.ValueRO.Lateral, 0f, velocity.ValueRO.Forward));
                float approach = math.dot(motion - listener.Velocity, math.normalizesafe(toListener));

                siren.ValueRW.Position = position;
                siren.ValueRW.Distance = distance;
                siren.ValueRW.RelativeVelocity = approach;

                float pitch = DopplerPitch(approach, speedOfSound, dopplerScale);
                siren.ValueRW.DopplerShift = fresh ? pitch : math.lerp(siren.ValueRO.DopplerShift, pitch, blend);
                siren.ValueRW.Volume = siren.ValueRO.IsActive ? Loudness(distance, maxDistance) : 0f;
            }
        }

        /// <summary>
        /// Pitch of something that comes closer at the given speed (m/s), or
        /// moves away at it if negative.
        /// </summary>
        public static float DopplerPitch(float approach, float speedOfSound, float scale)
        {
            return math.clamp(1f + approach / speedOfSound * scale, 0.7f, 1.4f);
        }

        /// <summary>
        /// Volume over distance: softer than nature, so that a siren is heard
        /// well before the car behind it is there, and gone at maxDistance.
        /// </summary>
        public static float Loudness(float distance, float maxDistance)
        {
            float near = 1f / (1f + distance / HalfwayDistance);
            return near * math.sqrt(near) * math.saturate((maxDistance - distance) / FadeDistance);
        }
    }
}
