// ============================================================================
// Nightflow - Audio System
// Execution Order: 4 (Presentation Group)
// ============================================================================

using Unity.Entities;
using Unity.Burst;
using Unity.Mathematics;
using Nightflow.Components;
using Nightflow.Tags;

namespace Nightflow.Systems
{
    /// <summary>
    /// Works out how the road the player is on should echo.
    ///
    /// From spec:
    /// - Environment: Reverb zones (tunnel boomy, overpass ringing, open dry)
    ///
    /// The sounds themselves are worked out by the systems in Systems/Audio and
    /// played by AudioManager.
    /// </summary>
    [BurstCompile]
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    [UpdateAfter(typeof(LightingSystem))]
    public partial struct AudioSystem : ISystem
    {
        // Reverb zones
        public const float TunnelReverbMix = 0.7f;
        private const float TunnelReverbDecay = 2.5f;
        private const float OverpassReverbMix = 0.4f;
        private const float OverpassReverbDecay = 1.2f;
        public const float OpenRoadReverbMix = 0.1f;
        private const float OpenRoadReverbDecay = 0.3f;

        // Entering a tunnel is heard over the first car lengths (1/s)
        private const float ZoneSmoothing = 4f;

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            float blend = VehicleDynamics.Damp(ZoneSmoothing, SystemAPI.Time.DeltaTime);

            float playerZ = 0f;
            foreach (var transform in SystemAPI.Query<RefRO<WorldTransform>>().WithAll<PlayerVehicleTag>())
            {
                playerZ = transform.ValueRO.Position.z;
                break;
            }

            // Detect current zone based on track segment type
            ReverbZoneType currentZone = ReverbZoneType.OpenRoad;
            float reverbMix = OpenRoadReverbMix;
            float reverbDecay = OpenRoadReverbDecay;

            foreach (var segment in SystemAPI.Query<RefRO<TrackSegment>>().WithAll<TrackSegmentTag>())
            {
                if (playerZ < segment.ValueRO.StartZ || playerZ > segment.ValueRO.EndZ)
                    continue;

                // Type 0 = straight, 1 = curve, 2 = tunnel, 3 = overpass
                if (segment.ValueRO.Type == 2)
                {
                    currentZone = ReverbZoneType.Tunnel;
                    reverbMix = TunnelReverbMix;
                    reverbDecay = TunnelReverbDecay;
                }
                else if (segment.ValueRO.Type == 3)
                {
                    currentZone = ReverbZoneType.Overpass;
                    reverbMix = OverpassReverbMix;
                    reverbDecay = OverpassReverbDecay;
                }
                break;
            }

            foreach (var audioState in SystemAPI.Query<RefRW<AudioState>>())
            {
                audioState.ValueRW.CurrentZone = currentZone;
                audioState.ValueRW.ReverbMix = math.lerp(audioState.ValueRO.ReverbMix, reverbMix, blend);
                audioState.ValueRW.ReverbDecay = math.lerp(audioState.ValueRO.ReverbDecay, reverbDecay, blend);
            }
        }
    }
}
