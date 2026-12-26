// ============================================================================
// Nightflow - Wireframe Mesh Builder
// Turns ECS mesh buffers into Unity meshes the wireframe shaders can draw
// ============================================================================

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

        /// <summary>Which corner of its triangle this is (TEXCOORD1).</summary>
        public float3 Barycentric;
    }

    /// <summary>
    /// Builds meshes for the wireframe shaders, which find triangle edges from
    /// barycentric coordinates. A corner has a different coordinate in each
    /// triangle that uses it, so shared vertices are split: the mesh gets one
    /// vertex per triangle corner. WebGL 2 and Metal have no geometry stage
    /// that could add the coordinates on the GPU.
    /// </summary>
    public static class WireframeMeshBuilder
    {
        /// <summary>Corners in a triangle.</summary>
        public const int CornersPerTriangle = 3;

        /// <summary>Most vertices a 16-bit index buffer can address.</summary>
        public const int MaxVerticesFor16BitIndices = 65535;

        private static readonly VertexAttributeDescriptor[] Layout =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
            new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.Float32, 3),
            new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.Float32, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 2),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord1, VertexAttributeFormat.Float32, 3),
        };

        /// <summary>
        /// Barycentric coordinate of a triangle corner: exactly one axis is 1.
        /// </summary>
        public static float3 CornerBarycentric(int corner)
        {
            return new float3(
                corner == 0 ? 1f : 0f,
                corner == 1 ? 1f : 0f,
                corner == 2 ? 1f : 0f);
        }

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
        /// unconverted, the near-black road would show as mid gray.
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
            for (int i = 0; i < indexCount; i++)
            {
                MeshVertex source = vertices[triangles[startIndex + i].Index];
                output[outputStart + i] = new WireVertex
                {
                    Position = source.Position,
                    Normal = source.Normal,
                    Color = convertColors ? SrgbToLinear(source.Color) : source.Color,
                    UV = source.UV,
                    Barycentric = CornerBarycentric(i % CornersPerTriangle)
                };
            }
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
