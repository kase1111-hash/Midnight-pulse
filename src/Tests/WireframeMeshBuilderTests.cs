// Nightflow - Wireframe Mesh Builder Tests
// The wireframe shaders draw an edge wherever a barycentric coordinate nears
// zero, so every triangle must own its three corners.

using NUnit.Framework;
using Unity.Collections;
using Unity.Mathematics;
using Nightflow.Buffers;
using Nightflow.Utilities;

namespace Nightflow.Tests
{
    [TestFixture]
    public class WireframeMeshBuilderTests
    {
        private static NativeArray<MeshVertex> QuadVertices()
        {
            var vertices = new NativeArray<MeshVertex>(4, Allocator.Temp);
            for (int i = 0; i < 4; i++)
            {
                vertices[i] = new MeshVertex
                {
                    Position = new float3(i, 0f, 0f),
                    Normal = new float3(0f, 1f, 0f),
                    UV = new float2(i, i * 2f),
                    Color = new float4(i * 0.5f, 0f, 0f, 1f)
                };
            }
            return vertices;
        }

        private static NativeArray<MeshTriangle> QuadTriangles()
        {
            int[] order = { 0, 2, 1, 1, 2, 3 };
            var triangles = new NativeArray<MeshTriangle>(order.Length, Allocator.Temp);
            for (int i = 0; i < order.Length; i++)
                triangles[i] = new MeshTriangle { Index = order[i] };
            return triangles;
        }

        [Test]
        public void WriteCorners_EachTriangleGetsAllThreeCorners()
        {
            var output = new NativeArray<WireVertex>(6, Allocator.Temp);
            WireframeMeshBuilder.WriteCorners(QuadVertices(), QuadTriangles(), 0, 6, output, 0);

            for (int t = 0; t < 2; t++)
            {
                float3 sum = output[t * 3].Barycentric + output[t * 3 + 1].Barycentric + output[t * 3 + 2].Barycentric;
                Assert.AreEqual(new float3(1f, 1f, 1f), sum, "every corner of a triangle must have its own axis");
            }
        }

        [Test]
        public void WriteCorners_KeepsWindingAndAttributes()
        {
            var output = new NativeArray<WireVertex>(6, Allocator.Temp);
            WireframeMeshBuilder.WriteCorners(QuadVertices(), QuadTriangles(), 0, 6, output, 0);

            float[] expected = { 0f, 2f, 1f, 1f, 2f, 3f };
            for (int i = 0; i < expected.Length; i++)
            {
                Assert.AreEqual(expected[i], output[i].Position.x);
                Assert.AreEqual(expected[i] * 2f, output[i].UV.y);
                Assert.AreEqual(expected[i] * 0.5f, output[i].Color.x, "HDR colors must survive unclamped");
                Assert.AreEqual(1f, output[i].Normal.y);
            }
        }

        [Test]
        public void WriteCorners_WritesAtOffset()
        {
            var output = new NativeArray<WireVertex>(6, Allocator.Temp);
            WireframeMeshBuilder.WriteCorners(QuadVertices(), QuadTriangles(), 3, 3, output, 3);

            Assert.AreEqual(0f, output[0].Barycentric.x, "nothing is written before the offset");
            Assert.AreEqual(1f, output[3].Position.x);
            Assert.AreEqual(3f, output[5].Position.x);
            Assert.AreEqual(new float3(1f, 0f, 0f), output[3].Barycentric);
        }

        [TestCase(0, 6, 6, 6)]
        [TestCase(0, 7, 7, 6)]
        [TestCase(3, 6, 6, 3)]
        [TestCase(6, 3, 6, 0)]
        [TestCase(-1, 3, 6, 0)]
        [TestCase(0, 0, 6, 0)]
        [TestCase(0, 6, 0, 0)]
        public void DrawableIndexCount_ClampsToWholeTriangles(int start, int count, int length, int expected)
        {
            Assert.AreEqual(expected, WireframeMeshBuilder.DrawableIndexCount(start, count, length));
        }

        [Test]
        public void SrgbToLinear_KeepsBlackWhiteAndAlpha_AndDarkensMidTones()
        {
            float4 result = WireframeMeshBuilder.SrgbToLinear(new float4(0f, 1f, 0.5f, 0.3f));

            Assert.AreEqual(0f, result.x, 1e-5f);
            Assert.AreEqual(1f, result.y, 1e-4f);
            Assert.AreEqual(0.2140f, result.z, 1e-3f);
            Assert.AreEqual(0.3f, result.w, 1e-6f, "Alpha is not a color");
        }

        [Test]
        public void SrgbToLinear_KeepsHdrBrighterThanWhite()
        {
            Assert.Greater(WireframeMeshBuilder.SrgbToLinear(new float4(2f, 2f, 2f, 1f)).x, 1f);

            // Three times as bright means three times the light, in the same hue
            float4 color = WireframeMeshBuilder.SrgbToLinear(new float4(1f, 0.5f, 0f, 1f));
            float4 bright = WireframeMeshBuilder.SrgbToLinear(new float4(3f, 1.5f, 0f, 1f));
            Assert.AreEqual(3f, bright.x, 1e-4f);
            Assert.AreEqual(color.y * 3f, bright.y, 1e-4f);
            Assert.AreEqual(0f, bright.z, 1e-4f);
        }
    }
}
