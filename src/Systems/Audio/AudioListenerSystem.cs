// ============================================================================
// Nightflow - Audio Listener System
// Keeps the ears on the camera
// ============================================================================

using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;
using Nightflow.Components;
using Nightflow.Tags;

namespace Nightflow.Systems.Audio
{
    /// <summary>
    /// The listener sits in the camera and moves with the player's car: camera
    /// shake and pull-back must not bend the pitch of a siren.
    /// </summary>
    [BurstCompile]
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    [UpdateAfter(typeof(VehicleCollisionSystem))]
    public partial struct AudioListenerSystem : ISystem
    {
        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            float3 velocity = float3.zero;
            foreach (var (transform, player) in
                SystemAPI.Query<RefRO<WorldTransform>, RefRO<Velocity>>().WithAll<PlayerVehicleTag>())
            {
                velocity = math.mul(transform.ValueRO.Rotation,
                    new float3(player.ValueRO.Lateral, 0f, player.ValueRO.Forward));
                break;
            }

            foreach (var (listener, camera) in
                SystemAPI.Query<RefRW<AudioListener>, RefRO<CameraState>>())
            {
                listener.ValueRW.Position = camera.ValueRO.Position;
                listener.ValueRW.Velocity = velocity;
            }
        }
    }
}
