// Nightflow - Road Systems Tests
// Runs the game's own systems on the road they build: it winds, climbs and
// falls, and makes way for a new one between two runs

using System;
using System.Collections.Generic;
using NUnit.Framework;
using Unity.Collections;
using Unity.Core;
using Unity.Entities;
using Unity.Mathematics;
using Nightflow.Archetypes;
using Nightflow.Buffers;
using Nightflow.Components;
using Nightflow.Config;
using Nightflow.Systems;
using Nightflow.Tags;
using Nightflow.Utilities;

namespace Nightflow.Tests
{
    [TestFixture]
    public class RoadSystemsTests
    {
        private const float RideHeight = 0.5f;

        // A run this far on has the most winding road there is
        private const float LateDistance = 6000f;
        private const float LateTime = 180f;

        internal delegate void Edit<T>(ref T data);

        #region Helpers

        /// <summary>The road under a place: its middle there and which way it goes and leans.</summary>
        internal struct RoadPoint
        {
            public TrackSegmentType Type;
            public float3 Middle;
            public float3 Forward;
            public float3 Right;
            public float3 Up;

            /// <summary>Metres from the start of the road.</summary>
            public float Along;

            public float HeightOf(float3 position) => math.dot(position - Middle, Up);
            public float OffsetOf(float3 position) => math.dot(position - Middle, Right);
        }

        /// <summary>The game as it starts, with the systems a test picks and a clock of its own.</summary>
        internal sealed class Drive : IDisposable
        {
            private readonly World _world = new World("Road systems");
            private readonly List<SystemHandle> _systems = new List<SystemHandle>();
            private double _time;

            public readonly Entity Car;

            public Drive(uint seed)
            {
                _world.CreateSystem<WorldInitializationSystem>().Update(_world.Unmanaged);
                _world.CreateSystem<GameBootstrapSystem>().Update(_world.Unmanaged);
                Car = All<PlayerVehicleTag>()[0];
                Change(All<ReplaySystemState>()[0], (ref ReplaySystemState replay) => replay.CurrentSeed = seed);
                Add<TrackGenerationSystem>();
            }

            public EntityManager Entities => _world.EntityManager;
            public float3 Position => Get<WorldTransform>(Car).Position;
            public ScoreSession Run => Get<ScoreSession>(Car);

            /// <summary>Systems run in the order they are added.</summary>
            public void Add<T>() where T : unmanaged, ISystem => _systems.Add(_world.CreateSystem<T>());

            /// <summary>What moves the car along the road.</summary>
            public void AddDriving()
            {
                Add<LaneMagnetismSystem>();
                Add<VehicleMovementSystem>();
            }

            public T Get<T>(Entity entity) where T : unmanaged, IComponentData =>
                Entities.GetComponentData<T>(entity);

            public void Change<T>(Entity entity, Edit<T> edit) where T : unmanaged, IComponentData
            {
                T data = Entities.GetComponentData<T>(entity);
                edit(ref data);
                Entities.SetComponentData(entity, data);
            }

            public List<Entity> All<T>()
            {
                using (EntityQuery query = Entities.CreateEntityQuery(typeof(T)))
                using (NativeArray<Entity> found = query.ToEntityArray(Allocator.Temp))
                    return new List<Entity>(found.ToArray());
            }

            /// <summary>One frame of the game.</summary>
            public void Step(float seconds = 1f / 60f)
            {
                _time += seconds;
                _world.SetTime(new TimeData(_time, seconds));
                foreach (SystemHandle system in _systems)
                    system.Update(_world.Unmanaged);

                if (!Run.Active)
                    return;

                float driven = Get<Velocity>(Car).Forward * seconds;
                Change(Car, (ref ScoreSession run) => run.Distance += driven);
                Change(Car, (ref ScoreSummary summary) => summary.TimeSurvived += seconds);
            }

            public void DriveFor(float seconds, float speed)
            {
                for (float time = 0f; time < seconds; time += 1f / 60f)
                {
                    Change(Car, (ref Velocity velocity) => velocity.Forward = speed);
                    Step();
                }
            }

            /// <summary>The player takes the wheel, in a run that is already this old.</summary>
            public void StartRun(float distance = 0f, float time = 0f)
            {
                Change(Car, (ref Autopilot autopilot) => autopilot.Enabled = false);
                Change(Car, (ref ScoreSession run) => { run.Active = true; run.Distance = distance; });
                Change(Car, (ref ScoreSummary summary) => summary.TimeSurvived = time);
            }

            /// <summary>The run is over. Its numbers stay, as in the game.</summary>
            public void EndRun()
            {
                Change(Car, (ref Autopilot autopilot) => autopilot.Enabled = true);
                Change(Car, (ref ScoreSession run) => run.Active = false);
            }

            public void ShowScreen(CrashFlowPhase phase, float fade)
            {
                Change(All<GameState>()[0], (ref GameState flow) => { flow.CrashPhase = phase; flow.FadeAlpha = fade; });
            }

            public RoadPoint RoadAt(float z)
            {
                foreach (Entity entity in All<TrackSegment>())
                {
                    var segment = Get<TrackSegment>(entity);
                    if (z < segment.StartZ || z > segment.EndZ)
                        continue;

                    var road = new RoadPoint { Type = (TrackSegmentType)segment.Type };
                    var spline = Get<HermiteSpline>(entity);
                    float t = SplineUtilities.ParameterAtZ(spline.P0, spline.T0, spline.P1, spline.T1, z);
                    SplineUtilities.BuildFrameAtT(spline.P0, spline.T0, spline.P1, spline.T1, t,
                        out road.Middle, out road.Forward, out road.Right, out road.Up);
                    road.Along = segment.FirstDash * RoadPlan.Dash + segment.Length * t;
                    return road;
                }

                throw new AssertionException($"No road at z = {z}");
            }

            /// <summary>The segments there are now, by their number.</summary>
            public SortedDictionary<int, (TrackSegment Segment, HermiteSpline Spline)> Road()
            {
                var road = new SortedDictionary<int, (TrackSegment, HermiteSpline)>();
                foreach (Entity entity in All<TrackSegment>())
                {
                    var segment = Get<TrackSegment>(entity);
                    road.Add(segment.Index, (segment, Get<HermiteSpline>(entity)));
                }

                return road;
            }

            public void Dispose() => _world.Dispose();
        }

        private static float LaneOffset(int lane) => (lane - 1.5f) * GameConstants.LaneWidth;

        private static float Degrees(float3 a, float3 b)
        {
            return math.degrees(math.acos(math.clamp(math.dot(math.normalize(a), math.normalize(b)), -1f, 1f)));
        }

        #endregion

        #region Building the road

        [Test]
        public void ARun_HasRoadUnderItForKilometres_AndHoldsItsLane()
        {
            using (var drive = new Drive(seed: 1))
            {
                drive.AddDriving();
                drive.Step();
                drive.StartRun();

                float startZ = drive.Position.z;
                int lane = drive.Get<LaneFollower>(drive.Car).CurrentLane;
                var road = drive.Road();
                float oldest = GameConstants.SegmentsBehind * GameConstants.SegmentLength;
                float ahead = GameConstants.SegmentsAhead * GameConstants.SegmentLength;

                while (drive.Run.Distance < 20000f)
                {
                    drive.Step(1f / 30f);
                    float3 car = drive.Position;

                    float first = float.MaxValue, last = float.MinValue;
                    foreach (var piece in drive.Road())
                    {
                        road[piece.Key] = piece.Value;
                        first = math.min(first, piece.Value.Segment.StartZ);
                        last = math.max(last, piece.Value.Segment.EndZ);
                        Assert.Greater(piece.Value.Segment.EndZ, car.z - oldest - 5f, "left behind");
                    }

                    Assert.Less(first, math.max(car.z - oldest, startZ - TrackGenerationSystem.RoadBehindStart + 1f));
                    Assert.Greater(last, car.z + ahead - 5f);

                    // Hands off the wheel: the lane is held through every bend
                    RoadPoint here = drive.RoadAt(car.z);
                    Assert.AreEqual(LaneOffset(lane), here.OffsetOf(car), 0.15f, $"at {drive.Run.Distance} m");
                    Assert.AreEqual(RideHeight, here.HeightOf(car), 0.03f, $"at {drive.Run.Distance} m");
                }

                float turned = 0f, low = 0f, high = 0f;
                (TrackSegment Segment, HermiteSpline Spline) before = road[0];
                for (int i = 1; i < road.Count; i++)
                {
                    var piece = road[i];   // no number is left out
                    Assert.AreEqual(before.Segment.EndZ, piece.Segment.StartZ);
                    Assert.AreEqual(before.Spline.P1, piece.Spline.P0);
                    Assert.Less(Degrees(before.Spline.T1, piece.Spline.T0), 0.1f, $"kink before {i}");
                    Assert.AreEqual(before.Segment.FirstDash * RoadPlan.Dash + before.Segment.Length,
                        piece.Segment.FirstDash * RoadPlan.Dash, 0.01f, $"the pattern breaks off before {i}");

                    // As the player first sees it
                    if (piece.Segment.EndZ < startZ + TrackGenerationSystem.StraightAheadOfStart)
                        Assert.Less(Degrees(piece.Spline.T1, new float3(0f, 0f, 1f)), 0.01f, $"piece {i}");

                    turned = math.max(turned, Degrees(piece.Spline.T1, new float3(0f, 0f, 1f)));
                    low = math.min(low, piece.Spline.P1.y);
                    high = math.max(high, piece.Spline.P1.y);
                    before = piece;
                }

                Assert.Greater(turned, 20f, "it winds");
                Assert.Greater(high - low, 10f, "it goes up and down");
            }
        }

        [Test]
        public void ANewRoad_TakesTheOldOnesPlace_WhileTheScreenIsBlack()
        {
            using (var drive = new Drive(seed: 1))
            {
                drive.Add<HazardSpawnSystem>();
                drive.Add<TrafficSpawnSystem>();
                drive.Add<StreetlightSpawnSystem>();
                drive.AddDriving();

                var ends = new List<float3>();
                for (int run = 0; run < 3; run++)
                {
                    drive.Step();
                    drive.StartRun(LateDistance, LateTime);
                    drive.DriveFor(25f, 60f);
                    drive.EndRun();

                    var old = new List<Entity>
                    {
                        drive.Entities.CreateEntity(typeof(EmergencyVehicleTag), typeof(WorldTransform))
                    };

                    // What stands beside the road is an entity of its own and only
                    // knows its segment, here one that is still far ahead
                    Entity ahead = drive.All<TrackSegment>().Find(segment =>
                        drive.Get<TrackSegment>(segment).StartZ > drive.Position.z + 500f);
                    Entity tunnel = drive.Entities.CreateEntity(typeof(TunnelGeometry));
                    drive.Change(tunnel, (ref TunnelGeometry geometry) => geometry.ParentSegment = ahead);
                    Entity overpass = drive.Entities.CreateEntity(typeof(OverpassGeometry));
                    drive.Change(overpass, (ref OverpassGeometry geometry) => geometry.ParentSegment = ahead);
                    Entity pillar = drive.Entities.CreateEntity(typeof(PillarGeometry));
                    drive.Change(pillar, (ref PillarGeometry geometry) => geometry.ParentSegment = ahead);
                    old.AddRange(new[] { tunnel, overpass, pillar });

                    foreach (List<Entity> kind in new[]
                    {
                        drive.All<TrackSegment>(), drive.All<Hazard>(),
                        drive.All<TrafficVehicleTag>(), drive.All<LightSourceTag>()
                    })
                    {
                        Assert.IsNotEmpty(kind);
                        old.AddRange(kind);
                    }

                    // The last picture before the black one still shows the old road
                    drive.ShowScreen(CrashFlowPhase.FadeOut, 0.99f);
                    drive.Step();
                    drive.ShowScreen(CrashFlowPhase.Reset, 1f);
                    drive.Step();
                    float3 car = drive.Position;
                    Assert.IsTrue(old.FindAll(drive.Entities.Exists).Count > old.Count * 0.9f);
                    RoadPoint before = drive.RoadAt(car.z);

                    drive.Step();
                    Assert.IsEmpty(old.FindAll(drive.Entities.Exists));

                    // It runs through the same place, so the car stays where it is
                    RoadPoint after = drive.RoadAt(car.z);
                    Assert.Less(math.distance(before.Middle, after.Middle), 0.01f);
                    Assert.Less(math.distance(car, drive.Position), 2f);

                    // Straight and level from where a siren can come up to far ahead
                    for (float z = car.z - TrackGenerationSystem.RoadBehindStart + 1f;
                         z < car.z + TrackGenerationSystem.StraightAheadOfStart; z += 10f)
                    {
                        RoadPoint road = drive.RoadAt(z);
                        Assert.Less(math.distance(new float3(after.Middle.xy, z), road.Middle), 0.01f, $"at {z}");
                        Assert.Less(math.distance(math.up(), road.Up), 1e-4f, $"at {z}");
                    }

                    // One per black screen
                    List<Entity> built = drive.All<TrackSegment>();
                    drive.DriveFor(0.3f, 20f);
                    Assert.IsEmpty(built.FindAll(segment => !drive.Entities.Exists(segment)));
                    drive.ShowScreen(CrashFlowPhase.FadeIn, 0.5f);
                    drive.Step();
                    drive.ShowScreen(CrashFlowPhase.None, 0f);
                    drive.Step();
                    Assert.IsEmpty(built.FindAll(segment => !drive.Entities.Exists(segment)));

                    foreach (var piece in drive.Road())
                        Assert.AreEqual(0f, piece.Value.Segment.Difficulty, "calm until the next run");
                    ends.Add(drive.RoadAt(car.z + 950f).Middle - after.Middle);
                }

                Assert.Greater(math.distance(ends[0], ends[1]), 0.01f, "every run has a road of its own");
                Assert.Greater(math.distance(ends[1], ends[2]), 0.01f, "every run has a road of its own");
            }
        }

        [Test]
        public void TheRoad_StaysCalm_UntilARunIsUnderWay()
        {
            using (var drive = new Drive(seed: 2))
            {
                drive.AddDriving();

                // The numbers of the last run are still there
                drive.StartRun(LateDistance, LateTime);
                drive.EndRun();
                drive.DriveFor(60f, 30f);
                foreach (var piece in drive.Road())
                    Assert.AreEqual(0f, piece.Value.Segment.Difficulty);

                drive.StartRun(LateDistance, LateTime);
                drive.DriveFor(20f, 60f);
                foreach (var piece in drive.Road())
                    if (piece.Value.Segment.StartZ > drive.Position.z)
                        Assert.AreEqual(1f, piece.Value.Segment.Difficulty, 0.001f);
            }
        }

        [TestCase(true)]
        [TestCase(false)]
        public void ARoadBuiltInAPause_IsForTheSpeedTheRunComesBackTo(bool paused)
        {
            // Queueing behind slow traffic: the autopilot during the pause, or the
            // player right after it
            const float queueing = 30f, before = 85f;
            float worst = 0f;

            for (uint seed = 1; seed <= 4; seed++)
            {
                using (var drive = new Drive(seed))
                {
                    drive.AddDriving();
                    drive.Step();
                    drive.StartRun(LateDistance, LateTime);
                    float builtSince = drive.Position.z + GameConstants.SegmentsAhead * GameConstants.SegmentLength;

                    for (int i = 0; i < 1000; i++)
                    {
                        drive.Change(drive.Car, (ref Autopilot autopilot) =>
                        {
                            autopilot.Enabled = paused;
                            autopilot.TargetSpeed = paused ? before : 0f;
                            autopilot.ResumeSpeed = paused ? 0f : before;
                        });
                        drive.Change(drive.Car, (ref Velocity velocity) => velocity.Forward = queueing);
                        drive.Change(drive.Car, (ref ScoreSession run) => run.Distance = LateDistance);
                        drive.Change(drive.Car, (ref ScoreSummary summary) => summary.TimeSurvived = LateTime);
                        drive.Step(0.1f);
                        if (i % 20 == 0)
                            worst = math.max(worst, HardestBend(drive, builtSince, before));
                    }
                }
            }

            Assert.Greater(worst, 0.2f, "there were bends");
            Assert.Less(worst, 0.45f, "share of the grip");
        }

        /// <summary>Share of a healthy car's grip that the hardest bend from here on takes.</summary>
        private static float HardestBend(Drive drive, float fromZ, float speed)
        {
            float sharpest = 0f;
            foreach (var (segment, spline) in drive.Road().Values)
                for (float t = 0f; t <= 1f && segment.StartZ > fromZ; t += 0.125f)
                    sharpest = math.max(sharpest, math.abs(SplineUtilities.EvaluateSignedCurvature(
                        spline.P0, spline.T0, spline.P1, spline.T1, t)));

            return VehicleDynamics.CurveAcceleration(speed, sharpest)
                / VehicleDynamics.GripLimit(speed, 1f, false, 1f, false, false, false);
        }

        [Test]
        public void ACarWithRuinedTires_GetsBendsItCanHold()
        {
            const float speed = 80f;

            float Hardest(ComponentFailures failed)
            {
                float worst = 0f;
                for (uint seed = 1; seed <= 3; seed++)
                {
                    using (var drive = new Drive(seed))
                    {
                        drive.AddDriving();
                        drive.Entities.AddComponentData(drive.Car, ComponentHealth.FullHealth);
                        drive.Entities.AddComponentData(drive.Car, new ComponentFailureState { FailedComponents = failed });
                        drive.Step();
                        drive.StartRun(LateDistance, LateTime);

                        // The road was there already, and so was the bend it may end in
                        float builtSince = drive.Position.z + 500f
                            + GameConstants.SegmentsAhead * GameConstants.SegmentLength;
                        for (int stop = 0; stop < 25; stop++)
                        {
                            drive.DriveFor(4f, speed);
                            worst = math.max(worst, HardestBend(drive, builtSince, speed));
                        }
                    }
                }

                return worst;
            }

            float healthy = Hardest(ComponentFailures.None);
            float ruined = Hardest(ComponentFailures.Tires);
            Assert.Greater(healthy, 0.3f, "there were bends");
            Assert.Less(ruined, 0.65f * healthy);
            Assert.Greater(ruined, 0.1f, "it still winds");
        }

        [Test]
        public void EachModeHasARoadForItsOwnPace()
        {
            float3 PlaceIn(GameMode mode)
            {
                using (var drive = new Drive(seed: 6))
                {
                    drive.AddDriving();
                    Entity state = drive.Entities.CreateEntity(typeof(GameModeState));
                    drive.Change(state, (ref GameModeState current) => current.CurrentMode = mode);
                    drive.Step();
                    drive.StartRun(LateDistance, LateTime);
                    float z = drive.Position.z + 1800f;
                    drive.DriveFor(30f, 60f);
                    return drive.RoadAt(z).Middle;
                }
            }

            Assert.Greater(math.distance(PlaceIn(GameMode.Nightflow), PlaceIn(GameMode.Redline)), 0.5f);
        }

        [Test]
        public void Tunnels_HaveTheirMouthsAtTheirEnds()
        {
            using (var drive = new Drive(seed: 3))
            {
                drive.AddDriving();
                drive.Step();
                drive.StartRun(LateDistance, LateTime);

                int mouths = 0, inside = 0;
                for (int stop = 0; stop < 20; stop++)
                {
                    drive.DriveFor(6f, 100f);   // fast enough for several segments in a row
                    var tunnels = new Dictionary<int, TunnelData>();
                    foreach (Entity segment in drive.All<TunnelData>())
                        tunnels.Add(drive.Get<TrackSegment>(segment).Index, drive.Get<TunnelData>(segment));

                    var road = drive.Road();
                    foreach (var tunnel in tunnels)
                    {
                        Assert.AreEqual((int)TrackSegmentType.Tunnel, road[tunnel.Key].Segment.Type);
                        foreach (int side in new[] { -1, 1 })
                        {
                            if (!road.ContainsKey(tunnel.Key + side)) continue;

                            bool goesOn = tunnels.ContainsKey(tunnel.Key + side);
                            Assert.AreEqual(!goesOn, side < 0 ? tunnel.Value.IsEntry : tunnel.Value.IsExit);
                            mouths += goesOn ? 0 : 1;
                            inside += goesOn ? 1 : 0;
                        }
                    }
                }

                Assert.Greater(mouths, 5);
                Assert.Greater(inside, 5);
            }
        }

        [Test]
        public void AFork_IsOnlyWhereTheRoadHasOne()
        {
            using (var drive = new Drive(seed: 4))
            {
                drive.Add<ForkSystem>();
                drive.AddDriving();
                drive.Step();
                drive.StartRun(LateDistance, LateTime);

                int forks = 0;
                bool wasAtFork = false;
                for (int i = 0; i < 30000 && (forks == 0 || wasAtFork); i++)   // at most 50 km
                {
                    drive.Change(drive.Car, (ref Velocity velocity) => velocity.Forward = 100f);
                    float z = drive.Position.z;
                    drive.Step();

                    bool atFork = drive.RoadAt(z).Type == TrackSegmentType.Fork;
                    var environment = drive.Get<EnvironmentState>(drive.Car);
                    Assert.AreEqual(atFork, environment.AtFork, $"at {z}");
                    if (!atFork)
                        Assert.AreEqual(0f, environment.ForkProgress);

                    forks += atFork && !wasAtFork ? 1 : 0;
                    wasAtFork = atFork;
                }

                Assert.AreEqual(1, forks);
            }
        }

        #endregion

        #region On the road

        [TestCase(3u)]
        [TestCase(6u)]
        public void EverythingOnTheRoad_StandsOnIt_WhereverItBendsAndClimbs(uint seed)
        {
            using (var drive = new Drive(seed))
            {
                drive.Add<HazardSpawnSystem>();
                drive.Add<TrafficSpawnSystem>();
                drive.Add<EmergencySpawnSystem>();
                drive.AddDriving();
                drive.Add<TrafficAISystem>();
                drive.Add<TrafficMovementSystem>();
                drive.Add<EmergencyVehicleSystem>();
                drive.Step();
                drive.StartRun(LateDistance, LateTime);
                drive.DriveFor(20f, 60f);   // off the straight it starts with

                float roadEdge = GameConstants.RoadWidth * 0.5f;
                var seen = new HashSet<Entity>();
                float turned = 0f, climbed = 0f, leaned = 0f;

                void Check(Entity thing, float clearance, float widest, float straightest)
                {
                    var transform = drive.Get<WorldTransform>(thing);
                    RoadPoint road = drive.RoadAt(transform.Position.z);
                    string where = $"{(seen.Add(thing) ? "new " : "")}{thing} at {transform.Position}";
                    Assert.AreEqual(clearance, road.HeightOf(transform.Position), 0.05f, where);
                    Assert.Less(math.abs(road.OffsetOf(transform.Position)), widest, where);
                    Assert.Less(Degrees(math.mul(transform.Rotation, math.up()), road.Up), 2f, where);
                    Assert.Less(Degrees(math.mul(transform.Rotation, new float3(0f, 0f, 1f)), road.Forward),
                        straightest, where);

                    turned = math.max(turned, math.abs(road.Forward.x));
                    climbed = math.max(climbed, math.abs(road.Forward.y));
                    leaned = math.max(leaned, math.abs(road.Right.y));
                }

                for (float time = 0f; time < 60f; time += 1f / 60f)
                {
                    drive.Change(drive.Car, (ref Velocity velocity) => velocity.Forward = 60f);
                    drive.Step();

                    foreach (Entity car in drive.All<TrafficVehicleTag>())
                        Check(car, RideHeight, roadEdge - 1f, 2f);
                    foreach (Entity siren in drive.All<EmergencyVehicleTag>())
                        Check(siren, RideHeight, roadEdge - 1f, 2f);
                    foreach (Entity hazard in drive.All<Hazard>())
                        Check(hazard, 0f, roadEdge, 181f);
                }

                Assert.Greater(seen.Count, 50);
                Assert.Greater(turned, 0.3f, "bends");
                Assert.Greater(climbed, 0.05f, "hills");
                Assert.Greater(leaned, 0.1f, "lean");
            }
        }

        [Test]
        public void Lamps_StandBesideTheRoad_AndReachOverIt()
        {
            using (var drive = new Drive(seed: 3))
            {
                drive.Add<StreetlightSpawnSystem>();
                drive.AddDriving();
                drive.Step();
                drive.StartRun(LateDistance, LateTime);

                float roadEdge = GameConstants.RoadWidth * 0.5f;
                int lamps = 0, tunnelLights = 0;
                float turned = 0f, climbed = 0f;

                for (int stop = 0; stop < 12; stop++)
                {
                    drive.DriveFor(8f, 60f);
                    var inTunnels = new List<float>();
                    foreach (Entity light in drive.All<LightSourceTag>())
                    {
                        var transform = drive.Get<WorldTransform>(light);
                        if (transform.Position.z < drive.Position.z) continue;

                        RoadPoint road = drive.RoadAt(transform.Position.z);
                        float offset = road.OffsetOf(transform.Position);
                        if (!drive.Entities.HasComponent<Streetlight>(light))
                        {
                            Assert.AreEqual(0f, offset, 0.05f, "in the middle of the tunnel");
                            Assert.AreEqual(5.7f, road.HeightOf(transform.Position), 0.05f, "under its ceiling");
                            inTunnels.Add(road.Along);
                            tunnelLights++;
                            continue;
                        }

                        Assert.Greater(math.abs(offset), roadEdge + 1f, "behind the barrier");
                        Assert.Less(math.abs(offset), roadEdge + 1.5f, "not out in the dark");
                        Assert.AreEqual(0f, road.HeightOf(transform.Position), 0.3f);
                        Assert.Less(Degrees(math.mul(transform.Rotation, math.up()), math.up()), 0.1f, "upright");

                        // The mesh has its arm along +X
                        float3 arm = math.mul(transform.Rotation, new float3(1f, 0f, 0f));
                        Assert.Less(math.dot(arm, road.Right) * math.sign(offset), -0.9f, "over the road");

                        lamps++;
                        turned = math.max(turned, math.abs(road.Forward.x));
                        climbed = math.max(climbed, math.abs(road.Forward.y));
                    }

                    inTunnels.Sort();
                    for (int i = 1; i < inTunnels.Count; i++)
                    {
                        float gap = inTunnels[i] - inTunnels[i - 1];
                        if (gap < 300f)   // the next one is in another tunnel
                            Assert.AreEqual(2f * RoadPlan.Dash, gap, 0.5f, "evenly along the tunnel");
                    }
                }

                Assert.Greater(lamps, 100);
                Assert.Greater(tunnelLights, 20);
                Assert.Greater(turned, 0.3f, "bends");
                Assert.Greater(climbed, 0.05f, "hills");
            }
        }

        [Test]
        public void AWreck_SlidesAlongTheRoad()
        {
            using (var drive = new Drive(seed: 5))
            {
                drive.AddDriving();
                drive.Step();
                drive.StartRun(LateDistance, LateTime);
                drive.DriveFor(12f, 60f);

                float turned = 0f;
                for (int crash = 0; crash < 20; crash++)
                {
                    float sideways = crash % 2 == 0 ? 9f : -9f;
                    drive.Entities.AddComponent<CrashedTag>(drive.Car);
                    drive.Change(drive.Car, (ref Velocity velocity) => velocity.Lateral = sideways);
                    drive.Change(drive.Car, (ref DriftState drift) => drift.YawRate = sideways * 0.4f);

                    for (int i = 0; i < 120; i++)
                    {
                        drive.Step();
                        float3 car = drive.Position;
                        RoadPoint road = drive.RoadAt(car.z);
                        Assert.AreEqual(RideHeight, road.HeightOf(car), 0.02f, $"crash {crash}, frame {i}");
                        Assert.Less(math.abs(road.OffsetOf(car)), GameConstants.RoadWidth * 0.5f - 0.99f, $"crash {crash}, frame {i}");
                        turned = math.max(turned, math.abs(road.Forward.x));
                    }

                    drive.Entities.RemoveComponent<CrashedTag>(drive.Car);
                    drive.Change(drive.Car, (ref DriftState drift) => drift = default);
                    drive.DriveFor(2f, 60f);
                }

                Assert.Greater(turned, 0.3f, "bends");
            }
        }

        [Test]
        public void TheGhost_KeepsItsGap_AlongTheRoad()
        {
            using (var drive = new Drive(seed: 6))
            {
                drive.AddDriving();
                drive.Add<ReplayPlaybackSystem>();
                drive.Step();
                drive.StartRun(LateDistance, LateTime);
                drive.DriveFor(12f, 60f);

                // The last run was faster: at the same time on the clock it was 80 m further on
                const float lead = 80f, side = 1.8f, speed = 60f;
                float runTime = drive.Get<ScoreSummary>(drive.Car).TimeSurvived;
                float distance = drive.Run.Distance;
                Entity recording = drive.Entities.CreateEntity();
                var path = drive.Entities.AddBuffer<GhostPathSample>(recording);
                for (int i = 0; i <= 100; i++)
                {
                    path.Add(new GhostPathSample
                    {
                        Sample = new RunPathSample { Time = runTime + i, Distance = distance + lead + i * speed, LateralOffset = side }
                    });
                }

                Entity ghost = drive.Entities.CreateEntity(EntityArchetypes.GhostVehicle);
                drive.Entities.SetComponentData(ghost, new ReplayState { IsPlaying = true, TotalDuration = runTime + 100f });

                float turned = 0f;
                for (int i = 0; i < 1800; i++)
                {
                    drive.Change(drive.Car, (ref Velocity velocity) => velocity.Forward = speed);
                    drive.Step();

                    // It is a frame behind: the clock ticks after the systems
                    float now = drive.Get<ScoreSummary>(drive.Car).TimeSurvived;
                    float gap = distance + lead + (now - runTime) * speed - drive.Run.Distance;
                    float3 position = drive.Get<WorldTransform>(ghost).Position;
                    RoadPoint car = drive.RoadAt(drive.Position.z), road = drive.RoadAt(position.z);
                    Assert.AreEqual(side, road.OffsetOf(position), 0.05f, $"frame {i}");
                    Assert.AreEqual(RideHeight, road.HeightOf(position), 0.05f, $"frame {i}");
                    Assert.AreEqual(gap, road.Along - car.Along, 2.5f, $"frame {i}");
                    turned = math.max(turned, math.abs(road.Forward.x));
                }

                Assert.Greater(turned, 0.3f, "bends");
            }
        }

        #endregion

        #region Traffic and bonuses

        [Test]
        public void TwoCars_DoNotPullIntoTheSameGap_FromBothSides()
        {
            using (var drive = new Drive(seed: 1))
            {
                drive.Add<TrafficAISystem>();
                drive.Step();
                float z = drive.Position.z + 200f;

                Entity AddCar(int lane)
                {
                    Entity car = drive.Entities.CreateEntity(
                        typeof(TrafficVehicleTag), typeof(TrafficAI), typeof(LaneScoreCache), typeof(Velocity),
                        typeof(WorldTransform), typeof(LaneFollower), typeof(SteeringState), typeof(VehicleContactState));
                    drive.Entities.SetComponentData(car, new WorldTransform
                        { Position = new float3(LaneOffset(lane), RideHeight, z), Rotation = quaternion.identity });
                    drive.Entities.SetComponentData(car, new Velocity { Forward = 22f });
                    drive.Entities.SetComponentData(car, new TrafficAI { TargetSpeed = 22f, PreferredLane = lane });
                    drive.Entities.SetComponentData(car, new LaneFollower { CurrentLane = lane, TargetLane = lane });
                    return car;
                }

                // Wrecks ahead of both, and only the lane between them is free
                Entity left = AddCar(0), right = AddCar(2);
                AddCar(3);
                foreach (int lane in new[] { 0, 2 })
                {
                    Entity wreck = drive.Entities.CreateEntity(typeof(HazardTag), typeof(Hazard), typeof(WorldTransform));
                    drive.Entities.SetComponentData(wreck, new Hazard
                    {
                        Type = HazardType.CrashedCar, Severity = 1f, Lane = lane,
                        LateralOffset = LaneOffset(lane), HalfSize = new float2(1f, 2.4f)
                    });
                    drive.Entities.SetComponentData(wreck, new WorldTransform
                        { Position = new float3(LaneOffset(lane), 0f, z + 40f), Rotation = quaternion.identity });
                }

                drive.Step();

                int leftLane = drive.Get<LaneFollower>(left).TargetLane;
                int rightLane = drive.Get<LaneFollower>(right).TargetLane;
                Assert.IsTrue(leftLane == 1 || rightLane == 1, "one of them takes it");
                Assert.AreNotEqual(leftLane, rightLane);
            }
        }

        [Test]
        public void Traffic_IsAsThinAsAtTheStart_AfterARun()
        {
            int CarsAt(bool running)
            {
                using (var drive = new Drive(seed: 1))
                {
                    drive.Add<TrafficSpawnSystem>();
                    drive.Step();
                    drive.StartRun(20000f, 400f);
                    if (!running)
                        drive.EndRun();
                    for (int i = 0; i < 600; i++)
                        drive.Step();
                    return drive.All<TrafficVehicleTag>().Count;
                }
            }

            Assert.Greater(CarsAt(running: true), CarsAt(running: false) + 5);
        }

        [Test]
        public void HazardsAndSirens_AreAsFewAsAtTheStart_AfterARun()
        {
            // All that turn up in two minutes
            (int Hazards, int Sirens) Count(bool running)
            {
                using (var drive = new Drive(seed: 1))
                {
                    drive.Add<HazardSpawnSystem>();
                    drive.Add<EmergencySpawnSystem>();
                    drive.AddDriving();
                    drive.Step();
                    drive.StartRun(20000f, 400f);
                    if (!running)
                        drive.EndRun();

                    var hazards = new HashSet<Entity>();
                    var sirens = new HashSet<Entity>();
                    for (int i = 0; i < 1200; i++)
                    {
                        drive.Change(drive.Car, (ref Velocity velocity) => velocity.Forward = 40f);
                        drive.Step(0.1f);
                        hazards.UnionWith(drive.All<Hazard>());
                        sirens.UnionWith(drive.All<EmergencyVehicleTag>());
                    }

                    return (hazards.Count, sirens.Count);
                }
            }

            var during = Count(running: true);
            var after = Count(running: false);
            Assert.Greater(during.Hazards, 1.5f * after.Hazards);
            Assert.Greater(during.Sirens, after.Sirens);
            Assert.Greater(after.Hazards, 0, "the road is never empty");
            Assert.Greater(after.Sirens, 0, "the road is never empty");
        }

        [TestCase(20f, false)]
        [TestCase(40f, true)]
        public void PerfectStretches_NeedSpeed_AndACarThatStillDrives(float speed, bool crashed)
        {
            using (var drive = new Drive(seed: 7))
            {
                drive.AddDriving();
                drive.Add<RiskEventSystem>();
                drive.Step();
                drive.StartRun(LateDistance, LateTime);
                if (crashed)
                {
                    drive.Entities.AddComponent<CrashedTag>(drive.Car);
                    drive.Change(drive.Car, (ref CrashState crash) => crash.IsCrashed = true);
                }

                drive.DriveFor(620f / speed, speed);
                Assert.AreEqual(0, drive.Get<ScoreSummary>(drive.Car).PerfectSegments);
            }
        }

        [Test]
        public void PerfectStretches_AreCountedInMetres()
        {
            using (var drive = new Drive(seed: 7))
            {
                drive.AddDriving();
                drive.Add<RiskEventSystem>();
                drive.Step();
                drive.StartRun(LateDistance, LateTime);
                drive.DriveFor(1010f / 60f, 60f);
                Assert.AreEqual(5, drive.Get<ScoreSummary>(drive.Car).PerfectSegments);

                // 190 m, a dent, and 210 m: the dent starts it over
                drive.DriveFor(180f / 60f, 60f);
                drive.Change(drive.Car, (ref DamageState damage) => damage.Total += 5f);
                drive.DriveFor(190f / 60f, 60f);
                Assert.AreEqual(5, drive.Get<ScoreSummary>(drive.Car).PerfectSegments);
                drive.DriveFor(20f / 60f, 60f);
                Assert.AreEqual(6, drive.Get<ScoreSummary>(drive.Car).PerfectSegments);
            }
        }

        #endregion
    }
}
