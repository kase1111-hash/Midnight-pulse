// ============================================================================
// Nightflow - Procedural Road Mesh Generation System
// Generates road surface, barriers, and lane markings from spline data
// Execution Order: After TrackGenerationSystem, before WireframeRenderSystem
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
    /// Generates procedural mesh geometry for road segments.
    /// Creates vertices, triangles, and UVs for wireframe rendering.
    /// </summary>
    [BurstCompile]
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    [UpdateBefore(typeof(WireframeRenderSystem))]
    public partial struct ProceduralRoadMeshSystem : ISystem
    {
        // The surface is a grid of lane-wide squares (see RoadGrid)
        private const float TotalWidth = RoadGrid.Width;            // 17.4m
        private const int WidthSegments = RoadGrid.Columns;

        // Barrier parameters
        private const float BarrierHeight = 0.8f;
        private const float BarrierWidth = 0.15f;

        // Lane marking parameters
        private const float LaneLineWidth = 0.15f;
        private const float EdgeLineWidth = 0.2f;
        private const float LineHeight = 0.02f;                     // Above the road, so the surface never hides it

        // Wireframe color values (RGBA)
        private static readonly float4 RoadColor = new float4(0.36f, 0.26f, 0.78f, 1f);     // Violet
        private static readonly float4 LaneLineColor = new float4(0.27f, 0.53f, 1f, 1f);    // Blue
        private static readonly float4 EdgeLineColor = new float4(1f, 0.53f, 0f, 1f);       // Orange
        private static readonly float4 BarrierColor = new float4(0.4f, 0.4f, 0.4f, 1f);

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<TrackSegmentTag>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            var ecb = new EntityCommandBuffer(Allocator.Temp);

            // Find segments that need mesh generation
            foreach (var (meshData, segment, spline, boundsRW, entity) in
                SystemAPI.Query<RefRW<ProceduralMeshData>, RefRO<TrackSegment>, RefRO<HermiteSpline>, RefRW<MeshBounds>>()
                    .WithAll<TrackSegmentTag>()
                    .WithEntityAccess())
            {
                if (meshData.ValueRO.IsGenerated)
                    continue;

                // Get buffers (they exist in archetype, just need to populate)
                var vertices = SystemAPI.GetBuffer<MeshVertex>(entity);
                var triangles = SystemAPI.GetBuffer<MeshTriangle>(entity);
                var subMeshes = SystemAPI.GetBuffer<SubMeshRange>(entity);
                vertices.Clear();
                triangles.Clear();
                subMeshes.Clear();

                // Get segment type for specialized mesh generation
                int segmentType = segment.ValueRO.Type;

                GenerateRoad(
                    vertices,
                    triangles,
                    subMeshes,
                    spline.ValueRO,
                    segment.ValueRO,
                    ref meshData.ValueRW,
                    ref boundsRW.ValueRW
                );
                int lengthSegments = meshData.ValueRO.LengthSegments;

                // Generate special geometry based on segment type
                switch (segmentType)
                {
                    case 2: // Tunnel
                        TunnelData tunnel = SystemAPI.HasComponent<TunnelData>(entity)
                            ? SystemAPI.GetComponent<TunnelData>(entity)
                            : default;
                        GenerateTunnelMesh(ref ecb, entity, spline.ValueRO, tunnel, lengthSegments);
                        break;
                    case 3: // Overpass
                        GenerateOverpassMesh(ref ecb, entity, spline.ValueRO, segment.ValueRO, lengthSegments);
                        break;
                }

                // Mark as generated
                meshData.ValueRW.IsGenerated = true;
                meshData.ValueRW.MarkingsGenerated = true;
                meshData.ValueRW.WidthSegments = WidthSegments;
                meshData.ValueRW.RoadWidth = TotalWidth;
                meshData.ValueRW.LODLevel = 0;
            }

            ecb.Playback(state.EntityManager);
            ecb.Dispose();
        }

        /// <summary>
        /// Generates the mesh of a road segment: surface, barriers and lane
        /// markings. All of it is cut at the same rows, so posts and dashes stand
        /// on the grid's lines, and tunnels and overpasses use them as well.
        /// </summary>
        public static void GenerateRoad(
            DynamicBuffer<MeshVertex> vertices,
            DynamicBuffer<MeshTriangle> triangles,
            DynamicBuffer<SubMeshRange> subMeshes,
            HermiteSpline spline,
            TrackSegment segment,
            ref ProceduralMeshData meshData,
            ref MeshBounds bounds)
        {
            float roadLength = SplineUtilities.ApproximateArcLength(spline.P0, spline.T0, spline.P1, spline.T1, 40);
            meshData.LengthSegments = RoadGrid.GetCellCount(roadLength);

            var rows = new NativeArray<float>(meshData.LengthSegments + 1, Allocator.Temp);
            SplineUtilities.EvenlySpacedParameters(spline.P0, spline.T0, spline.P1, spline.T1, rows);

            GenerateRoadMesh(vertices, triangles, subMeshes, spline, segment, rows, ref meshData, ref bounds);
            GenerateBarrierMesh(vertices, triangles, subMeshes, spline, rows);

            // In the same pass as the road: the renderer uploads each mesh once,
            // as soon as IsGenerated is set
            GenerateLaneMarkings(vertices, triangles, subMeshes, spline, rows);

            rows.Dispose();
        }

        /// <summary>
        /// Generates the main road surface mesh.
        /// </summary>
        private static void GenerateRoadMesh(
            DynamicBuffer<MeshVertex> vertices,
            DynamicBuffer<MeshTriangle> triangles,
            DynamicBuffer<SubMeshRange> subMeshes,
            HermiteSpline spline,
            TrackSegment segment,
            NativeArray<float> rows,
            ref ProceduralMeshData meshData,
            ref MeshBounds bounds)
        {
            // Calculate vertex and index counts
            int lengthSegments = rows.Length - 1;
            int vertsPerRow = WidthSegments + 1;
            int vertexCount = vertsPerRow * (lengthSegments + 1);
            int quadCount = WidthSegments * lengthSegments;
            int triangleCount = quadCount * 2;
            int indexCount = triangleCount * 3;

            meshData.VertexCount = vertexCount;
            meshData.TriangleCount = triangleCount;

            vertices.EnsureCapacity(vertexCount);
            triangles.EnsureCapacity(indexCount);

            // Generate vertices along the spline
            for (int z = 0; z <= lengthSegments; z++)
            {
                // Get spline frame at this point
                SplineUtilities.BuildFrameAtT(
                    spline.P0, spline.T0, spline.P1, spline.T1, rows[z],
                    out float3 position, out float3 forward, out float3 right, out float3 up);

                // Generate vertices across the road width
                for (int x = 0; x <= WidthSegments; x++)
                {
                    float xOffset = RoadGrid.GetLineOffset(x);

                    vertices.Add(new MeshVertex
                    {
                        Position = position + right * xOffset,
                        Normal = up,
                        UV = new float2(xOffset / TotalWidth + 0.5f, z / (float)lengthSegments * segment.Length / 10f), // Repeat every 10m
                        Color = RoadColor
                    });
                }
            }

            // Generate the cells
            for (int z = 0; z < lengthSegments; z++)
            {
                for (int x = 0; x < WidthSegments; x++)
                {
                    int bottomLeft = z * vertsPerRow + x;
                    int topLeft = bottomLeft + vertsPerRow;

                    WirePanels.AddQuad(triangles, bottomLeft, topLeft, topLeft + 1, bottomLeft + 1,
                        fadeAB: RoadGrid.GetLineFade(x), fadeCD: RoadGrid.GetLineFade(x + 1));
                }
            }

            // Add road surface sub-mesh
            subMeshes.Add(new SubMeshRange
            {
                StartIndex = 0,
                IndexCount = indexCount,
                MaterialType = 0 // Road surface
            });

            // Calculate and store bounds
            bounds = CalculateBounds(spline, segment);
        }

        /// <summary>
        /// Generates barrier meshes on both sides of the road.
        /// </summary>
        private static void GenerateBarrierMesh(
            DynamicBuffer<MeshVertex> vertices,
            DynamicBuffer<MeshTriangle> triangles,
            DynamicBuffer<SubMeshRange> subMeshes,
            HermiteSpline spline,
            NativeArray<float> rows)
        {
            // Barrier: 4 verts per cross-section (inner-bottom, inner-top, outer-top, outer-bottom)
            int vertsPerSection = 4;
            int lengthSegments = rows.Length - 1;
            int startVertexIndex = vertices.Length;
            int startTriangleIndex = triangles.Length;

            // Left barrier offset (outside road edge)
            float leftOffset = -TotalWidth / 2f - BarrierWidth / 2f;
            // Right barrier offset (outside road edge)
            float rightOffset = TotalWidth / 2f + BarrierWidth / 2f;

            // Generate both barriers
            // Two barriers; no managed arrays (this runs inside Burst)
            for (int side = 0; side < 2; side++)
            {
                float barrierOffset = side == 0 ? leftOffset : rightOffset;
                int barrierStartVert = vertices.Length;

                for (int z = 0; z <= lengthSegments; z++)
                {
                    float t = rows[z];

                    SplineUtilities.BuildFrameAtT(
                        spline.P0, spline.T0, spline.P1, spline.T1, t,
                        out float3 position, out float3 forward, out float3 right, out float3 up);

                    float3 barrierCenter = position + right * barrierOffset;

                    // Inner bottom
                    vertices.Add(new MeshVertex
                    {
                        Position = barrierCenter - right * (BarrierWidth / 2f),
                        Normal = -right,
                        UV = new float2(0f, t),
                        Color = BarrierColor
                    });

                    // Inner top
                    vertices.Add(new MeshVertex
                    {
                        Position = barrierCenter - right * (BarrierWidth / 2f) + up * BarrierHeight,
                        Normal = -right,
                        UV = new float2(0f, t),
                        Color = BarrierColor
                    });

                    // Outer top
                    vertices.Add(new MeshVertex
                    {
                        Position = barrierCenter + right * (BarrierWidth / 2f) + up * BarrierHeight,
                        Normal = right,
                        UV = new float2(1f, t),
                        Color = BarrierColor
                    });

                    // Outer bottom
                    vertices.Add(new MeshVertex
                    {
                        Position = barrierCenter + right * (BarrierWidth / 2f),
                        Normal = right,
                        UV = new float2(1f, t),
                        Color = BarrierColor
                    });
                }

                // One panel per cell of the road on each face: rails along the
                // barrier, posts at the grid's cross lines, a plain top
                for (int z = 0; z < lengthSegments; z++)
                {
                    int baseIdx = barrierStartVert + z * vertsPerSection;

                    for (int face = 0; face < vertsPerSection - 1; face++)
                    {
                        float postFade = face == 1 ? WirePanels.NoLine : WirePanels.FullLine;
                        int near = baseIdx + face;
                        int far = near + vertsPerSection;

                        WirePanels.AddQuad(triangles, near, far, far + 1, near + 1,
                            fadeBC: postFade, fadeDA: postFade);
                    }
                }
            }

            // Add barrier sub-mesh range
            int barrierIndexCount = triangles.Length - startTriangleIndex;
            if (barrierIndexCount > 0)
            {
                subMeshes.Add(new SubMeshRange
                {
                    StartIndex = startTriangleIndex,
                    IndexCount = barrierIndexCount,
                    MaterialType = 1 // Barrier material
                });
            }
        }

        /// <summary>
        /// Generates lane marking geometry (lines between lanes).
        /// </summary>
        private static void GenerateLaneMarkings(
            DynamicBuffer<MeshVertex> vertices,
            DynamicBuffer<MeshTriangle> triangles,
            DynamicBuffer<SubMeshRange> subMeshes,
            HermiteSpline spline,
            NativeArray<float> rows)
        {
            int startTriangleIndex = triangles.Length;

            const float laneWidth = GameConstants.LaneWidth;

            for (int z = 0; z < rows.Length - 1; z++)
            {
                // Dashes on the three boundaries between the four lanes
                if (z % RoadGrid.CellsPerDash == 0)
                {
                    for (int boundary = -1; boundary <= 1; boundary++)
                    {
                        GenerateLineQuad(vertices, triangles, spline, rows[z], rows[z + 1],
                            boundary * laneWidth, LaneLineWidth, LineHeight, LaneLineColor, WirePanels.FullLine);
                    }
                }

                // Solid edge lines, cut at the same rows as the road surface so
                // they bend with it instead of cutting corners or sinking into it
                GenerateLineQuad(vertices, triangles, spline, rows[z], rows[z + 1],
                    -2f * laneWidth, EdgeLineWidth, LineHeight, EdgeLineColor, WirePanels.NoLine);
                GenerateLineQuad(vertices, triangles, spline, rows[z], rows[z + 1],
                    2f * laneWidth, EdgeLineWidth, LineHeight, EdgeLineColor, WirePanels.NoLine);
            }

            // Add lane markings sub-mesh range
            int markingsIndexCount = triangles.Length - startTriangleIndex;
            if (markingsIndexCount > 0)
            {
                subMeshes.Add(new SubMeshRange
                {
                    StartIndex = startTriangleIndex,
                    IndexCount = markingsIndexCount,
                    MaterialType = 2 // Lane marking material
                });
            }
        }

        /// <summary>
        /// Generates a single line quad along the spline. A solid line leaves
        /// out the lines across its ends, where the next quad goes on.
        /// </summary>
        private static void GenerateLineQuad(
            DynamicBuffer<MeshVertex> vertices,
            DynamicBuffer<MeshTriangle> triangles,
            HermiteSpline spline,
            float tStart,
            float tEnd,
            float lateralOffset,
            float lineWidth,
            float height,
            float4 color,
            float endFade)
        {
            int baseIdx = vertices.Length;

            // Start position
            SplineUtilities.BuildFrameAtT(
                spline.P0, spline.T0, spline.P1, spline.T1, tStart,
                out float3 posStart, out float3 fwdStart, out float3 rightStart, out float3 upStart);

            // End position
            SplineUtilities.BuildFrameAtT(
                spline.P0, spline.T0, spline.P1, spline.T1, tEnd,
                out float3 posEnd, out float3 fwdEnd, out float3 rightEnd, out float3 upEnd);

            float3 startCenter = posStart + rightStart * lateralOffset + upStart * height;
            float3 endCenter = posEnd + rightEnd * lateralOffset + upEnd * height;

            float halfWidth = lineWidth / 2f;

            // Start left
            vertices.Add(new MeshVertex
            {
                Position = startCenter - rightStart * halfWidth,
                Normal = upStart,
                UV = new float2(0f, 0f),
                Color = color
            });

            // Start right
            vertices.Add(new MeshVertex
            {
                Position = startCenter + rightStart * halfWidth,
                Normal = upStart,
                UV = new float2(1f, 0f),
                Color = color
            });

            // End right
            vertices.Add(new MeshVertex
            {
                Position = endCenter + rightEnd * halfWidth,
                Normal = upEnd,
                UV = new float2(1f, 1f),
                Color = color
            });

            // End left
            vertices.Add(new MeshVertex
            {
                Position = endCenter - rightEnd * halfWidth,
                Normal = upEnd,
                UV = new float2(0f, 1f),
                Color = color
            });

            // Clockwise seen from above: up the left side, back down the right
            WirePanels.AddQuad(triangles, baseIdx, baseIdx + 3, baseIdx + 2, baseIdx + 1,
                fadeBC: endFade, fadeDA: endFade);
        }

        /// <summary>
        /// Generates tunnel enclosure mesh (walls and ceiling).
        /// </summary>
        private void GenerateTunnelMesh(
            ref EntityCommandBuffer ecb,
            Entity entity,
            HermiteSpline spline,
            TunnelData tunnel,
            int lengthSegments)
        {
            // The crown sits where StreetlightSpawnSystem expects the ceiling: it
            // hangs the light strips just below TrackGenerationSystem.TunnelHeight
            const float wallHeight = 4.5f;
            const float ceilingHeight = 6f;
            const float tunnelWallOffset = TotalWidth / 2f + 0.5f;
            const int archSegments = 8;

            // Add tunnel mesh config
            ecb.AddComponent(entity, new TunnelMeshConfig
            {
                WallHeight = wallHeight,
                CeilingHeight = ceilingHeight,
                WallThickness = 0.5f,
                GenerateLightStrips = true,
                LightStripSpacing = 20f
            });

            // Walls and ceiling have a mesh and a material of their own:
            // TunnelMeshGenerationSystem builds them from this entity
            Entity tunnelMeshEntity = ecb.CreateEntity();
            ecb.AddComponent(tunnelMeshEntity, new TunnelGeometry
            {
                ParentSegment = entity,
                WallHeight = wallHeight,
                CeilingHeight = ceilingHeight,
                WallOffset = tunnelWallOffset,
                ArchSegments = archSegments,
                LengthSegments = lengthSegments,
                IsEntry = tunnel.IsEntry,
                IsExit = tunnel.IsExit
            });
            ecb.AddComponent(tunnelMeshEntity, spline);
            ecb.AddComponent(tunnelMeshEntity, new TunnelMeshTag());
        }

        /// <summary>
        /// Generates the bridge structure of an overpass: side barriers and
        /// the pillars that carry the deck.
        ///
        /// The road surface itself is not raised on an overpass (see
        /// OverpassSystem), so nothing may rise above it but the barriers at
        /// its edge. The height comes from below: the deck stands on pillars.
        /// </summary>
        private void GenerateOverpassMesh(
            ref EntityCommandBuffer ecb,
            Entity entity,
            HermiteSpline spline,
            TrackSegment segment,
            int lengthSegments)
        {
            const float groundClearance = 8f;   // Deck surface above the foot of the pillars
            const float deckDepth = 0.6f;
            const float pillarSpacing = 40f;
            const float pillarWidth = 1.5f;
            const float barrierHeight = 1.2f;

            // Add overpass mesh config
            ecb.AddComponent(entity, new OverpassMeshConfig
            {
                BarrierHeight = barrierHeight,
                PillarWidth = pillarWidth,
                PillarSpacing = pillarSpacing,
                GeneratePillars = true
            });

            // Calculate number of support pillars
            int numPillars = math.max(1, (int)(segment.Length / pillarSpacing));

            // Create pillar entities along the overpass
            for (int i = 0; i < numPillars; i++)
            {
                float t = (i + 0.5f) / numPillars;

                SplineUtilities.BuildFrameAtT(
                    spline.P0, spline.T0, spline.P1, spline.T1, t,
                    out float3 position, out float3 forward, out float3 right, out float3 up);

                // Create pillar entity
                Entity pillarEntity = ecb.CreateEntity();
                ecb.AddComponent(pillarEntity, new PillarGeometry
                {
                    ParentSegment = entity,
                    Position = position - new float3(0f, groundClearance, 0f),
                    Height = groundClearance - deckDepth,
                    Width = pillarWidth,
                    Forward = forward,
                    Right = right
                });
                ecb.AddComponent(pillarEntity, new OverpassPillarTag());
            }

            // Create overpass geometry entity for the side barriers, right
            // behind the guardrails every segment has
            Entity overpassGeomEntity = ecb.CreateEntity();
            ecb.AddComponent(overpassGeomEntity, new OverpassGeometry
            {
                ParentSegment = entity,
                BarrierOffset = TotalWidth / 2f + BarrierWidth,
                BarrierHeight = barrierHeight,
                DeckDepth = deckDepth,
                LengthSegments = lengthSegments
            });
            ecb.AddComponent(overpassGeomEntity, spline);
            ecb.AddComponent(overpassGeomEntity, new OverpassMeshTag());
        }

        /// <summary>
        /// Calculates axis-aligned bounding box for the segment.
        /// </summary>
        private static MeshBounds CalculateBounds(HermiteSpline spline, TrackSegment segment)
        {
            // Sample spline to find extents
            float3 min = new float3(float.MaxValue);
            float3 max = new float3(float.MinValue);

            const int samples = 10;
            for (int i = 0; i <= samples; i++)
            {
                float t = i / (float)samples;
                SplineUtilities.BuildFrameAtT(
                    spline.P0, spline.T0, spline.P1, spline.T1, t,
                    out float3 pos, out float3 fwd, out float3 right, out float3 up);

                // Include road width extents
                float3 left = pos - right * (TotalWidth / 2f);
                float3 rightEdge = pos + right * (TotalWidth / 2f);

                min = math.min(min, left);
                min = math.min(min, rightEdge);
                max = math.max(max, left);
                max = math.max(max, rightEdge);
            }

            // Add vertical padding for barriers/tunnels
            min.y -= 1f;
            max.y += 10f; // Account for tunnel height

            float3 center = (min + max) * 0.5f;
            float3 extents = (max - min) * 0.5f;

            return new MeshBounds
            {
                Min = min,
                Max = max,
                Center = center,
                Extents = extents
            };
        }
    }
}
