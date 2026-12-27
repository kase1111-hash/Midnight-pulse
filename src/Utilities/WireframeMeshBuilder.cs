// ============================================================================
// Nightflow - Wireframe Mesh Builder
// Turns ECS mesh buffers into Unity meshes the wireframe shaders can draw
// ============================================================================

using System.Collections.Generic;
using System.Runtime.InteropServices;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;
using Nightflow.Buffers;

namespace Nightflow.Utilities
{
    /// <summary>
    /// One corner of one triangle, laid out as the GPU reads it.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct WireVertex
    {
        /// <summary>Position in local space.</summary>
        public float3 Position;

        /// <summary>Surface normal.</summary>
        public float3 Normal;

        /// <summary>Vertex color (HDR, so kept as floats).</summary>
        public float4 Color;

        /// <summary>Texture coordinates (TEXCOORD0).</summary>
        public float2 UV;

        /// <summary>
        /// Distance (m) of this corner to up to four lines of its panel (TEXCOORD1).
        /// </summary>
        public float4 LineDistance;

        /// <summary>
        /// Width of each of those lines, 1 = full, 0 = no line (TEXCOORD2).
        /// </summary>
        public float4 LineWidth;
    }

    /// <summary>
    /// Builds meshes for the wireframe shader, which draws a glowing line where
    /// the distance to it, interpolated across the triangle, nears zero. A
    /// corner lies at a different distance to the lines of each triangle that
    /// uses it, so shared vertices are split: the mesh gets one vertex per
    /// triangle corner. WebGL 2 and Metal have no geometry stage that could do
    /// this on the GPU.
    /// </summary>
    public static class WireframeMeshBuilder
    {
        /// <summary>Corners in a triangle.</summary>
        public const int CornersPerTriangle = 3;

        /// <summary>Lines the shader can draw in one triangle.</summary>
        public const int LinesPerTriangle = 4;

        /// <summary>Most vertices a 16-bit index buffer can address.</summary>
        public const int MaxVerticesFor16BitIndices = 65535;

        /// <summary>Stands for "no line": far from everything (m).</summary>
        public const float NoLineDistance = 1000f;

        // Corners closer than this to a line lie on it (m)
        private const float OnLine = 0.001f;

        // Where a triangle comes closer than this to a line, the line shows in full (m)
        private const float NextToLine = 0.002f;

        private static readonly VertexAttributeDescriptor[] Layout =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
            new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.Float32, 3),
            new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.Float32, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 2),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord1, VertexAttributeFormat.Float32, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord2, VertexAttributeFormat.Float32, 4),
        };

        /// <summary>A line on the outline of a panel.</summary>
        private struct PanelLine
        {
            public float3 Start;
            public float3 Direction;
            public float Length;

            /// <summary>In the panel's surface, square to the line, pointing into the panel.</summary>
            public float3 Inward;

            public float Width;
        }

        // The panel WriteCorners is working on; kept to spare the garbage collector
        private static readonly List<PanelLine> PanelLines = new List<PanelLine>();

        /// <summary>
        /// Number of indices of a range that can be drawn: clamped to the
        /// buffer and cut to whole triangles.
        /// </summary>
        public static int DrawableIndexCount(int startIndex, int indexCount, int bufferLength)
        {
            if (startIndex < 0 || startIndex >= bufferLength || indexCount <= 0)
                return 0;

            int available = math.min(indexCount, bufferLength - startIndex);
            return available - available % CornersPerTriangle;
        }

        /// <summary>
        /// Converts a color from how it should look on screen to the light it
        /// stands for. The mesh systems write screen colors, and in a linear
        /// project Unity converts material colors but not vertex colors:
        /// unconverted, the violet lines of the road would look pale.
        /// Channels above 1 are a color times a brightness; the brightness is
        /// already light, so only the color is converted.
        /// </summary>
        public static float4 SrgbToLinear(float4 color)
        {
            float3 rgb = math.max(color.xyz, 0f);
            float brightness = math.max(1f, math.cmax(rgb));
            float3 srgb = rgb / brightness;
            float3 linear = math.select(
                math.pow((srgb + 0.055f) / 1.055f, 2.4f),
                srgb / 12.92f,
                srgb <= 0.04045f);
            return new float4(linear * brightness, color.w);
        }

        /// <summary>
        /// Writes one vertex per triangle corner of an index range.
        /// </summary>
        /// <param name="vertices">Shared source vertices.</param>
        /// <param name="triangles">Source triangle indices.</param>
        /// <param name="startIndex">First index of the range.</param>
        /// <param name="indexCount">Whole-triangle index count (see <see cref="DrawableIndexCount"/>).</param>
        /// <param name="output">Destination, at least <paramref name="outputStart"/> + <paramref name="indexCount"/> long.</param>
        /// <param name="outputStart">Where to start writing.</param>
        /// <param name="convertColors">Convert the palette with <see cref="SrgbToLinear"/>.</param>
        public static void WriteCorners(
            NativeArray<MeshVertex> vertices,
            NativeArray<MeshTriangle> triangles,
            int startIndex,
            int indexCount,
            NativeArray<WireVertex> output,
            int outputStart,
            bool convertColors = false)
        {
            // Converting a color takes longer than the rest of a corner, and most
            // corners have the same one as the corner before
            float4 color = 0f, writtenColor = 0f;
            for (int i = 0; i < indexCount; i++)
            {
                MeshVertex source = vertices[triangles[startIndex + i].Index];
                if (!source.Color.Equals(color))
                {
                    color = source.Color;
                    writtenColor = convertColors ? SrgbToLinear(color) : color;
                }

                output[outputStart + i] = new WireVertex
                {
                    Position = source.Position,
                    Normal = source.Normal,
                    Color = writtenColor,
                    UV = source.UV,
                    LineDistance = NoLineDistance,
                    LineWidth = 0f
                };
            }

            int end = startIndex + indexCount;
            for (int panelStart = startIndex; panelStart < end;)
            {
                int panelEnd = FindPanelEnd(triangles, panelStart, end);
                FindPanelLines(vertices, triangles, panelStart, panelEnd);

                for (int i = panelStart; i < panelEnd; i += CornersPerTriangle)
                    WriteLines(output, outputStart + i - startIndex);

                panelStart = panelEnd;
            }
        }

        /// <summary>
        /// Returns the index after the panel that starts at a triangle: the
        /// following triangles belong to it as long as each shares a left-out
        /// line with one before it. The two triangles of a quad can come in either
        /// order, so the second one may join the first to the panel.
        /// </summary>
        private static int FindPanelEnd(NativeArray<MeshTriangle> triangles, int panelStart, int end)
        {
            int panelEnd = panelStart + CornersPerTriangle;
            while (panelEnd < end)
            {
                int second = panelEnd + CornersPerTriangle;
                if (SharesHiddenLine(triangles, panelEnd, panelStart, panelEnd))
                    panelEnd = second;
                else if (second < end
                    && SharesHiddenLine(triangles, second, panelEnd, second)
                    && SharesHiddenLine(triangles, second, panelStart, panelEnd))
                    panelEnd = second + CornersPerTriangle;
                else
                    break;
            }

            return panelEnd;
        }

        /// <summary>
        /// Whether a triangle shares a left-out line with one of a range.
        /// </summary>
        private static bool SharesHiddenLine(NativeArray<MeshTriangle> triangles, int triangle, int start, int end)
        {
            for (int corner = 0; corner < CornersPerTriangle; corner++)
            {
                MeshTriangle from = triangles[triangle + corner];
                if (from.LineFade < WirePanels.NoLine)
                    continue;

                int to = triangles[triangle + (corner + 1) % CornersPerTriangle].Index;

                // The neighbor runs along the shared line the other way
                for (int i = end - CornersPerTriangle; i >= start; i -= CornersPerTriangle)
                {
                    for (int c = 0; c < CornersPerTriangle; c++)
                    {
                        if (triangles[i + c].Index == to
                            && triangles[i + c].LineFade >= WirePanels.NoLine
                            && triangles[i + (c + 1) % CornersPerTriangle].Index == from.Index)
                            return true;
                    }
                }
            }

            return false;
        }

        private static void FindPanelLines(
            NativeArray<MeshVertex> vertices, NativeArray<MeshTriangle> triangles, int panelStart, int panelEnd)
        {
            PanelLines.Clear();
            for (int i = panelStart; i < panelEnd; i += CornersPerTriangle)
            {
                for (int corner = 0; corner < CornersPerTriangle; corner++)
                {
                    float width = 1f - triangles[i + corner].LineFade;
                    if (width <= 0f)
                        continue;

                    float3 start = vertices[triangles[i + corner].Index].Position;
                    float3 next = vertices[triangles[i + (corner + 1) % CornersPerTriangle].Index].Position;
                    float3 last = vertices[triangles[i + (corner + 2) % CornersPerTriangle].Index].Position;
                    float length = math.distance(start, next);
                    if (length < OnLine)
                        continue;

                    // Where a panel narrows to a point its last triangle is a splinter,
                    // which faces anywhere: there the panel's own facing counts
                    float3 direction = (next - start) / length;
                    float3 facing = math.cross(direction, last - start);
                    float height = math.length(facing);
                    float3 normal = height > OnLine
                        ? facing / height
                        : math.normalizesafe(vertices[triangles[i + corner].Index].Normal);
                    PanelLines.Add(new PanelLine
                    {
                        Start = start,
                        Direction = direction,
                        Length = length,
                        Inward = math.cross(normal, direction),
                        Width = width
                    });
                }
            }
        }

        /// <summary>
        /// Gives a triangle the four lines of its panel that lie closest to it.
        /// </summary>
        private static void WriteLines(NativeArray<WireVertex> output, int first)
        {
            float3 a = output[first].Position;
            float3 b = output[first + 1].Position;
            float3 c = output[first + 2].Position;

            float4 distanceA = NoLineDistance, distanceB = NoLineDistance, distanceC = NoLineDistance;
            float4 widths = 0f;
            float4 ranks = float.MaxValue;

            for (int i = 0; i < PanelLines.Count; i++)
            {
                PanelLine line = PanelLines[i];
                float3 toA = a - line.Start, toB = b - line.Start, toC = c - line.Start;
                var distances = new float3(
                    math.dot(toA, line.Inward), math.dot(toB, line.Inward), math.dot(toC, line.Inward));
                var along = new float3(
                    math.dot(toA, line.Direction), math.dot(toB, line.Direction), math.dot(toC, line.Direction));

                // A panel can bend around a corner. Where a line would run on past
                // its end and through this triangle, it does not belong to it.
                if (math.cmin(distances) < -OnLine || RunsPastItsEnds(line.Length, distances, along))
                    continue;

                // The nearest corner decides, the average of the corners breaks ties
                float3 onLine = math.clamp(along, 0f, line.Length);
                var toLine = new float3(
                    math.distance(toA, line.Direction * onLine.x),
                    math.distance(toB, line.Direction * onLine.y),
                    math.distance(toC, line.Direction * onLine.z));
                float rank = math.cmin(toLine) + 0.001f * math.csum(toLine);
                int slot = 0;
                for (int s = 1; s < LinesPerTriangle; s++)
                {
                    if (ranks[s] > ranks[slot])
                        slot = s;
                }

                if (rank >= ranks[slot])
                    continue;

                ranks[slot] = rank;
                widths[slot] = line.Width;
                distanceA[slot] = math.max(distances.x, 0f);
                distanceB[slot] = math.max(distances.y, 0f);
                distanceC[slot] = math.max(distances.z, 0f);
            }

            SetLines(output, first, distanceA, widths);
            SetLines(output, first + 1, distanceB, widths);
            SetLines(output, first + 2, distanceC, widths);
        }

        private static void SetLines(NativeArray<WireVertex> output, int index, float4 distance, float4 width)
        {
            WireVertex vertex = output[index];
            vertex.LineDistance = distance;
            vertex.LineWidth = width;
            output[index] = vertex;
        }

        /// <summary>
        /// Whether a triangle would show more of a line past its ends than of the
        /// line itself. The shader only knows the distance to the endless line, so
        /// what counts is the part of the triangle that comes next to that.
        /// </summary>
        private static bool RunsPastItsEnds(float length, float3 distances, float3 along)
        {
            // Mostly no corner lies past the ends, or the line runs somewhere else
            if (math.cmin(distances) > NextToLine
                || (math.cmin(along) >= -NextToLine && math.cmax(along) <= length + NextToLine))
                return false;

            float from = float.MaxValue, to = float.MinValue;
            for (int i = 0; i < CornersPerTriangle; i++)
            {
                int next = (i + 1) % CornersPerTriangle;
                bool isNextToLine = distances[i] <= NextToLine;
                if (isNextToLine)
                {
                    from = math.min(from, along[i]);
                    to = math.max(to, along[i]);
                }

                // Where a side of the triangle leaves the line or comes to it
                if (isNextToLine != distances[next] <= NextToLine)
                {
                    float at = math.lerp(along[i], along[next],
                        (NextToLine - distances[i]) / (distances[next] - distances[i]));
                    from = math.min(from, at);
                    to = math.max(to, at);
                }
            }

            float onItself = math.max(0f, math.min(to, length) - math.max(from, 0f));
            float pastItsEnds = to - from - onItself;
            return pastItsEnds > onItself + 2f * NextToLine;
        }

        /// <summary>
        /// Builds a mesh with one sub-mesh per range, or a single sub-mesh
        /// holding every triangle when <paramref name="ranges"/> is empty.
        /// Sub-mesh order matches the range order. The CPU copy is released
        /// after upload.
        /// </summary>
        public static Mesh Build(
            string name,
            NativeArray<MeshVertex> vertices,
            NativeArray<MeshTriangle> triangles,
            NativeArray<SubMeshRange> ranges)
        {
            bool hasRanges = ranges.IsCreated && ranges.Length > 0;
            int subMeshCount = hasRanges ? ranges.Length : 1;

            int cornerCount = 0;
            for (int s = 0; s < subMeshCount; s++)
                cornerCount += RangeCount(ranges, hasRanges, s, triangles.Length);

            var mesh = new Mesh { name = name };
            if (cornerCount == 0)
                return mesh;

            var corners = new NativeArray<WireVertex>(cornerCount, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
            var descriptors = new SubMeshDescriptor[subMeshCount];
            bool convertColors = QualitySettings.activeColorSpace == ColorSpace.Linear;

            int written = 0;
            for (int s = 0; s < subMeshCount; s++)
            {
                int start = hasRanges ? ranges[s].StartIndex : 0;
                int count = RangeCount(ranges, hasRanges, s, triangles.Length);
                if (count > 0)
                    WriteCorners(vertices, triangles, start, count, corners, written, convertColors);

                descriptors[s] = new SubMeshDescriptor(written, count);
                written += count;
            }

            mesh.SetVertexBufferParams(cornerCount, Layout);
            mesh.SetVertexBufferData(corners, 0, 0, cornerCount);
            corners.Dispose();

            WriteSequentialIndices(mesh, cornerCount);

            mesh.subMeshCount = subMeshCount;
            for (int s = 0; s < subMeshCount; s++)
                mesh.SetSubMesh(s, descriptors[s]);

            mesh.RecalculateBounds();
            mesh.UploadMeshData(true);
            return mesh;
        }

        private static int RangeCount(NativeArray<SubMeshRange> ranges, bool hasRanges, int index, int triangleLength)
        {
            return hasRanges
                ? DrawableIndexCount(ranges[index].StartIndex, ranges[index].IndexCount, triangleLength)
                : DrawableIndexCount(0, triangleLength, triangleLength);
        }

        private static void WriteSequentialIndices(Mesh mesh, int count)
        {
            if (count <= MaxVerticesFor16BitIndices)
            {
                var indices = new NativeArray<ushort>(count, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
                for (int i = 0; i < count; i++)
                    indices[i] = (ushort)i;
                mesh.SetIndexBufferParams(count, IndexFormat.UInt16);
                mesh.SetIndexBufferData(indices, 0, 0, count);
                indices.Dispose();
            }
            else
            {
                var indices = new NativeArray<uint>(count, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
                for (int i = 0; i < count; i++)
                    indices[i] = (uint)i;
                mesh.SetIndexBufferParams(count, IndexFormat.UInt32);
                mesh.SetIndexBufferData(indices, 0, 0, count);
                indices.Dispose();
            }
        }
    }
}
