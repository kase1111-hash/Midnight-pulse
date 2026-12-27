// ============================================================================
// Nightflow - Procedural Mesh Generation Components
// Runtime mesh generation for road segments, tunnels, and overpasses
// ============================================================================

using Unity.Entities;
using Unity.Mathematics;

namespace Nightflow.Components
{
    /// <summary>
    /// Marks an entity as requiring procedural mesh generation.
    /// Attached to TrackSegments when created.
    /// </summary>
    public struct ProceduralMeshData : IComponentData
    {
        /// <summary>Whether mesh has been generated.</summary>
        public bool IsGenerated;

        /// <summary>Number of vertices in the generated mesh.</summary>
        public int VertexCount;

        /// <summary>Number of triangles (indices / 3) in the mesh.</summary>
        public int TriangleCount;

        /// <summary>Road surface width in meters (all lanes combined).</summary>
        public float RoadWidth;

        /// <summary>Number of cross-section samples along the spline.</summary>
        public int LengthSegments;

        /// <summary>Number of vertices across the road width.</summary>
        public int WidthSegments;

        /// <summary>Mesh generation LOD level (0=high, 1=medium, 2=low).</summary>
        public int LODLevel;

        /// <summary>
        /// Whether the mesh includes lane and edge lines. ProceduralRoadMeshSystem
        /// builds them with the road, so on segments this turns true with IsGenerated.
        /// </summary>
        public bool MarkingsGenerated;
    }

    /// <summary>
    /// Configuration for tunnel mesh generation.
    /// </summary>
    public struct TunnelMeshConfig : IComponentData
    {
        /// <summary>Tunnel wall height from road surface.</summary>
        public float WallHeight;

        /// <summary>Tunnel ceiling height from road surface.</summary>
        public float CeilingHeight;

        /// <summary>Wall thickness for collision.</summary>
        public float WallThickness;

        /// <summary>Whether to generate interior light strip geometry.</summary>
        public bool GenerateLightStrips;

        /// <summary>Spacing between light strips (meters).</summary>
        public float LightStripSpacing;
    }

    /// <summary>
    /// Configuration for overpass mesh generation.
    /// </summary>
    public struct OverpassMeshConfig : IComponentData
    {
        /// <summary>Barrier height on elevated section.</summary>
        public float BarrierHeight;

        /// <summary>Support pillar width.</summary>
        public float PillarWidth;

        /// <summary>Spacing between support pillars (meters).</summary>
        public float PillarSpacing;

        /// <summary>Whether to generate support pillar geometry.</summary>
        public bool GeneratePillars;
    }

    /// <summary>
    /// Road marking configuration for procedural generation.
    /// </summary>
    public struct RoadMarkingConfig : IComponentData
    {
        /// <summary>Lane divider line width (meters).</summary>
        public float LineWidth;

        /// <summary>Dashed line segment length (meters).</summary>
        public float DashLength;

        /// <summary>Gap between dashed line segments (meters).</summary>
        public float DashGap;

        /// <summary>Edge line width (meters).</summary>
        public float EdgeLineWidth;

        /// <summary>Whether lane lines are dashed (vs solid).</summary>
        public bool DashedLines;
    }

    /// <summary>
    /// Barrier/guardrail mesh configuration.
    /// </summary>
    public struct BarrierMeshConfig : IComponentData
    {
        /// <summary>Barrier height (meters).</summary>
        public float Height;

        /// <summary>Barrier width/thickness (meters).</summary>
        public float Width;

        /// <summary>Spacing between barrier posts (meters).</summary>
        public float PostSpacing;

        /// <summary>Whether barriers are on left edge.</summary>
        public bool LeftBarrier;

        /// <summary>Whether barriers are on right edge.</summary>
        public bool RightBarrier;
    }

    /// <summary>
    /// Mesh bounds for culling and collision.
    /// </summary>
    public struct MeshBounds : IComponentData
    {
        /// <summary>Minimum corner of axis-aligned bounding box.</summary>
        public float3 Min;

        /// <summary>Maximum corner of axis-aligned bounding box.</summary>
        public float3 Max;

        /// <summary>Center of bounding box.</summary>
        public float3 Center;

        /// <summary>Half-extents of bounding box.</summary>
        public float3 Extents;
    }

    /// <summary>
    /// Tunnel geometry generation data.
    /// </summary>
    public struct TunnelGeometry : IComponentData
    {
        /// <summary>Reference to parent track segment entity.</summary>
        public Entity ParentSegment;

        /// <summary>Tunnel wall height from road surface (where the arch starts).</summary>
        public float WallHeight;

        /// <summary>Height of the ceiling arch at its crown, from road surface.</summary>
        public float CeilingHeight;

        /// <summary>Lateral offset for walls from road center.</summary>
        public float WallOffset;

        /// <summary>Number of segments for the ceiling arch.</summary>
        public int ArchSegments;

        /// <summary>Number of segments along tunnel length.</summary>
        public int LengthSegments;

        /// <summary>Whether the tunnel opens to the road at the start of this segment.</summary>
        public bool IsEntry;

        /// <summary>Whether the tunnel opens to the road at the end of this segment.</summary>
        public bool IsExit;
    }

    /// <summary>
    /// Overpass geometry generation data.
    /// </summary>
    public struct OverpassGeometry : IComponentData
    {
        /// <summary>Reference to parent track segment entity.</summary>
        public Entity ParentSegment;

        /// <summary>Lateral offset of the barriers' inner face from road center.</summary>
        public float BarrierOffset;

        /// <summary>Barrier height above road surface.</summary>
        public float BarrierHeight;

        /// <summary>How far the bridge deck's side reaches below road surface.</summary>
        public float DeckDepth;

        /// <summary>Number of segments along overpass length.</summary>
        public int LengthSegments;
    }

    /// <summary>
    /// Support pillar geometry data for overpasses.
    /// </summary>
    public struct PillarGeometry : IComponentData
    {
        /// <summary>Reference to parent track segment entity.</summary>
        public Entity ParentSegment;

        /// <summary>World position of pillar base.</summary>
        public float3 Position;

        /// <summary>Pillar height (from its base to the underside of the road deck).</summary>
        public float Height;

        /// <summary>Pillar width/thickness.</summary>
        public float Width;

        /// <summary>Forward direction at pillar location.</summary>
        public float3 Forward;

        /// <summary>Right direction at pillar location.</summary>
        public float3 Right;
    }
}

namespace Nightflow.Tags
{
    /// <summary>Tag for tunnel mesh entities.</summary>
    public struct TunnelMeshTag : IComponentData { }

    /// <summary>Tag for overpass mesh entities.</summary>
    public struct OverpassMeshTag : IComponentData { }

    /// <summary>Tag for overpass support pillar entities.</summary>
    public struct OverpassPillarTag : IComponentData { }
}
