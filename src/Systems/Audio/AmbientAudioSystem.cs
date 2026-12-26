// ============================================================================
// Nightflow - Ambient Audio System
// Night air, distant traffic and tunnels
// ============================================================================

using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;
using Nightflow.Components;

namespace Nightflow.Systems.Audio
{
    /// <summary>
    /// Fades the background layers with the road: open sky outside, the hum of
    /// the tube in a tunnel, and a taste of it under an overpass. The zone comes
    /// from AudioSystem.
    /// </summary>
    [BurstCompile]
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    public partial struct AmbientAudioSystem : ISystem
    {
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<AudioState>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            float echo = Enclosure(SystemAPI.GetSingleton<AudioState>().ReverbMix);

            foreach (var ambient in SystemAPI.Query<RefRW<AmbientAudio>>())
            {
                ambient.ValueRW.Echo = echo;
                ambient.ValueRW.OpenRoadVolume = 1f - 0.9f * echo;
                ambient.ValueRW.DistantTrafficVolume = 1f - 0.8f * echo;
                ambient.ValueRW.TunnelVolume = echo * echo;
            }
        }

        /// <summary>
        /// How enclosed the road is, from the echo of its zone: 0 under the open
        /// sky, 1 in a tunnel.
        /// </summary>
        public static float Enclosure(float reverbMix)
        {
            return math.saturate((reverbMix - AudioSystem.OpenRoadReverbMix) /
                                 (AudioSystem.TunnelReverbMix - AudioSystem.OpenRoadReverbMix));
        }
    }
}
