// Nightflow - Wire Model Tests
// Most parts of a vehicle are only described for the right side, and the left side
// is added as their mirror image. It must look the same down to the glow.

using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Nightflow.Buffers;
using Nightflow.Utilities;

namespace Nightflow.Tests
{
    [TestFixture]
    public class WireModelTests
    {
        private delegate void AddParts(ref WireModel model);

        private static List<WireVertex> Build(bool mirrored, AddParts addParts)
        {
            using (var world = new World("Wire model"))
            {
                Entity entity = world.EntityManager.CreateEntity();
                world.EntityManager.AddBuffer<MeshVertex>(entity);
                world.EntityManager.AddBuffer<MeshTriangle>(entity);
                var vertexBuffer = world.EntityManager.GetBuffer<MeshVertex>(entity);
                var triangleBuffer = world.EntityManager.GetBuffer<MeshTriangle>(entity);

                var model = new WireModel(vertexBuffer, triangleBuffer, new float4(1f)) { Mirrored = mirrored };
                addParts(ref model);

                var vertices = new NativeArray<MeshVertex>(vertexBuffer.Length, Allocator.Temp);
                for (int i = 0; i < vertices.Length; i++)
                    vertices[i] = vertexBuffer[i];
                var triangles = new NativeArray<MeshTriangle>(triangleBuffer.Length, Allocator.Temp);
                for (int i = 0; i < triangles.Length; i++)
                    triangles[i] = triangleBuffer[i];

                var corners = new NativeArray<WireVertex>(triangles.Length, Allocator.Temp);
                WireframeMeshBuilder.WriteCorners(vertices, triangles, 0, triangles.Length, corners, 0);
                return corners.ToList();
            }
        }

        /// <summary>
        /// Every triangle of the finished mesh as text: where its corners are and
        /// what they know about the lines around them. Mirrored parts are turned
        /// back, so both sides have to give the same.
        /// </summary>
        private static List<string> Describe(bool mirrored, AddParts addParts)
        {
            List<WireVertex> corners = Build(mirrored, addParts);
            var described = new List<string>();
            for (int i = 0; i < corners.Count; i += WireframeMeshBuilder.CornersPerTriangle)
            {
                var texts = new List<string>();
                for (int corner = 0; corner < WireframeMeshBuilder.CornersPerTriangle; corner++)
                    texts.Add(Describe(corners[i + corner], mirrored));
                described.Add(string.Join(" | ", texts.OrderBy(text => text)));
            }

            return described.OrderBy(text => text).ToList();
        }

        private static string Describe(WireVertex corner, bool mirrored)
        {
            float3 position = corner.Position;
            if (mirrored)
                position.x = -position.x;

            IEnumerable<string> lines = Enumerable.Range(0, WireframeMeshBuilder.LinesPerTriangle)
                .Where(i => corner.LineWidth[i] > 0f)
                .Select(i => $"{Rounded(corner.LineDistance[i])} x {Rounded(corner.LineWidth[i])}")
                .OrderBy(text => text);
            return $"{Rounded(position.x)} {Rounded(position.y)} {Rounded(position.z)}: {string.Join(", ", lines)}";
        }

        private static string Rounded(float value)
        {
            // Without a minus in front of zero
            return (math.round(value * 1000f) / 1000f + 0f).ToString("0.000", System.Globalization.CultureInfo.InvariantCulture);
        }

        [Test]
        public void Mirrored_Band_HasTheSameLines()
        {
            // A door panel with bends in both of its long sides
            AddParts door = (ref WireModel model) =>
            {
                var lower = new WirePath { { 0.9f, 0.2f, -1f }, { 0.95f, 0.25f, -0.3f }, { 0.9f, 0.2f, 1f } };
                var upper = new WirePath { { 0.8f, 0.9f, -1f }, { 0.85f, 0.95f, 0.4f }, { 0.8f, 0.9f, 1f } };
                model.AddBand(lower, upper, -1f, 1f, WirePanels.EdgeLine, 0.3f, WirePanels.FullLine, 0.5f);
            };

            CollectionAssert.AreEqual(Describe(false, door), Describe(true, door));
        }

        [Test]
        public void Mirrored_Parts_HaveTheSameLines()
        {
            AddParts parts = (ref WireModel model) =>
            {
                CarParts.AddWheel(ref model, new float3(0.86f, 0.31f, 1.3f), 0.31f, 0.22f, 0.37f, 0.2f);
                CarParts.AddMirror(ref model, new float3(0.96f, 0.9f, 0.6f), 0.18f, 0.12f);
                CarParts.AddSeat(ref model, new float3(0.37f, 0.28f, 0.1f), 0.22f);
                model.AddTriangle(new float3(0.5f, 0f, 0f), new float3(0.5f, 1f, 0f), new float3(0.7f, 1f, 1f),
                    0.2f, WirePanels.NoLine, 0.6f);
            };

            CollectionAssert.AreEqual(Describe(false, parts), Describe(true, parts));
        }

        [Test]
        public void Bands_AlongTheSameLineMeetCornerToCorner([Values] bool mirrored)
        {
            // A corner of one band in the middle of an edge of the other one would leave
            // that edge as soon as a dent moves them
            AddParts side = (ref WireModel model) =>
            {
                var lower = new WirePath { { 0.9f, 0.2f, -1f }, { 0.95f, 0.25f, -0.3f }, { 0.95f, 0.25f, 0.2f }, { 0.9f, 0.2f, 1f } };
                var middle = new WirePath { { 1f, 0.6f, -1f }, { 1.05f, 0.6f, 0.5f }, { 1f, 0.6f, 1f } };
                var upper = new WirePath { { 0.8f, 0.9f, -1f }, { 0.85f, 0.95f, -0.6f }, { 0.8f, 0.9f, 1f } };
                model.AddBand(lower, middle, -1f, 1f);
                model.AddBand(middle, upper, -1f, 1f);
            };

            List<WireVertex> corners = Build(mirrored, side);
            foreach (WireVertex corner in corners)
            {
                for (int i = 0; i < corners.Count; i++)
                {
                    int next = i % 3 == 2 ? i - 2 : i + 1;
                    float3 from = corners[i].Position, edge = corners[next].Position - from;
                    float share = math.dot(corner.Position - from, edge) / math.lengthsq(edge);
                    bool isBetween = share > 0.001f && share < 0.999f
                        && math.distance(corner.Position, from + edge * share) < 0.001f;
                    Assert.IsFalse(isBetween, $"corner at {corner.Position} on an edge from {from}");
                }
            }
        }

        [Test]
        public void Band_KeepsItsOutline([Values] bool mirrored)
        {
            // Both long sides have bends, at different places
            AddParts band = (ref WireModel model) =>
            {
                var lower = new WirePath { { 1f, 0f, 0f }, { 1f, -0.2f, 0.3f }, { 1f, 0f, 1f } };
                var upper = new WirePath { { 1f, 1f, 0f }, { 1f, 1.1f, 0.5f }, { 1f, 1.1f, 0.8f }, { 1f, 1f, 1f } };
                model.AddBand(lower, upper, 0f, 1f);
            };

            float area = 0f;
            List<WireVertex> corners = Build(mirrored, band);
            Assert.AreEqual(5 * WireframeMeshBuilder.CornersPerTriangle, corners.Count, "one triangle for each step along a line");
            for (int i = 0; i < corners.Count; i += WireframeMeshBuilder.CornersPerTriangle)
            {
                float3 facing = 0.5f * math.cross(
                    corners[i + 1].Position - corners[i].Position, corners[i + 2].Position - corners[i].Position);
                Assert.Greater(math.dot(facing, corners[i].Normal), 0f);
                area += math.abs(facing.x);
            }

            Assert.AreEqual(1f + 0.1f + 0.065f, area, 1e-4f, "no overlaps and no gaps");
        }

        [Test]
        public void Path_FindsTheWayBetweenItsPoints()
        {
            // Two of the points are close together, as at a pillar
            var path = new WirePath { { 1f, 0f, 0f }, { 2f, 4f, 1f }, { 2f, 5f, 1.02f }, { 0f, 5f, 2f } };
            Assert.AreEqual(new float3(1.25f, 1f, 0.25f), path.At(0.25f));
            Assert.AreEqual(path.Start, path.At(-1f));
            Assert.AreEqual(path.End, path.At(3f));

            Assert.AreEqual(1f, path.NextAfter(0f));
            Assert.AreEqual(1.02f, path.NextAfter(1f));
            Assert.AreEqual(2f, path.NextAfter(1.02f));
            Assert.AreEqual(float.MaxValue, path.NextAfter(2f));

            Assert.AreEqual(new float3(-1.25f, 1f, 0.25f), path.Opposite().At(0.25f));
        }

        [Test]
        public void Block_FacesOutward([Values] bool mirrored)
        {
            List<WireVertex> corners = Build(mirrored, (ref WireModel model) => model.AddBlock(
                new float3(0.5f, 0f, 0f), new float2(0.2f, 0.3f), new float3(0.6f, 1f, 0.1f), new float2(0.1f, 0.2f)));
            Assert.AreEqual(5 * 2 * WireframeMeshBuilder.CornersPerTriangle, corners.Count, "all sides but the underside");

            var middle = new float3(mirrored ? -0.55f : 0.55f, 0.5f, 0.05f);
            for (int i = 0; i < corners.Count; i += WireframeMeshBuilder.CornersPerTriangle)
            {
                float3 facing = math.cross(
                    corners[i + 1].Position - corners[i].Position, corners[i + 2].Position - corners[i].Position);
                Assert.Greater(math.dot(facing, corners[i].Position - middle), 0f, $"side at {corners[i].Position}");
            }
        }

        [Test]
        public void Lamp_ShowsTheMiddleOfItsSpot()
        {
            // The light shader is brightest at 0.5 and dark at 0 and 1
            List<WireVertex> corners = Build(false, (ref WireModel model) => model.AddLamp(
                new float3(0f, 0f, 0f), new float3(0f, 1f, 0f), new float3(1f, 1f, 0f), new float3(1f, 0f, 0f), new float2(0.5f, 0.8f)));

            foreach (WireVertex corner in corners)
            {
                Assert.AreEqual(corner.Position.x > 0.5f ? 0.75f : 0.25f, corner.UV.x, 1e-5f);
                Assert.AreEqual(corner.Position.y > 0.5f ? 0.9f : 0.1f, corner.UV.y, 1e-5f);
            }
        }

        [Test]
        public void Band_HasLinesOnlyAlongItsOutline([Values] bool mirrored)
        {
            const float fadeLower = 0.2f, fadeUpper = 0.4f, fadeRear = 0.6f, fadeFront = 0.8f;
            var outline = new List<(float3 From, float3 To, float Width)>
            {
                (new float3(1f, 0f, 0f), new float3(1f, -0.2f, 0.3f), 1f - fadeLower),
                (new float3(1f, -0.2f, 0.3f), new float3(1f, 0f, 1f), 1f - fadeLower),
                (new float3(1f, 1f, 0f), new float3(1f, 1.1f, 0.5f), 1f - fadeUpper),
                (new float3(1f, 1.1f, 0.5f), new float3(1f, 1.1f, 0.8f), 1f - fadeUpper),
                (new float3(1f, 1.1f, 0.8f), new float3(1f, 1f, 1f), 1f - fadeUpper),
                (new float3(1f, 0f, 0f), new float3(1f, 1f, 0f), 1f - fadeRear),
                (new float3(1f, 0f, 1f), new float3(1f, 1f, 1f), 1f - fadeFront)
            };

            AssertLines(mirrored, outline, (ref WireModel model) =>
            {
                var lower = new WirePath { outline[0].From, outline[1].From, outline[1].To };
                var upper = new WirePath { outline[2].From, outline[3].From, outline[4].From, outline[4].To };
                model.AddBand(lower, upper, 0f, 1f, fadeLower, fadeUpper, fadeRear, fadeFront);
            });
        }

        [Test]
        public void PanelWithWindow_HasTheLineOfEachSide([Values] bool mirrored)
        {
            const float fadeRear = 0.2f, fadeTop = 0.3f, fadeFront = 0.4f, fadeBottom = 0.5f, window = 1f - WirePanels.EdgeLine;
            var outline = new List<(float3 From, float3 To, float Width)>
            {
                (new float3(1f, 0f, 0f), new float3(1f, 1f, 0f), 1f - fadeRear),
                (new float3(1f, 1f, 0f), new float3(1f, 1f, 1f), 1f - fadeTop),
                (new float3(1f, 1f, 1f), new float3(1f, 0f, 1f), 1f - fadeFront),
                (new float3(1f, 0f, 1f), new float3(1f, 0f, 0f), 1f - fadeBottom),
                (new float3(1f, 0.25f, 0.25f), new float3(1f, 0.75f, 0.25f), window),
                (new float3(1f, 0.75f, 0.25f), new float3(1f, 0.75f, 0.75f), window),
                (new float3(1f, 0.75f, 0.75f), new float3(1f, 0.25f, 0.75f), window),
                (new float3(1f, 0.25f, 0.75f), new float3(1f, 0.25f, 0.25f), window)
            };

            AssertLines(mirrored, outline, (ref WireModel model) => model.AddPanelWithWindow(
                outline[0].From, outline[1].From, outline[2].From, outline[3].From, 0.25f,
                fadeRear, fadeTop, fadeFront, fadeBottom));
        }

        // The side of a car above a wheel: a panel with a corner that points into it
        private static readonly (float3 Corner, float Fade)[] Fender =
        {
            (new float3(1f, 1f, 0f), 0.2f), (new float3(1f, 1f, 1f), 0.3f), (new float3(1f, 0f, 1f), 0.4f),
            (new float3(1f, 0f, 0.7f), 0.5f), (new float3(1f, 0.3f, 0.4f), WirePanels.NoLine), (new float3(1f, 0.5f, 0f), WirePanels.NoLine)
        };

        private static void AddFender(ref WireModel model)
        {
            var outline = new WireOutline();
            foreach (var (corner, fade) in Fender)
                outline.Add(corner, fade);
            model.AddPanel(outline);
        }

        [Test]
        public void Panel_HasTheLineOfEachSide([Values] bool mirrored)
        {
            var outline = new List<(float3 From, float3 To, float Width)>();
            for (int i = 0; i < Fender.Length; i++)
            {
                if (Fender[i].Fade < WirePanels.NoLine)
                    outline.Add((Fender[i].Corner, Fender[(i + 1) % Fender.Length].Corner, 1f - Fender[i].Fade));
            }

            AssertLines(mirrored, outline, AddFender);
        }

        [Test]
        public void Panel_FillsItsOutlineAndFacesOut([Values] bool mirrored)
        {
            float area = 0f;
            List<WireVertex> corners = Build(mirrored, AddFender);
            for (int i = 0; i < corners.Count; i += WireframeMeshBuilder.CornersPerTriangle)
            {
                float3 facing = 0.5f * math.cross(
                    corners[i + 1].Position - corners[i].Position, corners[i + 2].Position - corners[i].Position);
                Assert.Greater(facing.x * (mirrored ? -1f : 1f), 0f);
                Assert.Greater(math.dot(facing, corners[i].Normal), 0f);
                area += math.length(facing);
            }

            Assert.AreEqual(1f - 0.4f * 0.4f - 0.5f * 0.3f * 0.3f, area, 1e-4f, "no overlaps and no gaps");
        }

        [Test]
        public void Panel_KnowsAllLinesThatMeetInACorner([Values] bool mirrored)
        {
            // Its triangles count as one panel. Otherwise the glow of a line would end
            // where the triangle ends that the line belongs to.
            foreach (WireVertex corner in Build(mirrored, AddFender))
            {
                int index = System.Array.FindIndex(Fender, side => math.distance(side.Corner.yz, corner.Position.yz) < 0.001f);
                if (index == 4)
                    continue; // It points into the panel: the line would go on beyond it

                int lines = Enumerable.Range(0, WireframeMeshBuilder.LinesPerTriangle)
                    .Count(i => corner.LineWidth[i] > 0f && corner.LineDistance[i] < 0.001f);
                int expected = new[] { index, (index + Fender.Length - 1) % Fender.Length }.Count(i => Fender[i].Fade < WirePanels.NoLine);
                Assert.AreEqual(expected, lines, $"at y = {corner.Position.y}, z = {corner.Position.z}");
            }
        }

        [Test]
        public void Outline_TheOtherWayAroundIsTheSamePanel([Values] bool mirrored)
        {
            // From the same first corner backward, each with the line to the one before it
            AddParts backward = (ref WireModel model) =>
            {
                var outline = new WireOutline();
                for (int i = Fender.Length; i > 0; i--)
                    outline.Add(Fender[i % Fender.Length].Corner, Fender[i - 1].Fade);
                model.AddPanel(outline.Reversed());
            };

            CollectionAssert.AreEqual(Describe(mirrored, AddFender), Describe(mirrored, backward));
        }

        /// <summary>
        /// Checks that parts have these lines, each of them once, and no others.
        /// </summary>
        private static void AssertLines(bool mirrored, List<(float3 From, float3 To, float Width)> outline, AddParts parts)
        {
            List<WireVertex> corners = Build(mirrored, parts);
            var found = new List<float>();
            for (int i = 0; i < corners.Count; i++)
            {
                WireVertex start = corners[i], end = corners[i % 3 == 2 ? i - 2 : i + 1];
                float3 side = mirrored ? new float3(-1f, 1f, 1f) : new float3(1f);
                List<float> expected = outline
                    .Where(line => IsOn(start.Position * side, line.From, line.To) && IsOn(end.Position * side, line.From, line.To))
                    .Select(line => line.Width).ToList();

                // A line runs along an edge of the triangle where both of its ends are on it
                List<float> lines = Enumerable.Range(0, WireframeMeshBuilder.LinesPerTriangle)
                    .Where(line => start.LineWidth[line] > 0f && start.LineDistance[line] < 0.001f && end.LineDistance[line] < 0.001f)
                    .Select(line => start.LineWidth[line]).ToList();
                Assert.AreEqual(expected.Count, lines.Count, $"lines from {start.Position} to {end.Position}");
                if (lines.Count > 0)
                    Assert.AreEqual(expected[0], lines[0], 1e-4f, $"width from {start.Position} to {end.Position}");
                found.AddRange(lines);
            }

            Assert.AreEqual(outline.Count, found.Count, "every line once");
        }

        private static bool IsOn(float3 point, float3 from, float3 to)
        {
            float share = math.saturate(math.dot(point - from, to - from) / math.distancesq(from, to));
            return math.distance(point, from + (to - from) * share) < 0.001f;
        }

        // A door of 1 m x 1 m whose window is half as wide and half as high
        private static void AddDoor(ref WireModel model)
        {
            model.AddPanelWithWindow(
                new float3(1f, 0f, 0f), new float3(1f, 1f, 0f), new float3(1f, 1f, 1f), new float3(1f, 0f, 1f), 0.25f,
                WirePanels.FullLine, WirePanels.FullLine, WirePanels.FullLine, WirePanels.FullLine);
        }

        [Test]
        public void PanelWithWindow_KnowsBothLinesThatMeetInACorner([Values] bool mirrored)
        {
            // Otherwise the glow breaks off along the line from the corner to the window
            int outerCorners = 0;
            foreach (WireVertex corner in Build(mirrored, AddDoor))
            {
                float2 place = math.abs(corner.Position.yz - 0.5f);
                if (math.cmin(place) < 0.49f)
                    continue;

                outerCorners++;
                int lines = Enumerable.Range(0, WireframeMeshBuilder.LinesPerTriangle)
                    .Count(i => corner.LineWidth[i] > 0f && corner.LineDistance[i] < 0.001f);
                Assert.AreEqual(2, lines, $"at y = {corner.Position.y}, z = {corner.Position.z}");
            }

            Assert.GreaterOrEqual(outerCorners, 4);
        }

        [Test]
        public void PanelWithWindow_LeavesTheWindowOpenAndFacesOut([Values] bool mirrored)
        {
            float area = 0f;
            List<WireVertex> corners = Build(mirrored, AddDoor);
            for (int i = 0; i < corners.Count; i += WireframeMeshBuilder.CornersPerTriangle)
            {
                float3 facing = 0.5f * math.cross(
                    corners[i + 1].Position - corners[i].Position, corners[i + 2].Position - corners[i].Position);
                area += facing.x;
                Assert.Greater(math.dot(facing, corners[i].Normal), 0f);
            }

            Assert.AreEqual(mirrored ? -0.75f : 0.75f, area, 1e-4f, "three quarters of the door");
        }
    }
}
