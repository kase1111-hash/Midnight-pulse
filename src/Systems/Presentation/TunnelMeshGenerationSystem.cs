// ============================================================================
// Nightflow - Tunnel Mesh Generation System
// Generates tunnel wall and ceiling geometry from TunnelGeometry entities
// ============================================================================

using Unity.Entities;
using Unity.Burst;
using Unity.Mathematics;
using Unity.Collections;
using Nightflow.Components;
using Nightflow.Buffers;
using Nightflow.Tags;
using Nightflow.Utilities;

namespace Nightflow.Systems
{
    /// <summary>
    /// Generates procedural mesh geometry for tunnel walls and ceilings.
    /// Processes entities with TunnelGeometry and TunnelMeshTag.
    /// </summary>
    [BurstCompile]
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    [UpdateAfter(typeof(ProceduralRoadMeshSystem))]
    public partial struct TunnelMeshGenerationSystem : ISystem
    {
        // Tunnel visual parameters
        private static readonly float4 WallColor = new float4(0.15f, 0.2f, 0.25f, 1f);
        private static readonly float4 CeilingColor = new float4(0.12f, 0.15f, 0.2f, 1f);
        private static readonly float4 LightStripColor = new float4(0.9f, 0.95f, 1f, 1f);

        // Faint lines (see MeshTriangle.LineFade). The others are drawn in full
        private const float RibFade = 0.6f;
        private const float CeilingLineFade = 0.6f;

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<TunnelMeshTag>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            var ecb = new EntityCommandBuffer(Allocator.Temp);

            foreach (var (geometry, spline, entity) in
                SystemAPI.Query<RefRO<TunnelGeometry>, RefRO<HermiteSpline>>()
                    .WithAll<TunnelMeshTag>()
                    .WithNone<ProceduralMeshData>()
                    .WithEntityAccess())
            {
                // Add mesh buffers to this entity
                ecb.AddBuffer<MeshVertex>(entity);
                ecb.AddBuffer<MeshTriangle>(entity);
                ecb.AddBuffer<SubMeshRange>(entity);
                ecb.AddComponent(entity, new ProceduralMeshData
                {
                    IsGenerated = false,
                    LODLevel = 0
                });
                ecb.AddComponent(entity, new MeshBounds());
            }

            ecb.Playback(state.EntityManager);
            ecb.Dispose();

            // Generate mesh for entities that have buffers but aren't generated
            foreach (var (geometry, spline, meshData, entity) in
                SystemAPI.Query<RefRO<TunnelGeometry>, RefRO<HermiteSpline>, RefRW<ProceduralMeshData>>()
                    .WithAll<TunnelMeshTag>()
                    .WithEntityAccess())
            {
                if (meshData.ValueRO.IsGenerated)
                    continue;

                var vertices = SystemAPI.GetBuffer<MeshVertex>(entity);
                var triangles = SystemAPI.GetBuffer<MeshTriangle>(entity);
                var subMeshes = SystemAPI.GetBuffer<SubMeshRange>(entity);

                vertices.Clear();
                triangles.Clear();
                subMeshes.Clear();

                GenerateTunnel(
                    vertices,
                    triangles,
                    subMeshes,
                    geometry.ValueRO,
                    spline.ValueRO
                );

                meshData.ValueRW.IsGenerated = true;
                meshData.ValueRW.VertexCount = vertices.Length;
                meshData.ValueRW.TriangleCount = triangles.Length / 3;
            }
        }

        /// <summary>
        /// Generates the walls and the ceiling of one segment.
        /// </summary>
        public static void GenerateTunnel(
            DynamicBuffer<MeshVertex> vertices,
            DynamicBuffer<MeshTriangle> triangles,
            DynamicBuffer<SubMeshRange> subMeshes,
            TunnelGeometry geometry,
            HermiteSpline spline)
        {
            // The road's own rows, so every rib stands on a cross line of its grid
            var rows = new NativeArray<float>(geometry.LengthSegments + 1, Allocator.Temp);
            SplineUtilities.EvenlySpacedParameters(spline.P0, spline.T0, spline.P1, spline.T1, rows);

            // Generate left wall
            GenerateWall(vertices, triangles, geometry, spline, rows, true);

            // Generate right wall
            GenerateWall(vertices, triangles, geometry, spline, rows, false);

            // Add wall sub-mesh
            int wallIndexCount = triangles.Length;
            subMeshes.Add(new SubMeshRange
            {
                StartIndex = 0,
                IndexCount = wallIndexCount,
                MaterialType = 3 // Tunnel wall material
            });

            // Generate ceiling arch
            int ceilingStartIndex = triangles.Length;
            GenerateCeiling(vertices, triangles, geometry, spline, rows);
            rows.Dispose();

            // Add ceiling sub-mesh
            int ceilingIndexCount = triangles.Length - ceilingStartIndex;
            if (ceilingIndexCount > 0)
            {
                subMeshes.Add(new SubMeshRange
                {
                    StartIndex = ceilingStartIndex,
                    IndexCount = ceilingIndexCount,
                    MaterialType = 3 // Same tunnel material
                });
            }
        }

        private static void GenerateWall(
            DynamicBuffer<MeshVertex> vertices,
            DynamicBuffer<MeshTriangle> triangles,
            TunnelGeometry geometry,
            HermiteSpline spline,
            NativeArray<float> rows,
            bool leftSide)
        {
            float lateralOffset = leftSide ? -geometry.WallOffset : geometry.WallOffset;
            int startVert = vertices.Length;
            int lengthSegments = rows.Length - 1;

            for (int z = 0; z <= lengthSegments; z++)
            {
                float t = rows[z];

                SplineUtilities.BuildFrameAtT(
                    spline.P0, spline.T0, spline.P1, spline.T1, t,
                    out float3 position, out float3 forward, out float3 right, out float3 up);

                float3 wallBase = position + right * lateralOffset;
                float3 normal = leftSide ? right : -right; // Toward the road

                // Bottom vertex
                vertices.Add(new MeshVertex
                {
                    Position = wallBase,
                    Normal = normal,
                    UV = new float2(0f, t),
                    Color = WallColor
                });

                // Top vertex
                vertices.Add(new MeshVertex
                {
                    Position = wallBase + up * geometry.WallHeight,
                    Normal = normal,
                    UV = new float2(1f, t),
                    Color = WallColor
                });
            }

            // Generate the wall panels
            for (int z = 0; z < lengthSegments; z++)
            {
                int near = startVert + z * 2;
                int far = near + 2;

                // Front faces toward the road: the driver only ever sees the inside
                if (leftSide)
                {
                    WirePanels.AddQuad(triangles, near, near + 1, far + 1, far,
                        fadeAB: GetRibFade(geometry, z), fadeCD: GetRibFade(geometry, z + 1));
                }
                else
                {
                    WirePanels.AddQuad(triangles, near + 1, near, far, far + 1,
                        fadeAB: GetRibFade(geometry, z), fadeCD: GetRibFade(geometry, z + 1));
                }
            }
        }

        /// <summary>
        /// Every third rib is a strong one, like the dashes on the road below. So
        /// is the outline of the tunnel's mouth, which has no panel on its other side.
        /// </summary>
        private static float GetRibFade(in TunnelGeometry geometry, int row)
        {
            if ((geometry.IsEntry && row == 0) || (geometry.IsExit && row == geometry.LengthSegments))
                return WirePanels.EdgeLine;

            return row % RoadGrid.CellsPerDash == 0 ? WirePanels.FullLine : RibFade;
        }

        private static void GenerateCeiling(
            DynamicBuffer<MeshVertex> vertices,
            DynamicBuffer<MeshTriangle> triangles,
            TunnelGeometry geometry,
            HermiteSpline spline,
            NativeArray<float> rows)
        {
            int archSegments = geometry.ArchSegments;
            float wallOffset = geometry.WallOffset;
            float wallHeight = geometry.WallHeight;
            float archRise = math.max(0f, geometry.CeilingHeight - wallHeight);
            int startVert = vertices.Length;
            int lengthSegments = rows.Length - 1;

            for (int z = 0; z <= lengthSegments; z++)
            {
                float t = rows[z];

                SplineUtilities.BuildFrameAtT(
                    spline.P0, spline.T0, spline.P1, spline.T1, t,
                    out float3 position, out float3 forward, out float3 right, out float3 up);

                // Generate arch cross-section
                for (int a = 0; a <= archSegments; a++)
                {
                    float archT = a / (float)archSegments;
                    float angle = math.PI * archT; // 0 to PI for half-ellipse

                    float x = math.cos(angle) * wallOffset;
                    float y = wallHeight + math.sin(angle) * archRise;

                    float3 archPos = position + right * x + up * y;
                    float3 archNormal = -math.normalize(new float3(math.cos(angle) * archRise, math.sin(angle) * wallOffset, 0));
                    archNormal = right * archNormal.x + up * archNormal.y;

                    vertices.Add(new MeshVertex
                    {
                        Position = archPos,
                        Normal = archNormal,
                        UV = new float2(archT, t),
                        Color = CeilingColor
                    });
                }
            }

            // Generate the ceiling panels
            int vertsPerSection = archSegments + 1;
            for (int z = 0; z < lengthSegments; z++)
            {
                for (int a = 0; a < archSegments; a++)
                {
                    int near = startVert + z * vertsPerSection + a;
                    int far = near + vertsPerSection;

                    // The ceiling's outer edges are the top edges of the walls
                    WirePanels.AddQuad(triangles, near, far, far + 1, near + 1,
                        fadeAB: a == 0 ? WirePanels.FullLine : CeilingLineFade,
                        fadeBC: GetRibFade(geometry, z + 1),
                        fadeCD: a == archSegments - 1 ? WirePanels.FullLine : CeilingLineFade,
                        fadeDA: GetRibFade(geometry, z));
                }
            }
        }
    }
}
