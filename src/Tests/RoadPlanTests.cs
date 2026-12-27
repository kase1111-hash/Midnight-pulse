// Nightflow - Road Plan Tests
// Validates what the road does over a run: it starts calm, winds more and more,
// rests on straight stretches, and can be driven at the speed it is built for

using System.Collections.Generic;
using NUnit.Framework;
using Unity.Mathematics;
using Nightflow.Components;
using Nightflow.Config;
using Nightflow.Systems;
using Nightflow.Utilities;

namespace Nightflow.Tests
{
    [TestFixture]
    public class RoadPlanTests
    {
        // Enough different roads that a rule broken once in a while shows up
        private const int Roads = 30;

        private const float LookAhead = GameConstants.SegmentsAhead * GameConstants.SegmentLength;

        #region Helpers

        /// <summary>A segment and what it was built for.</summary>
        private struct Built
        {
            public RoadPiece Piece;
            public float Level;
            public float Speed;

            /// <summary>Metres driven this run at the start of the segment.</summary>
            public float Distance;

            /// <summary>How fast the car really is when it gets there; 0 if it never does.</summary>
            public float Arrival;
        }

        /// <summary>
        /// The road of a run, built the way the game does it: as far ahead of the
        /// car as it looks, for the speed the car will have there. The first
        /// stretch is there before the run starts, right after the old road went.
        /// </summary>
        private static List<Built> DriveRun(uint seed, float seconds, float throttle = 0f, float throttleFrom = 0f)
        {
            var road = new List<Built>();
            RoadPlanState state = RoadPlan.Start(float3.zero, 0f, TrackGenerationSystem.StraightAheadOfStart, seed);

            float end = 0f;
            void Build(float level, float speed)
            {
                RoadPiece piece = RoadPlan.Next(ref state, level, speed);
                road.Add(new Built { Piece = piece, Level = level, Speed = speed, Distance = end });
                end += piece.Length;
            }

            while (end < LookAhead)
                Build(0f, VehicleDynamics.PaceStart);

            const float dt = 0.1f;
            float speed = VehicleDynamics.PaceStart, distance = 0f;
            int reached = 0;
            for (float time = 0f; time < seconds; time += dt)
            {
                while (end < distance + LookAhead)
                {
                    RoadPlan.Outlook(distance, time, speed, end - distance, GameMode.Nightflow,
                        out float level, out float speedThere);
                    Build(level, speedThere);
                }

                for (; road[reached].Distance <= distance; reached++)
                {
                    Built built = road[reached];
                    built.Arrival = speed;
                    road[reached] = built;
                }

                float pace = VehicleDynamics.PaceSpeed(time, distance);
                speed = VehicleDynamics.StepForwardSpeed(speed, pace, VehicleDynamics.MomentumFloor(pace),
                    time >= throttleFrom ? throttle : 0f, 0f, 1f, 1f, dt);
                distance += speed * dt;
            }

            return road;
        }

        /// <summary>A road of this length that winds as much at its end as at its start.</summary>
        private static List<RoadPiece> SteadyRoad(uint seed, float level, float speed, float length,
            float gripShare = 1f)
        {
            var road = new List<RoadPiece>();
            RoadPlanState state = RoadPlan.Start(float3.zero, 0f, 200f, seed);
            for (float end = 0f; end < length;)
            {
                RoadPiece piece = RoadPlan.Next(ref state, level, speed, gripShare);
                road.Add(piece);
                end += piece.Length;
            }

            return road;
        }

        private static float SignedCurvature(RoadPiece piece, float t)
        {
            return SplineUtilities.EvaluateSignedCurvature(piece.P0, piece.T0, piece.P1, piece.T1, t);
        }

        /// <summary>Share of the grip that the sharpest point of a segment takes at this speed.</summary>
        private static float GripShare(RoadPiece piece, float speed)
        {
            float sharpest = 0f;
            for (float t = 0f; t <= 1f; t += 0.125f)
                sharpest = math.max(sharpest, math.abs(SignedCurvature(piece, t)));

            return VehicleDynamics.CurveAcceleration(speed, sharpest)
                / VehicleDynamics.GripLimit(speed, 1f, false, 1f, false, false, false);
        }

        private static float3 Position(RoadPiece piece, float t)
        {
            return SplineUtilities.EvaluatePosition(piece.P0, piece.T0, piece.P1, piece.T1, t);
        }

        private static float3 Direction(RoadPiece piece, float t)
        {
            return math.normalize(SplineUtilities.EvaluateTangent(piece.P0, piece.T0, piece.P1, piece.T1, t));
        }

        private static float Heading(float3 direction)
        {
            return math.atan2(direction.x, direction.z);
        }

        /// <summary>How much steeper the road is at the end of a segment than at its start (rad per m).</summary>
        private static float Hollow(RoadPiece piece)
        {
            return (math.asin(Direction(piece, 1f).y) - math.asin(Direction(piece, 0f).y)) / piece.Length;
        }

        #endregion

        #region Build-up

        [Test]
        public void Road_StartsStraightAndLevel()
        {
            // Even when it is allowed to wind as much as it ever will
            RoadPlanState state = RoadPlan.Start(new float3(3f, -2f, 700f), 0f, 400f, 1u);

            float straight = 0f;
            RoadPiece piece = RoadPlan.Next(ref state, 1f, 70f);
            while (piece.IsStraight)
            {
                Assert.AreEqual(3f, piece.P1.x, 1e-3f);
                Assert.AreEqual(-2f, piece.P1.y, 1e-3f);
                Assert.AreEqual(700f + straight + piece.Length, piece.P1.z, 0.01f);
                straight += piece.Length;
                piece = RoadPlan.Next(ref state, 1f, 70f);
            }

            Assert.AreEqual(400f, straight, RoadPlan.Dash);
        }

        [Test]
        public void Start_KeepsTheDirectionOfTheRoadBefore()
        {
            RoadPlanState state = RoadPlan.Start(float3.zero, 0.3f, 200f, 1u);
            RoadPiece piece = RoadPlan.Next(ref state, 0f, 25f);

            Assert.AreEqual(0.3f, Heading(piece.T0), 1e-4f);
            Assert.AreEqual(0.3f, Heading(piece.T1), 1e-4f);
        }

        [Test]
        public void Run_StartsCalm_AndWindsMoreAndMore()
        {
            // Four quarters of the first three minutes, over many roads
            var sharpest = new float[4];
            var hardest = new float[4];
            var steepest = new float[4];
            var straight = new float[4];
            var length = new float[4];
            float end = VehicleDynamicsDistance(180f);

            for (uint seed = 1; seed <= Roads; seed++)
            {
                var sharp = new float[4];
                var hard = new float[4];
                var steep = new float[4];
                foreach (Built built in DriveRun(seed, 180f))
                {
                    int quarter = (int)(4f * built.Distance / end);
                    if (quarter > 3) break;

                    length[quarter] += built.Piece.Length;
                    if (built.Piece.IsStraight)
                        straight[quarter] += built.Piece.Length;

                    hard[quarter] = math.max(hard[quarter], GripShare(built.Piece, built.Speed));
                    for (float t = 0f; t <= 1f; t += 0.125f)
                    {
                        sharp[quarter] = math.max(sharp[quarter], math.abs(SignedCurvature(built.Piece, t)));
                        steep[quarter] = math.max(steep[quarter], math.abs(Direction(built.Piece, t).y));
                    }
                }

                for (int i = 0; i < 4; i++)
                {
                    sharpest[i] += sharp[i] / Roads;
                    hardest[i] += hard[i] / Roads;
                    steepest[i] += steep[i] / Roads;
                }
            }

            for (int i = 1; i < 4; i++)
            {
                // At the speed the car has by then: later on that alone makes a bend harder
                Assert.Greater(hardest[i], hardest[i - 1], $"Bends must get harder in quarter {i + 1}");
                Assert.Greater(steepest[i], steepest[i - 1], $"Hills must get steeper in quarter {i + 1}");
                Assert.Less(straight[i] / length[i], straight[i - 1] / length[i - 1],
                    $"There must be less straight road in quarter {i + 1}");
            }

            // The start is easy going, and by the end it really winds
            Assert.Less(sharpest[0], 1f / 250f);
            Assert.Greater(sharpest[3], 1f / 200f);
            Assert.Less(steepest[0], 0.07f);
            Assert.Greater(steepest[3], 0.08f);
        }

        /// <summary>
        /// Many runs are over after a minute or two. If the road only begins to wind
        /// by then, it is straight for whoever drives them.
        /// </summary>
        [Test]
        public void EveryRun_HasBendsAndHillsToSee_WithinItsFirstMinute()
        {
            const float clear = 15f;     // degrees
            int bends = 0;

            for (uint seed = 1; seed <= Roads; seed++)
            {
                int bendsHere = 0;
                float time = 0f, turned = 0f, steepest = 0f;

                // Without the gas they take the longest to come
                foreach (Built built in DriveRun(seed, 60f))
                {
                    time += built.Piece.Length / built.Arrival;
                    if (time > 60f) break;

                    float turn = math.degrees(Heading(built.Piece.T1) - Heading(built.Piece.T0));
                    bool wasClear = math.abs(turned) > clear;
                    turned = built.Piece.IsStraight || turn * turned < 0f ? turn : turned + turn;
                    if (math.abs(turned) > clear && !wasClear)
                        bendsHere++;

                    steepest = math.max(steepest, math.abs(Direction(built.Piece, 1f).y));
                }

                Assert.GreaterOrEqual(bendsHere, 2, $"road {seed}");
                Assert.Greater(steepest, 0.025f, $"road {seed}");
                bends += bendsHere;
            }

            Assert.Greater(bends / (float)Roads, 2.5f, "bends of the first minute");
        }

        /// <summary>
        /// A fast car can only hold wide bends. Made too wide, they looked straight
        /// again to everyone who kept their foot down: what counts is how fast the
        /// view turns, not the radius.
        /// </summary>
        [TestCase(0f)]
        [TestCase(0.5f)]
        [TestCase(1f)]
        public void Road_WindsAfterACalmStart_HoweverFastTheCarIs(float throttle)
        {
            var turned = new float[4];
            for (uint seed = 1; seed <= Roads; seed++)
            {
                float time = 0f;
                foreach (Built built in DriveRun(seed, 130f, throttle))
                {
                    int half = (int)(time / 30f);
                    if (half > 3) break;

                    float curvature = 0.5f * (math.abs(SignedCurvature(built.Piece, 0f))
                        + math.abs(SignedCurvature(built.Piece, 1f)));
                    turned[half] += math.degrees(curvature * built.Piece.Length) / (30f * Roads);
                    time += built.Piece.Length / built.Arrival;
                }
            }

            // Degrees per second in each half minute
            Assert.Less(turned[0], 2.25f, "The start is calm");
            Assert.Greater(turned[1], turned[0], "Then it winds more");
            Assert.Greater(0.5f * (turned[2] + turned[3]), 1.75f, "It must not straighten out again");
        }

        /// <summary>How far the car gets in this time without the gas (m).</summary>
        private static float VehicleDynamicsDistance(float seconds)
        {
            const float dt = 0.1f;
            float speed = VehicleDynamics.PaceStart, distance = 0f;
            for (float time = 0f; time < seconds; time += dt)
            {
                float pace = VehicleDynamics.PaceSpeed(time, distance);
                speed = VehicleDynamics.StepForwardSpeed(speed, pace, VehicleDynamics.MomentumFloor(pace),
                    0f, 0f, 1f, 1f, dt);
                distance += speed * dt;
            }

            return distance;
        }

        [Test]
        public void Level_BuildsUpSlowly_ToOne()
        {
            Assert.AreEqual(0f, RoadPlan.Level(0f, 0f));
            Assert.AreEqual(0f, RoadPlan.Level(-5f, float.NaN), "Broken input must not bend the road");

            float before = 0f;
            for (float time = 10f; time <= 600f; time += 10f)
            {
                float level = RoadPlan.Level(VehicleDynamicsDistance(time), time);
                Assert.GreaterOrEqual(level, before);
                Assert.LessOrEqual(level - before, 0.12f, $"Must not jump at {time} s");
                Assert.LessOrEqual(level, 1f);
                before = level;
            }

            Assert.Less(RoadPlan.Level(VehicleDynamicsDistance(30f), 30f), 0.2f, "The first half minute is calm");
            Assert.AreEqual(1f, before);
        }

        [Test]
        public void Outlook_ExpectsWhatTheRunIsLikeWhenTheCarGetsThere()
        {
            RoadPlan.Outlook(6000f, 140f, 60f, 1200f, GameMode.Nightflow, out float level, out float speed);

            // 1200 m at 60 m/s take 20 s
            Assert.AreEqual(RoadPlan.Level(7200f, 160f), level, 1e-5f);

            // As fast as the pace by then, and room for a driver who puts their foot down
            float pace = VehicleDynamics.PaceSpeed(160f, 7200f);
            Assert.GreaterOrEqual(speed, pace);
            Assert.Less(speed, pace + 10f);

            // Already faster than the pace: at least as fast as now
            RoadPlan.Outlook(6000f, 140f, 120f, 1200f, GameMode.Nightflow, out _, out speed);
            Assert.Greater(speed, 120f);
            Assert.Less(speed, 130f);

            // The car is there already
            RoadPlan.Outlook(6000f, 140f, 120f, 0f, GameMode.Nightflow, out _, out speed);
            Assert.AreEqual(120f, speed, 0.01f);
        }

        [Test]
        public void Outlook_KnowsTheGameMode()
        {
            // Slower than the pace, so what the pace does in the meantime shows
            RoadPlan.Outlook(6000f, 140f, 30f, 1000f, GameMode.Nightflow, out _, out float nightflow);
            RoadPlan.Outlook(6000f, 140f, 30f, 1000f, GameMode.Redline, out _, out float redline);
            RoadPlan.Outlook(6000f, 140f, 30f, 1000f, GameMode.Freeflow, out _, out float freeflow);

            Assert.Greater(redline, nightflow, "Redline builds up more speed");
            Assert.Less(freeflow, 0.8f * nightflow, "In Freeflow the pace does not climb by itself");
        }

        #endregion

        #region Straights and structures

        [TestCase(0f, 28f, 20f)]
        [TestCase(0.5f, 50f, 12f)]
        [TestCase(1f, 70f, 10f)]
        [TestCase(1f, 110f, 10f)]
        public void StraightStretches_LieBetweenTheBends(float level, float speed, float longest)
        {
            for (uint seed = 1; seed <= Roads; seed++)
            {
                float straight = 0f, winding = 0f;
                bool first = true;
                foreach (RoadPiece piece in SteadyRoad(seed, level, speed, 30000f))
                {
                    if (piece.IsStraight)
                    {
                        // Long enough to catch one's breath
                        straight += piece.Length;
                        winding = 0f;
                        Assert.Less(straight / speed, longest, $"Road {seed}: neither a bend nor a hill for too long");
                        continue;
                    }

                    if (straight > 0f && !first)
                        Assert.Greater(straight / speed, 1.9f, $"Road {seed}: too short a straight");

                    first = false;
                    straight = 0f;
                    winding += piece.Length;
                    Assert.Less(winding / speed, 45f, $"Road {seed}: no straight stretch for too long");
                }
            }
        }

        [Test]
        public void Structures_StandOnStraightLevelRoad()
        {
            var count = new int[5];
            for (uint seed = 1; seed <= Roads; seed++)
            {
                bool inTunnel = false;
                foreach (RoadPiece piece in SteadyRoad(seed, 0.7f, 60f, 30000f))
                {
                    count[(int)piece.Type]++;

                    if (piece.Type >= TrackSegmentType.Tunnel)
                    {
                        Assert.IsTrue(piece.IsStraight);
                        Assert.AreEqual(0f, SignedCurvature(piece, 0.5f), 1e-5f);
                        Assert.AreEqual(piece.P0.y, piece.P1.y, 1e-3f);
                    }

                    // A tunnel has one way in and one way out
                    if (piece.Type == TrackSegmentType.Tunnel)
                    {
                        Assert.AreEqual(!inTunnel, piece.IsEntry, "The first segment is the way in");
                        inTunnel = !piece.IsExit;
                    }
                    else
                    {
                        Assert.IsFalse(inTunnel, "A tunnel must not stop halfway");
                    }
                }
            }

            foreach (TrackSegmentType type in new[]
                     { TrackSegmentType.Tunnel, TrackSegmentType.Overpass, TrackSegmentType.Fork })
            {
                Assert.Greater(count[(int)type], Roads, $"{type}: at least one every 30 km");
            }
        }

        /// <summary>
        /// By distance, a fast car would meet one after the other and a slow car
        /// hardly any.
        /// </summary>
        [TestCase(0f)]
        [TestCase(0.5f)]
        [TestCase(1f)]
        public void Structures_ComeAboutEveryHalfMinute_HoweverFastTheCarIs(float throttle)
        {
            int structures = 0, straights = 0, startedWithout = 0;
            for (uint seed = 1; seed <= Roads; seed++)
            {
                float time = 0f;
                bool any = false, wasStraight = true;
                foreach (Built built in DriveRun(seed, 240f, throttle))
                {
                    if (built.Arrival == 0f) break;   // the car does not get there

                    structures += built.Piece.IsEntry ? 1 : 0;
                    any |= built.Piece.IsEntry && time < 60f;
                    time += built.Piece.Length / built.Arrival;
                    straights += built.Piece.IsStraight && !wasStraight ? 1 : 0;
                    wasStraight = built.Piece.IsStraight;
                }

                startedWithout += any ? 0 : 1;
            }

            float perRun = structures / (float)Roads;
            Assert.Greater(perRun, 8f, "in four minutes");
            Assert.Less(perRun, 12f, "in four minutes");
            Assert.Less(structures, straights * 0.95f, "some straight stretches are just that");
            Assert.LessOrEqual(startedWithout, Roads / 4, "runs without any in the first minute");
        }

        [TestCase(45f)]
        [TestCase(70f)]
        [TestCase(120f)]
        public void Structures_KeepTheirDistance_AndHaveOpenRoadAround(float speed)
        {
            // From the start of one to the start of the next of its kind. Each may
            // stand a little earlier or later on its straight stretch
            var apart = new Dictionary<TrackSegmentType, float>
            {
                { TrackSegmentType.Tunnel, 900f }, { TrackSegmentType.Overpass, 1500f }, { TrackSegmentType.Fork, 2300f }
            };
            var count = new Dictionary<TrackSegmentType, int>();
            float open = math.max(60f, speed) - 0.51f * RoadPlan.Dash;   // to the nearest whole dash

            for (uint seed = 1; seed <= Roads; seed++)
            {
                var last = new Dictionary<TrackSegmentType, float>();
                float at = 0f, straight = 0f;
                bool leaving = false;
                foreach (RoadPiece piece in SteadyRoad(seed, 1f, speed, 40000f))
                {
                    string where = $"Road {seed}: {piece.Type} at {at:F0} m";
                    if (piece.IsEntry)
                    {
                        Assert.Greater(straight, open, $"{where}, right after a bend");
                        if (last.TryGetValue(piece.Type, out float before))
                            Assert.GreaterOrEqual(at - before, apart[piece.Type], where);
                        last[piece.Type] = at;
                        count[piece.Type] = count.TryGetValue(piece.Type, out int found) ? found + 1 : 1;
                    }

                    if (leaving && !piece.IsStraight)
                        Assert.Greater(straight, open, $"{where}, right after a structure");

                    // Straight road since the last bend or structure
                    at += piece.Length;
                    straight = piece.IsStraight && !piece.IsExit ? straight + piece.Length : 0f;
                    leaving = piece.IsStraight && (leaving || piece.IsExit);
                }
            }

            foreach (TrackSegmentType type in apart.Keys)
                Assert.Greater(count[type], Roads, type.ToString());
        }

        [TestCase(28f)]
        [TestCase(45f)]
        [TestCase(70f)]
        [TestCase(110f)]
        public void Tunnels_LastAFewSeconds_HoweverFastTheCarIs(float speed)
        {
            int tunnels = 0;
            for (uint seed = 1; seed <= Roads; seed++)
            {
                float inside = 0f;
                foreach (RoadPiece piece in SteadyRoad(seed, 0.5f, speed, 20000f))
                {
                    if (piece.Type != TrackSegmentType.Tunnel)
                        continue;

                    inside += piece.Length / speed;
                    if (!piece.IsExit)
                        continue;

                    Assert.Greater(inside, 2.5f, $"Road {seed}: gone before the light has changed");
                    Assert.Less(inside, 8.05f, $"Road {seed}");
                    inside = 0f;
                    tunnels++;
                }
            }

            Assert.Greater(tunnels, Roads);
        }

        [Test]
        public void Curves_AreCalledCurves()
        {
            foreach (RoadPiece piece in SteadyRoad(5u, 1f, 70f, 30000f))
            {
                float sharpest = math.max(math.abs(SignedCurvature(piece, 0f)), math.abs(SignedCurvature(piece, 1f)));
                if (piece.Type == TrackSegmentType.Curve)
                    Assert.Greater(sharpest, 1f / 2000f);
                else
                    Assert.Less(sharpest, 1f / 20000f);
            }
        }

        #endregion

        #region Joints and lengths

        [Test]
        public void Segments_MeetWithoutAKink()
        {
            for (uint seed = 1; seed <= Roads; seed++)
            {
                List<Built> road = DriveRun(seed, 240f);
                for (int i = 1; i < road.Count; i++)
                {
                    RoadPiece last = road[i - 1].Piece, next = road[i].Piece;
                    Assert.AreEqual(0f, math.distance(last.P1, next.P0), 1e-3f, "Gap in the road");
                    Assert.Less(math.distance(Direction(last, 1f), Direction(next, 0f)), 1e-3f, "Kink in the road");

                    // Steering, too, goes on where it was: 0.2 per km is 1/33 of the sharpest bend
                    Assert.AreEqual(SignedCurvature(last, 1f), SignedCurvature(next, 0f), 2e-4f, "Jerk in the steering");
                }
            }
        }

        [Test]
        public void Segments_AreWholeDashesLong_SoThePatternCarriesOn()
        {
            for (uint seed = 1; seed <= Roads; seed++)
            {
                foreach (Built built in DriveRun(seed, 240f))
                {
                    RoadPiece piece = built.Piece;
                    float dashes = piece.Length / RoadPlan.Dash;
                    Assert.AreEqual(math.round(dashes), dashes, 1e-3f);
                    Assert.GreaterOrEqual(dashes, RoadPlan.ShortestPiece - 1e-3f);
                    Assert.LessOrEqual(dashes, RoadPlan.LongestPiece + 1e-3f);

                    // The spline is as long as the segment says, so the squares on it stay square
                    float length = SplineUtilities.ApproximateArcLength(piece.P0, piece.T0, piece.P1, piece.T1, 64);
                    Assert.AreEqual(piece.Length, length, 0.002f * piece.Length);

                    // It covers the segment evenly: a share of it is the same share of the way
                    float half = SplineUtilities.ApproximateArcLengthTo(piece.P0, piece.T0, piece.P1, piece.T1, 0.5f, 64);
                    Assert.AreEqual(0.5f * piece.Length, half, 0.002f * piece.Length);

                    Assert.AreEqual((int)math.round(dashes) * RoadGrid.CellsPerDash, RoadGrid.GetCellCount(length));
                }
            }
        }

        #endregion

        #region Limits

        [Test]
        public void Road_AlwaysMovesAhead_AndStaysNearLevelZero()
        {
            for (uint seed = 1; seed <= Roads; seed++)
            {
                foreach (Built built in DriveRun(seed, 360f))
                {
                    for (float t = 0f; t <= 1f; t += 0.125f)
                    {
                        float3 direction = Direction(built.Piece, t);

                        // World Z tells every system how far along the road something is
                        Assert.Less(math.abs(Heading(direction)), RoadPlan.MaxHeading + 0.02f);
                        Assert.Greater(direction.z, 0.8f);

                        Assert.Less(math.abs(direction.y), RoadPlan.SteepSlope + 0.01f);
                        Assert.Less(math.abs(Position(built.Piece, t).y), 1.75f * RoadPlan.MaxHeight);
                    }
                }
            }
        }

        [TestCase(0f)]
        [TestCase(1f)]
        public void Bends_CanBeHeldAtTheSpeedTheyAreBuiltFor(float throttle)
        {
            for (uint seed = 1; seed <= Roads; seed++)
            {
                foreach (Built built in DriveRun(seed, 300f, throttle))
                {
                    // A little more in its second half: the car gets faster on the way
                    Assert.Less(GripShare(built.Piece, built.Speed), RoadPlan.BendGripShare + 0.06f,
                        $"Road {seed} at {built.Distance:F0} m, {built.Speed:F0} m/s");
                }
            }
        }

        [TestCase(60f)]
        [TestCase(90f)]
        [TestCase(120f)]
        [TestCase(150f)]
        public void Bends_CanBeHeld_ByADriverWhoPutsTheirFootDown(float from)
        {
            // The road ahead was built before they did, and still they arrive faster
            // than anyone could expect. Holding the lane must stay possible
            for (uint seed = 1; seed <= Roads; seed++)
            {
                foreach (Built built in DriveRun(seed, from + 60f, 1f, from))
                {
                    Assert.Less(GripShare(built.Piece, built.Arrival), 0.85f,
                        $"Road {seed} at {built.Distance:F0} m: {built.Arrival:F0} m/s, built for {built.Speed:F0}");
                }
            }
        }

        [TestCase(50f)]
        [TestCase(75f)]
        [TestCase(100f)]
        public void Bends_CanBeHeld_WithRuinedTires(float speed)
        {
            float left = VehicleDynamics.GripShare(0f, true, 1f, false);
            float worst = 0f;
            for (uint seed = 1; seed <= Roads; seed++)
                foreach (RoadPiece piece in SteadyRoad(seed, 1f, speed, 20000f, left))
                    worst = math.max(worst, GripShare(piece, speed) / left);

            Assert.Less(worst, RoadPlan.BendGripShare + 0.02f, "share of the grip that is left");
            Assert.Greater(worst, 0.7f * RoadPlan.MinBendGripShare, "it still winds");

            // The first minute asks for so little that such a car gets the same road
            Assert.AreEqual(RoadPlan.MaxCurvature(0.3f, 35f), RoadPlan.MaxCurvature(0.3f, 35f, left), 1e-9f);
        }

        [TestCase(0f, 28f)]
        [TestCase(0.5f, 50f)]
        [TestCase(1f, 70f)]
        [TestCase(1f, 110f)]
        public void Bends_BeginAndEndGently(float level, float speed)
        {
            for (uint seed = 1; seed <= Roads; seed++)
            {
                foreach (RoadPiece piece in SteadyRoad(seed, level, speed, 30000f))
                {
                    // Turning in for the sharpest bend there is takes a second or more
                    float change = math.abs(SignedCurvature(piece, 1f) - SignedCurvature(piece, 0f));
                    Assert.Less(change * speed / piece.Length, RoadPlan.MaxCurvature(level, speed), $"Road {seed}");
                }
            }
        }

        [TestCase(0f, 28f)]
        [TestCase(1f, 70f)]
        [TestCase(1f, 110f)]
        public void Bends_AreNotLikeAnEndlessRoundabout(float level, float speed)
        {
            float longest = 0f;
            for (uint seed = 1; seed <= Roads; seed++)
            {
                float peak = 0f;
                foreach (RoadPiece piece in SteadyRoad(seed, level, speed, 30000f))
                {
                    // As sharp at its end as at its start: along the peak of a bend
                    float start = SignedCurvature(piece, 0f), end = SignedCurvature(piece, 1f);
                    bool steady = piece.Type == TrackSegmentType.Curve && math.abs(end - start) < 0.05f * math.abs(start);
                    peak = steady ? peak + piece.Length : 0f;
                    longest = math.max(longest, peak / speed);
                }
            }

            Assert.Less(longest, 3f + RoadPlan.Dash / speed);
            Assert.Greater(longest, 1f, "some hold their peak for a while");
        }

        [Test]
        public void MaxCurvature_LeavesMoreGripForLaneChanges_TheFasterItGets()
        {
            // Up to 80 m/s the level sets the sharpest bend, then the speed does
            Assert.AreEqual(RoadPlan.GentleCurvature, RoadPlan.MaxCurvature(0f, 25f), 1e-6f);
            Assert.AreEqual(RoadPlan.SharpCurvature, RoadPlan.MaxCurvature(1f, 50f), 1e-6f);

            float before = float.MaxValue;
            for (float speed = 80f; speed <= 300f; speed += 10f)
            {
                float curvature = RoadPlan.MaxCurvature(1f, speed);
                Assert.Less(curvature, before);
                Assert.Greater(curvature, 0f);
                before = curvature;

                float share = VehicleDynamics.CurveAcceleration(speed, curvature)
                    / VehicleDynamics.GripLimit(speed, 1f, false, 1f, false, false, false);
                Assert.LessOrEqual(share, RoadPlan.BendGripShare + 1e-3f);
                Assert.GreaterOrEqual(share, RoadPlan.MinBendGripShare - 1e-3f);
            }
        }

        [TestCase(45f)]
        [TestCase(70f)]
        [TestCase(100f)]
        public void Dips_DoNotSlamTheCarIntoTheRoad(float speed)
        {
            float hardest = 0f;
            for (uint seed = 1; seed <= Roads; seed++)
                foreach (RoadPiece piece in SteadyRoad(seed, 1f, speed, 20000f))
                    hardest = math.max(hardest, speed * speed * Hollow(piece));

            Assert.Less(hardest, 9.5f, "less than its weight again (m/s^2)");
            Assert.Greater(hardest, 2f, "there are dips");
        }

        [TestCase(45f)]
        [TestCase(75f)]
        public void Crests_AreWiderInBends_WhereTheBarrierHidesTheRoadToo(float speed)
        {
            float tightest = float.MaxValue;
            for (uint seed = 1; seed <= Roads; seed++)
                foreach (RoadPiece piece in SteadyRoad(seed, 1f, speed, 20000f))
                    if (piece.Type == TrackSegmentType.Curve && Hollow(piece) < -1e-5f)
                        tightest = math.min(tightest, -1f / Hollow(piece));

            Assert.Greater(tightest, 1.45f * RoadPlan.CrestRadius(speed));
            Assert.Less(tightest, 3f * RoadPlan.CrestRadius(speed), "there are crests in bends");
        }

        [Test]
        public void Crests_ShowWhatLiesBehindThemInTime()
        {
            // From behind the car, 3 m above the road, to a tyre lying on it
            const float eyeBack = 12f, eyeHeight = 3f, tyre = 0.6f;

            for (uint seed = 1; seed <= Roads; seed++)
            {
                List<Built> road = DriveRun(seed, 300f);

                // The road seen from the side: height every 4 m
                var height = new List<float>();
                var speed = new List<float>();
                foreach (Built built in road)
                {
                    float next = height.Count * 4f;
                    for (; next < built.Distance + built.Piece.Length; next += 4f)
                    {
                        height.Add(Position(built.Piece, (next - built.Distance) / built.Piece.Length).y);
                        speed.Add(built.Speed);
                    }
                }

                for (int car = (int)(eyeBack / 4f); car < height.Count; car += 3)
                {
                    int eye = car - (int)(eyeBack / 4f);
                    int target = car + (int)(speed[car] * 1.8f / 4f);
                    if (target >= height.Count) break;

                    float from = height[eye] + eyeHeight, to = height[target] + tyre;
                    for (int i = car; i < target; i++)
                    {
                        float sight = math.lerp(from, to, (i - eye) / (float)(target - eye));
                        Assert.Greater(sight, height[i],
                            $"Road {seed}: hidden {target * 4 - car * 4} m ahead of {car * 4} m at {speed[car]:F0} m/s");
                    }
                }
            }
        }

        #endregion

        #region Same seed, same road

        [Test]
        public void SameSeed_SameRoad()
        {
            List<Built> one = DriveRun(77u, 200f), two = DriveRun(77u, 200f);

            Assert.AreEqual(one.Count, two.Count);
            for (int i = 0; i < one.Count; i++)
            {
                Assert.AreEqual(one[i].Piece.P1, two[i].Piece.P1);
                Assert.AreEqual(one[i].Piece.Type, two[i].Piece.Type);
            }
        }

        [Test]
        public void OtherSeed_OtherRoad()
        {
            float3 one = DriveRun(77u, 200f)[60].Piece.P1, two = DriveRun(78u, 200f)[60].Piece.P1;
            Assert.Greater(math.distance(one, two), 5f);
        }

        [Test]
        public void Roads_GoLeftAndRight_UpAndDown()
        {
            float left = 0f, right = 0f, up = 0f, down = 0f;
            for (uint seed = 1; seed <= Roads; seed++)
            {
                foreach (RoadPiece piece in SteadyRoad(seed, 1f, 70f, 10000f))
                {
                    float turn = Heading(piece.T1) - Heading(piece.T0);
                    right += math.max(turn, 0f);
                    left -= math.min(turn, 0f);

                    float climb = piece.P1.y - piece.P0.y;
                    up += math.max(climb, 0f);
                    down -= math.min(climb, 0f);
                }
            }

            Assert.AreEqual(1f, left / right, 0.15f);
            Assert.AreEqual(1f, up / down, 0.15f);
        }

        #endregion
    }
}
