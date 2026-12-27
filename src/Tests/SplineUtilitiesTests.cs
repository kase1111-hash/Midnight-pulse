// Nightflow - Spline Utilities Tests
// Validates finding the spline parameter for a place on the road, which every
// car needs to sit on the road surface instead of riding above or sinking into it

using NUnit.Framework;
using Unity.Collections;
using Unity.Mathematics;
using Nightflow.Config;
using Nightflow.Utilities;

namespace Nightflow.Tests
{
    /// <summary>
    /// Tests SplineUtilities on segments shaped like the ones TrackGenerationSystem
    /// builds (tangents half as long as the segment).
    /// </summary>
    [TestFixture]
    public class SplineUtilitiesTests
    {
        private const float TangentAlpha = 0.5f; // mirrors TrackGenerationSystem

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
            float yaw = 0f, float pitch = 0f)
        {
            float3 start = math.mul(quaternion.RotateY(heading), math.normalize(new float3(0, slope, 1)));
            float3 end = math.mul(math.mul(quaternion.RotateY(yaw), quaternion.RotateX(pitch)), start);
            float length = GameConstants.SegmentLength;
            float3 p0 = new float3(0, 0, startZ);

            return new Segment
            {
                P0 = p0,
                T0 = start * length * TangentAlpha,
                P1 = p0 + math.normalize(start + end) * length,
                T1 = end * length * TangentAlpha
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
            // The mistake it exists for: on a plain straight the z fraction
            // names a point almost 10 m away, 0.5 m too high on a 5% slope
            Segment road = Road(slope: 0.05f);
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
            // Even steps in t make cells of all lengths
            Segment road = Road();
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
