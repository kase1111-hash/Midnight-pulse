// Nightflow - Vehicle Model Tests
// The vehicles are built from panels in code. A panel that faces the wrong way, a
// gap in the body or a seat that sticks out through a door is easy to miss while
// writing them, so these tests look at every model from all sides.

using System.Collections.Generic;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Nightflow.Buffers;
using Nightflow.Systems;
using Nightflow.Utilities;

namespace Nightflow.Tests
{
    [TestFixture]
    public class VehicleModelTests
    {
        public enum Vehicle { Sedan, Suv, Truck, Police, Ambulance, FireEngine, Wreck }

        private static readonly Vehicle[] OnTheMove =
        {
            Vehicle.Sedan, Vehicle.Suv, Vehicle.Truck, Vehicle.Police, Vehicle.Ambulance, Vehicle.FireEngine
        };

        private struct Face
        {
            public float3 A;
            public float3 B;
            public float3 C;
            public float3 Normal;       // From the corners
            public float3 VertexNormal; // What the shader gets
            public bool IsInside;       // Part of the interior
            public bool IsLamp;
            public int FirstCorner;
            public float3 Fades;        // Of the lines from A to B, B to C and C to A
        }

        private struct Hit
        {
            public float Distance;
            public Face Face;
            public bool SeesFront;
        }

        private static void AddBody(Vehicle vehicle, ref WireModel model)
        {
            switch (vehicle)
            {
                case Vehicle.Sedan: SedanModel.AddBody(ref model); break;
                case Vehicle.Suv: SuvModel.AddBody(ref model); break;
                case Vehicle.Truck: TruckModel.AddBody(ref model); break;
                case Vehicle.Police: PoliceModel.AddBody(ref model); break;
                case Vehicle.Ambulance: AmbulanceModel.AddBody(ref model); break;
                case Vehicle.FireEngine: FireEngineModel.AddBody(ref model); break;
                case Vehicle.Wreck: WreckModel.AddBody(ref model); break;
            }
        }

        private static void AddInterior(Vehicle vehicle, ref WireModel model)
        {
            switch (vehicle)
            {
                case Vehicle.Sedan: SedanModel.AddInterior(ref model); break;
                case Vehicle.Suv: SuvModel.AddInterior(ref model); break;
                case Vehicle.Truck: TruckModel.AddInterior(ref model); break;
                case Vehicle.Police: PoliceModel.AddInterior(ref model); break;
                case Vehicle.Ambulance: AmbulanceModel.AddInterior(ref model); break;
                case Vehicle.FireEngine: FireEngineModel.AddInterior(ref model); break;
                case Vehicle.Wreck: WreckModel.AddInterior(ref model); break;
            }
        }

        private static void AddLamps(Vehicle vehicle, ref WireModel model)
        {
            switch (vehicle)
            {
                case Vehicle.Sedan: SedanModel.AddLamps(ref model, 1f, 1f); break;
                case Vehicle.Suv: SuvModel.AddLamps(ref model, 1f, 1f); break;
                case Vehicle.Truck: TruckModel.AddLamps(ref model, 1f, 1f); break;
                case Vehicle.Police: PoliceModel.AddLamps(ref model, 1f, 1f); break;
                case Vehicle.Ambulance: AmbulanceModel.AddLamps(ref model, 1f, 1f); break;
                case Vehicle.FireEngine: FireEngineModel.AddLamps(ref model, 1f, 1f); break;
                case Vehicle.Wreck: break; // Its lights are out
            }
        }

        private static List<Face> Build(Vehicle vehicle) => Build(vehicle, out _);

        /// <summary>
        /// The faces of the vehicle, and its corners as the shader gets them.
        /// </summary>
        private static List<Face> Build(Vehicle vehicle, out NativeArray<WireVertex> corners)
        {
            using (var world = new World("Vehicle models"))
            {
                Entity entity = world.EntityManager.CreateEntity();
                world.EntityManager.AddBuffer<MeshVertex>(entity);
                world.EntityManager.AddBuffer<MeshTriangle>(entity);
                var vertices = world.EntityManager.GetBuffer<MeshVertex>(entity);
                var triangles = world.EntityManager.GetBuffer<MeshTriangle>(entity);

                var model = new WireModel(vertices, triangles, new float4(1f));
                AddBody(vehicle, ref model);
                int interior = model.IndexCount;
                AddInterior(vehicle, ref model);
                int lamps = model.IndexCount;
                AddLamps(vehicle, ref model);

                var allVertices = new NativeArray<MeshVertex>(vertices.Length, Allocator.Temp);
                for (int i = 0; i < vertices.Length; i++)
                    allVertices[i] = vertices[i];
                var allTriangles = new NativeArray<MeshTriangle>(triangles.Length, Allocator.Temp);
                for (int i = 0; i < triangles.Length; i++)
                    allTriangles[i] = triangles[i];
                corners = new NativeArray<WireVertex>(triangles.Length, Allocator.Temp);
                WireframeMeshBuilder.WriteCorners(allVertices, allTriangles, 0, triangles.Length, corners, 0);

                var faces = new List<Face>();
                for (int i = 0; i < triangles.Length; i += 3)
                {
                    MeshVertex a = vertices[triangles[i].Index];
                    float3 b = vertices[triangles[i + 1].Index].Position;
                    float3 c = vertices[triangles[i + 2].Index].Position;
                    float3 normal = math.cross(b - a.Position, c - a.Position);

                    // Where a panel narrows to a point its last triangle has no size
                    if (math.length(normal) < 1e-7f)
                        continue;

                    faces.Add(new Face
                    {
                        A = a.Position,
                        B = b,
                        C = c,
                        Normal = math.normalize(normal),
                        VertexNormal = a.Normal,
                        IsInside = i >= interior && i < lamps,
                        IsLamp = i >= lamps,
                        FirstCorner = i,
                        Fades = new float3(triangles[i].LineFade, triangles[i + 1].LineFade, triangles[i + 2].LineFade)
                    });
                }
                return faces;
            }
        }

        private static string Text(float3 point) => $"({point.x:0.00}, {point.y:0.00}, {point.z:0.00})";

        private static float Distance(in Face face, float3 from, float3 direction)
        {
            float speed = math.dot(face.Normal, direction);
            if (math.abs(speed) < 1e-6f)
                return -1f;

            float distance = math.dot(face.Normal, face.A - from) / speed;
            float3 point = from + direction * distance;
            bool isOnFace = math.dot(math.cross(face.B - face.A, point - face.A), face.Normal) >= 0f
                && math.dot(math.cross(face.C - face.B, point - face.B), face.Normal) >= 0f
                && math.dot(math.cross(face.A - face.C, point - face.C), face.Normal) >= 0f;
            return isOnFace ? distance : -1f;
        }

        /// <summary>
        /// Looks at random points of the vehicle from all around it, never from
        /// below, and reports the first faces on the way: the nearest one, and the
        /// nearest one that turns its front to the eye.
        /// </summary>
        private static IEnumerable<(Hit first, Hit firstFront)> LookFromAllSides(List<Face> faces, int looks)
        {
            var random = new Random(7u);
            for (int i = 0; i < looks; i++)
            {
                float side = random.NextFloat(2f * math.PI);
                float up = random.NextFloat(0.06f, 0.75f);
                float3 eye = new float3(
                    math.sin(side) * math.cos(up), math.sin(up), math.cos(side) * math.cos(up)) * random.NextFloat(6f, 20f);

                Face aim = faces[random.NextInt(faces.Count)];
                float2 share = random.NextFloat2();
                if (share.x + share.y > 1f)
                    share = 1f - share;

                (Hit first, Hit firstFront) = Look(
                    faces, eye, aim.A + (aim.B - aim.A) * share.x + (aim.C - aim.A) * share.y);
                if (first.Distance < float.MaxValue)
                    yield return (first, firstFront);
            }
        }

        private static (Hit first, Hit firstFront) Look(List<Face> faces, float3 eye, float3 at)
        {
            float3 direction = math.normalize(at - eye);
            var first = new Hit { Distance = float.MaxValue };
            var firstFront = new Hit { Distance = float.MaxValue };
            foreach (Face face in faces)
            {
                if (face.IsLamp)
                    continue;

                float distance = Distance(face, eye, direction);
                if (distance <= 0f)
                    continue;

                var hit = new Hit { Distance = distance, Face = face, SeesFront = math.dot(face.Normal, direction) < 0f };
                if (distance < first.Distance)
                    first = hit;
                if (hit.SeesFront && distance < firstFront.Distance)
                    firstFront = hit;
            }

            return (first, firstFront);
        }

        // The collision boxes and the damage zones go by the length and the width
        [TestCase(Vehicle.Sedan, 4.5f, 1.8f, 1.4f)]
        [TestCase(Vehicle.Suv, 4.8f, 2f, 1.82f)]        // With its roof rails
        [TestCase(Vehicle.Truck, 5.5f, 2.1f, 2.2f)]
        [TestCase(Vehicle.Police, 4.5f, 1.8f, 1.56f)]   // With its light bar
        [TestCase(Vehicle.Ambulance, 5.5f, 2.1f, 2.4f)] // With its light bar
        [TestCase(Vehicle.FireEngine, 5.5f, 2.1f, 2.4f)] // With its light bar
        public void Vehicle_KeepsItsSizeAndStandsOnTheRoad(Vehicle vehicle, float length, float width, float height)
        {
            float3 low = float.MaxValue, high = float.MinValue;
            foreach (Face face in Build(vehicle))
            {
                low = math.min(low, math.min(face.A, math.min(face.B, face.C)));
                high = math.max(high, math.max(face.A, math.max(face.B, face.C)));
            }

            Assert.AreEqual(0f, low.y, 0.01f, "the wheels touch the road");
            Assert.AreEqual(height, high.y, 0.05f);
            Assert.AreEqual(length, high.z - low.z, 0.05f);
            Assert.AreEqual(0f, high.z + low.z, 0.05f, "centered");
            Assert.AreEqual(-low.x, high.x, 1e-4f, "both sides reach equally far");
            Assert.That(high.x * 2f, Is.InRange(width, width + 0.4f), "only the mirrors stick out");
        }

        [Test]
        public void Wreck_FillsItsCollisionBox()
        {
            // See HazardSpawnSystem.GetHazardSize. The door that hangs open may stick out.
            float3 low = float.MaxValue, high = float.MinValue;
            foreach (Face face in Build(Vehicle.Wreck))
            {
                low = math.min(low, math.min(face.A, math.min(face.B, face.C)));
                high = math.max(high, math.max(face.A, math.max(face.B, face.C)));
            }

            Assert.AreEqual(0f, low.y, 0.02f, "it lies on the road");
            Assert.AreEqual(1.4f, high.y, 0.05f);
            Assert.AreEqual(-2.25f, low.z, 0.1f);
            Assert.AreEqual(2.25f, high.z, 0.1f);
            Assert.That(low.x, Is.InRange(-1.2f, -0.85f));
            Assert.That(high.x, Is.InRange(0.85f, 1.2f));
        }

        [Test]
        public void Vehicle_PanelsFaceTheWayTheyAreLit([Values] Vehicle vehicle)
        {
            foreach (Face face in Build(vehicle))
                Assert.Greater(math.dot(face.Normal, face.VertexNormal), 0f, $"panel at {Text(face.A)}, {Text(face.B)}, {Text(face.C)}");
        }

        [Test]
        public void Vehicle_NoPanelIsTurnedInward([Values] Vehicle vehicle)
        {
            // A handle or a license plate that lies face down on the panel it belongs to
            // is invisible. Only the spots where the tires meet the road face the tread.
            List<Face> faces = Build(vehicle);
            faces.RemoveAll(face => face.IsInside || face.IsLamp
                || math.max(face.A.y, math.max(face.B.y, face.C.y)) < 0.01f);

            foreach (Face part in faces)
                Assert.IsFalse(LiesFaceDown(part, faces), $"panel at {Text(part.A)}, {Text(part.B)}, {Text(part.C)}");
        }

        private static bool LiesFaceDown(Face part, List<Face> faces)
        {
            float3 middle = (part.A + part.B + part.C) / 3f;
            foreach (float3 corner in new[] { part.A, part.B, part.C })
            {
                bool isCovered = false;
                foreach (Face face in faces)
                {
                    if (math.dot(face.Normal, part.Normal) > -0.9f)
                        continue;

                    float distance = Distance(face, math.lerp(corner, middle, 0.1f), part.Normal);
                    isCovered |= distance > 0.0005f && distance < 0.015f;
                }

                if (!isCovered)
                    return false;
            }

            return true;
        }

        [Test]
        public void Vehicle_HasNoHoles([Values] Vehicle vehicle)
        {
            // The shader leaves out panels seen from behind. Where a look meets the back of
            // the body, with no front right behind it, it goes on right through the vehicle.
            int looks = 0, holes = 0;
            foreach (var (first, firstFront) in LookFromAllSides(Build(vehicle), 2000))
            {
                looks++;
                if (!first.Face.IsInside && firstFront.Distance > first.Distance + 0.05f)
                    holes++;
            }

            // A few looks graze an edge
            Assert.Greater(looks, 1500);
            Assert.Less(holes, looks * 0.01f);
        }

        [Test]
        public void Vehicle_GoesOnBehindEveryLine([Values] Vehicle vehicle)
        {
            // A panel draws only its half of a line, unless it is the only one there. So
            // where nothing goes on behind such a half, a panel is missing.
            List<Face> faces = Build(vehicle);
            faces.RemoveAll(face => face.IsInside || face.IsLamp);
            foreach (Face face in faces)
            {
                float3[] corners = { face.A, face.B, face.C };
                for (int i = 0; i < 3; i++)
                {
                    float3 from = corners[i], to = corners[(i + 1) % 3];
                    float length = math.distance(from, to);
                    float3 line = (to - from) / length, outward = math.normalize(math.cross(line, face.Normal));
                    bool isHalf = face.Fades[i] >= 0f && face.Fades[i] < WirePanels.NoLine;
                    if (!isHalf || length < 0.12f || outward.y < -0.5f) // Mirrors have no underside
                        continue;

                    for (float share = 0.1f; share < 1f; share += 0.2f)
                    {
                        float3 point = math.lerp(from, to, share);
                        Assert.IsTrue(faces.Exists(other => GoesOn(face, other, point, line, outward)),
                            $"nothing behind the line {Text(from)} to {Text(to)} at {Text(point)}");
                    }
                }
            }
        }

        // Whether the other panel goes on where this one ends at a point of a line. For a
        // small part, that is the panel it lies on.
        private static bool GoesOn(in Face face, in Face other, float3 point, float3 line, float3 outward)
        {
            float3 across = math.normalizesafe(math.cross(other.Normal, line)) * 0.03f;
            if (math.dot(across, outward) < 0f)
                across = -across;

            // Behind a sharp edge the other panel may lead back under this one
            return DistanceToFace(other, point + across) < 0.028f
                || (math.dot(other.Normal, face.Normal) < 0.3f && DistanceToFace(other, point - across) < 0.028f);
        }

        private static float DistanceToFace(in Face face, float3 point)
        {
            float height = math.dot(face.Normal, point - face.A);
            if (Distance(face, point + face.Normal * (1f - height), -face.Normal) > 0f)
                return math.abs(height);

            return math.min(DistanceToSide(point, face.A, face.B),
                math.min(DistanceToSide(point, face.B, face.C), DistanceToSide(point, face.C, face.A)));
        }

        [Test]
        public void Vehicle_HidesItsInteriorBelowTheWindows(
            [ValueSource(nameof(OnTheMove))] Vehicle vehicle)
        {
            // Looks that stay below the windows all the way, and above the underside except
            // for that of the truck's box
            const float bottom = 0.5f, top = 0.8f;
            List<Face> faces = Build(vehicle);
            var random = new Random(5u);
            int looks = 0, seen = 0;
            for (int i = 0; i < 2000; i++)
            {
                math.sincos(random.NextFloat(2f * math.PI), out float x, out float z);
                float3 eye = new float3(x * 10f, random.NextFloat(bottom, top), z * 10f);
                float3 at = random.NextFloat3(new float3(-0.7f, bottom, -1.5f), new float3(0.7f, top, 1.5f));
                (Hit first, Hit firstFront) = Look(faces, eye, at);
                if (first.Distance == float.MaxValue)
                    continue;

                looks++;
                if (firstFront.Distance == float.MaxValue || firstFront.Face.IsInside)
                    seen++;
            }

            Assert.Greater(looks, 1500);
            Assert.Less(seen, looks * 0.005f);
        }

        [Test]
        public void Vehicle_HasARoofOverItsCeiling([Values] Vehicle vehicle)
        {
            List<Face> faces = Build(vehicle);
            float area = 0f;
            foreach (Face ceiling in faces)
            {
                float3 middle = (ceiling.A + ceiling.B + ceiling.C) / 3f;
                if (ceiling.Normal.y > -0.8f || middle.y < 1f)
                    continue;

                area += 0.5f * math.length(math.cross(ceiling.B - ceiling.A, ceiling.C - ceiling.A));
                (_, Hit firstFront) = Look(faces, middle + new float3(0f, 5f, 0f), middle);
                Assert.Less(firstFront.Distance, 5.01f, $"no roof above {Text(middle)}");
            }

            Assert.Greater(area, 0.7f, "square meters");
        }

        /// <summary>
        /// The nearest line of the face: x is how far it is from a point on it,
        /// y its width.
        /// </summary>
        private static float2 NearestLine(NativeArray<WireVertex> corners, in Face face, float3 point)
        {
            float area = math.dot(math.cross(face.B - face.A, face.C - face.A), face.Normal);
            float a = math.dot(math.cross(face.C - face.B, point - face.B), face.Normal) / area;
            float b = math.dot(math.cross(face.A - face.C, point - face.C), face.Normal) / area;
            float4 distances = corners[face.FirstCorner].LineDistance * a
                + corners[face.FirstCorner + 1].LineDistance * b
                + corners[face.FirstCorner + 2].LineDistance * (1f - a - b);

            var nearest = new float2(float.MaxValue, 0f);
            for (int i = 0; i < WireframeMeshBuilder.LinesPerTriangle; i++)
            {
                float width = corners[face.FirstCorner].LineWidth[i];
                if (width >= 0.5f && distances[i] < nearest.x)
                    nearest = new float2(distances[i], width);
            }
            return nearest;
        }

        /// <summary>
        /// Walks along one side of the vehicle, from front to rear, and tells
        /// what is there at that height.
        /// </summary>
        private static IEnumerable<(float z, bool isBody, float2 line)> WalkAlongTheSide(
            List<Face> faces, NativeArray<WireVertex> corners, float side, float height, float front, float rear)
        {
            for (float z = front; z > rear; z -= SideStep)
            {
                (bool isBody, float2 line) = LookAtTheSide(faces, corners, side, height, z);
                yield return (z, isBody, line);
            }
        }

        private static (bool isBody, float2 line) LookAtTheSide(
            List<Face> faces, NativeArray<WireVertex> corners, float side, float height, float z)
        {
            const float toMiddle = 10f; // What lies behind the middle is the far side, seen through a window
            float3 eye = new float3(side * toMiddle, height, z);
            (_, Hit seen) = Look(faces, eye, new float3(0f, height, z));
            if (seen.Distance > toMiddle || seen.Face.IsInside || seen.Face.IsLamp)
                return default;

            return (true, NearestLine(corners, seen.Face, eye - new float3(side * seen.Distance, 0f, 0f)));
        }

        private const float SideStep = 0.005f;

        // At the height of the windows, above the mirrors
        [Test]
        public void Vehicle_OutlinesItsWindows([Values(1f, -1f)] float side,
            [ValueSource(nameof(OnTheMove))] Vehicle vehicle)
        {
            (float height, int expected) = vehicle switch
            {
                Vehicle.Suv => (1.5f, 3),
                Vehicle.Truck => (1.6f, 1),
                Vehicle.Ambulance => (1.6f, 2),
                Vehicle.FireEngine => (1.6f, 1),
                _ => (1.2f, 2)
            };

            List<Face> faces = Build(vehicle, out NativeArray<WireVertex> corners);
            int windows = 0;
            bool hasBegun = false, wasBody = false;
            float lastToLine = 0f, front = 0f;
            foreach ((float z, bool isBody, float2 line) in WalkAlongTheSide(faces, corners, side, height, 2f, -2.05f))
            {
                if (isBody && !wasBody)
                {
                    Assert.Less(line.x, 2f * SideStep, $"no line around the gap that ends at z = {z:0.00}");
                    if (hasBegun)
                    {
                        windows++;

                        // On the way down through the middle of the window
                        float middle = 0.5f * (front + z), y = height;
                        while (y > 0f && !LookAtTheSide(faces, corners, side, y, middle).isBody)
                            y -= SideStep;
                        float2 lowerLine = LookAtTheSide(faces, corners, side, y, middle).line;
                        Assert.Less(lowerLine.x, 2f * SideStep, $"no line below the window at z = {middle:0.00}");
                        Assert.Greater(lowerLine.y, 1.5f, $"only half a line below the window at z = {middle:0.00}");
                    }
                    hasBegun = true;
                }
                else if (wasBody && !isBody)
                {
                    Assert.Less(lastToLine, 2f * SideStep, $"no line around the gap that begins at z = {z:0.00}");
                    front = z;
                }
                wasBody = isBody;
                lastToLine = line.x;
            }
            Assert.AreEqual(expected, windows);
        }

        // Below the windows and above the wheels. The last line of the truck is the rear
        // edge of its sliding door
        [Test]
        public void Vehicle_OutlinesItsDoors([Values(1f, -1f)] float side,
            [ValueSource(nameof(OnTheMove))] Vehicle vehicle)
        {
            (float height, float[] expected) = vehicle switch
            {
                Vehicle.Suv => (0.90f, new[] { 0.97f, 0.01f, -1.10f }),
                Vehicle.Truck => (0.95f, new[] { 1.67f, 0.57f, -0.21f }),
                Vehicle.FireEngine => (1.00f, new[] { 1.67f, 0.57f, -0.21f }), // Between its stripe and the handles
                Vehicle.Ambulance => (0.80f, new[] { 1.53f, 0.63f, 0.50f, -0.35f }),
                _ => (0.72f, new[] { 1.01f, 0.00f, -0.98f })
            };

            List<Face> faces = Build(vehicle, out NativeArray<WireVertex> corners);
            var walk = new List<(float z, bool isBody, float2 line)>(
                WalkAlongTheSide(faces, corners, side, height, 1.7f, -1.2f));
            var lines = new List<float>();
            for (int i = 1; i < walk.Count; i++)
            {
                float z = walk[i].z;
                Assert.IsTrue(walk[i].isBody, $"a gap at z = {z:0.00}");
                if (walk[i].line.x >= SideStep || walk[i - 1].line.x < SideStep)
                    continue;

                lines.Add(z);
                if (walk[i].line.y > 1.5f)
                    continue; // This panel draws all of the line

                Assert.Less(walk[i - 4].line.x, 6f * SideStep, $"half of the line at z = {z:0.00} is missing");
                Assert.Less(walk[i + 4].line.x, 6f * SideStep, $"half of the line at z = {z:0.00} is missing");
            }

            string found = string.Join(", ", lines.ConvertAll(z => z.ToString("0.00")));
            Assert.AreEqual(expected.Length, lines.Count, $"lines at {found}");
            for (int i = 0; i < expected.Length; i++)
                Assert.AreEqual(expected[i], lines[i], 0.03f, $"lines at {found}");
        }

        [Test]
        public void Vehicle_HangsTogether([Values] Vehicle vehicle)
        {
            // Panels that share corners make one piece. The roof belongs to the biggest
            // one, unless the pillars are missing.
            List<Face> faces = Build(vehicle);
            faces.RemoveAll(face => face.IsInside || face.IsLamp);
            var pieces = new Dictionary<int3, int3>();
            int3 Find(int3 corner)
            {
                while (!pieces[corner].Equals(corner))
                    corner = pieces[corner];
                return corner;
            }

            foreach (Face face in faces)
            {
                foreach (float3 corner in new[] { face.A, face.B, face.C })
                {
                    int3 key = Key(corner);
                    if (!pieces.ContainsKey(key))
                        pieces[key] = key;
                    pieces[Find(key)] = Find(Key(face.A));
                }
            }

            var sizes = new Dictionary<int3, int>();
            foreach (int3 corner in new List<int3>(pieces.Keys))
            {
                int3 piece = Find(corner);
                sizes[piece] = sizes.TryGetValue(piece, out int size) ? size + 1 : 1;
            }

            Face roof = default;
            float roofArea = 0f;
            foreach (Face face in faces)
            {
                float area = math.length(math.cross(face.B - face.A, face.C - face.A));
                if (face.Normal.y > 0.8f && face.A.y > 1.1f && area > roofArea)
                {
                    roof = face;
                    roofArea = area;
                }
            }

            Assert.Greater(roofArea, 0f);
            foreach (int size in sizes.Values)
                Assert.LessOrEqual(size, sizes[Find(Key(roof.A))], "the roof is a piece of its own");
        }

        // Equal for corners at the same place
        private static int3 Key(float3 corner) => (int3)math.round(corner * 1000f);

        [Test]
        public void Vehicle_ShowsAllItsLamps([Values] Vehicle vehicle)
        {
            List<Face> faces = Build(vehicle);
            int lamps = 0;
            foreach (Face lamp in faces)
            {
                if (!lamp.IsLamp)
                    continue;

                lamps++;
                float3 middle = (lamp.A + lamp.B + lamp.C) / 3f;
                foreach (Face face in faces)
                {
                    if (!face.IsLamp && math.dot(face.Normal, lamp.Normal) > 0f)
                        Assert.LessOrEqual(Distance(face, middle, lamp.Normal), 0f, $"lamp at {Text(middle)} is covered");
                }
            }

            Assert.AreEqual(vehicle == Vehicle.Wreck, lamps == 0);
        }

        [Test]
        public void Vehicle_HasLampsOnBothSides(
            [ValueSource(nameof(OnTheMove))] Vehicle vehicle)
        {
            List<Face> lamps = Build(vehicle).FindAll(face => face.IsLamp);
            foreach (float side in new[] { -1f, 1f })
            {
                List<Face> onSide = lamps.FindAll(lamp => lamp.A.x * side > 0.05f);
                Assert.IsTrue(onSide.Exists(lamp => lamp.A.z > 2f && lamp.Normal.z > 0.5f), "headlight");
                Assert.IsTrue(onSide.Exists(lamp => lamp.A.z < -2f && lamp.Normal.z < -0.5f), "tail light");
                Assert.AreEqual(vehicle == Vehicle.Police || vehicle == Vehicle.Ambulance || vehicle == Vehicle.FireEngine,
                    onSide.Exists(lamp => math.abs(lamp.A.z) < 2f), "half of a light bar");
            }
        }

        // They lie a little in front of the flat panel that both places are on
        [TestCase(Vehicle.Police, 0.53f, 0.49f, 0.53f, 0.70f, TestName = "PoliceCar_HasAStar")]
        [TestCase(Vehicle.Ambulance, 1.57f, -1.53f, 1.57f, -1.10f, TestName = "Ambulance_HasAStar")]
        [TestCase(Vehicle.Ambulance, 1.02f, -1.53f, 1.12f, -1.53f, TestName = "Ambulance_HasAStripe")]
        [TestCase(Vehicle.FireEngine, 0.93f, -1.40f, 1.10f, -1.40f, TestName = "FireEngine_HasAStripe")]
        [TestCase(Vehicle.FireEngine, 1.42f, -1.40f, 1.30f, -1.40f, TestName = "FireEngine_HasALadder")]
        [TestCase(Vehicle.FireEngine, 1.86f, -1.40f, 1.98f, -1.40f, TestName = "FireEngine_HasALadderWithTwoRails")]
        public void EmergencyVehicle_ShowsItsMarkings(
            Vehicle vehicle, float height, float z, float heightBeside, float zBeside)
        {
            List<Face> faces = Build(vehicle);
            foreach (float side in new[] { -1f, 1f })
            {
                (_, Hit marking) = Look(faces, new float3(side * 10f, height, z), new float3(0f, height, z));
                (_, Hit panel) = Look(faces, new float3(side * 10f, heightBeside, zBeside), new float3(0f, heightBeside, zBeside));
                Assert.That(panel.Distance - marking.Distance, Is.InRange(0.003f, 0.02f), side < 0f ? "left side" : "right side");
            }
        }

        [TestCase(Vehicle.Police, 1.44f, -0.33f)]
        [TestCase(Vehicle.Ambulance, 2.26f, 0.08f)]
        [TestCase(Vehicle.FireEngine, 2.26f, 0.14f)]
        public void EmergencyVehicle_JoinsTheLampsOnItsRoof(Vehicle vehicle, float height, float z)
        {
            (_, Hit bar) = Look(Build(vehicle), new float3(0f, height, 10f), new float3(0f, height, 0f));
            Assert.AreEqual(10f - z, bar.Distance, 0.3f);
        }

        [Test]
        public void FireEngine_CarriesHosesBehindItsRearWindows([Values(1f, -1f)] float side)
        {
            float3 at = new float3(side * 0.5f, 1.46f, -2.1f);
            (_, Hit hose) = Look(Build(Vehicle.FireEngine), at - new float3(0f, 0f, 10f), at);
            Assert.AreEqual(10f, hose.Distance, 0.01f);
            Assert.IsTrue(hose.Face.IsInside);
        }

        [Test]
        public void Vehicle_ShowsItsInteriorOnlyThroughTheWindows([Values] Vehicle vehicle)
        {
            List<Face> faces = Build(vehicle);
            int looks = 0, seen = 0, sticksOut = 0;
            foreach (var (first, _) in LookFromAllSides(faces, 2000))
            {
                looks++;
                if (!first.Face.IsInside || !first.SeesFront)
                    continue;
                seen++;

                // Right behind it is the outside of the body: it broke through
                float3 direction = -first.Face.Normal;
                foreach (Face face in faces)
                {
                    if (!face.IsInside && !face.IsLamp && math.dot(face.Normal, first.Face.Normal) > 0.5f)
                    {
                        float3 middle = (first.Face.A + first.Face.B + first.Face.C) / 3f;
                        float distance = Distance(face, middle, direction);
                        if (distance > 0.0005f && distance < 0.1f)
                        {
                            sticksOut++;
                            break;
                        }
                    }
                }
            }

            Assert.Greater(seen, looks * 0.05f, "the interior can be seen");
            Assert.AreEqual(0, sticksOut, "and only through the windows");
        }

        // Front, rear, left, right. Only the player's car can be dented.
        [TestCase(0.35f, 0f, 0f, 0f)]
        [TestCase(1f, 0f, 0f, 0f)]
        [TestCase(0f, 1f, 0f, 0f)]
        [TestCase(0f, 0f, 1f, 0f)]
        [TestCase(0f, 0f, 0f, 1f)]
        [TestCase(0.8f, 0f, 0.8f, 0f)]
        [TestCase(0f, 0.8f, 0f, 0.8f)]
        [TestCase(1f, 1f, 1f, 1f)]
        public void Sedan_StaysClosedWhenDented(float front, float rear, float left, float right)
        {
            using (var world = new World("Dented sedan"))
            {
                Entity entity = world.EntityManager.CreateEntity();
                world.EntityManager.AddBuffer<MeshVertex>(entity);
                world.EntityManager.AddBuffer<MeshTriangle>(entity);
                var vertices = world.EntityManager.GetBuffer<MeshVertex>(entity);
                var triangles = world.EntityManager.GetBuffer<MeshTriangle>(entity);

                var model = new WireModel(vertices, triangles, new float4(1f));
                SedanModel.AddBody(ref model);

                float3[] before = Positions(vertices);
                VehicleDamageVisualsSystem.ApplyDeformation(
                    vertices, vertices.Length, new float4(front, rear, left, right), 0f, 4.5f, 1.8f);
                float3[] after = Positions(vertices);

                // A corner that lies on the side of another panel leaves it in a dent,
                // because the side stays straight. The road would shine through the gap.
                int checkedCorners = 0;
                for (int i = 0; i < triangles.Length; i++)
                {
                    int from = triangles[i].Index;
                    int to = triangles[i % 3 == 2 ? i - 2 : i + 1].Index;
                    float3 side = before[to] - before[from];
                    float length = math.length(side);
                    bool isUnderside = vertices[from].Normal.y < -0.5f; // Nobody looks at the car from below
                    if (length < 0.01f || isUnderside)
                        continue;

                    for (int corner = 0; corner < before.Length; corner++)
                    {
                        float along = math.dot(before[corner] - before[from], side) / length;
                        if (along < 0.005f || along > length - 0.005f
                            || DistanceToSide(before[corner], before[from], before[to]) > 0.001f)
                            continue;

                        checkedCorners++;
                        float gap = DistanceToSide(after[corner], after[from], after[to]);
                        Assert.Less(gap, 0.01f, $"{Text(before[corner])} on {Text(before[from])} to {Text(before[to])}");
                    }
                }

                Assert.Greater(checkedCorners, 0);
            }
        }

        private static float3[] Positions(DynamicBuffer<MeshVertex> vertices)
        {
            var positions = new float3[vertices.Length];
            for (int i = 0; i < positions.Length; i++)
                positions[i] = vertices[i].Position;
            return positions;
        }

        private static float DistanceToSide(float3 point, float3 from, float3 to)
        {
            float3 side = to - from;
            float share = math.saturate(math.dot(point - from, side) / math.max(math.lengthsq(side), 1e-9f));
            return math.distance(point, from + side * share);
        }

        [Test]
        public void Vehicle_IsSmallEnoughForManyOfThem([Values] Vehicle vehicle)
        {
            Assert.Less(Build(vehicle).Count, 1200);
        }
    }
}
