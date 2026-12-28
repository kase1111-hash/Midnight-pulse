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
        public void SlowCar_DoesNotMoveSideways()
        {
            // At a steeper angle than this it would look as if it slid
            foreach (float speed in new[] { 8f, 12f, 20f })
            {
                float fastest = 0f;
                new SteeredCar(speed).Until(c =>
                {
                    fastest = math.max(fastest, c.Lateral.Velocity);
                    return c.Time > 2f;
                }, Key(1));
                Assert.Less(fastest, 0.25f * speed + 0.05f, $"{speed} m/s");
                Assert.Greater(fastest, 0.2f * speed, $"{speed} m/s");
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

        [TestCaseSource(nameof(PlayedSpeeds))]
        public void OtherKey_BringsTheCarBack_BehindSomebodySlower(float speed)
        {
            // More than a second behind them: as on the way out, what comes in
            // that lane is up to the driver
            float Back(SteeredCar car)
            {
                car.Tap(1).Wait(0.35f);
                Assert.Greater(car.From(1), 1.8f);
                float seconds = car.Until(c => c.From(1) < 0.4f, Key(-1));
                Assert.AreEqual(1, car.Steering.GoalLane);
                return seconds;
            }

            var behind = new SteeredCar(speed);
            behind.Others.Add(Somebody(1, 55f, 20f));
            Assert.AreEqual(Back(new SteeredCar(speed)), Back(behind), 0.001f);
        }

        [TestCaseSource(nameof(PlayedSpeeds))]
        public void OtherKey_WithSomethingRightAhead_NeverMeansInFrontOfIt(float speed)
        {
            // Home is where it stands. Regression: the car went back there. Now it
            // goes on to the lane beyond, or waits beside it until it is past
            float latest = speed > 80f ? 1.2f : speed > 60f ? 0.8f : 0.7f;
            foreach (bool beside in new[] { false, true })
            {
                foreach (float halfWidth in new[] { 0.25f, 0.6f })
                {
                    foreach (float between in new[] { 0.05f, 0.15f, 0.25f, 0.35f })
                    {
                        for (float before = latest; before < 1.25f; before += 0.1f)
                        {
                            foreach (int direction in new[] { -1, 1 })
                            {
                                int lane = direction > 0 ? 1 : 2;
                                float along = (0.1f + between + before) * speed + VehicleContact.PlayerHalfLength + halfWidth;
                                var car = new SteeredCar(speed, lane);
                                car.Others.Add(Hazard(along, speed, PlayerSteering.LaneCentre(lane), halfWidth));
                                if (beside)
                                    car.Others.Add(Somebody(lane + direction));
                                car.Tap(direction).Wait(between).Tap(-direction).Wait(2.5f);

                                string what = $"{halfWidth} m, {direction}, back after {between} s, {before} s before it" +
                                              (beside ? ", somebody beside" : "");
                                Assert.IsFalse(car.HitHazard, what);
                                Assert.AreNotEqual(lane + direction, car.Lanes.CurrentLane, what);
                                if (before > 1.05f && between < 0.3f)
                                    Assert.AreEqual(lane - direction, car.Lanes.CurrentLane, what);
                            }
                        }
                    }
                }
            }
        }

        [TestCaseSource(nameof(PlayedSpeeds))]
        public void OtherKey_BesideTheCone_IsHomeOnceItIsPast(float speed)
        {
            // Too early, and no time to get across in front of it
            foreach (float before in new[] { 0.1f, 0.2f, 0.3f })
            {
                var car = new SteeredCar(speed);
                float seconds = 0.45f + before;
                car.Others.Add(Hazard(seconds * speed + 2.45f, speed, PlayerSteering.LaneCentre(1), 0.25f));
                car.Tap(1).Wait(0.35f).Tap(-1).Wait(2f);
                Assert.IsFalse(car.HitHazard, $"{before} s before it");
                Assert.AreEqual(1, car.Lanes.CurrentLane, $"{before} s before it");
            }
        }

        [TestCaseSource(nameof(PlayedSpeeds))]
        public void OtherKey_WhileItWaitsFarOver_IsTheLaneBeyondTheCone(float speed)
        {
            // The one beside keeps to the far side of their lane: the car waits
            // for them more than half a lane over. Regression: the other key only
            // brought it home, in front of the cone
            foreach (int first in new[] { -1, 1 })
            {
                for (float before = speed > 60f ? 1.2f : 0.8f; before < 1.75f; before += 0.1f)
                {
                    int home = first > 0 ? 1 : 2;
                    var car = new SteeredCar(speed, home);
                    SideObstacle beside = Somebody(home + first);
                    beside.Offset = beside.GoalOffset = beside.Offset + 0.6f * first;
                    car.Others.Add(beside);
                    car.Others.Add(Hazard((0.8f + before) * speed + 2.45f, speed, PlayerSteering.LaneCentre(home), 0.25f));
                    car.Hold(first, 0.8f);
                    Assert.Greater(car.From(home) * first, 0.5f * GameConstants.LaneWidth);
                    Assert.IsFalse(car.Steering.ChangingLanes);

                    string what = $"{first}, {before} s before it";
                    car.Tap(-first).Wait(before + 1f);
                    Assert.IsFalse(car.HitHazard, what);
                    Assert.AreEqual(home - first, car.Lanes.CurrentLane, what);
                }
            }
        }

        [TestCaseSource(nameof(PlayedSpeeds))]
        public void OtherKey_AwayFromTheCone_IsTheLaneItCameFrom(float speed)
        {
            // The cone is on the side the car was going to
            foreach (int first in new[] { -1, 1 })
            {
                for (float before = speed > 60f ? 1f : 0.7f; before < 1.35f; before += 0.1f)
                {
                    int home = first > 0 ? 1 : 2;
                    var car = new SteeredCar(speed, home);
                    float cone = PlayerSteering.LaneCentre(home) + 2.1f * first;
                    car.Others.Add(Hazard((0.4f + before) * speed + 2.45f, speed, cone, 0.25f));
                    car.Tap(first).Wait(0.3f).Tap(-first).Wait(2f);
                    Assert.IsFalse(car.HitHazard, $"{before} s before it");
                    Assert.AreEqual(home, car.Lanes.CurrentLane, $"{before} s before it");
                }
            }
        }

        [TestCaseSource(nameof(PlayedSpeeds))]
        public void OtherKey_InAnOuterLane_WaitsForTheConeToPass(float speed)
        {
            // There is no lane beyond it. Regression: the car went home in front of it
            foreach (int lane in new[] { 0, 3 })
            {
                int inward = lane == 0 ? 1 : -1;
                foreach (float between in new[] { 0.3f, 0.4f })
                {
                    for (float before = 0.2f; before < 1.05f; before += 0.1f)
                    {
                        var car = new SteeredCar(speed, lane);
                        float seconds = 0.1f + between + before;
                        car.Others.Add(Hazard(seconds * speed + 2.45f, speed, PlayerSteering.LaneCentre(lane), 0.25f));
                        car.Tap(inward).Wait(between).Tap(-inward).Wait(before + 1.2f);

                        string what = $"lane {lane}, back after {between} s, {before} s before it";
                        Assert.IsFalse(car.HitHazard, what);
                        Assert.AreEqual(0f, car.From(lane), 0.1f, what);
                    }
                }

                // Far ahead it is no reason to wait
                var early = new SteeredCar(speed, lane);
                early.Others.Add(Hazard(2.2f * speed, speed, PlayerSteering.LaneCentre(lane), 0.25f));
                early.Tap(inward).Wait(0.3f);
                Assert.Less(early.Until(c => c.From(lane) * inward < 0.4f, Key(-inward, 0.1f)), 1.1f, "home at once");
            }
        }

        [TestCaseSource(nameof(PlayedSpeeds))]
        public void OtherKey_InAnOuterLane_NeverMeansOffTheRoad(float speed)
        {
            // Still in front of the cone when it turns back
            foreach (float between in new[] { 0.05f, 0.1f, 0.2f })
            {
                var car = new SteeredCar(speed, 0);
                car.Others.Add(Hazard(0.9f * speed, speed, PlayerSteering.LaneCentre(0), 0.25f));
                car.Tap(1).Wait(between).Tap(-1).Wait(2f);
                Assert.AreEqual(0, car.Lanes.CurrentLane, $"{between} s");
                Assert.AreEqual(0f, car.From(0), 0.02f, $"{between} s");
                Assert.Greater(car.MinOffset, PlayerSteering.LaneCentre(0) - 0.05f, $"{between} s");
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

        [TestCaseSource(nameof(PlayedSpeeds))]
        public void TwoTaps_BesideSomebody_AreTwoLanes(float speed)
        {
            // Regression: the car waited for room, and the second tap was lost
            foreach (float along in new[] { -1f, 3f, 8f })
            {
                foreach (float pause in new[] { 0.05f, 0.25f })
                {
                    var car = new SteeredCar(speed, 0);
                    car.Others.Add(Somebody(1, along, 12f));
                    car.Tap(1).Wait(pause).Tap(1).Wait(3f);
                    string what = $"{along} m ahead, {pause} s apart";
                    Assert.AreEqual(2, car.Lanes.CurrentLane, what);
                    Assert.AreEqual(0f, car.From(2), 0.02f, what);
                    Assert.Greater(car.LeastGap, 0.15f, what);

                    // Thought better of it while the car waits: back where it came from
                    car = new SteeredCar(speed, 0);
                    car.Others.Add(Somebody(1, math.min(along, 3f)));
                    car.Tap(1).Wait(pause).Tap(1).Wait(0.1f).Tap(-1).Wait(3f);
                    Assert.AreEqual(0, car.Lanes.CurrentLane, what);
                    Assert.AreEqual(0f, car.From(0), 0.02f, what);
                }
            }
        }

        [TestCaseSource(nameof(PlayedSpeeds))]
        public void TappedAgain_BecauseTheCarStillWaits_IsOneLane(float speed)
        {
            // Regression: it went right past the lane the driver was waiting for
            foreach (float apart in new[] { 0.45f, 0.6f, 0.9f })
            {
                var car = new SteeredCar(speed, 0);
                car.Others.Add(Somebody(1, 0f, 4f));
                car.Tap(1).Wait(apart - 0.1f);
                Assert.IsFalse(car.Steering.ChangingLanes, "it still waits");
                car.Tap(1).Wait(3f);
                Assert.AreEqual(1, car.Lanes.CurrentLane, $"{apart} s apart");
                Assert.AreEqual(0f, car.From(1), 0.02f, $"{apart} s apart");
                Assert.Less(car.MaxOffset, PlayerSteering.LaneCentre(1) + 0.1f, $"{apart} s apart");
            }

            // Nor does it take back the second lane asked for before, and a quick
            // double tap is still two lanes
            foreach (var (first, second) in new[] { (0.1f, 0.4f), (0.4f, 0.1f) })
            {
                var car = new SteeredCar(speed, 0);
                car.Others.Add(Somebody(1, 0f, 4f));
                car.Tap(1).Wait(first).Tap(1).Wait(second);
                Assert.IsFalse(car.Steering.ChangingLanes, "it still waits");
                car.Tap(1).Wait(3f);
                Assert.AreEqual(2, car.Lanes.CurrentLane, $"{first} s, {second} s");
                Assert.AreEqual(0f, car.From(2), 0.02f, $"{first} s, {second} s");
            }
        }

        [TestCaseSource(nameof(PlayedSpeeds))]
        public void TappedAgain_BeforeTheDriverCanSeeItGo_IsOneLane(float speed)
        {
            // Nobody sees at once that the car has stopped waiting
            foreach (float closing in new[] { 6f, 8f, 12f, 13f })
            {
                foreach (float after in new[] { Dt, 0.1f, 0.22f, 0.3f, 0.4f })
                {
                    // Not the first lane change of the trip
                    SteeredCar car = new SteeredCar(speed).Tap(-1).Wait(1.5f);
                    car.Others.Add(Somebody(1, 0f, closing));
                    float waited = car.Until(c => c.Steering.ChangingLanes, Key(1, 0.1f));
                    Assert.IsTrue(waited > 0.1f && waited < 1.5f, $"waited {waited} s");
                    if (math.abs(waited + after - 0.4f) < 0.03f)
                        continue;
                    car.Wait(after).Tap(1);

                    string what = $"{closing} m/s, waited {waited} s, {after} s after it went";
                    bool doubleTap = waited + after < 0.4f;
                    int lane = after < 0.25f && !doubleTap ? 1 : 2;
                    Assert.AreEqual(lane, car.Steering.GoalLane, what);
                    Assert.AreEqual(lane, car.Wait(3f).Lanes.CurrentLane, what);

                    // The other key always counts
                    car = new SteeredCar(speed).Tap(-1).Wait(1.5f);
                    car.Others.Add(Somebody(1, 0f, closing));
                    car.Tap(1).Wait(waited - 0.1f + after).Tap(-1);
                    Assert.AreEqual(0, car.Steering.GoalLane, what + ", and back");
                    Assert.AreEqual(0f, car.Wait(2f).From(0), 0.02f, what + ", and back");
                }
            }
        }

        [TestCaseSource(nameof(PlayedSpeeds))]
        public void TappedAgain_JustAfterItWent_IsAPressLikeAnyOther(float speed)
        {
            foreach (float after in new[] { Dt, 0.05f })
            {
                // Held a moment too long it is still one lane
                foreach (float held in new[] { 0.1f, 0.3f, 0.35f, 0.4f })
                {
                    var car = new SteeredCar(speed, 0);
                    car.Others.Add(Somebody(1, 0f, 8f));
                    car.Until(c => c.Steering.ChangingLanes, Key(1, 0.1f));
                    car.Wait(after).Hold(1f, held).Wait(3f);
                    Assert.AreEqual(1, car.Lanes.CurrentLane, $"{after} s after it went, held {held} s");
                }

                // And with a second one right after it, two
                var two = new SteeredCar(speed, 0);
                two.Others.Add(Somebody(1, 0f, 8f));
                two.Until(c => c.Steering.ChangingLanes, Key(1, 0.1f));
                two.Wait(after).Hold(1f, 0.05f).Wait(0.05f).Tap(1).Wait(3f);
                Assert.AreEqual(2, two.Lanes.CurrentLane, $"{after} s after it went, and again");
            }
        }

        [TestCaseSource(nameof(PlayedSpeeds))]
        public void TappedAgain_HeldUpOnTheWay_IsNoLaneMore(float speed)
        {
            // Two lanes over, but somebody drives in the second one: the car
            // waits beside them in the middle lane
            foreach (float after in new[] { 0.05f, 0.1f, 0.2f, 0.35f, 0.6f, 9f })
            {
                var car = new SteeredCar(speed, 0);
                car.Others.Add(Somebody(2, 0f, 3f));
                car.Tap(1).Wait(0.1f).Tap(1);
                car.Until(c => !c.Steering.ChangingLanes, Key(0));
                Assert.AreEqual(1, car.Lanes.CurrentLane, "held up on the way");
                if (after < 1f)
                    car.Wait(after).Tap(1);
                car.Wait(4f);
                Assert.AreEqual(2, car.Lanes.CurrentLane, $"tapped again {after} s after that");
                Assert.AreEqual(0f, car.From(2), 0.02f, $"tapped again {after} s after that");
            }
        }

        [TestCaseSource(nameof(PlayedSpeeds))]
        public void TapAfterAHeldKey_IsOneLaneMore(float speed)
        {
            // Also just after the car has left the next lane too: nobody was in the
            // way, so it is not one made again
            foreach (float after in new[] { 0.05f, 0.1f, 0.2f, 0.3f })
            {
                var car = new SteeredCar(speed, 0);
                car.Until(c => c.Lanes.CurrentLane == 1 && c.Lanes.TargetLane == 2, Key(1));
                car.Wait(after).Tap(1).Wait(3f);
                Assert.AreEqual(3, car.Lanes.CurrentLane, $"tapped {after} s after letting go");
                Assert.AreEqual(0f, car.From(3), 0.02f, $"tapped {after} s after letting go");
            }
        }

        [TestCaseSource(nameof(PlayedSpeeds))]
        public void SomebodyOnOneSide_ThenTheOtherKey_IsTheLaneOnTheOtherSide(float speed)
        {
            // Regression: the car only came back to the middle of its lane, in
            // front of the cone, and it took a third press to get away
            foreach (int first in new[] { -1, 1 })
            {
                foreach (float held in new[] { 0.1f, 0.3f, 1f })
                {
                    foreach (float pause in new[] { 0f, 0.05f, 0.3f, 0.4f })
                    {
                        // Already leaning on it, or still on the way over to it
                        var car = new SteeredCar(speed);
                        car.Others.Add(Somebody(1 + first));
                        car.Hold(first, held).Wait(pause);
                        float seconds = car.Until(c => c.From(1) * -first > ClearOfACone, Key(-first, 0.1f));
                        string what = $"{first}, held {held} s, {pause} s later";
                        Assert.Less(seconds, 0.75f, what);
                        Assert.AreEqual(1 - first, car.Wait(2f).Lanes.CurrentLane, what);
                        Assert.AreEqual(0f, car.From(1 - first), 0.02f, what);
                        Assert.Greater(car.LeastGap, 0f, what);
                    }
                }
            }
        }

        [Test]
        public void HeldUpOnTheWayAcrossTwoLanes_ItGoesOnToTheSecond()
        {
            var car = new SteeredCar(60f, 0);
            car.Hold(1f, 2f * Dt).Wait(2f * Dt).Hold(1f, 2f * Dt);
            Assert.AreEqual(2, car.Steering.GoalLane);
            Assert.IsTrue(car.Steering.ChangingLanes);

            car.Others.Add(Somebody(1, 3f, 12f));
            car.Wait(0.2f);
            Assert.IsFalse(car.Steering.ChangingLanes, "it waits");
            car.Wait(3f);
            Assert.AreEqual(2, car.Lanes.CurrentLane);
            Assert.Greater(car.LeastGap, 0.15f);
        }

        [Test]
        public void TapBesideSomebodyWhoStays_IsGivenUpSoon()
        {
            foreach (float speed in PlayedSpeeds)
            {
                var car = new SteeredCar(speed);
                car.Others.Add(Somebody(2));
                car.Tap(1).Wait(0.45f);
                Assert.AreEqual(1, car.Steering.WishDirection, $"{speed} m/s: it waits");
                car.Wait(0.15f);
                Assert.AreEqual(0, car.Steering.WishDirection, $"{speed} m/s: not for long");
                Assert.AreEqual(0f, car.Wait(1f).From(1), 0.05f, $"{speed} m/s");
            }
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
                    car.Tap(1).Wait(0.75f);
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

            // One and a half seconds are enough to go first
            car = new SteeredCar(45f);
            car.Others.Add(Somebody(2, -28.7f, -16f, traffic: false));
            Assert.Less(car.Until(c => c.From(1) > 1.8f, Key(1)), 0.45f);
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

        [TestCaseSource(nameof(PlayedSpeeds))]
        public void StartTime_IsWhatTheCarReallyLoses(float speed)
        {
            float grip = VehicleDynamics.GripLimit(speed, 1f, false, 1f, false, false, false);
            SideGrip sideGrip = PlayerSteering.Grip(speed, grip, 0f, 0f, 1f);
            foreach (int direction in new[] { -1, 1 })
            {
                float full = PlayerSteering.FullSideSpeed(speed, sideGrip, direction, 0f);
                foreach (float share in new[] { -1f, -0.5f, 0f, 0.5f, 1f })
                {
                    var car = new SteeredCar(speed, direction > 0 ? 1 : 2);
                    int lane = car.Lanes.CurrentLane;
                    car.Lateral.Velocity = share * full * direction;
                    float seconds = car.Until(c => c.From(lane) * direction > 1.7f, Key(direction));
                    float startTime = PlayerSteering.StartTime(full, share * full * direction, sideGrip, direction);
                    Assert.AreEqual(seconds - 1.7f / full, startTime, 0.06f, $"{direction}, {share} of the full speed");
                }
            }

            // In a bend the car gets going quicker to its outside
            var bend = new SideGrip { Left = 20f, Right = 40f };
            Assert.Greater(PlayerSteering.StartTime(8f, 0f, bend, -1), PlayerSteering.StartTime(8f, 0f, bend, 1) + 0.05f);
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
                PlayerSteering.KeepClear(ref room, other, offset, new float2(0.9f, 2.2f), 1, 8f, 0.15f, side);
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

        [TestCaseSource(nameof(PlayedSpeeds))]
        public void WreckFurtherAhead_AnEarlyTapGetsPastItToo(float speed)
        {
            // Regression: a tap more than a second before the wreck waited for
            // the one beside, gave up and drove into it
            for (float seconds = 0.6f; seconds < 2.45f; seconds += 0.1f)
            {
                foreach (float along in new[] { -2f, 0f, 3f })
                {
                    SteeredCar car = Trapped(speed, seconds, traffic: true);
                    SideObstacle beside = car.Others[0];
                    beside.Along = along;
                    car.Others[0] = beside;
                    car.Tap(1).Wait(seconds + 0.3f);
                    Assert.IsFalse(car.HitHazard, $"{seconds} s before, {along} m");
                }
            }
        }

        [TestCaseSource(nameof(PlayedSpeeds))]
        public void ConeAheadAndSomebodyBeside_TheCarFitsBetweenThem(float speed)
        {
            // Regression: it rubbed doors although there was room for it. Only
            // where it gets too tight for that, a rub is better than a hit
            foreach (float offset in new[] { -0.3f, 0f, 0.2f })
            {
                foreach (float held in new[] { 0.1f, 0.4f })
                {
                    for (float seconds = speed > 60f ? 0.8f : 0.7f; seconds < 2.45f; seconds += 0.1f)
                    {
                        var car = new SteeredCar(speed);
                        car.Others.Add(Somebody(2));
                        car.Others.Add(Hazard(seconds * speed + 2.45f, speed, PlayerSteering.LaneCentre(1) + offset,
                            new float2(0.25f, 0.25f)));
                        car.Hold(1f, held).Wait(seconds + 0.5f);
                        string what = $"{seconds} s before, {offset} m, key held {held} s";
                        Assert.IsFalse(car.HitHazard, what);
                        Assert.Greater(car.LeastGap, 0f, what);
                    }
                }
            }
        }

        [TestCaseSource(nameof(PlayedSpeeds))]
        public void SomebodyBeside_HalfASecondIsEnoughToDodge(float speed)
        {
            // Rubbing doors if it has to. The car's nose turns on the way over,
            // and is straight again only a while after
            foreach (float halfWidth in new[] { 0.25f, 0.35f, 0.6f })
            {
                foreach (float offset in new[] { -0.3f, -0.1f, 0.1f, 0.25f })
                {
                    foreach (float along in new[] { -3f, 0f, 3f })
                    {
                        for (float seconds = speed > 80f ? 0.8f : 0.5f; seconds < 1.55f; seconds += 0.1f)
                        {
                            var car = new SteeredCar(speed);
                            car.Others.Add(Somebody(2, along));
                            car.Others.Add(Hazard(seconds * speed + VehicleContact.PlayerHalfLength + halfWidth, speed,
                                PlayerSteering.LaneCentre(1) + offset, halfWidth));
                            car.Tap(1).Wait(seconds + 0.5f);
                            Assert.IsFalse(car.HitHazard, $"{halfWidth} m, {offset} m, {along} m, {seconds} s before it");
                        }
                    }
                }
            }
        }

        [TestCaseSource(nameof(PlayedSpeeds))]
        public void ClearOfTheConeButForTheNose_TheCarWaitsForItToPass(float speed)
        {
            // Its sides are clear of the cone, its nose is still turned
            float home = PlayerSteering.LaneCentre(1);
            float offset = home + ClearOfACone + 0.05f;
            var halfSize = new float2(VehicleContact.PlayerHalfWidth + 0.2f, VehicleContact.PlayerHalfLength);

            SideRoom Room(float seconds)
            {
                SideRoom room = PlayerSteering.OpenRoad(offset);
                SideObstacle cone = Hazard(seconds * speed + 2.45f, speed, home, 0.25f);
                PlayerSteering.KeepClear(ref room, cone, offset, halfSize, 1, 6f, 0.15f, -1);
                return room;
            }

            Assert.AreEqual(offset, Room(0.4f).Left, 1e-4f, "no time to get across in front of it");
            Assert.AreEqual(-PlayerSteering.MaxRoadOffset, Room(0.9f).Left, "time enough");
        }

        [TestCaseSource(nameof(PlayedSpeeds))]
        public void ClearOfACone_TheCarDoesNotGoBackInFrontOfIt(float speed)
        {
            // Tapped or let go early: the car stays beside the one in the next
            // lane until it is past the cone. Regression: it came home by itself
            // and hit it
            foreach (float held in new[] { 0.1f, 0.35f, 0.7f })
            {
                for (float seconds = 1.2f; seconds < 2.45f; seconds += 0.1f)
                {
                    var car = new SteeredCar(speed);
                    car.Others.Add(Somebody(2));
                    car.Others.Add(Hazard(seconds * speed + 2.45f, speed, PlayerSteering.LaneCentre(1), new float2(0.25f, 0.25f)));
                    car.Hold(1f, held).Wait(seconds - held);
                    string what = $"{seconds} s before, key held {held} s";
                    Assert.IsFalse(car.Wait(0.3f).HitHazard, what);
                    Assert.Greater(car.LeastGap, 0f, what);
                    Assert.AreEqual(0f, car.Wait(2f).From(1), 0.02f, $"{what}: home afterwards");
                }
            }
        }

        [TestCaseSource(nameof(PlayedSpeeds))]
        public void KeyLetGoBeforeTheWreck_TheDodgeGoesOn(float speed)
        {
            // Regression: held longer than a tap and let go, it was forgotten at
            // once, and the car came back in front of what it was dodging
            foreach (float held in new[] { 0.3f, 0.5f, 0.8f })
            {
                for (float seconds = 1.5f; seconds < 1.95f + held; seconds += 0.1f)
                {
                    SteeredCar car = Trapped(speed, seconds, traffic: true);
                    car.Hold(1f, held).Wait(seconds + 0.3f - held);
                    Assert.IsFalse(car.HitHazard, $"{seconds} s before, key held {held} s");
                }
            }
        }

        [Test]
        public void ConeInFrontOfAWreck_TheRoomForTheConeIsNotEnough()
        {
            foreach (float speed in PlayedSpeeds)
            {
                SteeredCar car = Trapped(speed, 1.1f, traffic: true);
                car.Others.Add(Hazard(0.7f * speed + 2.45f, speed, PlayerSteering.LaneCentre(1), new float2(0.25f, 0.25f)));
                car.Tap(1).Wait(1.5f);
                Assert.IsFalse(car.HitHazard, $"{speed} m/s");
            }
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

        [TestCaseSource(nameof(PlayedSpeeds))]
        public void PushingPast_TheOtherKeyIsTheFreeSide(float speed)
        {
            // Towards the car beside first, then to the side where nobody is.
            // Regression: that brought the car home, in front of the wreck
            for (float seconds = 0.8f; seconds < 1.05f; seconds += 0.05f)
            {
                SteeredCar car = Trapped(speed, 0.45f + seconds, traffic: true);
                car.Tap(1).Wait(0.35f).Tap(-1).Wait(2f);
                Assert.IsFalse(car.HitHazard, $"{seconds} s before it");
                Assert.Less(car.Lanes.CurrentLane, 2, $"{seconds} s before it");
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
                    if (car.Steering.ChangingLanes)
                        Assert.IsTrue(car.Steering.WishDirection == 0 && car.Steering.PressLeft == 0f, what + ": it goes or it waits");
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

        [TestCaseSource(nameof(PlayedSpeeds))]
        public void MakingRoomForASiren_TheLaneChangeStillEnds(float speed)
        {
            // The car comes to rest beside the middle of its lane. Regression: it
            // stayed in both lanes for the siren, which then never came past
            foreach (float push in new[] { -VehicleDynamics.MaxYieldOffset, VehicleDynamics.MaxYieldOffset })
            {
                foreach (float held in new[] { 0.1f, 0.45f })
                {
                    var car = new SteeredCar(speed) { YieldRequest = push };
                    car.Wait(0.3f).Hold(1f, held);
                    float seconds = held + car.Until(c => !c.Steering.ChangingLanes, Key(0));
                    string what = $"pushed {push} m, key held {held} s";
                    Assert.Less(seconds, 1f, what);
                    Assert.AreEqual(2, car.Lanes.CurrentLane, what);
                    Assert.AreEqual(push, car.Wait(1f).From(2), 0.05f, what);
                }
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
