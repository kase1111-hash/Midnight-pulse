// Nightflow - Wireframe Mesh Builder Tests
// The wireframe shaders draw a line wherever the distance to it nears zero, so
// every triangle must know its distance to the lines around its panel.

using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Nightflow.Buffers;
using Nightflow.Rendering;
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
                    Position = new float3(i, 0f, i % 2),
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

        /// <summary>
        /// Builds the corners of panels on the points, as WirePanels adds them.
        /// </summary>
        private static NativeArray<WireVertex> BuildPanels(
            float3[] points, System.Action<DynamicBuffer<MeshTriangle>> addPanels)
        {
            var vertices = new NativeArray<MeshVertex>(points.Length, Allocator.Temp);
            for (int i = 0; i < points.Length; i++)
                vertices[i] = new MeshVertex { Position = points[i], Normal = new float3(0f, 1f, 0f), Color = 1f };

            using (var world = new World("Wire panels"))
            {
                var buffer = world.EntityManager.AddBuffer<MeshTriangle>(world.EntityManager.CreateEntity());
                addPanels(buffer);

                var triangles = new NativeArray<MeshTriangle>(buffer.Length, Allocator.Temp);
                for (int i = 0; i < buffer.Length; i++)
                    triangles[i] = buffer[i];

                var output = new NativeArray<WireVertex>(triangles.Length, Allocator.Temp);
                WireframeMeshBuilder.WriteCorners(vertices, triangles, 0, triangles.Length, output, 0);
                return output;
            }
        }

        /// <summary>
        /// The nearest line the shader sees at a point of a triangle, given as
        /// shares of its corners: x is the distance, y the width.
        /// </summary>
        private static float2 NearestLine(NativeArray<WireVertex> corners, int triangle, float3 shares)
        {
            int first = triangle * WireframeMeshBuilder.CornersPerTriangle;
            float4 distance = corners[first].LineDistance * shares.x
                + corners[first + 1].LineDistance * shares.y
                + corners[first + 2].LineDistance * shares.z;

            var nearest = new float2(float.MaxValue, 0f);
            for (int i = 0; i < WireframeMeshBuilder.LinesPerTriangle; i++)
            {
                float width = corners[first].LineWidth[i];
                if (width > 0f && distance[i] < nearest.x)
                    nearest = new float2(distance[i], width);
            }
            return nearest;
        }

        // On the ground, clockwise seen from above: 2 m wide, 4 m long
        private static float3[] Quad() => new[]
        {
            new float3(0f, 0f, 0f), new float3(0f, 0f, 4f), new float3(2f, 0f, 4f), new float3(2f, 0f, 0f)
        };

        [Test]
        public void WriteCorners_Triangle_HasALineOnEverySide()
        {
            var points = new[] { new float3(0f, 0f, 0f), new float3(0f, 0f, 3f), new float3(4f, 0f, 0f) };
            var corners = BuildPanels(points, triangles => WirePanels.AddTriangle(triangles, 0, 1, 2));

            Assert.AreEqual(0f, NearestLine(corners, 0, new float3(0.5f, 0.5f, 0f)).x, 1e-4f);
            Assert.AreEqual(0f, NearestLine(corners, 0, new float3(0f, 0.5f, 0.5f)).x, 1e-4f);
            Assert.AreEqual(0f, NearestLine(corners, 0, new float3(0.5f, 0f, 0.5f)).x, 1e-4f);

            // The circle that touches all sides of a 3-4-5 triangle has a radius of 1
            Assert.AreEqual(1f, NearestLine(corners, 0, new float3(5f, 4f, 3f) / 12f).x, 1e-4f);
        }

        [Test]
        public void WriteCorners_Quad_ShowsItsOutlineButNotTheDiagonal()
        {
            var corners = BuildPanels(Quad(), triangles => WirePanels.AddQuad(triangles, 0, 1, 2, 3));

            Assert.AreEqual(6, corners.Length);
            Assert.AreEqual(1f, NearestLine(corners, 0, new float3(0.5f, 0f, 0.5f)).x, 1e-4f,
                "the middle of the diagonal is 1 m from the nearest side");
            Assert.AreEqual(1f, NearestLine(corners, 1, new float3(0.5f, 0.5f, 0f)).x, 1e-4f,
                "both triangles agree there, or the glow would jump at the diagonal");

            for (int t = 0; t < 2; t++)
            {
                for (int i = 0; i < 3; i++)
                    Assert.AreEqual(new float4(1f, 1f, 1f, 1f), corners[t * 3 + i].LineWidth, "each half knows all four sides");
            }
        }

        [Test]
        public void WriteCorners_Quad_KeepsTheWidthOfEachSide()
        {
            var corners = BuildPanels(Quad(), triangles => WirePanels.AddQuad(triangles, 0, 1, 2, 3,
                fadeAB: 0.25f, fadeBC: WirePanels.NoLine, fadeCD: 0.5f, fadeDA: WirePanels.EdgeLine));

            // Triangle 0 is a-b-c, triangle 1 is a-c-d
            Assert.AreEqual(new float2(0f, 0.75f), NearestLine(corners, 0, new float3(0.5f, 0.5f, 0f)), "a-b");
            Assert.Greater(NearestLine(corners, 0, new float3(0f, 0.5f, 0.5f)).x, 0.9f, "b-c is left out");
            Assert.AreEqual(new float2(0f, 0.5f), NearestLine(corners, 1, new float3(0f, 0.5f, 0.5f)), "c-d");
            Assert.AreEqual(new float2(0f, 2f), NearestLine(corners, 1, new float3(0.5f, 0f, 0.5f)), "d-a");
        }

        [Test]
        public void WriteCorners_PanelThatNarrowsToAPoint_ShowsItsThreeSides()
        {
            // A strip that ends in a point, such as the top of a fender at a window
            // pillar: two of its corners lie in the same place
            var points = new[]
            {
                new float3(0f, 0f, 0f), new float3(0f, 0f, 3f), new float3(4f, 0f, 0f), new float3(4f, 0f, 0f)
            };
            var corners = BuildPanels(points, triangles => WirePanels.AddQuad(triangles, 0, 1, 2, 3));

            Assert.AreEqual(0f, NearestLine(corners, 0, new float3(0.5f, 0.5f, 0f)).x, 1e-4f, "a-b");
            Assert.AreEqual(0f, NearestLine(corners, 0, new float3(0f, 0.5f, 0.5f)).x, 1e-4f, "b-c");
            Assert.AreEqual(0f, NearestLine(corners, 0, new float3(0.5f, 0f, 0.5f)).x, 1e-4f, "d-a");

            // The circle that touches all sides of a 3-4-5 triangle has a radius of 1
            Assert.AreEqual(1f, NearestLine(corners, 0, new float3(5f, 4f, 3f) / 12f).x, 1e-4f,
                "the middle of the panel stays dark");
        }

        [Test]
        public void WriteCorners_NeighboringPanels_KeepTheLineBetweenThem()
        {
            var points = new[]
            {
                new float3(0f, 0f, 0f), new float3(0f, 0f, 1f), new float3(1f, 0f, 1f), new float3(1f, 0f, 0f),
                new float3(2f, 0f, 1f), new float3(2f, 0f, 0f)
            };
            var corners = BuildPanels(points, triangles =>
            {
                WirePanels.AddQuad(triangles, 0, 1, 2, 3);
                WirePanels.AddQuad(triangles, 3, 2, 4, 5);
            });

            Assert.AreEqual(0f, NearestLine(corners, 1, new float3(0f, 0.5f, 0.5f)).x, 1e-4f, "seen from the left panel");
            Assert.AreEqual(0f, NearestLine(corners, 2, new float3(0.5f, 0.5f, 0f)).x, 1e-4f, "seen from the right panel");
        }

        [Test]
        public void WriteCorners_Polygon_GlowsOnlyAroundItsRim()
        {
            var points = new float3[8];
            for (int i = 0; i < points.Length; i++)
            {
                math.sincos(-i * math.PI * 0.25f, out float sin, out float cos);
                points[i] = new float3(cos, 0f, sin);
            }

            var corners = BuildPanels(points, triangles =>
            {
                for (int i = 1; i < points.Length - 1; i++)
                    WirePanels.AddTriangle(triangles, 0, i, i + 1,
                        fadeAB: i == 1 ? WirePanels.FullLine : WirePanels.NoLine,
                        fadeCA: i == points.Length - 2 ? WirePanels.FullLine : WirePanels.NoLine);
            });
            Assert.AreEqual(6 * 3, corners.Length);

            float apothem = math.cos(math.PI / 8f);
            for (int t = 0; t < 6; t++)
            {
                for (int i = 0; i <= 20; i++)
                {
                    for (int j = 0; j <= 20 - i; j++)
                    {
                        float3 shares = new float3(i, j, 20 - i - j) / 20f;
                        float3 p = corners[t * 3].Position * shares.x
                            + corners[t * 3 + 1].Position * shares.y
                            + corners[t * 3 + 2].Position * shares.z;

                        float toRim = float.MaxValue;
                        for (int side = 0; side < points.Length; side++)
                        {
                            float3 outward = math.normalize(points[side] + points[(side + 1) % points.Length]);
                            toRim = math.min(toRim, apothem - math.dot(p, outward));
                        }

                        float seen = NearestLine(corners, t, shares).x;
                        Assert.GreaterOrEqual(seen, toRim - 1e-3f, $"no line runs through the panel at {p}");
                        if (toRim < 0.1f)
                            Assert.AreEqual(toRim, seen, 0.05f, $"the rim glows all the way round, also at {p}");
                    }
                }
            }
        }

        [Test]
        public void WriteCorners_PanelAroundAWheel_DrawsNoLineAcrossItself()
        {
            // The side of a car over a wheel: a strip between the arch and a straight top
            const int steps = 6;
            var points = new float3[(steps + 1) * 2];
            for (int i = 0; i <= steps; i++)
            {
                math.sincos(math.PI * i / steps, out float sin, out float cos);
                points[i] = new float3(cos, sin, 0f);
                points[steps + 1 + i] = new float3(1.5f * cos, 2f, 0f);
            }

            // Each piece starts at the side it shares with the one before
            var corners = BuildPanels(points, triangles =>
            {
                for (int i = 0; i < steps; i++)
                {
                    WirePanels.AddQuad(triangles, steps + 1 + i, i, i + 1, steps + 2 + i,
                        fadeAB: i == 0 ? WirePanels.FullLine : WirePanels.NoLine,
                        fadeCD: i == steps - 1 ? WirePanels.FullLine : WirePanels.NoLine);
                }
            });

            Assert.AreEqual(new float4(1f), corners[steps * 3].LineWidth, "it is one panel, not a row of them");
            for (int t = 0; t < steps * 2; t++)
            {
                for (int i = 1; i < 10; i++)
                {
                    for (int j = 1; j < 10 - i; j++)
                    {
                        float3 shares = new float3(i, j, 10 - i - j) / 10f;
                        float3 p = corners[t * 3].Position * shares.x
                            + corners[t * 3 + 1].Position * shares.y
                            + corners[t * 3 + 2].Position * shares.z;

                        float real = math.min(math.length(p) - math.cos(math.PI / steps * 0.5f), 2f - p.y);
                        if (real < 0.25f || math.abs(p.x) > 1f)
                            continue;

                        // The lines of a car are 1 cm wide and their glow reaches 4 cm
                        Assert.Greater(NearestLine(corners, t, shares).x, 0.1f,
                            $"a line runs through the open panel at {p}");
                    }
                }
            }
        }

        [Test]
        public void WriteCorners_PanelAroundAWindow_ShowsBothOutlinesAndNothingElse()
        {
            // Eight squares around an open one, like a car door with its window
            var points = new float3[16];
            for (int i = 0; i < points.Length; i++)
                points[i] = new float3(i % 4, i / 4, 0f);

            // Around the window; each square starts at the side it shares with the one before
            var squares = new (int x, int y, int firstSide)[]
            {
                (0, 0, 3), (0, 1, 3), (0, 2, 3), (1, 2, 0), (2, 2, 0), (2, 1, 1), (2, 0, 1), (1, 0, 2)
            };
            bool IsPanel(int x, int y) => x >= 0 && x < 3 && y >= 0 && y < 3 && !(x == 1 && y == 1);
            float Fade(int x, int y) => IsPanel(x, y) ? WirePanels.NoLine : WirePanels.FullLine;

            var corners = BuildPanels(points, triangles =>
            {
                foreach (var (x, y, first) in squares)
                {
                    // Clockwise from the lower left corner: left, upper, right and lower side
                    int[] p = { y * 4 + x, y * 4 + 4 + x, y * 4 + 5 + x, y * 4 + 1 + x };
                    float[] fades = { Fade(x - 1, y), Fade(x, y + 1), Fade(x + 1, y), Fade(x, y - 1) };
                    WirePanels.AddQuad(triangles,
                        p[first], p[(first + 1) % 4], p[(first + 2) % 4], p[(first + 3) % 4],
                        fades[first], fades[(first + 1) % 4], fades[(first + 2) % 4], fades[(first + 3) % 4]);
                }
            });

            for (int t = 0; t < corners.Length / 3; t++)
            {
                for (int i = 1; i < 20; i++)
                {
                    for (int j = 1; j < 20 - i; j++)
                    {
                        float3 shares = new float3(i, j, 20 - i - j) / 20f;
                        float2 p = (corners[t * 3].Position * shares.x
                            + corners[t * 3 + 1].Position * shares.y
                            + corners[t * 3 + 2].Position * shares.z).xy;

                        // To the outside, and to the window: beside it, or from a corner of it
                        float toOutside = math.min(math.cmin(p), math.cmin(3f - p));
                        float2 besideWindow = math.max(math.abs(p - 1.5f) - 0.5f, 0f);
                        float toOutline = math.min(toOutside, math.length(besideWindow));
                        bool isPastACorner = math.cmin(besideWindow) > 0f;

                        float seen = NearestLine(corners, t, shares).x;
                        Assert.GreaterOrEqual(seen, 0.7f * toOutline - 1e-3f, $"a line runs through the panel at {p}");
                        if (toOutside < 0.2f)
                            Assert.LessOrEqual(seen, toOutside + 1e-3f, $"a piece of the outside is missing at {p}");
                        else if (toOutline < 0.2f && !isPastACorner)
                            Assert.LessOrEqual(seen, toOutline + 1e-3f, $"a piece of the window's frame is missing at {p}");
                    }
                }
            }
        }

        [Test]
        public void WriteCorners_PieceThatJoinsAnEarlierOne_KnowsItsLines()
        {
            // An L of three pieces: the last one shares its side with the first
            var points = new[]
            {
                new float3(0f, -1f, 0f), new float3(0f, 4f, 0f), new float3(1f, 4f, 0f), new float3(1f, 0f, 0f),
                new float3(0f, 5f, 0f), new float3(1f, 5f, 0f), new float3(5f, 4f, 0f), new float3(5f, 0f, 0f)
            };
            var corners = BuildPanels(points, triangles =>
            {
                WirePanels.AddQuad(triangles, 0, 1, 2, 3, fadeBC: WirePanels.NoLine, fadeCD: WirePanels.NoLine);
                WirePanels.AddQuad(triangles, 2, 1, 4, 5, fadeAB: WirePanels.NoLine);
                WirePanels.AddQuad(triangles, 3, 2, 6, 7, fadeAB: WirePanels.NoLine);
            });

            // Halfway up the shared side the first piece's left side is closest
            Assert.AreEqual(1f, NearestLine(corners, 4, new float3(0.5f, 0.5f, 0f)).x, 1e-4f);
        }

        [Test]
        public void WriteCorners_MirroredStrip_KnowsTheSameLines()
        {
            // The side of a car over a wheel, and its mirror image as WireModel adds it:
            // each quad goes around the other way, so its two triangles swap places
            const int steps = 6;
            NativeArray<WireVertex> Side(bool mirrored)
            {
                var points = new float3[(steps + 1) * 2];
                for (int i = 0; i <= steps; i++)
                {
                    math.sincos(math.PI * i / steps, out float sin, out float cos);
                    points[i] = new float3(mirrored ? -1f : 1f, sin, cos);
                    points[steps + 1 + i] = new float3(mirrored ? -1f : 1f, 2f, 1.5f * cos);
                }

                return BuildPanels(points, triangles =>
                {
                    for (int i = 0; i < steps; i++)
                    {
                        int a = i, b = i + 1, c = steps + 2 + i, d = steps + 1 + i;
                        float bc = i == steps - 1 ? WirePanels.FullLine : WirePanels.NoLine;
                        float da = i == 0 ? WirePanels.FullLine : WirePanels.NoLine;
                        if (mirrored)
                            WirePanels.AddQuad(triangles, a, d, c, b, fadeAB: da, fadeCD: bc);
                        else
                            WirePanels.AddQuad(triangles, a, b, c, d, fadeBC: bc, fadeDA: da);
                    }
                });
            }

            NativeArray<WireVertex> right = Side(false), left = Side(true);
            for (int quad = 0; quad < steps; quad++)
            {
                for (int half = 0; half < 2; half++)
                {
                    Assert.AreEqual(
                        LinesAtCenter(right, quad * 2 + half), LinesAtCenter(left, quad * 2 + 1 - half),
                        $"quad {quad}, triangle {half}");
                }
            }
        }

        /// <summary>
        /// The distances from a triangle's center to all lines it knows, nearest first (cm).
        /// </summary>
        private static string LinesAtCenter(NativeArray<WireVertex> corners, int triangle)
        {
            int first = triangle * WireframeMeshBuilder.CornersPerTriangle;
            float4 distance = (corners[first].LineDistance + corners[first + 1].LineDistance
                + corners[first + 2].LineDistance) / 3f;

            var lines = new List<int>();
            for (int i = 0; i < WireframeMeshBuilder.LinesPerTriangle; i++)
            {
                if (corners[first].LineWidth[i] > 0f)
                    lines.Add((int)math.round(distance[i] * 100f));
            }

            lines.Sort();
            return string.Join(" ", lines);
        }

        [Test]
        public void WriteCorners_LineTowardsAJoin_StopsAtItsEnd([Values(0f, 0.005f)] float beside)
        {
            // An L of three squares. The top of the first one ends at the L's inner corner,
            // and goes on, or passes a few millimeters beside, where the other two join.
            var points = new[]
            {
                new float3(0f, 0f, 0f), new float3(0f, 1f, 0f), new float3(1f, 1f, 0f), new float3(1f, 0f, 0f),
                new float3(2f, 1f - beside, 0f), new float3(2f, 0f, 0f), new float3(1f, 2f, 0f), new float3(2f, 2f, 0f)
            };
            var corners = BuildPanels(points, triangles =>
            {
                WirePanels.AddQuad(triangles, 0, 1, 2, 3, fadeCD: WirePanels.NoLine);
                WirePanels.AddQuad(triangles, 3, 2, 4, 5, fadeAB: WirePanels.NoLine, fadeBC: WirePanels.NoLine);
                WirePanels.AddQuad(triangles, 2, 6, 7, 4, fadeDA: WirePanels.NoLine);
            });

            // In the middle of the join, seen from the square below it: 0.5 m to the right side
            Assert.Greater(NearestLine(corners, 2, new float3(0f, 0.5f, 0.5f)).x, 0.4f);
        }

        [Test]
        public void WriteCorners_PanelAroundAGap_KeepsItsTwoInnerSidesApart()
        {
            // A U: the inner side of its left arm lies behind everything in its right arm
            var points = new[]
            {
                new float3(0f, 0f, 0f), new float3(0f, 1f, 0f), new float3(0f, 3f, 0f), new float3(1f, 3f, 0f),
                new float3(1f, 1f, 0f), new float3(1f, 0f, 0f), new float3(2f, 0f, 0f), new float3(2f, 1f, 0f),
                new float3(2f, 3f, 0f), new float3(3f, 3f, 0f), new float3(3f, 1f, 0f), new float3(3f, 0f, 0f)
            };

            const float none = WirePanels.NoLine, full = WirePanels.FullLine;
            var corners = BuildPanels(points, triangles =>
            {
                WirePanels.AddQuad(triangles, 1, 2, 3, 4, none, none, full, none);
                WirePanels.AddQuad(triangles, 0, 1, 4, 5, none, none, none, none);
                WirePanels.AddQuad(triangles, 5, 4, 7, 6, none, full, none, none);
                WirePanels.AddQuad(triangles, 6, 7, 10, 11, none, none, none, none);
                WirePanels.AddQuad(triangles, 7, 8, 9, 10, full, none, none, none);
            });

            // In the right arm, 0.6 m from its inner side
            Assert.Greater(NearestLine(corners, 8, new float3(0.2f, 0.2f, 0.6f)).x, 0.5f);
        }

        [Test]
        public void WriteCorners_LineOfOnePanel_StaysOffTheOther([Values] bool isDrawnByTheFirst)
        {
            // Two squares at a right angle, and only one draws the line between them.
            // The other lies in the plane square to it, all of it at a distance of 0.
            var points = new[]
            {
                new float3(0f, 0f, 0f), new float3(0f, 0f, 1f), new float3(1f, 0f, 1f), new float3(1f, 0f, 0f),
                new float3(1f, 1f, 1f), new float3(1f, 1f, 0f)
            };
            var corners = BuildPanels(points, triangles =>
            {
                WirePanels.AddQuad(triangles, 0, 1, 2, 3,
                    fadeCD: isDrawnByTheFirst ? WirePanels.FullLine : WirePanels.NoLine);
                WirePanels.AddQuad(triangles, 3, 2, 4, 5,
                    fadeAB: isDrawnByTheFirst ? WirePanels.NoLine : WirePanels.FullLine);
            });

            float fromFirst = NearestLine(corners, 1, new float3(0f, 0.5f, 0.5f)).x;
            float fromSecond = NearestLine(corners, 2, new float3(0.5f, 0.5f, 0f)).x;
            Assert.AreEqual(isDrawnByTheFirst ? 0f : 0.5f, fromFirst, 1e-4f, "seen from the first");
            Assert.AreEqual(isDrawnByTheFirst ? 0.5f : 0f, fromSecond, 1e-4f, "seen from the second");
        }

        [Test]
        public void WriteCorners_SmallPanel_KeepsItsOutline()
        {
            // Like the top of a cone or a door handle, 2 cm wide
            var points = new[]
            {
                new float3(0f, 0f, 0f), new float3(0f, 0f, 0.02f), new float3(0.02f, 0f, 0.02f), new float3(0.02f, 0f, 0f)
            };

            foreach (WireVertex corner in BuildPanels(points, triangles => WirePanels.AddQuad(triangles, 0, 1, 2, 3)))
                Assert.AreEqual(new float4(1f), corner.LineWidth);
        }

        [Test]
        public void WriteCorners_Triangle_KeepsTheWidthOfEachSide()
        {
            var points = new[] { new float3(0f, 0f, 0f), new float3(0f, 0f, 3f), new float3(4f, 0f, 0f) };
            var corners = BuildPanels(points, triangles => WirePanels.AddTriangle(triangles, 0, 1, 2,
                fadeAB: 0.25f, fadeBC: 0.5f, fadeCA: WirePanels.NoLine));

            Assert.AreEqual(new float2(0f, 0.75f), NearestLine(corners, 0, new float3(0.5f, 0.5f, 0f)), "a-b");
            Assert.AreEqual(0.5f, NearestLine(corners, 0, new float3(0f, 0.5f, 0.5f)).y, "b-c");
            Assert.Greater(NearestLine(corners, 0, new float3(0.5f, 0f, 0.5f)).x, 1f, "c-a is left out");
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
        public void WriteCorners_ConvertsTheColorOfEveryCorner([Values] bool convertColors)
        {
            var vertices = QuadVertices();
            var triangles = QuadTriangles();
            var output = new NativeArray<WireVertex>(6, Allocator.Temp);
            WireframeMeshBuilder.WriteCorners(vertices, triangles, 0, 6, output, 0, convertColors);

            for (int i = 0; i < output.Length; i++)
            {
                float4 color = vertices[triangles[i].Index].Color;
                Assert.AreEqual(convertColors ? WireframeMeshBuilder.SrgbToLinear(color) : color, output[i].Color, $"corner {i}");
            }
        }

        [Test]
        public void WriteCorners_WritesAtOffset()
        {
            var output = new NativeArray<WireVertex>(6, Allocator.Temp);
            WireframeMeshBuilder.WriteCorners(QuadVertices(), QuadTriangles(), 3, 3, output, 3);

            Assert.AreEqual(new float4(0f, 0f, 0f, 0f), output[0].LineDistance, "nothing is written before the offset");
            Assert.AreEqual(1f, output[3].Position.x);
            Assert.AreEqual(3f, output[5].Position.x);
            Assert.AreEqual(1f, output[3].LineWidth.x, "lines are written behind it");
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
        public void Build_PutsEveryValueWhereTheShadersReadIt()
        {
            Mesh mesh = WireframeMeshBuilder.Build("Test", QuadVertices(), QuadTriangles(), default);

            void AssertAttribute(VertexAttribute attribute, string field, int dimension)
            {
                Assert.AreEqual((int)Marshal.OffsetOf<WireVertex>(field), mesh.GetVertexAttributeOffset(attribute), field);
                Assert.AreEqual(dimension, mesh.GetVertexAttributeDimension(attribute), field);
            }

            try
            {
                Assert.AreEqual(Marshal.SizeOf<WireVertex>(), mesh.GetVertexBufferStride(0));
                AssertAttribute(VertexAttribute.Position, nameof(WireVertex.Position), 3);
                AssertAttribute(VertexAttribute.Normal, nameof(WireVertex.Normal), 3);
                AssertAttribute(VertexAttribute.Color, nameof(WireVertex.Color), 4);
                AssertAttribute(VertexAttribute.TexCoord0, nameof(WireVertex.UV), 2);
                AssertAttribute(VertexAttribute.TexCoord1, nameof(WireVertex.LineDistance), 4);
                AssertAttribute(VertexAttribute.TexCoord2, nameof(WireVertex.LineWidth), 4);
            }
            finally
            {
                Object.DestroyImmediate(mesh);
            }
        }

        [Test]
        public void Build_GivesEveryRangeItsOwnSubMesh()
        {
            var ranges = new NativeArray<SubMeshRange>(3, Allocator.Temp);
            ranges[0] = new SubMeshRange { StartIndex = 3, IndexCount = 3 };
            ranges[1] = new SubMeshRange { StartIndex = 0, IndexCount = 0 };
            ranges[2] = new SubMeshRange { StartIndex = 0, IndexCount = 6 };
            Mesh mesh = WireframeMeshBuilder.Build("Test", QuadVertices(), QuadTriangles(), ranges);

            try
            {
                Assert.AreEqual(3, mesh.subMeshCount);
                Assert.AreEqual(9, mesh.vertexCount);
                Assert.AreEqual(new int2(0, 3), new int2(mesh.GetSubMesh(0).indexStart, mesh.GetSubMesh(0).indexCount));
                Assert.AreEqual(0, mesh.GetSubMesh(1).indexCount);
                Assert.AreEqual(new int2(3, 6), new int2(mesh.GetSubMesh(2).indexStart, mesh.GetSubMesh(2).indexCount));
            }
            finally
            {
                Object.DestroyImmediate(mesh);
            }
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

        private static string Shader([CallerFilePath] string thisFile = "")
        {
            return File.ReadAllText(Path.Combine(
                Path.GetDirectoryName(thisFile), "..", "Shaders", "NeonWireframe.shader"));
        }

        [Test]
        public void HazeDepth_IsWhereTheShaderHasJustFadedAThingOut([Values(0.007f, 0.008f, 0.009f)] float fogDensity)
        {
            Match factor = Regex.Match(Shader(), @"seen = saturate\(ComputeFogIntensity\([\w.]+\) \* ([\d.]+)\)");
            Assert.IsTrue(factor.Success, "The shader fades things out in another way now");
            float strength = float.Parse(factor.Groups[1].Value, CultureInfo.InvariantCulture);

            float Seen(float metres) => strength * math.exp(-math.pow(fogDensity * metres, 2f));
            float depth = ProceduralMeshRenderer.HazeDepth(fogDensity);

            Assert.Less(Seen(depth), 0.5f / 255f, "Not drawn, although there is something of it left");
            Assert.Greater(Seen(depth * 0.9f), 1f / 255f, "Drawn, although nothing is left of it for long");
        }
    }
}
