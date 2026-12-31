// Nightflow - Mesh Generation Tests
// Builds the road, its tunnels and overpasses, the vehicles, the hazards and the lamps as
// the game does and looks at the result: panels must face the driver, and the dashes, posts
// and ribs along the road must stand on the lines of its grid.

using System;
using System.Collections.Generic;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Nightflow.Buffers;
using Nightflow.Components;
using Nightflow.Config;
using Nightflow.Systems;
using Nightflow.Tags;
using Nightflow.Utilities;

namespace Nightflow.Tests
{
    [TestFixture]
    public class MeshGenerationTests
    {
        private const int RoadSurface = 0, Barrier = 1, LaneMarking = 2, VehicleLamps = 7;

        private delegate void Generate(
            DynamicBuffer<MeshVertex> vertices,
            DynamicBuffer<MeshTriangle> triangles,
            DynamicBuffer<SubMeshRange> subMeshes);

        private sealed class Built
        {
            public MeshVertex[] Vertices;
            public MeshTriangle[] Triangles;
            public SubMeshRange[] Ranges;

            public MeshVertex Corner(int index) => Vertices[Triangles[index].Index];

            public SubMeshRange Range(int material) => Array.Find(Ranges, range => range.MaterialType == material);

            /// <summary>
            /// Every line of a range: where it starts and ends and how wide it is.
            /// </summary>
            public IEnumerable<(float3 From, float3 To, float Width)> Lines(SubMeshRange range)
            {
                for (int i = range.StartIndex; i < range.StartIndex + range.IndexCount; i++)
                {
                    float width = 1f - Triangles[i].LineFade;
                    if (width > 0f)
                        yield return (Corner(i).Position, Corner(i % 3 == 2 ? i - 2 : i + 1).Position, width);
                }
            }
        }

        private static Built Build(Generate generate)
        {
            using (var world = new World("Mesh generation"))
            {
                Entity entity = world.EntityManager.CreateEntity();
                world.EntityManager.AddBuffer<MeshVertex>(entity);
                world.EntityManager.AddBuffer<MeshTriangle>(entity);
                world.EntityManager.AddBuffer<SubMeshRange>(entity);
                var vertices = world.EntityManager.GetBuffer<MeshVertex>(entity);
                var triangles = world.EntityManager.GetBuffer<MeshTriangle>(entity);
                var subMeshes = world.EntityManager.GetBuffer<SubMeshRange>(entity);
                generate(vertices, triangles, subMeshes);

                var built = new Built
                {
                    Vertices = new MeshVertex[vertices.Length],
                    Triangles = new MeshTriangle[triangles.Length],
                    Ranges = new SubMeshRange[subMeshes.Length]
                };
                for (int i = 0; i < vertices.Length; i++) built.Vertices[i] = vertices[i];
                for (int i = 0; i < triangles.Length; i++) built.Triangles[i] = triangles[i];
                for (int i = 0; i < subMeshes.Length; i++) built.Ranges[i] = subMeshes[i];
                return built;
            }
        }

        /// <summary>
        /// What the road can ask of a mesh at its hardest. Each names the segment
        /// that has the most of it, out of many a run could have late on.
        /// </summary>
        public enum Stretch { SharpestBend, HardestTurnIn, SteepestHill, TightestCrest }

        private static readonly HermiteSpline[] Hardest = FindHardestStretches();

        private static HermiteSpline[] FindHardestStretches()
        {
            var hardest = new HermiteSpline[4];
            var most = new float[4];
            for (uint seed = 1; seed <= 10; seed++)
            {
                foreach (HermiteSpline spline in WindingRoad(seed, 200))
                {
                    float3 start = math.normalize(spline.T0), end = math.normalize(spline.T1);
                    float before = CurvatureAt(spline, 0f), after = CurvatureAt(spline, 1f), length = LengthOf(spline);
                    var has = new float[4];
                    has[(int)Stretch.SharpestBend] = math.min(math.abs(before), math.abs(after));
                    has[(int)Stretch.HardestTurnIn] = math.abs(after - before) / length;
                    has[(int)Stretch.SteepestHill] = math.min(math.abs(start.y), math.abs(end.y));
                    has[(int)Stretch.TightestCrest] = (start.y - end.y) / length;

                    for (int i = 0; i < has.Length; i++)
                    {
                        if (has[i] <= most[i])
                            continue;
                        most[i] = has[i];
                        hardest[i] = spline;
                    }
                }
            }
            return hardest;
        }

        /// <summary>Segments in a row, winding as much as the road ever does.</summary>
        private static HermiteSpline[] WindingRoad(uint seed, int count)
        {
            RoadPlanState state = RoadPlan.Start(new float3(0f, 0f, 400f), 0f, 0f, seed);
            var road = new HermiteSpline[count];
            for (int i = 0; i < count; i++)
            {
                RoadPiece piece = RoadPlan.Next(ref state, 1f, 60f);
                road[i] = new HermiteSpline { P0 = piece.P0, T0 = piece.T0, P1 = piece.P1, T1 = piece.T1 };
            }
            return road;
        }

        private static float CurvatureAt(HermiteSpline spline, float t)
        {
            return SplineUtilities.EvaluateSignedCurvature(spline.P0, spline.T0, spline.P1, spline.T1, t);
        }

        private static float LengthOf(HermiteSpline spline)
        {
            return SplineUtilities.ApproximateArcLength(spline.P0, spline.T0, spline.P1, spline.T1, 64);
        }

        private static Built Road(HermiteSpline spline)
        {
            return Build((vertices, triangles, subMeshes) =>
            {
                ProceduralMeshData meshData = default;
                MeshBounds bounds = default;
                ProceduralRoadMeshSystem.GenerateRoad(vertices, triangles, subMeshes, spline,
                    new TrackSegment { Length = LengthOf(spline) }, ref meshData, ref bounds);
            });
        }

        private static Built Tunnel(HermiteSpline spline, bool isEntry = false, bool isExit = false)
        {
            return Build((vertices, triangles, subMeshes) => TunnelMeshGenerationSystem.GenerateTunnel(
                vertices, triangles, subMeshes, new TunnelGeometry
                {
                    WallHeight = 4.5f,
                    CeilingHeight = 6f,
                    WallOffset = RoadGrid.Width / 2f + 0.5f,
                    ArchSegments = 8,
                    LengthSegments = RowCount(spline) - 1,
                    IsEntry = isEntry,
                    IsExit = isExit
                }, spline));
        }

        private static Built OverpassBarriers(HermiteSpline spline)
        {
            return Build((vertices, triangles, subMeshes) => OverpassBarrierMeshSystem.GenerateBarriers(
                vertices, triangles, subMeshes, new OverpassGeometry
                {
                    BarrierOffset = RoadGrid.Width / 2f + 0.1f,
                    BarrierHeight = 1.2f,
                    DeckDepth = 0.6f,
                    LengthSegments = RowCount(spline) - 1
                }, spline));
        }

        private static Built Hazard(HazardType type)
        {
            return Build((vertices, triangles, subMeshes) =>
            {
                HazardMeshData meshData = default;
                ProceduralHazardMeshSystem.GenerateHazard(type, vertices, triangles, subMeshes, ref meshData);
            });
        }

        private static Built Vehicle(int bodyStyle, bool generateLights = true)
        {
            return Build((vertices, triangles, subMeshes) => ProceduralVehicleMeshSystem.GenerateUndamagedMesh(
                MeshDataOf(bodyStyle), vertices, triangles, subMeshes, generateLights));
        }

        private static VehicleMeshData MeshDataOf(int bodyStyle)
        {
            return new VehicleMeshData
            {
                BodyStyle = bodyStyle,
                WireframeColor = new float4(0f, 1f, 1f, 0.5f),
                GlowIntensity = 1.5f
            };
        }

        private static Built Lamp(int type)
        {
            return Build((vertices, triangles, subMeshes) => ProceduralLightMeshSystem.GenerateFixture(
                vertices, triangles, subMeshes,
                new LightFixtureMeshData { FixtureType = type, PoleHeight = 8f, ArmLength = 2.5f },
                new float3(1f, 0.8f, 0.5f)));
        }

        private static Built OverpassPillar()
        {
            return Build((vertices, triangles, subMeshes) => OverpassPillarMeshSystem.GeneratePillar(
                vertices, triangles, subMeshes, new PillarGeometry
                {
                    Height = 8f,
                    Width = 1.5f,
                    Forward = new float3(0.6f, 0f, 0.8f),
                    Right = new float3(0.8f, 0f, -0.6f)
                }));
        }

        public enum Kind
        {
            Road, Tunnel, OverpassBarriers, OverpassPillar,
            Cone, LooseTire, Debris, BarrierBlock, CrashedCar,
            Sedan, Suv, Truck, PoliceCar, Ambulance, FireEngine,
            Streetlight, TunnelLight, OverpassLight
        }

        /// <summary>The road and what follows it once for every kind of stretch, the rest once.</summary>
        private static IEnumerable<Built> BuildAll(Kind kind)
        {
            if (kind > Kind.OverpassBarriers)
            {
                yield return Build(kind);
                yield break;
            }

            foreach (HermiteSpline spline in Hardest)
            {
                yield return kind == Kind.Road ? Road(spline)
                    : kind == Kind.Tunnel ? Tunnel(spline)
                    : OverpassBarriers(spline);
            }
        }

        private static Built Build(Kind kind)
        {
            switch (kind)
            {
                case Kind.OverpassPillar: return OverpassPillar();
                case Kind.Cone: return Hazard(HazardType.Cone);
                case Kind.LooseTire: return Hazard(HazardType.LooseTire);
                case Kind.Debris: return Hazard(HazardType.Debris);
                case Kind.BarrierBlock: return Hazard(HazardType.Barrier);
                case Kind.CrashedCar: return Hazard(HazardType.CrashedCar);
                case Kind.Sedan: return Vehicle(0);
                case Kind.Suv: return Vehicle(1);
                case Kind.Truck: return Vehicle(2);
                case Kind.PoliceCar: return Vehicle(3);
                case Kind.Ambulance: return Vehicle(4);
                case Kind.FireEngine: return Vehicle(5);
                case Kind.Streetlight: return Lamp(0);
                case Kind.TunnelLight: return Lamp(1);
                case Kind.OverpassLight: return Lamp(2);
                default: throw new ArgumentOutOfRangeException(nameof(kind));
            }
        }

        [Test]
        public void Panels_FaceTheWayTheyAreLit([Values] Kind kind)
        {
            // The shaders leave out panels seen from behind
            foreach (Built mesh in BuildAll(kind))
            {
                Assert.Greater(mesh.Triangles.Length, 0);

                for (int i = 0; i < mesh.Triangles.Length; i += 3)
                {
                    MeshVertex a = mesh.Corner(i), b = mesh.Corner(i + 1), c = mesh.Corner(i + 2);
                    float3 facing = math.cross(b.Position - a.Position, c.Position - a.Position);
                    if (math.length(facing) < 1e-7f)
                        continue;

                    // The narrow top of a barrier shares the corners of its sides, whose
                    // normals cancel out: it has to face up
                    facing = math.normalize(facing);
                    float toLight = math.dot(facing, a.Normal + b.Normal + c.Normal);
                    if (math.abs(toLight) < 0.05f)
                        toLight = facing.y;

                    Assert.Greater(toLight, 0f, $"panel at {a.Position}, {b.Position}, {c.Position}");
                }
            }
        }

        [Test]
        public void Ranges_HoldEveryTriangleOnce([Values] Kind kind)
        {
            foreach (Built mesh in BuildAll(kind))
            {
                int next = 0;
                foreach (SubMeshRange range in mesh.Ranges)
                {
                    Assert.AreEqual(next, range.StartIndex);
                    Assert.Greater(range.IndexCount, 0);
                    Assert.AreEqual(0, range.IndexCount % 3);
                    next += range.IndexCount;
                }

                Assert.AreEqual(mesh.Triangles.Length, next);
            }
        }

        // ----- The road's grid -----

        /// <summary>Rows of the grid, both ends included.</summary>
        private static int RowCount(HermiteSpline spline) => Rows(spline).Length;

        /// <summary>A cross line of the grid: its middle, and which ways are right, up and along there.</summary>
        private struct Row
        {
            public float3 Middle, Across, Up, Along;
        }

        private static Row[] Rows(HermiteSpline spline)
        {
            Built road = Road(spline);
            SubMeshRange surface = road.Range(RoadSurface);
            int vertexCount = 0;
            for (int i = surface.StartIndex; i < surface.StartIndex + surface.IndexCount; i++)
                vertexCount = math.max(vertexCount, road.Triangles[i].Index + 1);

            int perRow = RoadGrid.Columns + 1;
            var rows = new Row[vertexCount / perRow];
            for (int row = 0; row < rows.Length; row++)
            {
                MeshVertex left = road.Vertices[row * perRow], right = road.Vertices[row * perRow + perRow - 1];
                float3 across = math.normalize(right.Position - left.Position);
                rows[row] = new Row
                {
                    Middle = (left.Position + right.Position) / 2f,
                    Across = across,
                    Up = left.Normal,
                    Along = math.cross(across, left.Normal)
                };
            }
            return rows;
        }

        /// <summary>
        /// The row whose cross line runs right below a point, -1 if there is none.
        /// </summary>
        private static int RowBelow(Row[] rows, float3 point)
        {
            for (int row = 0; row < rows.Length; row++)
            {
                float3 from = point - rows[row].Middle;
                if (math.abs(math.dot(from, rows[row].Along)) < 0.2f && math.length(from) < 12f)
                    return row;
            }
            return -1;
        }

        [Test]
        public void Road_RowsStandSquareToTheRoad([Values] Stretch stretch)
        {
            Row[] rows = Rows(Hardest[(int)stretch]);
            for (int row = 0; row < rows.Length; row++)
            {
                Assert.AreEqual(1f, math.length(rows[row].Along), 1e-4f, "up is at right angles to the cross line");
                if (row == 0 || row == rows.Length - 1)
                    continue;

                float3 ahead = math.normalize(rows[row + 1].Middle - rows[row - 1].Middle);
                Assert.Less(math.distance(ahead, rows[row].Along), 0.001f, $"row {row}");
            }
        }

        [Test]
        public void Road_HasTheLinesOfTheGrid([Values] Stretch stretch)
        {
            HermiteSpline spline = Hardest[(int)stretch];
            Built road = Road(spline);
            var rows = Rows(spline);
            var alongTheRoad = new float[RoadGrid.Columns + 1];
            var acrossTheRoad = new float[rows.Length];

            foreach (var (from, to, width) in road.Lines(road.Range(RoadSurface)))
            {
                int row = RowBelow(rows, from), nextRow = RowBelow(rows, to);
                Assert.GreaterOrEqual(math.min(row, nextRow), 0, "lines only cross on a row");
                float offset = math.dot(from - rows[row].Middle, rows[row].Across);
                float nextOffset = math.dot(to - rows[nextRow].Middle, rows[nextRow].Across);

                if (row == nextRow)
                {
                    acrossTheRoad[row] += width * math.abs(nextOffset - offset);
                }
                else
                {
                    Assert.AreEqual(offset, nextOffset, 0.02f, "no line is slanted");
                    for (int line = 0; line <= RoadGrid.Columns; line++)
                    {
                        if (math.abs(RoadGrid.GetLineOffset(line) - offset) < 0.02f)
                            alongTheRoad[line] += width / (rows.Length - 1);
                    }
                }
            }

            // Each panel draws its own half, so the lines inside the road are there twice
            for (int line = 0; line <= RoadGrid.Columns; line++)
            {
                float panels = line == 0 || line == RoadGrid.Columns ? 1f : 2f;
                Assert.AreEqual(panels * (1f - RoadGrid.GetLineFade(line)), alongTheRoad[line], 1e-3f, $"line {line}");
            }
            for (int row = 0; row < rows.Length; row++)
            {
                float panels = row == 0 || row == rows.Length - 1 ? 1f : 2f;
                Assert.AreEqual(panels * RoadGrid.Width, acrossTheRoad[row], 0.01f, $"row {row}");
            }
        }

        [Test]
        public void Road_SegmentsJoinWithoutAGap()
        {
            // At the edges too: both lean the same there
            HermiteSpline[] road = WindingRoad(3u, 40);
            Row[] before = Rows(road[0]);
            for (int i = 1; i < road.Length; i++)
            {
                Row[] after = Rows(road[i]);
                Row end = before[before.Length - 1], start = after[0];
                float3 edge = 0.5f * RoadGrid.Width;

                Assert.Less(math.distance(end.Middle, start.Middle), 0.001f, $"segment {i}");
                Assert.Less(math.distance(end.Across * edge, start.Across * edge), 0.05f, $"segment {i}");
                before = after;
            }
        }

        [Test]
        public void LaneMarkings_LightUpTheGrid([Values] Stretch stretch)
        {
            // Dashes on the three lines between the lanes, solid lines at the outer edges
            HermiteSpline spline = Hardest[(int)stretch];
            Built road = Road(spline);
            var rows = Rows(spline);
            SubMeshRange markings = road.Range(LaneMarking);
            int dashes = 0, leftEdges = 0, rightEdges = 0;

            for (int i = markings.StartIndex; i < markings.StartIndex + markings.IndexCount; i += 6)
            {
                // The corners of a panel go up its left side and back down the right one
                float3 start = (road.Corner(i).Position + road.Corner(i + 5).Position) / 2f;
                float3 end = (road.Corner(i + 1).Position + road.Corner(i + 2).Position) / 2f;
                int row = RowBelow(rows, start);
                Assert.GreaterOrEqual(row, 0, "it starts on a cross line");
                Assert.AreEqual(row + 1, RowBelow(rows, end), "and ends on the next one");

                float offset = math.dot(start - rows[row].Middle, rows[row].Across);
                float lanes = offset / GameConstants.LaneWidth;
                Assert.AreEqual(math.round(lanes), lanes, 0.01f, "it runs between two lanes");

                float height = math.dot(start - rows[row].Middle, rows[row].Up);
                Assert.That(height, Is.InRange(0.01f, 0.05f), "it lies on the road, not in it");

                if (math.abs(math.round(lanes)) < 2f)
                {
                    dashes++;
                    Assert.AreEqual(0, row % RoadGrid.CellsPerDash);
                }
                else if (lanes < 0f)
                {
                    leftEdges++;
                }
                else
                {
                    rightEdges++;
                }
            }

            int cells = rows.Length - 1;
            Assert.AreEqual(cells / RoadGrid.CellsPerDash * 3, dashes);
            Assert.AreEqual(cells, leftEdges);
            Assert.AreEqual(cells, rightEdges);
        }

        [Test]
        public void Posts_StandOnTheCrossLines([Values] bool overpass, [Values] Stretch stretch)
        {
            HermiteSpline spline = Hardest[(int)stretch];
            var rows = Rows(spline);
            Built mesh = overpass ? OverpassBarriers(spline) : Road(spline);
            SubMeshRange range = overpass ? mesh.Ranges[0] : mesh.Range(Barrier);

            int posts = 0;
            foreach (var (from, to, width) in mesh.Lines(range))
            {
                int row = RowBelow(rows, from);
                Assert.GreaterOrEqual(row, 0, $"line at {from}");
                if (math.dot(to - from, rows[row].Up) < 0.5f && math.dot(from - to, rows[row].Up) < 0.5f)
                    continue;

                posts++;

                // The barriers of an overpass end with it: nothing draws the other half
                bool isEnd = overpass && (row == 0 || row == rows.Length - 1);
                Assert.AreEqual(isEnd ? 2f : 1f, width, $"post at {from}");
            }

            // Two sides of two barriers, and the panels before and after a post both draw it
            Assert.AreEqual((rows.Length - 1) * 2 * 2 * 2, posts);
        }

        [Test]
        public void TunnelRibs_StandOnTheCrossLines([Values] bool isEntry, [Values] bool isExit)
        {
            HermiteSpline spline = Hardest[(int)Stretch.SharpestBend];
            var rows = Rows(spline);
            Built tunnel = Tunnel(spline, isEntry, isExit);
            var ribs = new List<float>[rows.Length];

            foreach (SubMeshRange range in tunnel.Ranges)
            {
                foreach (var (from, to, width) in tunnel.Lines(range))
                {
                    int row = RowBelow(rows, from);
                    Assert.GreaterOrEqual(row, 0, $"line at {from}");
                    if (row != RowBelow(rows, to))
                        continue;

                    if (ribs[row] == null)
                        ribs[row] = new List<float>();
                    ribs[row].Add(width);
                }
            }

            int last = rows.Length - 1;
            for (int row = 0; row <= last; row++)
            {
                bool isMouth = (isEntry && row == 0) || (isExit && row == last);
                bool isStrong = row % RoadGrid.CellsPerDash == 0;

                // Two walls and eight pieces of ceiling, drawn from both sides
                Assert.AreEqual(row == 0 || row == last ? 10 : 20, ribs[row].Count, $"row {row}");
                foreach (float width in ribs[row])
                {
                    if (isMouth)
                        Assert.AreEqual(2f, width, "no other panel draws the rest of the mouth's outline");
                    else if (isStrong)
                        Assert.AreEqual(1f, width, $"strong rib at row {row}");
                    else
                        Assert.That(width, Is.InRange(0.2f, 0.8f), $"faint rib at row {row}");
                }
            }
        }

        [Test]
        public void Streetlight_HoldsItsLampAtTheEndOfTheArm()
        {
            // The arm's last cross-section is a square around its end
            Built lamp = Lamp(0);
            SubMeshRange structure = lamp.Ranges[0], head = lamp.Ranges[1];
            float3 armEnd = 0f, low = float.MaxValue, high = float.MinValue;
            float reach = 0f;
            for (int i = structure.StartIndex; i < structure.StartIndex + structure.IndexCount; i++)
                reach = math.max(reach, lamp.Corner(i).Position.x);

            int corners = 0;
            for (int i = structure.StartIndex; i < structure.StartIndex + structure.IndexCount; i++)
            {
                if (lamp.Corner(i).Position.x < reach - 0.001f)
                    continue;
                armEnd += lamp.Corner(i).Position;
                corners++;
            }
            armEnd /= corners;

            for (int i = head.StartIndex; i < head.StartIndex + head.IndexCount; i++)
            {
                low = math.min(low, lamp.Corner(i).Position);
                high = math.max(high, lamp.Corner(i).Position);
            }

            Assert.IsTrue(math.all(armEnd > low) && math.all(armEnd < high), $"arm ends at {armEnd}, lamp from {low} to {high}");
        }

        // ----- Vehicles -----

        private delegate void AddParts(ref WireModel model);

        private static void AssertBuiltFrom(Kind kind, int material, AddParts addBodyAndInterior, AddParts addLamps)
        {
            Built mesh = Build(kind);
            Assert.AreEqual(2, mesh.Ranges.Length);
            Assert.AreEqual(material, mesh.Ranges[0].MaterialType);
            Assert.AreEqual(VehicleLamps, mesh.Ranges[1].MaterialType);

            Built expected = Build((vertices, triangles, subMeshes) =>
            {
                var model = new WireModel(vertices, triangles, 1f);
                addBodyAndInterior(ref model);
                Assert.AreEqual(model.IndexCount, mesh.Ranges[0].IndexCount);
                addLamps(ref model);
            });
            CollectionAssert.AreEqual(
                Array.ConvertAll(expected.Vertices, vertex => vertex.Position),
                Array.ConvertAll(mesh.Vertices, vertex => vertex.Position));
        }

        [Test]
        public void Vehicles_HaveTheShapeOfTheirStyle()
        {
            AssertBuiltFrom(Kind.Sedan, 6,
                (ref WireModel model) => { SedanModel.AddBody(ref model); SedanModel.AddInterior(ref model); },
                (ref WireModel model) => SedanModel.AddLamps(ref model, 1f, 1f));
            AssertBuiltFrom(Kind.Suv, 6,
                (ref WireModel model) => { SuvModel.AddBody(ref model); SuvModel.AddInterior(ref model); },
                (ref WireModel model) => SuvModel.AddLamps(ref model, 1f, 1f));
            AssertBuiltFrom(Kind.Truck, 6,
                (ref WireModel model) => { TruckModel.AddBody(ref model); TruckModel.AddInterior(ref model); },
                (ref WireModel model) => TruckModel.AddLamps(ref model, 1f, 1f));
            AssertBuiltFrom(Kind.PoliceCar, 8,
                (ref WireModel model) => { PoliceModel.AddBody(ref model); PoliceModel.AddInterior(ref model); },
                (ref WireModel model) => PoliceModel.AddLamps(ref model, 1f, 1f));
            AssertBuiltFrom(Kind.Ambulance, 8,
                (ref WireModel model) => { AmbulanceModel.AddBody(ref model); AmbulanceModel.AddInterior(ref model); },
                (ref WireModel model) => AmbulanceModel.AddLamps(ref model, 1f, 1f));
            AssertBuiltFrom(Kind.FireEngine, 8,
                (ref WireModel model) => { FireEngineModel.AddBody(ref model); FireEngineModel.AddInterior(ref model); },
                (ref WireModel model) => FireEngineModel.AddLamps(ref model, 1f, 1f));
        }

        [TestCase(SirenType.Police, Kind.PoliceCar, 0f, 0.4f, 1f)]
        [TestCase(SirenType.Ambulance, Kind.Ambulance, 1f, 1f, 1f)]
        [TestCase(SirenType.Fire, Kind.FireEngine, 1f, 0.12f, 0.06f)]
        public void EmergencyVehicles_LookLikeTheirSiren(SirenType siren, Kind kind, float red, float green, float blue)
        {
            using (var world = new World("Emergency vehicle"))
            {
                Entity vehicle = world.EntityManager.CreateEntity(
                    typeof(WorldTransform), typeof(EmergencyVehicleTag), typeof(EmergencyAI), typeof(SirenAudio));
                world.EntityManager.SetComponentData(vehicle, new SirenAudio { Type = siren });
                world.CreateSystem<ProceduralMeshInitSystem>().Update(world.Unmanaged);
                world.CreateSystem<ProceduralVehicleMeshSystem>().Update(world.Unmanaged);

                MeshVertex[] expected = Build(kind).Vertices;
                var vertices = world.EntityManager.GetBuffer<MeshVertex>(vehicle);
                Assert.AreEqual(expected.Length, vertices.Length);
                for (int i = 0; i < expected.Length; i++)
                {
                    // Once Burst has compiled the system, its last digits can differ
                    float3 position = vertices[i].Position;
                    Assert.Less(math.distance(expected[i].Position, position), 1e-4f, $"corner at {position}");
                }

                Assert.AreEqual(
                    new float4(red, green, blue, 1f),
                    world.EntityManager.GetComponentData<VehicleMeshData>(vehicle).WireframeColor);
            }
        }

        [Test]
        public void StreetLamps_AlternateSidesAcrossSegments()
        {
            using (var world = new World("Street lamps"))
            {
                // Segments of all lengths in a row, from the shortest the game builds to the longest
                int dashes = 0;
                for (int count = RoadPlan.ShortestPiece; count <= RoadPlan.LongestPiece; count++)
                {
                    float start = dashes * RoadPlan.Dash, length = count * RoadPlan.Dash;
                    Entity segment = world.EntityManager.CreateEntity(
                        typeof(TrackSegmentTag), typeof(TrackSegment), typeof(HermiteSpline));
                    world.EntityManager.SetComponentData(segment, new TrackSegment { Length = length, FirstDash = dashes });
                    world.EntityManager.SetComponentData(segment, new HermiteSpline
                    {
                        P0 = new float3(0f, 0f, start), T0 = new float3(0f, 0f, length),
                        P1 = new float3(0f, 0f, start + length), T1 = new float3(0f, 0f, length)
                    });
                    dashes += count;
                }

                world.CreateSystem<StreetlightSpawnSystem>().Update(world.Unmanaged);

                var lamps = new List<(float Z, int Side)>();
                using (EntityQuery query = world.EntityManager.CreateEntityQuery(typeof(Streetlight), typeof(WorldTransform)))
                using (NativeArray<Entity> found = query.ToEntityArray(Allocator.Temp))
                {
                    foreach (Entity lamp in found)
                        lamps.Add((world.EntityManager.GetComponentData<WorldTransform>(lamp).Position.z,
                                   world.EntityManager.GetComponentData<Streetlight>(lamp).Side));
                }

                lamps.Sort();
                Assert.AreEqual(dashes / 4f, lamps.Count, 1f);
                for (int i = 1; i < lamps.Count; i++)
                {
                    Assert.AreEqual(-lamps[i - 1].Side, lamps[i].Side, $"at {lamps[i].Z}");
                    Assert.AreEqual(4f * RoadPlan.Dash, lamps[i].Z - lamps[i - 1].Z, 0.05f, $"at {lamps[i].Z}");
                }
            }
        }

        [Test]
        public void Vehicles_AddTheirInteriorAfterTheBody(
            [Values(Kind.Sedan, Kind.Suv, Kind.Truck, Kind.PoliceCar, Kind.Ambulance, Kind.FireEngine, Kind.CrashedCar)] Kind kind)
        {
            // Only what is drawn before the interior can hide it. It has a color of its own.
            Built mesh = Build(kind);
            SubMeshRange body = mesh.Ranges[0];
            float4 interior = mesh.Corner(body.IndexCount - 1).Color;
            Assert.Greater(interior.z, interior.x);
            Assert.Greater(interior.z, interior.y);

            int first = 0;
            while (!mesh.Corner(first).Color.Equals(interior))
                first++;

            Assert.Greater(first, body.IndexCount / 2, "most of it is the body");
            for (int i = first; i < body.IndexCount; i++)
                Assert.AreEqual(interior, mesh.Corner(i).Color, $"at {mesh.Corner(i).Position}");
        }

        [Test]
        public void Ghost_IsSeeThroughAndHasNoLamps()
        {
            Built ghost = Vehicle(0, generateLights: false);
            Assert.AreEqual(1, ghost.Ranges.Length);
            foreach (MeshVertex vertex in ghost.Vertices)
                Assert.AreEqual(0.5f, vertex.Color.w);
        }

        // ----- Dents -----

        [Test]
        public void Dents_LeaveTheLampsTheirColor()
        {
            Built clean = Vehicle(0);
            Built dented = Build((vertices, triangles, subMeshes) =>
            {
                VehicleMeshData meshData = MeshDataOf(0);
                VehicleDamageVisualsSystem.RebuildMesh(
                    ref meshData, vertices, triangles, subMeshes, new float4(0.8f), 0f, 1f);
            });

            Assert.AreEqual(clean.Triangles.Length, dented.Triangles.Length);
            SubMeshRange lamps = clean.Ranges[1];
            Assert.AreEqual(clean.Triangles.Length, lamps.StartIndex + lamps.IndexCount);

            int moved = 0, recolored = 0;
            for (int i = 0; i < clean.Triangles.Length; i++)
            {
                MeshVertex before = clean.Corner(i), after = dented.Corner(i);
                if (i >= lamps.StartIndex)
                {
                    Assert.AreEqual(before.Color, after.Color, $"lamp at {before.Position}");
                    moved += math.distance(before.Position, after.Position) > 0.1f ? 1 : 0;
                }
                else
                {
                    recolored += before.Color.Equals(after.Color) ? 0 : 1;
                }
            }

            Assert.AreEqual(lamps.IndexCount, moved, "they bend with the body");
            Assert.Greater(recolored, 0);
        }

        [Test]
        public void Dents_MoveNeighborsTogether()
        {
            // Points 1 cm apart, all over a car, dented as much as the game can
            var random = new Unity.Mathematics.Random(3u);
            var points = new List<float3>();
            for (int i = 0; i < 4000; i++)
            {
                float3 point = random.NextFloat3(new float3(-0.9f, 0f, -2.25f), new float3(0.9f, 1.4f, 2.25f));
                points.Add(point);
                points.Add(point + random.NextFloat3Direction() * 0.01f);
            }

            Built dented = Build((vertices, triangles, subMeshes) =>
            {
                foreach (float3 point in points)
                    vertices.Add(new MeshVertex { Position = point, Color = 1f });
                VehicleDamageVisualsSystem.ApplyDeformation(vertices, points.Count, 1f, 1f, 4.5f, 1.8f);
            });

            float furthest = 0f;
            for (int i = 0; i < points.Count; i += 2)
            {
                float3 move = dented.Vertices[i].Position - points[i];
                float3 neighborsMove = dented.Vertices[i + 1].Position - points[i + 1];
                Assert.Less(math.distance(move, neighborsMove), 0.02f, $"torn apart at {points[i]}");
                furthest = math.max(furthest, math.length(move));

                Assert.GreaterOrEqual(dented.Vertices[i].Position.y, math.min(points[i].y, 0f), "nothing goes through the road");
            }

            Assert.Greater(furthest, 0.3f, "there is a dent");
        }
    }
}
