// ============================================================================
// Nightflow - Streetlight Spawn System
// Spawns light fixture entities along freshly generated track segments:
// sodium streetlights on open road, fluorescent strips in tunnels.
// Culls fixtures behind the player alongside segment culling.
// ============================================================================

using Unity.Entities;
using Unity.Burst;
using Unity.Mathematics;
using Unity.Collections;
using Nightflow.Components;
using Nightflow.Buffers;
using Nightflow.Tags;
using Nightflow.Utilities;
using Nightflow.Config;

namespace Nightflow.Systems
{
    /// <summary>
    /// Marker added to track segments once their light fixtures exist.
    /// </summary>
    public struct SegmentLightsSpawned : IComponentData { }

    /// <summary>
    /// Creates LightSource entities (streetlights, tunnel lights) for each
    /// new track segment. ProceduralLightMeshSystem generates their meshes
    /// and ProceduralMeshRenderer draws them - together they provide the
    /// "driving past city lights" pools of glow along the freeway.
    /// </summary>
    [BurstCompile]
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    [UpdateAfter(typeof(TrackGenerationSystem))]
    public partial struct StreetlightSpawnSystem : ISystem
    {
        // Streetlight placement
        private const int DashesPerStreetlight = 4;        // 43 m, on alternating sides
        private const float RoadsideOffset = 1.2f;         // beyond road edge (m)
        private const float PoleHeight = 8f;
        private const float ArmLength = 2.5f;

        // Tunnel light placement
        private const int DashesPerTunnelLight = 2;        // 22 m
        private const float TunnelCeilingHeight = 6f;      // matches TrackGenerationSystem.TunnelHeight
        private const float TunnelLightDrop = 0.3f;        // below ceiling

        // Emission
        private static readonly float3 SodiumColor = new float3(1f, 0.82f, 0.5f);
        private static readonly float3 FluorescentColor = new float3(0.9f, 0.95f, 1f);

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<TrackSegmentTag>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            // Player position drives culling (same rule as track segments)
            float playerZ = 0f;
            foreach (var transform in SystemAPI.Query<RefRO<WorldTransform>>().WithAll<PlayerVehicleTag>())
            {
                playerZ = transform.ValueRO.Position.z;
                break;
            }

            var ecb = new EntityCommandBuffer(Allocator.Temp);

            try
            {
                // =========================================================
                // Spawn fixtures for segments that don't have them yet
                // =========================================================

                foreach (var (segment, spline, entity) in
                    SystemAPI.Query<RefRO<TrackSegment>, RefRO<HermiteSpline>>()
                        .WithAll<TrackSegmentTag>()
                        .WithNone<SegmentLightsSpawned>()
                        .WithEntityAccess())
                {
                    bool isTunnel = SystemAPI.HasComponent<TunnelData>(entity);

                    if (isTunnel)
                    {
                        SpawnTunnelLights(ref ecb, spline.ValueRO, segment.ValueRO);
                    }
                    else
                    {
                        SpawnStreetlights(ref ecb, spline.ValueRO, segment.ValueRO);
                    }

                    ecb.AddComponent<SegmentLightsSpawned>(entity);
                }

                // =========================================================
                // Cull fixtures behind the player
                // =========================================================

                float cullZ = playerZ - GameConstants.SegmentsBehind * GameConstants.SegmentLength;

                foreach (var (transform, entity) in
                    SystemAPI.Query<RefRO<WorldTransform>>()
                        .WithAll<LightSourceTag>()
                        .WithEntityAccess())
                {
                    if (transform.ValueRO.Position.z < cullZ)
                    {
                        ecb.DestroyEntity(entity);
                    }
                }

                ecb.Playback(state.EntityManager);
            }
            finally
            {
                ecb.Dispose();
            }
        }

        /// <summary>
        /// Sodium streetlights on alternating road sides, arms toward the road.
        /// </summary>
        private void SpawnStreetlights(ref EntityCommandBuffer ecb, in HermiteSpline spline, in TrackSegment segment)
        {
            float sideOffset = GameConstants.RoadWidth * 0.5f + RoadsideOffset;
            int dashes = GetDashCount(segment);

            for (int i = 0; i < dashes; i++)
            {
                // Counted from the start of the road, so that spacing and sides
                // carry on where the next segment starts
                int dash = segment.FirstDash + i;
                if (dash % DashesPerStreetlight != 0)
                    continue;

                SplineUtilities.BuildFrameAtT(
                    spline.P0, spline.T0, spline.P1, spline.T1, (i + 0.5f) / dashes,
                    out float3 position, out float3 forward, out float3 right, out _);

                bool leftSide = dash / DashesPerStreetlight % 2 == 0;
                float side = leftSide ? -1f : 1f;
                float3 basePos = position + right * (side * sideOffset);

                // Streetlight mesh extends its arm along local +X; aim +X at
                // the road: left poles face forward, right poles face back.
                // They stand upright, however the road climbs and leans
                var level = new float3(forward.x, 0f, forward.z);
                quaternion rotation = quaternion.LookRotationSafe(leftSide ? level : -level, math.up());

                Entity fixture = CreateFixture(ref ecb, basePos, rotation,
                    fixtureType: 0, SodiumColor, intensity: 2f, radius: 25f);

                // Enables distance-LOD intensity in WireframeRenderSystem
                ecb.AddComponent(fixture, new Streetlight
                {
                    Color = SodiumColor,
                    Intensity = 2f,
                    Height = PoleHeight,
                    Radius = 25f,
                    Side = leftSide ? -1 : 1
                });
            }
        }

        /// <summary>
        /// Fluorescent strips along the tunnel ceiling.
        /// </summary>
        private void SpawnTunnelLights(ref EntityCommandBuffer ecb, in HermiteSpline spline, in TrackSegment segment)
        {
            int dashes = GetDashCount(segment);

            for (int i = 0; i < dashes; i++)
            {
                if ((segment.FirstDash + i) % DashesPerTunnelLight != 0)
                    continue;

                SplineUtilities.BuildFrameAtT(
                    spline.P0, spline.T0, spline.P1, spline.T1, (i + 0.5f) / dashes,
                    out float3 position, out float3 forward, out float3 right, out float3 up);

                float3 lightPos = position + up * (TunnelCeilingHeight - TunnelLightDrop);
                quaternion rotation = quaternion.LookRotationSafe(forward, up);

                CreateFixture(ref ecb, lightPos, rotation,
                    fixtureType: 1, FluorescentColor, intensity: 1.5f, radius: 15f);
            }
        }

        private static int GetDashCount(in TrackSegment segment)
        {
            return math.max(1, (int)math.round(segment.Length / RoadGrid.DashSpacing));
        }

        private Entity CreateFixture(ref EntityCommandBuffer ecb, float3 position, quaternion rotation,
            int fixtureType, float3 color, float intensity, float radius)
        {
            Entity fixture = ecb.CreateEntity();

            ecb.AddComponent<LightSourceTag>(fixture);
            ecb.AddComponent(fixture, new WorldTransform
            {
                Position = position,
                Rotation = rotation
            });
            ecb.AddComponent(fixture, new LightEmitter
            {
                Color = color,
                Intensity = intensity,
                Radius = radius,
                Strobe = false,
                StrobeRate = 0f,
                StrobePhase = 0f
            });
            ecb.AddComponent(fixture, new LightFixtureMeshData
            {
                IsGenerated = false,
                FixtureType = fixtureType,
                PoleHeight = PoleHeight,
                ArmLength = ArmLength
            });
            ecb.AddBuffer<MeshVertex>(fixture);
            ecb.AddBuffer<MeshTriangle>(fixture);
            ecb.AddBuffer<SubMeshRange>(fixture);

            return fixture;
        }
    }
}
