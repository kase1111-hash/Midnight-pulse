// Nightflow - Spline Utilities Tests
// Validates finding the spline parameter for a place on the road, and which way
// the road goes and leans there: every car needs both to sit on its surface
// instead of riding above or sinking into it

using NUnit.Framework;
using Unity.Collections;
using Unity.Mathematics;
using Nightflow.Config;
using Nightflow.Utilities;

namespace Nightflow.Tests
{
    /// <summary>
    /// Tests SplineUtilities on segments shaped like the ones RoadPlan makes
    /// (tangents as long as the segment).
    /// </summary>
    [TestFixture]
    public class SplineUtilitiesTests
    {
        private struct Segment
        {
            public float3 P0;
            public float3 T0;
            public float3 P1;
            public float3 T1;

            public float ParameterAtZ(float z) => SplineUtilities.ParameterAtZ(P0, T0, P1, T1, z);
            public float3 At(float t) => SplineUtilities.EvaluatePosition(P0, T0, P1, T1, t);
            public float ZFraction(float z) => (z - P0.z) / (P1.z - P0.z);
        }

        /// <summary>Segment starting at a heading and slope, bending by yaw and pitch (radians).</summary>
        private static Segment Road(float startZ = 0f, float heading = 0f, float slope = 0f,
            float yaw = 0f, float pitch = 0f, float tangents = 1f)
        {
            float3 start = math.mul(quaternion.RotateY(heading), math.normalize(new float3(0, slope, 1)));
            float3 end = math.mul(math.mul(quaternion.RotateY(yaw), quaternion.RotateX(pitch)), start);
            float length = GameConstants.SegmentLength;
            float3 p0 = new float3(0, 0, startZ);

            return new Segment
            {
                P0 = p0,
                T0 = start * length * tangents,
                P1 = p0 + math.normalize(start + end) * length,
                T1 = end * length * tangents
            };
        }

        [TestCase(0f, 0f, 0f, 0f)]            // straight and level
        [TestCase(0f, 0.05f, 0f, 0.02f)]      // over a crest
        [TestCase(0.4f, -0.05f, 0.15f, -0.02f)] // tight bend, falling
        [TestCase(-0.4f, 0.05f, -0.15f, 0f)]  // tight bend, climbing
        public void ParameterAtZ_FindsThePointAtThatZ(float heading, float slope, float yaw, float pitch)
        {
            Segment road = Road(0f, heading, slope, yaw, pitch);

            for (int i = 0; i <= 50; i++)
            {
                float t = i / 50f;
                float3 point = road.At(t);

                float found = road.ParameterAtZ(point.z);
                Assert.AreEqual(t, found, 0.0005f, $"Wrong parameter at t={t}");
                Assert.AreEqual(point.y, road.At(found).y, 0.005f, $"Off the road surface at t={t}");
            }
        }

        [Test]
        public void ParameterAtZ_CorrectsTheZFraction()
        {
            // The mistake it exists for: in a bend the z fraction names a point
            // more than 5 m away, 0.5 m too high on a 10% slope
            Segment road = Road(slope: 0.1f, yaw: 0.8f);
            float worst = 0f;

            for (int i = 0; i <= 50; i++)
            {
                float z = math.lerp(road.P0.z, road.P1.z, i / 50f);
                worst = math.max(worst, math.abs(road.At(road.ZFraction(z)).z - z));
                Assert.AreEqual(z, road.At(road.ParameterAtZ(z)).z, 0.01f, $"Wrong point at z={z}");
            }

            Assert.Greater(worst, 5f);
        }

        [Test]
        public void ParameterAtZ_FarDownTheRoad_StaysOnTheSurface()
        {
            // 100 km out a float only resolves ~8 mm of z
            Segment road = Road(startZ: 100000f, heading: 0.3f, slope: 0.05f, yaw: -0.15f);

            for (int i = 0; i <= 50; i++)
            {
                float3 point = road.At(i / 50f);
                Assert.AreEqual(point.y, road.At(road.ParameterAtZ(point.z)).y, 0.005f);
            }
        }

        [Test]
        public void ParameterAtZ_EndsAndBeyond_Clamped()
        {
            Segment road = Road(heading: 0.2f, slope: 0.03f, yaw: 0.1f);

            Assert.AreEqual(0f, road.ParameterAtZ(road.P0.z), 1e-5f);
            Assert.AreEqual(1f, road.ParameterAtZ(road.P1.z), 1e-5f);
            Assert.AreEqual(0f, road.ParameterAtZ(road.P0.z - 50f));
            Assert.AreEqual(1f, road.ParameterAtZ(road.P1.z + 50f));
        }

        [Test]
        public void ParameterAtZ_IsMonotonic()
        {
            Segment road = Road(heading: -0.4f, slope: 0.05f, yaw: -0.15f, pitch: 0.02f);

            float previous = -1f;
            for (int i = 0; i <= 200; i++)
            {
                float t = road.ParameterAtZ(math.lerp(road.P0.z, road.P1.z, i / 200f));
                Assert.Greater(t, previous, $"Went back at step {i}");
                previous = t;
            }
        }

        [Test]
        public void ParameterAtZ_NoLengthAlongZ_ReturnsStart()
        {
            // Runs sideways: no z to follow, so nothing to divide by
            float3 tangent = new float3(100, 0, 0);
            float t = SplineUtilities.ParameterAtZ(float3.zero, tangent, new float3(200, 0, 0), tangent, 10f);

            Assert.AreEqual(0f, t);
        }

        [Test]
        public void ParameterAtZ_TangentWithoutZ_StaysInRange()
        {
            // Leaves and arrives at right angles to z: the spline's z stands
            // still at both ends, where a Newton step would divide by zero
            float3 p0 = float3.zero;
            float3 p1 = new float3(50, 0, 200);
            float3 tangent = new float3(100, 0, 0);

            for (int i = -10; i <= 210; i++)
            {
                float t = SplineUtilities.ParameterAtZ(p0, tangent, p1, tangent, i);
                Assert.IsFalse(float.IsNaN(t), $"NaN at z={i}");
                Assert.GreaterOrEqual(t, 0f, $"Below 0 at z={i}");
                Assert.LessOrEqual(t, 1f, $"Above 1 at z={i}");
            }
        }

        // ----- The road's frame: it leans into its bends -----

        private static void Frame(Segment road, float t, out float3 position, out float3 forward, out float3 right, out float3 up)
        {
            SplineUtilities.BuildFrameAtT(road.P0, road.T0, road.P1, road.T1, t, out position, out forward, out right, out up);
        }

        [TestCase(0f, 0f)]
        [TestCase(1f / 400f, 0.065f)]
        [TestCase(-1f / 400f, -0.065f)]
        [TestCase(1f / 50f, 0.2f)]      // never by more than ~11 degrees
        [TestCase(-1f / 50f, -0.2f)]
        public void BankAngle_GrowsWithTheCurvature_UpToALimit(float curvature, float angle)
        {
            Assert.AreEqual(angle, SplineUtilities.BankAngle(curvature), 1e-5f);
        }

        [Test]
        public void Frame_IsLevelOnAStraight_EvenOnASlope()
        {
            Frame(Road(heading: 0.3f, slope: 0.1f), 0.5f, out _, out float3 forward, out float3 right, out float3 up);

            Assert.AreEqual(0f, right.y, 1e-5f);
            Assert.Greater(up.y, 0.99f);
            Assert.Greater(forward.y, 0.09f);
        }

        [TestCase(0.4f)]     // to the right
        [TestCase(-0.4f)]    // to the left
        public void Frame_LeansIntoTheBend(float yaw)
        {
            Segment road = Road(heading: 0.2f, slope: 0.05f, yaw: yaw);
            for (float t = 0.1f; t < 1f; t += 0.2f)
            {
                Frame(road, t, out _, out float3 forward, out float3 right, out float3 up);

                // The inner side is lower, by the lean that belongs to the bend
                float lean = SplineUtilities.BankAngle(
                    SplineUtilities.EvaluateSignedCurvature(road.P0, road.T0, road.P1, road.T1, t));
                Assert.Greater(lean * yaw, 0f);
                Assert.AreEqual(-math.sin(lean) * math.sqrt(1f - forward.y * forward.y), right.y, 1e-4f);

                // Still a frame, and still along the road
                Assert.Less(math.distance(math.cross(forward, right), up), 1e-4f);
                Assert.AreEqual(1f, math.length(up), 1e-4f);
                Assert.Less(math.distance(forward, math.normalize(
                    SplineUtilities.EvaluateTangent(road.P0, road.T0, road.P1, road.T1, t))), 1e-4f);
            }
        }

        [Test]
        public void HeightOverRoad_FollowsTheSlopeAndTheLean()
        {
            Frame(Road(heading: 0.4f, slope: 0.1f, yaw: 0.4f), 0.5f,
                out float3 middle, out float3 forward, out float3 right, out float3 up);

            foreach (float side in new[] { -5.4f, 0f, 5.4f })
            foreach (float along in new[] { -3f, 0f, 3f })
            {
                float3 car = middle + right * side + forward * along + up * 0.5f;
                Assert.AreEqual(car.y, SplineUtilities.HeightOverRoad(car, middle, up, 0.5f), 1e-3f);

                // Its own height does not matter, only where it is
                Assert.AreEqual(car.y, SplineUtilities.HeightOverRoad(car + new float3(0f, 7f, 0f), middle, up, 0.5f), 1e-3f);
            }
        }

        [TestCase(0.5f, 5.4f, 1f / 150f)]
        [TestCase(0.5f, -5.4f, 1f / 150f)]
        [TestCase(-0.5f, 5.4f, 1f / 300f)]
        [TestCase(0.3f, 1.8f, -1f / 200f)]
        [TestCase(0f, 5.4f, 1f / 150f)]
        public void SidewaysDrift_IsHowFastACarLeavesItsLane_KeepingToTheRoadsDirection(
            float heading, float offset, float curvature)
        {
            // A road that is a circle. The car beside it goes where the road goes at the same z
            const float speed = 60f, dt = 1e-3f;
            double radius = 1.0 / curvature;

            void RoadAt(double z, out double x, out double direction)
            {
                direction = System.Math.Asin(System.Math.Sin(heading) + z / radius);
                x = radius * (System.Math.Cos(heading) - System.Math.Cos(direction));
            }

            double OffsetAt(double carX, double carZ)
            {
                RoadAt(carZ, out double x, out double direction);
                return (carX - x) * System.Math.Cos(direction);
            }

            // At the car, its offset is measured across the road at its own z
            double px = offset / System.Math.Cos(heading), pz = 0.0;
            double before = OffsetAt(px, pz);
            for (int i = 0; i < 10; i++)
            {
                RoadAt(pz, out _, out double direction);
                px += System.Math.Sin(direction) * speed * dt;
                pz += System.Math.Cos(direction) * speed * dt;
            }

            Assert.AreEqual(offset, before, 1e-6);
            float drift = SplineUtilities.SidewaysDrift(
                new float3(math.sin(heading), 0f, math.cos(heading)), offset, speed, curvature);
            Assert.AreEqual(drift, (OffsetAt(px, pz) - before) / (10 * dt), 0.02f + 0.03f * math.abs(drift));
        }

        // ----- EvenlySpacedParameters: the rows of the road's grid -----

        private static float[] EvenlySpaced(Segment road, int count)
        {
            var parameters = new NativeArray<float>(count, Allocator.Temp);
            SplineUtilities.EvenlySpacedParameters(road.P0, road.T0, road.P1, road.T1, parameters);
            return parameters.ToArray();
        }

        /// <summary>Length of the road between two parameters.</summary>
        private static float Distance(Segment road, float from, float to)
        {
            const int steps = 50;
            float distance = 0f;
            for (int i = 0; i < steps; i++)
                distance += math.distance(road.At(math.lerp(from, to, i / (float)steps)),
                                          road.At(math.lerp(from, to, (i + 1) / (float)steps)));
            return distance;
        }

        [TestCase(0f, 0f, 0f, 0f)]
        [TestCase(0f, 0.05f, 0f, 0.02f)]
        [TestCase(0.4f, -0.05f, 0.15f, -0.02f)]
        [TestCase(-0.4f, 0.05f, -0.15f, 0f)]
        public void EvenlySpacedParameters_AreTheSameDistanceApart(float heading, float slope, float yaw, float pitch)
        {
            Segment road = Road(0f, heading, slope, yaw, pitch);
            float[] rows = EvenlySpaced(road, 58);
            float cell = Distance(road, 0f, 1f) / 57f;

            Assert.AreEqual(0f, rows[0]);
            Assert.AreEqual(1f, rows[57]);
            for (int i = 0; i < 57; i++)
                Assert.AreEqual(cell, Distance(road, rows[i], rows[i + 1]), cell * 0.01f, $"Row {i}");
        }

        [Test]
        public void EvenlySpacedParameters_BrokenSpline_StaysOnTheSpline()
        {
            Segment broken = Road();
            broken.P1 = float.NaN;

            foreach (float t in EvenlySpaced(broken, 5))
                Assert.That(t, Is.InRange(0f, 1f));
        }

        [Test]
        public void EvenlySpacedParameters_CorrectsEvenSteps()
        {
            // With short tangents, even steps in t make cells of all lengths
            Segment road = Road(tangents: 0.5f);
            Assert.Greater(Distance(road, 28f / 57f, 29f / 57f), 2f * Distance(road, 0f, 1f / 57f));

            float[] rows = EvenlySpaced(road, 58);
            float atTheJoint = Distance(road, rows[0], rows[1]);
            Assert.AreEqual(atTheJoint, Distance(road, rows[28], rows[29]), atTheJoint * 0.01f);
        }

        [Test]
        public void EvenlySpacedParameters_FewOrNone()
        {
            Segment road = Road();

            CollectionAssert.IsEmpty(EvenlySpaced(road, 0));
            CollectionAssert.AreEqual(new[] { 0f }, EvenlySpaced(road, 1));
            CollectionAssert.AreEqual(new[] { 0f, 1f }, EvenlySpaced(road, 2));
        }

        [Test]
        public void EvenlySpacedParameters_NoLength_NeverLeavesTheRange()
        {
            float[] rows = EvenlySpaced(default, 5);

            Assert.AreEqual(0f, rows[0]);
            Assert.AreEqual(1f, rows[4]);
            foreach (float row in rows)
                Assert.That(row, Is.InRange(0f, 1f));
        }
    }
}
