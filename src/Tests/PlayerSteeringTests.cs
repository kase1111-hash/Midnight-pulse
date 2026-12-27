// Nightflow - Player Steering Tests
// A press moves the car at once, the lanes hold it loosely, and it finds the
// room there is

using System;
using NUnit.Framework;
using Unity.Mathematics;
using Nightflow.Components;
using Nightflow.Config;
using Nightflow.Systems;

namespace Nightflow.Tests
{
    [TestFixture]
    public class PlayerSteeringTests
    {
        private const float Dt = SteeredCar.Dt;

        // Sideways way out of the path of a cone in the middle of the lane:
        // half the car, half the cone and a little air (m)
        private const float ClearOfACone = VehicleContact.PlayerHalfWidth + 0.25f;

        private static readonly float[] PlayedSpeeds = { 25f, 30f, 45f, 60f, 75f, 90f };

        private static Func<float, float> Key(int direction, float seconds = 9f) => t => t < seconds ? direction : 0f;

        // Somebody level with the player (or this far ahead) in the middle of a lane
        private static SideObstacle Somebody(int lane, float along = 0f, float closing = 0f, bool traffic = true)
        {
            return new SideObstacle
            {
                Along = along,
                Closing = closing,
                Offset = PlayerSteering.LaneCentre(lane),
                GoalOffset = PlayerSteering.LaneCentre(lane),
                HalfSize = traffic ? new float2(0.9f, 2f) : new float2(1f, 2.5f),
                Traffic = traffic
            };
        }

        private static SideObstacle Hazard(float along, float closing, float offset, float2 halfSize)
        {
            return new SideObstacle { Along = along, Closing = closing, Offset = offset, GoalOffset = offset, HalfSize = halfSize };
        }

        #region A press moves the car

        [TestCaseSource(nameof(PlayedSpeeds))]
        public void Tap_TakesTheCarOneLaneOver_AndItStaysThere(float speed)
        {
            for (int lane = 0; lane < 4; lane++)
            {
                foreach (int direction in new[] { -1, 1 })
                {
                    int next = lane + direction;
                    if (next < 0 || next > 3) continue;

                    string what = $"{speed} m/s, lane {lane} to {next}";
                    var car = new SteeredCar(speed, lane);
                    car.Tap(direction);
                    Assert.IsTrue(car.Steering.ChangingLanes, what);
                    car.Wait(1.1f);
                    Assert.AreEqual(0f, car.From(next), 0.05f, what);
                    Assert.IsFalse(car.Steering.ChangingLanes, what);
                    Assert.AreEqual(next, car.Lanes.CurrentLane, what);
                    Assert.AreEqual(next, car.Lanes.TargetLane, what);

                    // Not past it and back again
                    float past = direction > 0 ? car.MaxOffset : car.MinOffset;
                    Assert.Less((past - PlayerSteering.LaneCentre(next)) * direction, 0.05f, what);

                    car.Wait(2f);
                    Assert.AreEqual(0f, car.From(next), 0.001f, what);
                }
            }
        }

        [TestCaseSource(nameof(PlayedSpeeds))]
        public void Press_ClearsAConeRightAhead_InTime(float speed)
        {
            // Regression: held to its lane the car took 0.4 s and more to leave it
            float seconds = new SteeredCar(speed).Until(c => c.From(1) > ClearOfACone, Key(1));
            Assert.Less(seconds, speed < 65f ? 0.29f : 0.38f);

            // The shortest tap does it just as well
            Assert.AreEqual(seconds, new SteeredCar(speed).Until(c => c.From(1) > ClearOfACone, Key(1, 0.01f)), 0.03f);
        }

        [Test]
        public void Press_IsAsQuickInBends()
        {
            // The sharpest there are at this speed take nearly half the grip
            foreach (float speed in new[] { 45f, 60f, 75f })
            {
                float bend = 0.43f * VehicleDynamics.GripLimit(speed, 1f, false, 1f, false, false, false)
                    / VehicleDynamics.CurveAcceleration(speed, 1f);
                foreach (float curvature in new[] { -bend, bend })
                {
                    float seconds = new SteeredCar(speed) { Curvature = curvature }.Until(c => c.From(1) > ClearOfACone, Key(1));
                    Assert.Less(seconds, 0.45f, $"{speed} m/s, bend {curvature}");
                }
            }
        }

        [TestCase(25f)]
        [TestCase(40f)]
        [TestCase(60f)]
        [TestCase(80f)]
        [TestCase(100f)]
        [TestCase(120f)]
        [TestCase(140f)]
        public void Press_LeavesTheLane_AsSoonAsATimedChange(float speed)
        {
            // HazardPlacement and WayThrough leave room for a timed one
            foreach (float away in new[] { ClearOfACone, 1.8f, 2.7f })
            {
                float timed = VehicleDynamicsTests.SecondsOutOfTheLane(speed, away);
                Assert.LessOrEqual(new SteeredCar(speed).Until(c => c.From(1) > away, Key(1)), timed + 0.001f, $"{away} m");
            }
        }

        [Test]
        public void Stick_PushedGently_TakesTheCarOverGently()
        {
            float slow = new SteeredCar(60f).Until(c => c.From(1) > 3.3f, t => t < 0.2f ? 0.4f : 0f);
            float quick = new SteeredCar(60f).Until(c => c.From(1) > 3.3f, t => t < 0.2f ? 1f : 0f);
            Assert.Less(slow, 1.3f, "it gets there");
            Assert.Greater(slow, quick + 0.3f);
        }

        [Test]
        public void Stick_BelowTheThreshold_LeansInsideTheLane()
        {
            SteeredCar car = new SteeredCar(60f).Hold(0.3f, 2f);
            Assert.AreEqual(VehicleDynamics.InLaneOffset(0.3f), car.From(1), 0.02f);
            Assert.AreEqual(1, car.Lanes.TargetLane);
            Assert.AreEqual(0f, car.Wait(1.5f).From(1), 0.01f);
        }

        [Test]
        public void Stick_TremblingAtTheThreshold_IsOnePress()
        {
            var car = new SteeredCar(45f);
            for (float t = 0f; t < 0.5f; t += Dt)
                car.Step(0.345f + 0.05f * math.sin(t * 60f));
            Assert.AreEqual(0f, car.Wait(2f).From(2), 0.02f);
        }

        #endregion

        #region The wheel held on

        [TestCaseSource(nameof(PlayedSpeeds))]
        public void KeyHeldALittleLong_IsStillOneLane(float speed)
        {
            foreach (float seconds in new[] { 0.2f, 0.4f, 0.6f })
            {
                SteeredCar car = new SteeredCar(speed, 0).Hold(1f, seconds).Wait(1.5f);
                Assert.AreEqual(1, car.Lanes.CurrentLane, $"{seconds} s");
                Assert.AreEqual(0f, car.From(1), 0.02f, $"{seconds} s");
                Assert.Less(car.MaxOffset, PlayerSteering.LaneCentre(1) + 0.7f, $"{seconds} s");
            }
        }

        [TestCaseSource(nameof(PlayedSpeeds))]
        public void KeyHeldOn_TakesTheCarAcrossTheRoad(float speed)
        {
            Assert.AreEqual(2, new SteeredCar(speed, 0).Hold(1f, 1.2f).Wait(1.5f).Lanes.CurrentLane);

            float seconds = new SteeredCar(speed, 0).Until(c => c.From(3) > 0f, Key(1));
            Assert.Less(seconds, 2.4f);
            Assert.Greater(seconds, 1.2f, "still under control");
        }

        [Test]
        public void KeyHeldOn_EachLaneCatchesTheCarALittle()
        {
            var car = new SteeredCar(45f, 0);
            float between = 0f, atLane = float.MaxValue;
            while (car.From(2) < 0f)
            {
                car.Step(1f);
                if (math.abs(car.From(1)) < 0.2f)
                    atLane = math.min(atLane, car.Lateral.Velocity);
                else
                    between = math.max(between, car.Lateral.Velocity);
            }
            Assert.Less(atLane, 0.65f * between);
            Assert.Greater(atLane, 0.35f * between, "a little, it does not stop there");
        }

        [Test]
        public void KeyHeldOn_IsALaneChangeForEachLane()
        {
            // The rest of the game sees the car in one lane, on its way to the next
            foreach (float speed in PlayedSpeeds)
            {
                var car = new SteeredCar(speed, 0);
                int lane = 0;
                while (car.Time < 3f)
                {
                    car.Step(1f);
                    Assert.LessOrEqual(car.Lanes.TargetLane - car.Lanes.CurrentLane, 1);
                    Assert.LessOrEqual(car.Lanes.CurrentLane - lane, 1, "it skips none");
                    lane = car.Lanes.CurrentLane;
                    Assert.AreEqual(car.Lanes.CurrentLane != car.Lanes.TargetLane, car.Steering.ChangingLanes);
                    Assert.Less(math.abs(car.From(car.Steering.ChangingLanes ? car.Lanes.TargetLane : lane)),
                        GameConstants.LaneWidth + 0.1f, "where the car is");
                }
                Assert.AreEqual(3, lane, $"{speed} m/s");
            }
        }

        [TestCaseSource(nameof(PlayedSpeeds))]
        public void AtTheEdgeOfTheRoad_ItLeansOverAndComesBack(float speed)
        {
            foreach (int edge in new[] { 0, 3 })
            {
                int direction = edge == 0 ? -1 : 1;
                SteeredCar car = new SteeredCar(speed, edge).Hold(direction, 1.5f);
                Assert.AreEqual(PlayerSteering.MaxRoadOffset, math.abs(car.Lateral.Offset), 0.05f);
                Assert.Less(math.max(car.MaxOffset, -car.MinOffset), PlayerSteering.MaxRoadOffset + 0.02f);
                Assert.IsFalse(car.Steering.ChangingLanes);
                Assert.AreEqual(edge, car.Lanes.TargetLane);
                Assert.AreEqual(0f, car.Wait(1f).From(edge), 0.01f);
                Assert.Less(car.MaxUsage, 0.75f, "no squeal");

                // Held all the way from the lane before
                var across = new SteeredCar(speed, edge - direction);
                across.Hold(direction, 2.5f);
                Assert.Less(math.max(across.MaxOffset, -across.MinOffset), PlayerSteering.MaxRoadOffset + 0.02f);
            }
        }

        #endregion

        #region Back again, and once more

        [TestCaseSource(nameof(PlayedSpeeds))]
        public void OtherKey_AtAnyTime_BringsTheCarBack(float speed)
        {
            // Regression: a lane change could only be taken back while it was
            // less than half done
            foreach (float held in new[] { 0.1f, 0.25f })
            {
                for (float at = held + 0.1f; at < 1.4f; at += 0.05f)
                {
                    SteeredCar car = new SteeredCar(speed).Hold(1f, held).Wait(at - held);
                    float turnsAt = car.Lateral.Offset;
                    car.Tap(-1).Wait(1.4f);
                    bool hadLeft = turnsAt > PlayerSteering.LaneCentre(1) + 0.9f;
                    Assert.IsTrue(car.Lanes.CurrentLane == 1 || !hadLeft && car.Lanes.CurrentLane == 0,
                        $"after {at} s it ends in lane {car.Lanes.CurrentLane}");
                    Assert.AreEqual(0f, car.From(car.Lanes.CurrentLane), 0.02f);
                    Assert.IsFalse(car.Steering.LaneChangeAborting);
                }
            }
        }

        [Test]
        public void WrongKey_PutRightAtOnce_GoesTheOtherWay()
        {
            // The car has hardly left the middle of its lane: the second press
            // is worth a lane from there, not only the way back
            foreach (float speed in PlayedSpeeds)
            {
                SteeredCar car = new SteeredCar(speed).Hold(1f, 0.07f).Tap(-1);
                Assert.Less(car.Until(c => c.From(1) < -1.15f, Key(0)), 0.45f, $"{speed} m/s");
                Assert.AreEqual(0, car.Wait(1.5f).Lanes.CurrentLane, $"{speed} m/s");
            }
        }

        [Test]
        public void OnTheWayBack_ItIsStillInTheLaneItLeft()
        {
            var car = new SteeredCar(60f);
            car.Tap(1).Wait(0.1f).Step(-1f);
            Assert.IsTrue(car.Steering.ChangingLanes && car.Steering.LaneChangeAborting);
            Assert.AreEqual(1, car.Lanes.CurrentLane);
            Assert.AreEqual(2, car.Lanes.TargetLane);
        }

        [TestCaseSource(nameof(PlayedSpeeds))]
        public void TwoTaps_AreTwoLanes(float speed)
        {
            foreach (float apart in new[] { 0.15f, 0.25f, 0.4f, 0.6f, 0.9f })
            {
                SteeredCar car = new SteeredCar(speed, 0).Tap(1).Wait(apart - 0.1f).Tap(1).Wait(2f);
                Assert.AreEqual(2, car.Lanes.CurrentLane, $"{apart} s apart");
                Assert.AreEqual(0f, car.From(2), 0.02f, $"{apart} s apart");
            }
        }

        [Test]
        public void Taps_NeverRunAheadOfTheCarByMoreThanTwoLanes()
        {
            var car = new SteeredCar(60f, 0);
            for (int i = 0; i < 3; i++)
                car.Hold(1f, 0.03f).Wait(0.03f);
            Assert.AreEqual(2, car.Steering.GoalLane);
        }

        #endregion

        #region Room

        [TestCaseSource(nameof(PlayedSpeeds))]
        public void SomebodyBeside_ThePressStillMovesTheCar_WithoutTouchingThem(float speed)
        {
            foreach (bool traffic in new[] { true, false })
            {
                foreach (float seconds in new[] { 0.1f, 3f })
                {
                    var car = new SteeredCar(speed);
                    car.Others.Add(Somebody(2, traffic: traffic));

                    // Regression: a press toward somebody did nothing at all
                    Assert.Less(car.Until(c => c.From(1) > 0.8f, Key(1, seconds)), 0.4f, "it leans on them");
                    Assert.IsFalse(car.Steering.ChangingLanes, "that is no lane change");
                    Assert.AreEqual(1, car.Lanes.TargetLane);

                    car.Hold(1f, math.max(0f, seconds - car.Time)).Wait(2f);
                    Assert.Greater(car.LeastGap, 0.15f, "air between the doors");
                    Assert.AreEqual(0f, car.From(1), 0.02f, "home again");
                    Assert.AreEqual(1, car.Lanes.CurrentLane);
                }
            }
        }

        [TestCaseSource(nameof(PlayedSpeeds))]
        public void KeyHeldBesideSomebody_SlidesInAsSoonAsTheyAreGone(float speed)
        {
            // Closing in on them or dropping back behind them
            foreach (float closing in new[] { 8f, 20f, -8f })
            {
                var car = new SteeredCar(speed);
                car.Others.Add(Somebody(2, 0f, closing));
                float gone = (2.2f + 2f) / math.abs(closing);
                float seconds = car.Until(c => c.From(1) > 1.8f, Key(1));
                Assert.Less(seconds, gone + 0.45f, $"{closing} m/s");
                Assert.AreEqual(2, car.Hold(1f, 0.1f).Wait(1.5f).Lanes.CurrentLane);
                Assert.Greater(car.LeastGap, 0.15f, $"{closing} m/s");
            }
        }

        [TestCaseSource(nameof(PlayedSpeeds))]
        public void TapBesideSomebody_WaitsForTheGapThatIsAboutToOpen(float speed)
        {
            // Nose to tail when the tap comes; the gap opens in less than a second
            var car = new SteeredCar(speed);
            car.Others.Add(Somebody(2, 3f, 9f));
            car.Tap(1).Wait(2.5f);
            Assert.AreEqual(2, car.Lanes.CurrentLane);
            Assert.Greater(car.LeastGap, 0.15f);

            // One that does not open: nobody expects the car to jump over later
            car = new SteeredCar(speed);
            car.Others.Add(Somebody(2, 3f, 2f));
            car.Tap(1).Wait(7f);
            Assert.AreEqual(1, car.Lanes.CurrentLane);
            Assert.Less(car.Others[0].Along, -5f, "it is long open");
            Assert.AreEqual(0f, car.From(1), 0.01f);
        }

        [Test]
        public void LeaningOnSomebody_IsForgottenWithTheKey()
        {
            var car = new SteeredCar(60f);
            car.Others.Add(Somebody(2, 0f, 5f));
            car.Hold(1f, 0.7f);
            Assert.Greater(car.From(1), 0.8f);
            car.Wait(2.5f);
            Assert.Less(car.Others[0].Along, -10f, "the lane is free");
            Assert.AreEqual(1, car.Lanes.CurrentLane);
        }

        [Test]
        public void SomebodyPullingIntoTheLaneAhead_TheCarWaitsBesideThem()
        {
            // Two lanes over, and on the way into the lane the player goes for
            var car = new SteeredCar(60f, 0);
            SideObstacle other = Somebody(2);
            other.GoalOffset = PlayerSteering.LaneCentre(1);
            car.Others.Add(other);
            car.Hold(1f, 1f);
            Assert.AreEqual(0, car.Lanes.TargetLane);
            Assert.Less(car.Lateral.Offset + VehicleContact.PlayerHalfWidth, PlayerSteering.LaneCentre(1) - 0.9f);
        }

        [Test]
        public void SomebodyPullsIn_DuringTheLaneChange_ThatIsTheEndOfIt()
        {
            // From the lane beyond into the one the car is on its way to
            foreach (float seconds in new[] { 0.1f, 5f })
            {
                var car = new SteeredCar(60f, 0);
                car.Others.Add(Somebody(2));
                car.Hold(1f, 0.1f);
                Assert.IsTrue(car.Steering.ChangingLanes);

                SideObstacle other = car.Others[0];
                other.GoalOffset = PlayerSteering.LaneCentre(1);
                car.Others[0] = other;
                for (; other.Offset > other.GoalOffset; other.Offset -= 4f * Dt)
                {
                    car.Others[0] = other;
                    car.Step(car.Time < seconds ? 1f : 0f);
                    Assert.IsFalse(car.Steering.ChangingLanes, "no lane to change to");
                    Assert.AreEqual(0, car.Lanes.TargetLane);
                }
                Assert.Greater(car.LeastGap, 0.15f);

                car.Hold(seconds > 1f ? 1f : 0f, 1.5f);
                if (seconds > 1f)
                    Assert.Greater(car.From(0), 0.8f, "it waits beside them");
                else
                    Assert.AreEqual(0f, car.From(0), 0.02f, "home again");
            }
        }

        [Test]
        public void Gap_ThatIsOpenNow_CanBeUsed()
        {
            // Somebody a little ahead in the next lane, the player closing in:
            // room enough to get in behind them or back out. Regression: refused
            foreach (float speed in PlayedSpeeds)
            {
                var car = new SteeredCar(speed);
                car.Others.Add(Somebody(2, 30f, 20f));
                Assert.Less(car.Until(c => c.From(1) > ClearOfACone, Key(1)), 0.45f, $"{speed} m/s");
            }
        }

        [TestCaseSource(nameof(PlayedSpeeds))]
        public void OnItsWayOver_TheCarTouchesNobody(float speed)
        {
            // Wherever they are and whoever is the faster one. What comes once
            // the car is in their lane is up to the driver
            foreach (float closing in new[] { -15f, -5f, 2f, 10f, 20f, 25f })
            {
                for (float along = -15f; along < 40f; along += 1f)
                {
                    var car = new SteeredCar(speed);
                    car.Others.Add(Somebody(2, along, closing));
                    car.Tap(1).Wait(0.65f);
                    Assert.Greater(car.LeastGap, 0.1f, $"{along} m ahead, {closing} m/s slower");
                }
            }
        }

        [Test]
        public void SomebodyFastFromBehind_IsLetThrough()
        {
            // A siren in the next lane, still behind: the driver does not see it
            var car = new SteeredCar(45f);
            car.Others.Add(Somebody(2, -14f, -16f, traffic: false));
            float seconds = car.Until(c => c.From(1) > 1.8f, Key(1));
            Assert.Greater(seconds, 1.1f, "it goes first");
            Assert.Less(seconds, 1.7f);
            Assert.Greater(car.LeastGap, 0.15f);

            // Wherever it comes from: in front of it only if it is not there at once
            for (float behind = 5f; behind < 40f; behind += 1f)
            {
                car = new SteeredCar(45f);
                car.Others.Add(Somebody(2, -behind, -16f, traffic: false));
                car.Tap(1).Wait(1.05f);
                Assert.Greater(car.LeastGap, 0.15f, $"{behind} m behind");
            }
        }

        [Test]
        public void WhatIsInTheCarsOwnPath_NeverHoldsItThere()
        {
            // A cone, a wreck and a slower car right ahead, off to the side the
            // player dodges to
            foreach (float speed in PlayedSpeeds)
            {
                foreach (float2 size in new[] { new float2(0.25f, 0.25f), new float2(1.4f, 2.4f), new float2(0.9f, 2f) })
                {
                    var car = new SteeredCar(speed);
                    float free = new SteeredCar(speed).Until(c => c.From(1) > 1.8f, Key(1));
                    car.Others.Add(Hazard(0.7f * speed, speed, PlayerSteering.LaneCentre(1) + 0.3f, size));
                    Assert.AreEqual(free, car.Until(c => c.From(1) > 1.8f, Key(1)), 0.001f, $"{speed} m/s, {size}");
                }
            }
        }

        [Test]
        public void Room_IsNeverLessThanTheCarHas()
        {
            // Somebody already closer than the air it likes to leave
            float offset = PlayerSteering.LaneCentre(1);
            foreach (int side in new[] { -1, 1 })
            {
                SideRoom room = PlayerSteering.OpenRoad(offset);
                SideObstacle other = Somebody(1);
                other.Offset = other.GoalOffset = offset + side * 1.85f;
                PlayerSteering.KeepClear(ref room, other, offset, new float2(0.9f, 2.2f), 1, 8f, side);
                Assert.AreEqual(offset, side > 0 ? room.Right : room.Left, 1e-4f);
                Assert.Greater(math.abs((side > 0 ? room.Left : room.Right) - offset), 2f, "the other side is free");
            }

            // On the barrier after a slide
            SideRoom edge = PlayerSteering.OpenRoad(6.6f);
            Assert.AreEqual(6.6f, edge.Right);
            Assert.AreEqual(-PlayerSteering.MaxRoadOffset, edge.Left);
        }

        #endregion

        #region Pushing past

        // A wreck this many seconds ahead in the player's lane, somebody beside
        private static SteeredCar Trapped(float speed, float seconds, bool traffic)
        {
            var car = new SteeredCar(speed);
            car.Others.Add(Somebody(2, traffic: traffic));
            car.Others.Add(Hazard(seconds * speed + 4.6f, speed, PlayerSteering.LaneCentre(1), new float2(1f, 2.4f)));
            return car;
        }

        [TestCaseSource(nameof(PlayedSpeeds))]
        public void WreckRightAhead_TheCarPushesPastTheOneBeside(float speed)
        {
            // Regression: the only way out was shut and the wreck was hit head-on
            SteeredCar car = Trapped(speed, 0.7f, traffic: true);
            Assert.Less(car.Until(c => c.From(1) > 1.9f + 0.05f, Key(1)), 0.7f);
            Assert.Greater(car.Hold(1f, 0.05f).Lanes.TargetLane, 1);
        }

        [TestCase(45f)]
        [TestCase(60f)]
        [TestCase(75f)]
        public void GapThatOpensJustBeforeTheWreck_IsNotWaitedFor(float speed)
        {
            // The one beside is gone a moment before the car runs into the
            // wreck, or well before: it gets past the wreck either way
            const float impact = 0.6f;
            for (float closing = 5f; closing < 26f; closing += 0.5f)
            {
                var car = new SteeredCar(speed);
                car.Others.Add(Somebody(2, 0f, closing));
                car.Others.Add(Hazard(impact * speed + 4.6f, speed, PlayerSteering.LaneCentre(1), new float2(1f, 2.4f)));
                Assert.Less(car.Until(c => c.From(1) > 1.95f, Key(1)), impact, $"{closing} m/s slower");
            }
        }

        [Test]
        public void ItPushesNobodyElseAside()
        {
            // A siren weighs too much, a wreck does not move
            Assert.Less(Trapped(60f, 0.7f, traffic: false).Hold(1f, 0.6f).From(1), 1.7f);

            // The wreck is a second and a half away, or the driver steers
            // somewhere else: no reason yet
            Assert.Less(Trapped(60f, 1.7f, traffic: true).Hold(1f, 0.6f).From(1), 1.8f);
            Assert.AreEqual(1f, Trapped(60f, 0.7f, traffic: true).Hold(-1f, 0.4f).Lateral.Offset < -3f ? 1f : 0f);

            // Only a corner of the other car is in the way: that would be a crash
            foreach (float along in new[] { -4f, 4f })
            {
                var corner = new SteeredCar(60f);
                corner.Others.Add(Somebody(2, along));
                corner.Others.Add(Hazard(0.7f * 60f + 4.6f, 60f, PlayerSteering.LaneCentre(1), new float2(1f, 2.4f)));
                Assert.Greater(corner.Hold(1f, 0.6f).LeastGap, 0.15f, $"{along} m");
            }

            // A car ahead that is hardly slower does less harm than the doors
            var behind = new SteeredCar(60f);
            behind.Others.Add(Somebody(2));
            behind.Others.Add(Somebody(1, 6f, 4f));
            Assert.Greater(behind.Hold(1f, 0.4f).LeastGap, 0.15f);

            // And with a gap opening in time it uses that
            var inTime = new SteeredCar(60f);
            inTime.Others.Add(Somebody(2, 0f, 20f));
            inTime.Others.Add(Hazard(0.95f * 60f + 4.6f, 60f, PlayerSteering.LaneCentre(1), new float2(0.25f, 0.25f)));
            Assert.Less(inTime.Until(c => c.From(1) > ClearOfACone, Key(1)), 0.95f);
            Assert.Greater(inTime.LeastGap, 0.15f);
        }

        #endregion

        #region Whatever the driver does

        [Test]
        public void RandomDriversInTraffic_StayOnTheRoad_AndEndUpInALane()
        {
            var random = new Unity.Mathematics.Random(11);
            for (int trip = 0; trip < 300; trip++)
            {
                float speed = random.NextFloat(20f, 95f);
                var car = new SteeredCar(speed, random.NextInt(4)) { Quickness = random.NextFloat() };
                string what = $"trip {trip}, {speed} m/s";
                for (int i = random.NextInt(5); i > 0; i--)
                {
                    SideObstacle other = Somebody(random.NextInt(4), random.NextFloat(-40f, 60f),
                        random.NextFloat(-20f, 20f), random.NextBool());
                    if (random.NextInt(4) == 0)
                        other.GoalOffset = PlayerSteering.LaneCentre(random.NextInt(4));
                    car.Others.Add(other);
                }

                float steer = 0f, until = 0f;
                while (car.Time < 6f)
                {
                    if (car.Time >= until)
                    {
                        until = car.Time + random.NextFloat(0.03f, 0.8f);
                        steer = random.NextInt(4) == 0 ? random.NextFloat(-1f, 1f) : random.NextInt(-1, 2);
                    }
                    int lane = car.Lanes.CurrentLane;
                    bool changing = car.Steering.ChangingLanes;
                    car.Step(steer, random.NextFloat(1f / 90f, 1f / 25f));

                    LaneFollower lanes = car.Lanes;
                    if (changing && !car.Steering.ChangingLanes && car.Steering.WishDirection == 0)
                        Assert.Less(math.abs(car.From(lanes.CurrentLane)), 0.45f, what + ": over in the middle of its lane");
                    Assert.LessOrEqual(math.abs(lanes.CurrentLane - lane), 1, what);
                    Assert.IsTrue(lanes.CurrentLane >= 0 && lanes.CurrentLane <= 3, what);
                    Assert.IsTrue(lanes.TargetLane >= 0 && lanes.TargetLane <= 3, what);
                    Assert.AreEqual(car.Steering.ChangingLanes ? 1 : 0, math.abs(lanes.TargetLane - lanes.CurrentLane), what);
                    Assert.LessOrEqual(math.abs(car.Lateral.Offset), PlayerSteering.MaxRoadOffset + 0.1f, what);
                    Assert.LessOrEqual(math.abs(car.Lateral.Velocity), 1.25f * PlayerSteering.SideSpeed + 0.1f, what);
                }

                // Hands off, and everybody gone
                car.Others.Clear();
                car.Wait(3f);
                Assert.IsFalse(car.Steering.ChangingLanes, what);
                Assert.AreEqual(0, car.Steering.WishDirection, what);
                Assert.AreEqual(0f, car.From(car.Lanes.CurrentLane), 0.02f, what);
            }
        }

        #endregion

        #region The tyres

        [Test]
        public void LoadGrowsWithSpeed_SlidesOnlyAtExtremeSpeed()
        {
            foreach (float held in new[] { 0.1f, 0.6f, 1.2f })
            {
                SteeredCar Change(float speed) => new SteeredCar(speed, 0).Hold(1f, held).Wait(1.5f);

                Assert.Less(Change(90f).MaxUsage, 0.75f, "no squeal at the speeds of a long run");
                Assert.Less(Change(105f).MaxUsage, 1f);
                Assert.Greater(Change(115f).MaxUsage, 1f, "it slides");
                Assert.IsFalse(Change(130f).LostControl);
                Assert.IsTrue(Change(150f).LostControl);
            }
        }

        [Test]
        public void KeyHeldIntoSomebody_NoHarderThanATap()
        {
            foreach (float speed in new[] { 80f, 100f, 110f })
            {
                float tapped = new SteeredCar(speed).Tap(1).Wait(2f).MaxUsage;
                var held = new SteeredCar(speed);
                held.Others.Add(Somebody(2, 3f, 9f));
                held.Hold(1f, 1.3f).Wait(2f);
                Assert.Greater(held.Lanes.CurrentLane, 1);
                Assert.Less(held.MaxUsage, tapped + 0.05f, $"{speed} m/s");
                Assert.IsFalse(held.LostControl);
            }
        }

        [Test]
        public void MakingRoomForASiren_DoesNotLoadTheTyres()
        {
            foreach (float speed in new[] { 60f, 80f, 100f })
            {
                foreach (int direction in new[] { -1, 1 })
                {
                    float plain = new SteeredCar(speed).Tap(direction).Wait(2f).MaxUsage;
                    foreach (float yield in new[] { -2.2f, 2.2f })
                    {
                        // Already over, just told to, and on the way back
                        foreach (float before in new[] { 0f, 0.15f, 2f })
                        {
                            var car = new SteeredCar(speed) { YieldRequest = yield };
                            car.Wait(before).Tap(direction).Wait(0.5f);
                            car.YieldRequest = 0f;
                            car.Wait(2f);
                            string what = $"{speed} m/s, {direction}, yields {yield} for {before} s";
                            Assert.Less(car.MaxUsage, plain + 0.05f, what);
                            Assert.IsFalse(car.LostControl, what);
                            Assert.AreEqual(0f, car.From(1 + direction), 0.05f, what);
                        }
                    }
                }
            }
        }

        [Test]
        public void SideDamage_SlowsTheSteering_NeverStopsIt()
        {
            float healthy = new SteeredCar(60f).Until(c => c.From(1) > ClearOfACone, Key(1));
            var bent = new SteeredCar(60f);
            bent.Lanes.MagnetStrength = 0.3f;
            float damaged = bent.Until(c => c.From(1) > ClearOfACone, Key(1));
            Assert.Greater(damaged, healthy);
            Assert.Less(damaged, healthy + 0.1f);
        }

        [Test]
        public void HighestSensitivity_QuickerAtEveryRoadSpeed_NoSqueal()
        {
            foreach (float speed in PlayedSpeeds)
            {
                float Seconds(float quickness) =>
                    new SteeredCar(speed) { Quickness = quickness }.Until(c => c.From(1) > 3.3f, SteeredCar.TapOf(1));

                Assert.Less(Seconds(1f), Seconds(0f) - 0.02f, $"{speed} m/s");
                SteeredCar quick = new SteeredCar(speed) { Quickness = 1f }.Tap(1).Wait(2f);
                Assert.Less(quick.MaxUsage, 0.75f, $"{speed} m/s");
                Assert.Less(quick.MaxOffset, PlayerSteering.LaneCentre(2) + 0.05f, $"{speed} m/s");
            }
        }

        [TestCase(45f)]
        [TestCase(90f)]
        [TestCase(120f)]
        public void TheSameAtEveryFrameRate(float speed)
        {
            foreach (float held in new[] { 0.1f, 0.6f, 1.2f })
            {
                SteeredCar At(int fps) => new SteeredCar(speed, 0).Hold(1f, held, 1f / fps).Wait(1.8f, 1f / fps);

                SteeredCar smooth = At(120);
                foreach (int fps in new[] { 20, 30, 60 })
                {
                    SteeredCar other = At(fps);
                    string what = $"{fps} fps, held {held} s";
                    Assert.AreEqual(smooth.Lanes.CurrentLane, other.Lanes.CurrentLane, what);
                    Assert.AreEqual(smooth.Lateral.Offset, other.Lateral.Offset, 0.01f, what);
                    Assert.AreEqual(smooth.MaxOffset, other.MaxOffset, 0.12f, what);
                    Assert.AreEqual(smooth.MaxUsage, other.MaxUsage, 0.05f, what);
                    Assert.AreEqual(smooth.LostControl, other.LostControl, what);
                }
            }
        }

        #endregion
    }
}
