// ============================================================================
// Nightflow - Overpass Mesh Generation System
// Generates overpass pillar and bridge barrier geometry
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
    /// Generates procedural mesh geometry for overpass pillars.
    /// Processes entities with PillarGeometry and OverpassPillarTag.
    /// </summary>
    [BurstCompile]
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    [UpdateAfter(typeof(ProceduralRoadMeshSystem))]
    public partial struct OverpassPillarMeshSystem : ISystem
    {
        private static readonly float4 PillarColor = new float4(0.2f, 0.22f, 0.28f, 1f);

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<OverpassPillarTag>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            var ecb = new EntityCommandBuffer(Allocator.Temp);

            // Add buffers to pillar entities
            foreach (var (geometry, entity) in
                SystemAPI.Query<RefRO<PillarGeometry>>()
                    .WithAll<OverpassPillarTag>()
                    .WithNone<ProceduralMeshData>()
                    .WithEntityAccess())
            {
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

            // Generate pillar meshes
            foreach (var (geometry, meshData, entity) in
                SystemAPI.Query<RefRO<PillarGeometry>, RefRW<ProceduralMeshData>>()
                    .WithAll<OverpassPillarTag>()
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

                GeneratePillarMesh(vertices, triangles, subMeshes, geometry.ValueRO);

                meshData.ValueRW.IsGenerated = true;
                meshData.ValueRW.VertexCount = vertices.Length;
                meshData.ValueRW.TriangleCount = triangles.Length / 3;
            }
        }

        private void GeneratePillarMesh(
            DynamicBuffer<MeshVertex> vertices,
            DynamicBuffer<MeshTriangle> triangles,
            DynamicBuffer<SubMeshRange> subMeshes,
            PillarGeometry geometry)
        {
            float3 position = geometry.Position;
            float height = geometry.Height;
            float width = geometry.Width;
            float3 forward = geometry.Forward;
            float3 right = geometry.Right;
            float3 up = new float3(0, 1, 0);

            float halfWidth = width / 2f;

            // Box pillar: 8 vertices, 8 triangles (4 sides; the deck hides the
            // top and nothing ever sees the bottom)
            // Bottom vertices
            vertices.Add(new MeshVertex
            {
                Position = position + forward * halfWidth + right * halfWidth,
                Normal = math.normalize(forward + right),
                UV = new float2(0, 0),
                Color = PillarColor
            });
            vertices.Add(new MeshVertex
            {
                Position = position + forward * halfWidth - right * halfWidth,
                Normal = math.normalize(forward - right),
                UV = new float2(1, 0),
                Color = PillarColor
            });
            vertices.Add(new MeshVertex
            {
                Position = position - forward * halfWidth - right * halfWidth,
                Normal = math.normalize(-forward - right),
                UV = new float2(1, 0),
                Color = PillarColor
            });
            vertices.Add(new MeshVertex
            {
                Position = position - forward * halfWidth + right * halfWidth,
                Normal = math.normalize(-forward + right),
                UV = new float2(0, 0),
                Color = PillarColor
            });

            // Top vertices
            float3 topOffset = up * height;
            vertices.Add(new MeshVertex
            {
                Position = position + forward * halfWidth + right * halfWidth + topOffset,
                Normal = math.normalize(forward + right),
                UV = new float2(0, 1),
                Color = PillarColor
            });
            vertices.Add(new MeshVertex
            {
                Position = position + forward * halfWidth - right * halfWidth + topOffset,
                Normal = math.normalize(forward - right),
                UV = new float2(1, 1),
                Color = PillarColor
            });
            vertices.Add(new MeshVertex
            {
                Position = position - forward * halfWidth - right * halfWidth + topOffset,
                Normal = math.normalize(-forward - right),
                UV = new float2(1, 1),
                Color = PillarColor
            });
            vertices.Add(new MeshVertex
            {
                Position = position - forward * halfWidth + right * halfWidth + topOffset,
                Normal = math.normalize(-forward + right),
                UV = new float2(0, 1),
                Color = PillarColor
            });

            // Front face (0, 1, 5, 4)
            triangles.Add(new MeshTriangle { Index = 0 });
            triangles.Add(new MeshTriangle { Index = 5 });
            triangles.Add(new MeshTriangle { Index = 1 });
            triangles.Add(new MeshTriangle { Index = 0 });
            triangles.Add(new MeshTriangle { Index = 4 });
            triangles.Add(new MeshTriangle { Index = 5 });

            // Left face (1, 2, 6, 5)
            triangles.Add(new MeshTriangle { Index = 1 });
            triangles.Add(new MeshTriangle { Index = 6 });
            triangles.Add(new MeshTriangle { Index = 2 });
            triangles.Add(new MeshTriangle { Index = 1 });
            triangles.Add(new MeshTriangle { Index = 5 });
            triangles.Add(new MeshTriangle { Index = 6 });

            // Back face (2, 3, 7, 6)
            triangles.Add(new MeshTriangle { Index = 2 });
            triangles.Add(new MeshTriangle { Index = 7 });
            triangles.Add(new MeshTriangle { Index = 3 });
            triangles.Add(new MeshTriangle { Index = 2 });
            triangles.Add(new MeshTriangle { Index = 6 });
            triangles.Add(new MeshTriangle { Index = 7 });

            // Right face (3, 0, 4, 7)
            triangles.Add(new MeshTriangle { Index = 3 });
            triangles.Add(new MeshTriangle { Index = 4 });
            triangles.Add(new MeshTriangle { Index = 0 });
            triangles.Add(new MeshTriangle { Index = 3 });
            triangles.Add(new MeshTriangle { Index = 7 });
            triangles.Add(new MeshTriangle { Index = 4 });

            // Add sub-mesh
            subMeshes.Add(new SubMeshRange
            {
                StartIndex = 0,
                IndexCount = triangles.Length,
                MaterialType = 4 // Overpass/pillar material
            });
        }
    }

    /// <summary>
    /// Generates the side barriers of an overpass. They follow the road edge,
    /// stand taller than the guardrail and reach down past the road surface, so
    /// the road reads as a bridge deck where a bend shows it from the side.
    /// </summary>
    [BurstCompile]
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    [UpdateAfter(typeof(OverpassPillarMeshSystem))]
    public partial struct OverpassBarrierMeshSystem : ISystem
    {
        private static readonly float4 BarrierColor = new float4(0.25f, 0.27f, 0.32f, 1f);
        private const float BarrierWidth = 0.2f;

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<OverpassMeshTag>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            var ecb = new EntityCommandBuffer(Allocator.Temp);

            foreach (var (geometry, spline, entity) in
                SystemAPI.Query<RefRO<OverpassGeometry>, RefRO<HermiteSpline>>()
                    .WithAll<OverpassMeshTag>()
                    .WithNone<ProceduralMeshData>()
                    .WithEntityAccess())
            {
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

            foreach (var (geometry, spline, meshData, entity) in
                SystemAPI.Query<RefRO<OverpassGeometry>, RefRO<HermiteSpline>, RefRW<ProceduralMeshData>>()
                    .WithAll<OverpassMeshTag>()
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

                GenerateBarriers(vertices, triangles, subMeshes, geometry.ValueRO, spline.ValueRO);

                meshData.ValueRW.IsGenerated = true;
                meshData.ValueRW.VertexCount = vertices.Length;
                meshData.ValueRW.TriangleCount = triangles.Length / 3;
            }
        }

        private void GenerateBarriers(
            DynamicBuffer<MeshVertex> vertices,
            DynamicBuffer<MeshTriangle> triangles,
            DynamicBuffer<SubMeshRange> subMeshes,
            OverpassGeometry geometry,
            HermiteSpline spline)
        {
            int lengthSegments = geometry.LengthSegments;
            float barrierHeight = geometry.BarrierHeight;
            float deckDepth = geometry.DeckDepth;

            // 4 verts per cross-section (left-bottom, left-top, right-top, right-bottom)
            const int vertsPerSection = 4;

            // Barrier on each side; no managed arrays (Burst-compiled)
            for (int side = 0; side < 2; side++)
            {
                bool leftBarrier = side == 0;
                float innerOffset = geometry.BarrierOffset;
                float outerOffset = innerOffset + BarrierWidth;
                float leftOffset = leftBarrier ? -outerOffset : innerOffset;
                float rightOffset = leftBarrier ? -innerOffset : outerOffset;

                // Only the face away from the road covers the edge of the deck
                float leftBottom = leftBarrier ? -deckDepth : 0f;
                float rightBottom = leftBarrier ? 0f : -deckDepth;

                int startVert = vertices.Length;

                for (int z = 0; z <= lengthSegments; z++)
                {
                    float t = z / (float)lengthSegments;

                    SplineUtilities.BuildFrameAtT(
                        spline.P0, spline.T0, spline.P1, spline.T1, t,
                        out float3 position, out float3 forward, out float3 right, out float3 up);

                    float3 leftEdge = position + right * leftOffset;
                    float3 rightEdge = position + right * rightOffset;

                    // Left bottom
                    vertices.Add(new MeshVertex
                    {
                        Position = leftEdge + up * leftBottom,
                        Normal = -right,
                        UV = new float2(0f, t),
                        Color = BarrierColor
                    });

                    // Left top
                    vertices.Add(new MeshVertex
                    {
                        Position = leftEdge + up * barrierHeight,
                        Normal = -right,
                        UV = new float2(0f, t),
                        Color = BarrierColor
                    });

                    // Right top
                    vertices.Add(new MeshVertex
                    {
                        Position = rightEdge + up * barrierHeight,
                        Normal = right,
                        UV = new float2(1f, t),
                        Color = BarrierColor
                    });

                    // Right bottom
                    vertices.Add(new MeshVertex
                    {
                        Position = rightEdge + up * rightBottom,
                        Normal = right,
                        UV = new float2(1f, t),
                        Color = BarrierColor
                    });
                }

                // Left, top and right face of each length step
                for (int z = 0; z < lengthSegments; z++)
                {
                    for (int face = 0; face < vertsPerSection - 1; face++)
                    {
                        int baseIdx = startVert + z * vertsPerSection + face;

                        triangles.Add(new MeshTriangle { Index = baseIdx });
                        triangles.Add(new MeshTriangle { Index = baseIdx + vertsPerSection });
                        triangles.Add(new MeshTriangle { Index = baseIdx + vertsPerSection + 1 });
                        triangles.Add(new MeshTriangle { Index = baseIdx });
                        triangles.Add(new MeshTriangle { Index = baseIdx + vertsPerSection + 1 });
                        triangles.Add(new MeshTriangle { Index = baseIdx + 1 });
                    }
                }
            }

            subMeshes.Add(new SubMeshRange
            {
                StartIndex = 0,
                IndexCount = triangles.Length,
                MaterialType = 4 // Overpass material
            });
        }
    }
}
