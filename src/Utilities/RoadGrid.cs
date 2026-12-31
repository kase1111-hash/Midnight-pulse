// ============================================================================
// Nightflow - Road Grid
// The pattern of glowing lines on the road
// ============================================================================

using Unity.Mathematics;
using Nightflow.Config;

namespace Nightflow.Utilities
{
    /// <summary>
    /// The road is a grid of lane-wide squares. Its lines run only along and
    /// across the road: at speed the ones along it stay sharp and the ones
    /// across it rush past, while a slanted line would smear into haze.
    ///
    /// Lane dashes, barrier posts, tunnel ribs and overpass posts go by the same
    /// rows, so they stand on the grid's cross lines.
    /// </summary>
    public static class RoadGrid
    {
        private const float ShoulderWidth = 1.5f; // Each side

        /// <summary>From one barrier to the other (m).</summary>
        public const float Width = GameConstants.RoadWidth + 2f * ShoulderWidth;

        /// <summary>A lane dash lights up every third cell's edge.</summary>
        public const int CellsPerDash = 3;

        /// <summary>Panels across the road: two halves per lane, two shoulders.</summary>
        public const int Columns = 2 * GameConstants.DefaultNumLanes + 2;

        private const float CellLength = GameConstants.LaneWidth;

        /// <summary>From one lane dash to the next (m).</summary>
        public const float DashSpacing = CellsPerDash * CellLength;

        // The line down the middle of a lane is fainter than its edges
        private const float LaneMiddleFade = 0.65f;

        /// <summary>
        /// How many cells fit into a stretch of road. Always a whole number of
        /// dashes with their gaps, so the rhythm carries on unbroken where the
        /// next segment starts.
        /// </summary>
        public static int GetCellCount(float roadLength)
        {
            return CellsPerDash * math.max(1, (int)math.round(roadLength / DashSpacing));
        }

        /// <summary>
        /// How far from the middle of the road a line along it runs (m). From left
        /// to right: the edge, the edges and middles of the lanes in turn, the edge.
        /// </summary>
        public static float GetLineOffset(int line)
        {
            if (line == 0) return -Width * 0.5f;
            if (line == Columns) return Width * 0.5f;
            return (line - 1) * GameConstants.LaneWidth * 0.5f - GameConstants.RoadWidth * 0.5f;
        }

        /// <summary>
        /// How faint a line along the road is (see
        /// <see cref="Nightflow.Buffers.MeshTriangle.LineFade"/>).
        /// </summary>
        public static float GetLineFade(int line)
        {
            // The solid edge markings lie on the outer edges of the outer lanes
            if (line == 1 || line == Columns - 1)
                return WirePanels.NoLine;

            bool middleOfLane = line > 0 && line < Columns && line % 2 == 0;
            return middleOfLane ? LaneMiddleFade : WirePanels.FullLine;
        }
    }
}
