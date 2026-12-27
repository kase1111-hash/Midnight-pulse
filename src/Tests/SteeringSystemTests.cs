// Nightflow - Steering System Tests
// The player's steering in the game's own systems: on a winding road, among
// others, through a shove, a crash and the autopilot taking over

using System;
using System.Collections.Generic;
using NUnit.Framework;
using Unity.Entities;
using Unity.Mathematics;
using Nightflow.Components;
using Nightflow.Config;
using Nightflow.Systems;
using Nightflow.Systems.Audio;
using Nightflow.Tags;
using Nightflow.Utilities;
using Drive = Nightflow.Tests.RoadSystemsTests.Drive;
using RoadPoint = Nightflow.Tests.RoadSystemsTests.RoadPoint;

namespace Nightflow.Tests
{
    [TestFixture]
    public class SteeringSystemTests
    {
        private const float Dt = SteeredCar.Dt;

        #region Helpers

        /// <summary>The player at the wheel, at a constant speed, with the others a test puts on the road.</summary>
        private sealed class Trip : IDisposable
        {
            public readonly Drive Drive;
            public readonly List<CollisionEvent> Hits = new List<CollisionEvent>();
            public float Speed;
            public float MaxUsage;

            private readonly List<Entity> _others = new List<Entity>();

            /// <param name="late">Late in a run, where the road winds most.</param>
            public Trip(float speed, uint seed = 1, bool late = false)
            {
                Speed = speed;
                Drive = new Drive(seed);
                Drive.Add<SteeringSystem>();
                Drive.AddDriving();
                Drive.Add<CollisionSystem>();
                Drive.Add<VehicleCollisionSystem>();
                Drive.Step();
                Drive.StartRun(late ? 6000f : 0f, late ? 180f : 0f);
                Hold(0f, late ? 1500f / speed : 0.2f);
                MaxUsage = 0f;
            }

            public Entity Car => Drive.Car;
            public LaneFollower Lanes => Drive.Get<LaneFollower>(Car);
            public SteeringState Steering => Drive.Get<SteeringState>(Car);
            public Velocity Velocity => Drive.Get<Velocity>(Car);

            /// <summary>How far the car is from the middle of a lane of the road it is on (m, + = right).</summary>
            public float From(int lane) =>
                Drive.RoadAt(Drive.Position.z).OffsetOf(Drive.Position) - PlayerSteering.LaneCentre(lane);

            /// <summary>One frame. As in the game, the others move after the player.</summary>
            public void Step(float steer, float frame = Dt)
            {
                Drive.Change(Car, (ref Velocity velocity) => velocity.Forward = Speed);
                Drive.Change(Car, (ref PlayerInput input) => input.Steer = steer);
                Drive.Step(frame);
                MaxUsage = math.max(MaxUsage, Drive.Get<TractionState>(Car).Usage);

                var hit = Drive.Get<CollisionEvent>(Car);
                if (hit.Occurred)
                    Hits.Add(hit);

                foreach (Entity other in _others)
                    Place(other, Drive.Get<WorldTransform>(other).Position.z + Drive.Get<Velocity>(other).Forward * frame);
            }

            public void Hold(float steer, float seconds)
            {
                for (int i = SteeredCar.Frames(seconds, Dt); i > 0; i--)
                    Step(steer);
            }

            public void Tap(int direction) => Hold(direction, 0.1f);

            public void Autopilot(bool drives) =>
                Drive.Change(Car, (ref Autopilot autopilot) => autopilot.Enabled = drives);

            /// <summary>A traffic car, or an ambulance, in the middle of a lane and so far ahead of the player.</summary>
            public Entity AddCar(int lane, float ahead, float speed, bool siren = false)
            {
                Entity car = Drive.Entities.CreateEntity(typeof(WorldTransform), typeof(LaneFollower), typeof(Velocity),
                    typeof(CollisionShape), typeof(VehicleContactState),
                    siren ? typeof(EmergencyVehicleTag) : typeof(TrafficVehicleTag));
                Drive.Entities.SetComponentData(car, new LaneFollower
                    { CurrentLane = lane, TargetLane = lane, LateralOffset = PlayerSteering.LaneCentre(lane) });
                Drive.Entities.SetComponentData(car, new Velocity { Forward = speed });
                Drive.Entities.SetComponentData(car, new CollisionShape
                {
                    ShapeType = CollisionShapeType.Box,
                    Size = siren
                        ? new float3(VehicleContact.EmergencyHalfWidth, 0.8f, VehicleContact.EmergencyHalfLength)
                        : new float3(0.9f, 0.6f, VehicleContact.TrafficHalfLength)
                });
                Place(car, Drive.Position.z + ahead);
                _others.Add(car);
                return car;
            }

            public Entity AddWreck(int lane, float ahead)
            {
                Entity wreck = Drive.Entities.CreateEntity(typeof(HazardTag), typeof(Hazard), typeof(WorldTransform),
                    typeof(CollisionShape));
                RoadPoint road = Drive.RoadAt(Drive.Position.z + ahead);
                float offset = PlayerSteering.LaneCentre(lane);
                Drive.Entities.SetComponentData(wreck, new Hazard
                {
                    Type = HazardType.CrashedCar, Severity = 1f, MassFactor = 1f, Lane = lane,
                    LateralOffset = offset, HalfSize = new float2(1f, 2.4f)
                });
                Drive.Entities.SetComponentData(wreck, new CollisionShape
                    { ShapeType = CollisionShapeType.Box, Size = new float3(1f, 0.8f, 2.4f) });
                Drive.Entities.SetComponentData(wreck, new WorldTransform
                {
                    Position = road.Middle + road.Right * offset,
                    Rotation = quaternion.LookRotationSafe(road.Forward, road.Up)
                });
                return wreck;
            }

            /// <summary>How far ahead of the player it is now (m).</summary>
            public float Ahead(Entity other) => Drive.Get<WorldTransform>(other).Position.z - Drive.Position.z;

            private void Place(Entity car, float z)
            {
                RoadPoint road = Drive.RoadAt(z);
                float offset = Drive.Get<LaneFollower>(car).LateralOffset;
                Drive.Entities.SetComponentData(car, new WorldTransform
                {
                    Position = road.Middle + road.Right * offset + road.Up * 0.5f,
                    Rotation = quaternion.LookRotationSafe(road.Forward, road.Up)
                });
            }

            public void Dispose() => Drive.Dispose();
        }

        /// <summary>The bend under the player's car (1/m, + = to the right).</summary>
        private static float CurvatureOf(Drive drive)
        {
            float z = drive.Position.z;
            foreach (var piece in drive.Road().Values)
            {
                if (z < piece.Segment.StartZ || z > piece.Segment.EndZ)
                    continue;
                HermiteSpline s = piece.Spline;
                float t = SplineUtilities.ParameterAtZ(s.P0, s.T0, s.P1, s.T1, z);
                return SplineUtilities.EvaluateSignedCurvature(s.P0, s.T0, s.P1, s.T1, t);
            }
            throw new AssertionException($"No road at z = {z}");
        }

        #endregion

        #region Lane changes

        [TestCase(45f, false)]
        [TestCase(75f, false)]
        [TestCase(110f, false)]
        [TestCase(60f, true)]
        [TestCase(80f, true)]
        public void SteeredCar_DoesWhatTheSystemsDo(float speed, bool winding)
        {
            // Whatever a driver does with the wheel (until s, how far it is turned)
            var wheel = new (float Until, float Steer)[]
            {
                (0.2f, 0f), (0.3f, 1f), (1.6f, 0f), (2.2f, -1f), (2.8f, 0f), (2.9f, 1f), (3.05f, 0f), (3.15f, -1f),
                (3.8f, 0.3f), (4.2f, 0.6f), (4.8f, -0.3f), (6.2f, 1f), (7f, -1f), (8f, 0f)
            };

            // Somebody the car meets on the way: lane, how far ahead (m) and how
            // much slower (m/s). The first tap and the held key have to wait for them
            var others = new (int Lane, float Ahead, float Closing)[] { (2, 1f, 7f), (3, 55f, 11f) };

            using (var trip = new Trip(speed, seed: 3, late: winding))
            {
                var car = new SteeredCar(speed);
                var entities = new List<Entity>();
                foreach (var other in others)
                {
                    entities.Add(trip.AddCar(other.Lane, other.Ahead, speed - other.Closing));
                    car.Others.Add(new SideObstacle
                    {
                        Closing = other.Closing, Offset = PlayerSteering.LaneCentre(other.Lane),
                        GoalOffset = PlayerSteering.LaneCentre(other.Lane), HalfSize = new float2(0.9f, 2f), Traffic = true
                    });
                }

                float worst = 0f, waited = 0f;
                bool straight = true;
                foreach (var part in wheel)
                {
                    // Nobody can drive a bend at more than 100 m/s: up to the first one
                    while (car.Time < part.Until - 0.5f * Dt && (straight || speed < 100f))
                    {
                        for (int i = 0; i < entities.Count; i++)
                        {
                            SideObstacle other = car.Others[i];
                            other.Along = trip.Ahead(entities[i]);
                            car.Others[i] = other;
                        }
                        car.Curvature = CurvatureOf(trip.Drive);
                        car.RoadDrift = SplineUtilities.SidewaysDrift(trip.Drive.RoadAt(trip.Drive.Position.z).Forward,
                            car.Lateral.Offset, speed, car.Curvature);

                        trip.Step(part.Steer);
                        car.Step(part.Steer);

                        // In a bend one of them may do something a frame before the other
                        straight &= math.abs(car.Curvature) < 1e-6f;
                        worst = math.max(worst, math.abs(trip.From(0) - car.From(0)));
                        waited += car.Steering.WishDirection != 0 && !car.Steering.ChangingLanes ? Dt : 0f;
                        Assert.AreEqual(car.From(0), trip.From(0), straight ? 0.002f : 0.3f, $"at {car.Time:0.00} s");
                    }

                    Assert.AreEqual(car.Lanes.CurrentLane, trip.Lanes.CurrentLane, $"at {part.Until} s");
                    Assert.AreEqual(car.Lanes.TargetLane, trip.Lanes.TargetLane, $"at {part.Until} s");
                    Assert.AreEqual(car.Steering.ChangingLanes, trip.Steering.ChangingLanes, $"at {part.Until} s");
                }

                TestContext.WriteLine($"{speed} m/s: {worst:0.000} m apart, waited {waited:0.00} s");
                Assert.AreEqual(car.MaxUsage, trip.MaxUsage, 0.05f);
                Assert.IsEmpty(trip.Hits);
            }
        }

        [TestCase(45f)]
        [TestCase(60f)]
        [TestCase(75f)]
        public void OnAWindingRoad_EveryTapIsOneLane(float speed)
        {
            using (var trip = new Trip(speed, seed: 2, late: true))
            {
                var random = new Unity.Mathematics.Random(5);
                float bend = 0f;
                for (int i = 0; i < 40; i++)
                {
                    int lane = trip.Lanes.CurrentLane;
                    int direction = lane == 0 ? 1 : lane == 3 ? -1 : random.NextBool() ? 1 : -1;
                    bend = math.max(bend, math.abs(CurvatureOf(trip.Drive)));

                    float seconds = 0f;
                    while (trip.From(lane) * direction < 1.15f && seconds < 2f)
                    {
                        trip.Step(seconds < 0.1f ? direction : 0f);
                        seconds += Dt;
                    }
                    Assert.Less(seconds, speed < 70f ? 0.36f : 0.45f, $"tap {i}");

                    trip.Hold(0f, 1.2f + random.NextFloat(0.5f));
                    Assert.AreEqual(lane + direction, trip.Lanes.CurrentLane, $"tap {i}");
                    Assert.IsFalse(trip.Steering.ChangingLanes, $"tap {i}");
                    Assert.AreEqual(0f, trip.From(lane + direction), 0.1f, $"tap {i}");
                }

                Assert.Greater(bend, 1f / 800f, "some of them in a bend");
                Assert.Less(trip.MaxUsage, 1f, "no slide");
            }
        }

        #endregion

        #region Others

        [Test]
        public void OnAWindingRoad_TheCarKeepsToItsLane_WithNobodyAtTheWheel()
        {
            for (int lane = 0; lane < 4; lane += 3)
            {
                using (var trip = new Trip(70f, seed: 2, late: true))
                {
                    while (trip.Lanes.CurrentLane != lane)
                    {
                        trip.Tap(lane == 0 ? -1 : 1);
                        trip.Hold(0f, 1.5f);
                    }

                    float sum = 0f, furthest = 0f, heading = 0f;
                    int frames = SteeredCar.Frames(40f, Dt);
                    for (int i = 0; i < frames; i++)
                    {
                        trip.Step(0f);
                        sum += math.abs(trip.From(lane));
                        furthest = math.max(furthest, math.abs(trip.From(lane)));
                        heading = math.max(heading, math.abs(trip.Drive.RoadAt(trip.Drive.Position.z).Forward.x));
                    }
                    Assert.Greater(heading, 0.4f, "a road that winds");
                    Assert.Less(furthest, 0.075f, $"lane {lane}");
                }
            }
        }

        [Test]
        public void KeyHeldIntoACar_LeansOnIt_NeverTouches_AndSlidesInBehindIt()
        {
            foreach (int direction in new[] { -1, 1 })
            {
                foreach (float closing in new[] { -6f, 6f, 25f })
                {
                    using (var trip = new Trip(50f))
                    {
                        Entity other = trip.AddCar(1 + direction, closing > 20f ? 12f : 0f, 50f - closing);
                        trip.Hold(direction, 0.45f);
                        float lean = trip.From(1) * direction;
                        Assert.Greater(lean, 0.8f, $"{closing} m/s: it leans on it");
                        Assert.AreEqual(1, trip.Lanes.TargetLane);

                        for (float t = 0f; t < 2.5f && trip.Lanes.CurrentLane == 1; t += Dt)
                            trip.Step(direction);
                        Assert.AreEqual(1 + direction, trip.Lanes.CurrentLane, $"{closing} m/s: and gets there");
                        Assert.Less(math.abs(trip.Ahead(other)), 40f, $"{closing} m/s: as soon as there is room");
                        Assert.IsEmpty(trip.Hits, $"{closing} m/s");
                    }
                }
            }
        }

        [Test]
        public void ASirenComesPast_TheCarWaitsForIt()
        {
            foreach (float behind in new[] { 22f, 12f, 4f, -6f })
            {
                using (var trip = new Trip(45f))
                {
                    Entity siren = trip.AddCar(2, -behind, 65f, siren: true);
                    for (float t = 0f; t < 3f && trip.Lanes.CurrentLane == 1; t += Dt)
                        trip.Step(1f);
                    Assert.AreEqual(2, trip.Lanes.CurrentLane, $"{behind} m");
                    Assert.Greater(trip.Ahead(siren), 4.7f, $"{behind} m: behind it");
                    Assert.IsEmpty(trip.Hits, $"{behind} m");
                }
            }
        }

        [Test]
        public void AWreckAheadAndACarBeside_ItSqueezesPast()
        {
            foreach (float speed in new[] { 35f, 55f, 80f })
            {
                foreach (int direction in new[] { -1, 1 })
                {
                    using (var trip = new Trip(speed))
                    {
                        trip.AddCar(1 + direction, 0.5f, speed);
                        Entity wreck = trip.AddWreck(1, 0.7f * speed + 4.6f);
                        while (trip.Ahead(wreck) > -5f)
                            trip.Step(direction);

                        string what = $"{speed} m/s, {direction}";
                        Assert.IsFalse(trip.Drive.Get<Hazard>(wreck).Hit, what);
                        foreach (CollisionEvent hit in trip.Hits)
                        {
                            Assert.IsTrue(hit.WithVehicle && !hit.Fatal, what);
                            Assert.Less(hit.ImpactSpeed, PlayerSteering.SideSpeed, what);
                        }
                    }

                    // An ambulance weighs too much for that
                    using (var trip = new Trip(speed))
                    {
                        trip.AddCar(1 + direction, 0.5f, speed, siren: true);
                        trip.AddWreck(1, 0.7f * speed + 4.6f);
                        trip.Hold(direction, 0.6f);
                        Assert.IsEmpty(trip.Hits, $"{speed} m/s, {direction}");
                    }
                }
            }
        }

        [Test]
        public void AWreckKnockedAway_IsNoLongerInTheWay()
        {
            using (var trip = new Trip(50f))
            {
                // Standing, the car would have to wait for it
                Entity wreck = trip.AddWreck(2, 25f);
                trip.Step(1f);
                Assert.IsFalse(trip.Steering.ChangingLanes);

                trip.Drive.Change(wreck, (ref Hazard hazard) => hazard.Hit = true);
                trip.Step(1f);
                Assert.IsTrue(trip.Steering.ChangingLanes);
                trip.Hold(0f, 1.2f);
                Assert.AreEqual(2, trip.Lanes.CurrentLane);
                Assert.IsEmpty(trip.Hits);
            }
        }

        [Test]
        public void HazardsKnowWhereTheyStandOnTheRoad()
        {
            using (var drive = new Drive(seed: 4))
            {
                drive.Add<HazardSpawnSystem>();
                drive.AddDriving();
                drive.Step();
                drive.StartRun(6000f, 180f);

                var seen = new HashSet<Entity>();
                float furthest = 0f;
                for (int i = 0; i < 60; i++)
                {
                    drive.DriveFor(0.5f, 60f);
                    foreach (Entity entity in drive.All<Hazard>())
                    {
                        if (!seen.Add(entity))
                            continue;
                        var hazard = drive.Get<Hazard>(entity);
                        var transform = drive.Get<WorldTransform>(entity);
                        RoadPoint road = drive.RoadAt(transform.Position.z);
                        Assert.AreEqual(road.OffsetOf(transform.Position), hazard.LateralOffset, 0.02f);
                        furthest = math.max(furthest, math.abs(hazard.LateralOffset - PlayerSteering.LaneCentre(hazard.Lane)));

                        // The box it fills, seen along the road
                        float3 half = drive.Get<CollisionShape>(entity).Size;
                        float3 across = math.mul(transform.Rotation, new float3(half.x, 0f, 0f));
                        float3 along = math.mul(transform.Rotation, new float3(0f, 0f, half.z));
                        Assert.AreEqual(math.abs(math.dot(across, road.Right)) + math.abs(math.dot(along, road.Right)),
                            hazard.HalfSize.x, 0.02f);
                        Assert.AreEqual(math.abs(math.dot(across, road.Forward)) + math.abs(math.dot(along, road.Forward)),
                            hazard.HalfSize.y, 0.02f);
                    }
                }

                Assert.Greater(seen.Count, 20);
                Assert.Greater(furthest, 0.3f, "not all in the middle of their lane");
            }
        }

        #endregion

        #region Taken over

        [TestCase(false)]
        [TestCase(true)]
        public void AfterAReset_NothingIsLeftOfTheLaneChange(bool crashed)
        {
            using (var trip = new Trip(60f))
            {
                trip.Drive.Add<CrashSystem>();
                Entity flow = trip.Drive.All<GameState>()[0];
                trip.Hold(1f, 0.3f);
                Assert.IsTrue(trip.Steering.ChangingLanes);

                if (crashed)
                {
                    trip.Drive.Change(trip.Car, (ref DamageState damage) => damage.Total = 1000f);
                    trip.Hold(1f, 0.5f);
                    Assert.IsTrue(trip.Drive.Get<CrashState>(trip.Car).IsCrashed);
                }

                trip.Drive.Change(flow, (ref GameState game) => game.VehicleResetPending = true);
                trip.Step(0f);
                Assert.IsFalse(trip.Drive.Get<CrashState>(trip.Car).IsCrashed);
                SteeringState steering = trip.Steering;
                Assert.IsFalse(steering.ChangingLanes || steering.Steered);
                Assert.AreEqual(0, steering.WishDirection);
                Assert.AreEqual(0f, steering.PressLeft);

                // The autopilot has the wheel, and the lane has the car
                trip.Speed = GameConstants.AutopilotRecoverySpeed;
                trip.MaxUsage = 0f;
                int lane = trip.Lanes.CurrentLane;
                float distance = math.abs(trip.From(lane));
                for (float t = 0f; t < 2f; t += Dt)
                {
                    trip.Step(0f);
                    Assert.Less(math.abs(trip.From(lane)), distance + 0.05f, $"{t} s");
                }
                Assert.AreEqual(lane, trip.Lanes.TargetLane);
                Assert.AreEqual(0f, trip.From(lane), 0.05f);
                Assert.Less(trip.MaxUsage, 0.75f);
            }
        }

        [Test]
        public void TheAutopilotTakesTheWheel_AndSeesTheLaneChangeThrough()
        {
            foreach (float after in new[] { 0.05f, 0.15f, 0.3f })
            {
                foreach (bool back in new[] { false, true })
                {
                    using (var trip = new Trip(60f))
                    {
                        trip.Hold(1f, 0.2f);
                        if (back)
                            trip.Hold(-1f, 0.05f);
                        trip.Hold(back ? -1f : 1f, after);
                        bool changing = trip.Steering.ChangingLanes;
                        int target = back ? 1 : trip.Steering.GoalLane;

                        trip.Autopilot(true);
                        trip.Hold(0f, 1.5f);

                        string what = $"{after} s, back: {back}";
                        Assert.IsTrue(changing || back, what);
                        Assert.IsFalse(trip.Steering.ChangingLanes, what);
                        Assert.AreEqual(target, trip.Lanes.CurrentLane, what);
                        Assert.AreEqual(0f, trip.From(target), 0.05f, what);
                        Assert.Less(trip.MaxUsage, 0.75f, what);
                    }
                }
            }
        }

        [Test]
        public void TheAutopilotTakesTheWheel_OfALaneChangeAcrossTwoLanes()
        {
            using (var trip = new Trip(60f))
            {
                trip.Tap(1);
                trip.Hold(0f, 0.05f);
                trip.Tap(1);
                Assert.AreEqual(3, trip.Steering.GoalLane);
                Assert.AreEqual(2, trip.Lanes.TargetLane);

                trip.Autopilot(true);
                trip.Hold(0f, 1.5f);
                Assert.AreEqual(2, trip.Lanes.CurrentLane, "to the next lane, no further");
                Assert.AreEqual(0f, trip.From(2), 0.05f);
            }
        }

        [Test]
        public void TheAutopilotTakesTheWheel_FromSomebodyLeaningOnACar()
        {
            // On the way over to it, or already beside it
            foreach (float after in new[] { 0.1f, 0.15f, 0.2f, 0.6f })
            {
                using (var trip = new Trip(60f))
                {
                    trip.AddCar(2, 0f, 60f);
                    trip.Hold(1f, after);
                    Assert.IsFalse(trip.Steering.ChangingLanes);

                    // Home smoothly, without a word about the lane beside it
                    trip.Autopilot(true);
                    trip.MaxUsage = 0f;
                    float before = trip.Velocity.Lateral;
                    for (float t = 0f; t < 1.5f; t += Dt)
                    {
                        trip.Step(0f);
                        Assert.Less(math.abs(trip.Velocity.Lateral - before), 0.75f, $"{after} s: no jolt");
                        before = trip.Velocity.Lateral;
                    }
                    Assert.AreEqual(0f, trip.From(1), 0.05f, $"{after} s");
                    Assert.AreEqual(1, trip.Lanes.TargetLane, $"{after} s");
                    Assert.IsEmpty(trip.Hits, $"{after} s");
                }
            }
        }

        [Test]
        public void TheAutopilotChangesLanes_BeforeTheCarIsBackInItsOwn()
        {
            // It takes the wheel from somebody leaning on a car, and has to go
            // the other way at once
            foreach (float speed in new[] { 45f, 60f, 75f })
            {
                using (var trip = new Trip(speed))
                {
                    trip.AddCar(2, 0f, speed);
                    trip.Hold(1f, 0.6f);
                    Assert.Greater(trip.From(1), 1.3f, "leaning on it");

                    trip.Autopilot(true);
                    trip.Drive.Change(trip.Car, (ref SteeringState steering) =>
                    {
                        steering.LaneChangeRequested = true;
                        steering.LaneChangeDirection = -1;
                    });
                    trip.MaxUsage = 0f;
                    trip.Step(0f);
                    Assert.IsTrue(trip.Steering.ChangingLanes && !trip.Steering.Steered, $"{speed} m/s: it goes");
                    trip.Hold(0f, 3f);
                    Assert.Less(trip.MaxUsage, 0.85f, $"{speed} m/s");
                    Assert.AreEqual(0, trip.Lanes.CurrentLane, $"{speed} m/s");
                    Assert.AreEqual(0f, trip.From(0), 0.05f, $"{speed} m/s");
                }
            }
        }

        // The handbrake is on from one time to another, the key held for a while
        // before the other one is (s)
        private static float FurthestWithTheHandbrake(Trip trip, float on, float off, float key, float otherKey,
            out float clearOfACone, out bool lost)
        {
            float furthest = 0f;
            clearOfACone = 9f;
            lost = false;
            for (float t = 0f; t < 3f; t += Dt)
            {
                bool handbrake = t >= on - 0.5f * Dt && t < off - 0.5f * Dt;
                trip.Drive.Change(trip.Car, (ref PlayerInput input) => input.Handbrake = handbrake);
                if (clearOfACone > 8f && trip.From(1) > 1.15f)
                    clearOfACone = t;
                trip.Step(t < key - 0.5f * Dt ? 1f : t < key + otherKey - 0.5f * Dt ? -1f : 0f);
                furthest = math.max(furthest, trip.From(1));
                lost |= VehicleDynamics.IsLostControl(trip.Drive.Get<DriftState>(trip.Car).SlipAngle, trip.Speed);
            }
            return furthest;
        }

        [TestCase(30f)]
        [TestCase(45f)]
        [TestCase(60f)]
        [TestCase(75f)]
        public void Handbrake_DoesNotSpoilADodge(float speed)
        {
            // Pulled in the heat of the moment: with the key, just before or just
            // after it. Regression: the car took twice as long to move over
            foreach (float on in new[] { -0.2f, 0f, 0.1f })
            {
                using (var trip = new Trip(speed))
                {
                    if (on < 0f)
                    {
                        trip.Drive.Change(trip.Car, (ref PlayerInput input) => input.Handbrake = true);
                        trip.Hold(0f, -on);
                    }

                    // On its way already, the car does not even swing out
                    string what = $"handbrake at {on} s";
                    float furthest = FurthestWithTheHandbrake(trip, on, math.max(on, 0f) + 0.4f, 0.1f, 0f,
                        out float seconds, out bool lost);
                    Assert.Less(seconds, 0.38f, what);
                    Assert.Less(furthest, on > 0f ? 3.8f : 4.8f, what);
                    Assert.IsFalse(lost, what);
                    Assert.AreEqual(2, trip.Lanes.CurrentLane, what);
                    Assert.AreEqual(0f, trip.From(2), 0.05f, what);
                }
            }
        }

        [Test]
        public void HandbrakeAndTheWheelHeld_IsStillADrift()
        {
            foreach (float speed in new[] { 45f, 60f })
            {
                // Across two lanes and more; caught with the other key, not even
                // one lane too far
                using (var trip = new Trip(speed))
                    Assert.Greater(FurthestWithTheHandbrake(trip, 0f, 1f, 0.6f, 0f, out _, out _), 7f, $"{speed} m/s");
                using (var trip = new Trip(speed))
                {
                    Assert.Less(FurthestWithTheHandbrake(trip, 0f, 0.6f, 0.5f, 0.3f, out _, out bool lost), 6.5f, $"{speed} m/s");
                    Assert.IsFalse(lost, $"{speed} m/s");
                }
            }
        }

        [Test]
        public void ThePlayerTakesTheWheel_DuringTheAutopilotsLaneChange()
        {
            // From lane 1 to 2. A tap is worth one lane from where the car is:
            // still in its lane, on its way, or almost there
            foreach (var (after, direction, lane) in new[]
            {
                (0.15f, -1, 0), (0.15f, 0, 2), (0.15f, 1, 2),
                (0.35f, -1, 1), (0.35f, 0, 2), (0.35f, 1, 2),
                (0.6f, -1, 1), (0.6f, 0, 2), (0.6f, 1, 3)
            })
            {
                using (var trip = new Trip(50f))
                {
                    trip.Autopilot(true);
                    trip.Drive.Change(trip.Car, (ref SteeringState steering) =>
                    {
                        steering.LaneChangeRequested = true;
                        steering.LaneChangeDirection = 1;
                    });
                    trip.Hold(0f, after);
                    string what = $"{after} s, {direction}, {trip.From(1)} m out";
                    Assert.IsTrue(trip.Steering.ChangingLanes && !trip.Steering.Steered, what);

                    trip.Autopilot(false);
                    trip.Tap(direction);
                    trip.Hold(0f, 1.6f);

                    Assert.AreEqual(lane, trip.Lanes.CurrentLane, what);
                    Assert.AreEqual(0f, trip.From(lane), 0.05f, what);
                    Assert.Less(trip.MaxUsage, 0.75f, what);
                }
            }
        }

        [Test]
        public void ShovedAside_WhileLeaningTheOtherWay()
        {
            // An ambulance on the bumper, a car on the left and the key held
            // against it: over to the right
            using (var trip = new Trip(45f))
            {
                trip.AddCar(0, 0f, 45f);
                trip.Hold(-1f, 0.5f);
                Assert.Less(trip.From(1), -0.8f);
                Assert.IsFalse(trip.Steering.ChangingLanes);

                Entity siren = trip.AddCar(1, -5.5f, 60f, siren: true);
                for (float t = 0f; t < 1f && trip.Hits.Count == 0; t += Dt)
                    trip.Step(-1f);
                Assert.AreEqual(1, trip.Hits.Count, "it runs into the back of the car");
                Assert.IsTrue(trip.Steering.ChangingLanes);
                Assert.AreEqual(2, trip.Lanes.TargetLane);

                float seconds = 0f;
                for (; trip.From(1) < 1.9f && seconds < 2f; seconds += Dt)
                    trip.Step(-1f);
                Assert.Less(seconds, 0.6f, "out of its way");
                Assert.Less(trip.MaxUsage, 0.75f);

                // The driver still wants to go left, once it is through
                trip.Hold(-1f, 1.5f);
                Assert.AreEqual(1, trip.Lanes.CurrentLane);
                Assert.Greater(trip.Ahead(siren), 4.7f);
                Assert.AreEqual(1, trip.Hits.Count);
            }
        }

        #endregion

        #region What the rest of the game makes of it

        [TestCase(1f)]
        [TestCase(3f)]
        [TestCase(20f)]
        public void PullingInAheadOfACar_IsStillOneClosePass(float closing)
        {
            // Key held: it leans on the car, and slides in as soon as it is past.
            // The other one lets go of the key then and stays in the lane. On a
            // fast screen: there the car is a little on its way before it counts
            const float frame = 1f / 144f;
            float Pass(bool pullsIn, out int lane)
            {
                using (var trip = new Trip(35f))
                {
                    trip.Drive.Add<RiskEventSystem>();
                    Entity other = trip.AddCar(2, math.min(8f, 2f * closing), 35f - closing);
                    trip.Step(0f, frame);
                    float before = trip.Drive.Get<RiskState>(trip.Car).Value;
                    while (trip.Ahead(other) > -4.1f)
                        trip.Step(trip.Ahead(other) < 7f && trip.Lanes.TargetLane == 1 ? 1f : 0f, frame);
                    float bonus = 0f;
                    for (float t = 0f; t < 0.5f || trip.Ahead(other) > -6f; t += frame)
                    {
                        trip.Step(pullsIn && trip.Lanes.TargetLane == 1 ? 1f : 0f, frame);
                        if (trip.Ahead(other) > -6f)
                            bonus = trip.Drive.Get<RiskState>(trip.Car).Value - before;
                    }

                    lane = trip.Lanes.TargetLane;
                    Assert.AreEqual(1, trip.Drive.Get<ScoreSummary>(trip.Car).ClosePasses, $"pulls in: {pullsIn}");
                    Assert.IsEmpty(trip.Hits);
                    return bonus;
                }
            }

            float stays = Pass(pullsIn: false, out int lane);
            float pulledIn = Pass(pullsIn: true, out int laneAfter);
            Assert.AreEqual(1, lane);
            Assert.AreEqual(2, laneAfter);
            Assert.Greater(stays, 0f);
            Assert.AreEqual(stays, pulledIn, 0.02f, "not closer because it pulls in ahead");
        }

        [Test]
        public void AQuickLaneChange_IsNoSlideSave()
        {
            foreach (float speed in new[] { 110f, 118f })
            {
                using (var trip = new Trip(speed))
                {
                    trip.Drive.Add<RiskEventSystem>();
                    trip.Tap(1);
                    trip.Hold(0f, 1.5f);
                    Assert.Greater(trip.MaxUsage, 1f, "it did slide");
                    Assert.AreEqual(0, trip.Drive.Get<ScoreSummary>(trip.Car).DriftRecoveries, $"{speed} m/s");
                }
            }
        }

        [Test]
        public void ARealSlide_CaughtInTime_IsOne()
        {
            using (var drive = new Drive(seed: 1))
            {
                drive.Add<RiskEventSystem>();
                drive.Step();
                drive.StartRun();
                for (int i = 1; i <= 36; i++)
                {
                    drive.Change(drive.Car, (ref TractionState traction) =>
                    {
                        traction.Usage = i <= 30 ? 1.2f : 0.8f;
                        traction.Sliding = i <= 30;
                        traction.SlideTime = i <= 30 ? i * Dt : 0f;
                    });
                    drive.Step();
                }
                Assert.AreEqual(1, drive.Get<ScoreSummary>(drive.Car).DriftRecoveries);
            }
        }

        [Test]
        public void LaneChangeSound_OncePerLane()
        {
            int Sounds(Action<Trip, Action> drives)
            {
                using (var trip = new Trip(50f))
                {
                    trip.Drive.Entities.AddComponentData(trip.Car, new ComponentFailureState());
                    trip.Drive.Add<UIAudioSystem>();
                    Entity audio = trip.Drive.All<OneShotAudioRequest>()[0];
                    trip.Hold(0f, 0.5f);
                    int sounds = 0;
                    void Listen()
                    {
                        // AudioManager empties it every frame
                        DynamicBuffer<OneShotAudioRequest> requests = trip.Drive.Entities.GetBuffer<OneShotAudioRequest>(audio);
                        foreach (OneShotAudioRequest request in requests)
                            sounds += request.Sound == SoundEffect.LaneChange ? 1 : 0;
                        requests.Clear();
                    }
                    Listen();
                    sounds = 0;
                    drives(trip, Listen);
                    return sounds;
                }
            }

            void Hold(Trip trip, Action listen, float steer, float seconds)
            {
                for (float t = 0f; t < seconds; t += Dt)
                {
                    trip.Step(steer);
                    listen();
                }
            }

            Assert.AreEqual(1, Sounds((trip, listen) =>
            {
                Hold(trip, listen, 1f, 0.1f);
                Hold(trip, listen, 0f, 1.5f);
            }), "a tap");

            Assert.AreEqual(2, Sounds((trip, listen) => Hold(trip, listen, 1f, 3f)), "the key held, across two lanes");

            Assert.AreEqual(2, Sounds((trip, listen) =>
            {
                Hold(trip, listen, 1f, 0.1f);
                Hold(trip, listen, 0f, 0.05f);
                Hold(trip, listen, 1f, 0.1f);
                Hold(trip, listen, 0f, 1.5f);
            }), "two taps, two lanes in one go");

            Assert.AreEqual(1, Sounds((trip, listen) =>
            {
                Hold(trip, listen, 1f, 0.25f);
                Hold(trip, listen, -1f, 0.1f);
                Hold(trip, listen, 0f, 1.5f);
            }), "there and back");

            Assert.AreEqual(0, Sounds((trip, listen) =>
            {
                trip.AddCar(2, 0f, 50f);
                Hold(trip, listen, 1f, 1.5f);
            }), "nothing but leaning on somebody");
        }

        [Test]
        public void ALaneChange_IsSeenOnTheScreen()
        {
            using (var trip = new Trip(50f))
            {
                trip.Drive.Add<CameraSystem>();
                Entity camera = trip.Drive.All<CameraState>()[0];

                // How far the car is to the right of the camera
                float Ahead() => math.dot(trip.Drive.Position - trip.Drive.Get<CameraState>(camera).Position,
                    trip.Drive.RoadAt(trip.Drive.Position.z).Right);

                trip.Hold(0f, 1f);
                Assert.AreEqual(0f, Ahead(), 0.1f);

                float most = 0f;
                trip.Tap(1);
                for (float t = 0f; t < 1f; t += Dt)
                {
                    trip.Step(0f);
                    most = math.max(most, Ahead());
                }
                Assert.Greater(most, 0.6f, "it moves on the screen, not only the road");
                Assert.Less(most, 2f);

                trip.Hold(0f, 1.2f);
                Assert.AreEqual(0f, Ahead(), 0.1f, "and the camera has caught up");
            }
        }

        [Test]
        public void TheDriftCamera_StaysWithTheCar()
        {
            using (var drive = new Drive(seed: 1))
            {
                drive.Add<CameraSystem>();
                drive.Step();
                Entity camera = drive.All<CameraState>()[0];
                float Lag(bool drifting)
                {
                    drive.Change(drive.Car, (ref Velocity velocity) => { velocity.Forward = 50f; velocity.Lateral = 6f; });
                    drive.Change(drive.Car, (ref VehicleVelocity velocity) => velocity.Linear = new float3(6f, 0f, 50f));
                    drive.Change(drive.Car, (ref DriftState drift) => drift.IsDrifting = drifting);
                    for (int i = 0; i < 90; i++)
                        drive.Step();
                    return drive.Position.x - drive.Get<CameraState>(camera).Position.x;
                }

                Assert.Greater(Lag(drifting: false), 1.5f);
                Assert.Less(Lag(drifting: true), 1.3f);
            }
        }

        #endregion
    }
}
