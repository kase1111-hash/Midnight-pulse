// ============================================================================
// Nightflow - Wire Panels
// Adds flat panels to mesh buffers so that only their outlines glow
// ============================================================================

using Unity.Entities;
using Nightflow.Buffers;

namespace Nightflow.Utilities
{
    /// <summary>
    /// Appends panels to the triangle buffer of a wireframe mesh. The GPU can
    /// only draw triangles, but a wireframe looks clean when it shows the shapes
    /// a modeler would draw: the line between the triangles of one panel stays
    /// hidden, and WireframeMeshBuilder finds the panel's outline again.
    /// Corners go clockwise seen from the front, as Unity draws them.
    /// </summary>
    public static class WirePanels
    {
        /// <summary>A line drawn in full.</summary>
        public const float FullLine = 0f;

        /// <summary>A line that is left out.</summary>
        public const float NoLine = 1f;

        /// <summary>
        /// A line with no panel on its other side, such as the frame of a window.
        /// Each panel only draws its own half of a line, so this one is twice as
        /// wide to look like the rest.
        /// </summary>
        public const float EdgeLine = -1f;

        /// <summary>
        /// Adds a panel with three corners. The fades belong to the lines a-b, b-c
        /// and c-a (see <see cref="MeshTriangle.LineFade"/>).
        /// </summary>
        public static void AddTriangle(
            DynamicBuffer<MeshTriangle> triangles,
            int a, int b, int c,
            float fadeAB = FullLine, float fadeBC = FullLine, float fadeCA = FullLine)
        {
            triangles.Add(new MeshTriangle { Index = a, LineFade = fadeAB });
            triangles.Add(new MeshTriangle { Index = b, LineFade = fadeBC });
            triangles.Add(new MeshTriangle { Index = c, LineFade = fadeCA });
        }

        /// <summary>
        /// Adds a panel with four corners. The fades belong to the lines a-b,
        /// b-c, c-d and d-a (see <see cref="MeshTriangle.LineFade"/>).
        /// </summary>
        public static void AddQuad(
            DynamicBuffer<MeshTriangle> triangles,
            int a, int b, int c, int d,
            float fadeAB = FullLine, float fadeBC = FullLine,
            float fadeCD = FullLine, float fadeDA = FullLine)
        {
            triangles.Add(new MeshTriangle { Index = a, LineFade = fadeAB });
            triangles.Add(new MeshTriangle { Index = b, LineFade = fadeBC });
            triangles.Add(new MeshTriangle { Index = c, LineFade = NoLine });

            triangles.Add(new MeshTriangle { Index = a, LineFade = NoLine });
            triangles.Add(new MeshTriangle { Index = c, LineFade = fadeCD });
            triangles.Add(new MeshTriangle { Index = d, LineFade = fadeDA });
        }
    }
}
