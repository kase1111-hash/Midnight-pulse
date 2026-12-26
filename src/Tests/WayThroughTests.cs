// Nightflow - Way Through Tests
// Validates the look-ahead that keeps traffic from closing the whole road:
// when there is a way past, and which car has to make room when there is not.

using NUnit.Framework;
using Unity.Collections;
using Nightflow.Systems;

namespace Nightflow.Tests
{
    [TestFixture]
    public class WayThroughTests
    {
        private const float PlayerSpeed = 40f;

        private static RoadUser Car(float z, int lane, float speed = 20f, int targetLane = -1)
        {
            return new RoadUser
            {
                Z = z,
                Speed = speed,
                HalfLength = 2f,
                Lane = lane,
                TargetLane = targetLane < 0 ? lane : targetLane,
                CanGiveWay = true
            };
        }

        private static RoadUser Hazard(float z, int lane)
        {
            return new RoadUser { Z = z, HalfLength = 2f, Lane = lane, TargetLane = lane };
        }

        private static int Blocker(int lane, params RoadUser[] road)
        {
            var users = new NativeArray<RoadUser>(road, Allocator.Temp);
            int blocker = WayThrough.FindBlocker(users, WayThrough.Player(0f, PlayerSpeed, lane));
            users.Dispose();
            return blocker;
        }

        private static int Survival(int lane, params RoadUser[] road)
        {
            var users = new NativeArray<RoadUser>(road, Allocator.Temp);
            int steps = WayThrough.Survival(users, WayThrough.Player(0f, PlayerSpeed, lane), -1);
            users.Dispose();
            return steps;
        }

        [Test]
        public void EmptyRoad_IsOpen()
        {
            Assert.AreEqual(WayThrough.Steps, Survival(1));
            Assert.AreEqual(-1, Blocker(1));
        }

        [Test]
        public void OneCarAhead_CanBePassed()
        {
            for (int lane = 0; lane < 4; lane++)
                Assert.AreEqual(-1, Blocker(lane, Car(70f, lane)), "lane {0}", lane);
        }

        [Test]
        public void ThreeLanesFull_LeaveOneOpen()
        {
            Assert.AreEqual(-1, Blocker(2, Car(80f, 0), Car(80f, 1), Car(80f, 2)));
        }

        [Test]
        public void AllLanesFull_OneCarMakesRoom()
        {
            int blocker = Blocker(2, Car(80f, 0), Car(80f, 1), Car(80f, 2), Car(80f, 3));

            Assert.GreaterOrEqual(blocker, 0);
        }

        [Test]
        public void AllLanesFull_TheCarFurthestAheadGoes()
        {
            Assert.AreEqual(3, Blocker(2, Car(70f, 0), Car(70f, 1), Car(70f, 2), Car(78f, 3)));
        }

        [Test]
        public void HazardsNeverMakeRoom()
        {
            // Hazards close lanes 0, 1 and 3 where the car in lane 2 is met
            int blocker = Blocker(2, Hazard(160f, 0), Hazard(160f, 1), Car(80f, 2), Hazard(160f, 3));

            Assert.AreEqual(2, blocker);
        }

        [Test]
        public void OnlyHazards_HaveNobodyToAsk()
        {
            Assert.AreEqual(-1, Blocker(0, Hazard(100f, 0), Hazard(100f, 1), Hazard(100f, 2), Hazard(100f, 3)));
        }

        [Test]
        public void CarChangingLanes_ClosesBoth()
        {
            Assert.Less(Survival(0, Car(80f, 0), Car(80f, 1, 20f, 2), Car(80f, 3)), WayThrough.Steps);
            Assert.AreEqual(WayThrough.Steps, Survival(0, Car(80f, 0), Car(80f, 1), Car(80f, 3)));
        }

        [Test]
        public void Takes_ItsLaneAndTheWayToTheNext()
        {
            Assert.IsTrue(Car(0f, 1).Takes(1));
            Assert.IsFalse(Car(0f, 1).Takes(2));

            RoadUser changing = Car(0f, 1, 20f, 2);
            Assert.IsFalse(changing.Takes(0));
            Assert.IsTrue(changing.Takes(1));
            Assert.IsTrue(changing.Takes(2));
            Assert.IsFalse(changing.Takes(3));

            Assert.IsTrue(Car(0f, 3, 20f, 1).Takes(2), "on its way across a whole lane");
        }

        [Test]
        public void WallMovingAsFastAsThePlayer_IsNoWall()
        {
            Assert.AreEqual(-1, Blocker(1,
                Car(40f, 0, PlayerSpeed), Car(40f, 1, PlayerSpeed),
                Car(40f, 2, PlayerSpeed), Car(40f, 3, PlayerSpeed)));
        }

        [Test]
        public void BoxedIn_CountsTheTimeUntilTheHit()
        {
            // Closing at 20 m/s on a car 60 m ahead with cars on both sides
            int steps = Survival(1, Car(60f, 1), Car(0f, 0, PlayerSpeed), Car(0f, 2, PlayerSpeed));
            float seconds = steps * WayThrough.StepSeconds;

            Assert.Greater(seconds, 2.4f);
            Assert.Less(seconds, 3f);
        }

        [TestCase(8f, PlayerSpeed)]     // just ahead
        [TestCase(-8f, PlayerSpeed)]    // just behind
        [TestCase(-20f, 48f)]           // coming up from behind
        public void NeighboursWithoutTouching_RefuseTheLaneChange(float z, float speed)
        {
            Assert.Less(Survival(1, Car(60f, 1), Car(z, 0, speed), Car(z, 2, speed)), WayThrough.Steps);
        }

        [Test]
        public void SlowerCarInTheNextLane_NeedsRoomForTheWholeChange()
        {
            Assert.Less(Survival(0, Car(60f, 0), Car(14f, 1, 35f)), WayThrough.Steps);
        }

        [Test]
        public void LaneChange_TakesTimeToLeaveTheOldLane()
        {
            Assert.Less(Survival(0, Car(12f, 0)), WayThrough.Steps);
            Assert.AreEqual(WayThrough.Steps, Survival(0, Car(16f, 0)));
        }

        [Test]
        public void BlocksChange_GrowsWithTheClosingSpeed()
        {
            Assert.IsTrue(WayThrough.BlocksChange(11.9f, 0f, 1f));
            Assert.IsFalse(WayThrough.BlocksChange(12.1f, 0f, 1f));
            Assert.IsTrue(WayThrough.BlocksChange(41.9f, 30f, 1f));
            Assert.IsFalse(WayThrough.BlocksChange(42.1f, 30f, 1f));

            Assert.IsTrue(WayThrough.BlocksChange(-9.9f, 30f, 1f));
            Assert.IsFalse(WayThrough.BlocksChange(-10.1f, 30f, 1f));
            Assert.IsTrue(WayThrough.BlocksChange(-24.9f, -10f, 1f));
            Assert.IsFalse(WayThrough.BlocksChange(-25.1f, -10f, 1f));
        }

        [Test]
        public void CarCrossingTwoLanes_BlocksTheOneBetween()
        {
            // Off to lane 2 before it is out of lane 0
            Assert.Less(Straight(1, Car(60f, 0, targetLane: 2)), 3f);
            Assert.AreEqual(LookAheadSeconds, Straight(3, Car(60f, 0, targetLane: 2)), 1e-3f);
        }

        [Test]
        public void VeryFastTraveller_MissesNothingBetweenTwoSteps()
        {
            // One step is 17 m of road here, longer than both vehicles together
            const float speed = 115f;

            for (float z = 80f; z <= 300f; z += 1f)
            {
                var wall = new NativeArray<RoadUser>(
                    new[] { Hazard(z, 0), Hazard(z, 1), Hazard(z, 2), Hazard(z, 3) }, Allocator.Temp);
                int steps = WayThrough.Survival(wall, new Traveller
                {
                    Speed = speed,
                    Lane = 1,
                    Reach = 3f,
                    ChangeSeconds = 1f,
                    Self = -1
                }, -1);
                wall.Dispose();

                Assert.Less(steps * WayThrough.StepSeconds, z / speed, "wall {0} m ahead", z);
            }
        }

        [Test]
        public void FastPlayer_NeedsLongerToChangeLanes()
        {
            // At 40 m/s there is still time to get around the car, at 90 m/s not
            var users = new NativeArray<RoadUser>(new[] { Car(60f, 0) }, Allocator.Temp);
            int slow = WayThrough.Survival(users, WayThrough.Player(0f, 40f, 0), -1);
            int fast = WayThrough.Survival(users, WayThrough.Player(0f, 90f, 0), -1);
            users.Dispose();

            Assert.AreEqual(WayThrough.Steps, slow);
            Assert.Less(fast, WayThrough.Steps);
        }

        [Test]
        public void CarAlongside_IsAskedToMakeRoom()
        {
            // It keeps pace in the only lane that leads around the wreck
            Assert.AreEqual(1, Blocker(0, Hazard(100f, 0), Car(-1f, 1, PlayerSpeed)));
        }

        #region SideToTake

        private const float LookAheadSeconds = WayThrough.Steps * WayThrough.StepSeconds;

        /// <summary>Side an emergency vehicle at 0 m takes at PlayerSpeed; the last road user is itself.</summary>
        private static int Side(int lane, float patience, params RoadUser[] others)
        {
            return Side(lane, patience, 0f, out _, others);
        }

        private static int Side(int lane, float patience, float trafficClearsIn, out float open, params RoadUser[] others)
        {
            var users = new NativeArray<RoadUser>(others.Length + 1, Allocator.Temp);
            for (int i = 0; i < others.Length; i++)
                users[i] = others[i];
            users[others.Length] = Car(0f, lane, PlayerSpeed);

            int side = WayThrough.SideToTake(users, new Traveller
            {
                Speed = PlayerSpeed,
                Lane = lane,
                Reach = 3f,
                ChangeSeconds = 0.8f,
                Self = others.Length,
                TrafficClearsIn = trafficClearsIn
            }, patience, out open);

            users.Dispose();
            return side;
        }

        private static int Side(int lane, params RoadUser[] others)
        {
            return Side(lane, float.MaxValue, others);
        }

        /// <summary>How long (s) it can keep going with cars it could not dodge in the lanes beside it.</summary>
        private static float Straight(int lane, params RoadUser[] others)
        {
            var road = new RoadUser[others.Length + 2];
            others.CopyTo(road, 0);
            road[others.Length] = Car(0f, lane - 1, PlayerSpeed);
            road[others.Length + 1] = Car(0f, lane + 1, PlayerSpeed);
            Side(lane, float.MaxValue, 0f, out float open, road);
            return open;
        }

        [Test]
        public void SideToTake_ClearLane_Stays()
        {
            Assert.AreEqual(0, Side(1));
            Assert.AreEqual(0, Side(1, Car(60f, 0), Car(60f, 2)));
        }

        [Test]
        public void SideToTake_CarAhead_TakesTheFreeSide()
        {
            Assert.AreEqual(1, Side(1, Car(30f, 1), Car(30f, 0)));
            Assert.AreEqual(-1, Side(1, Car(30f, 1), Car(30f, 2)));
            Assert.AreEqual(1, Side(0, Car(30f, 0)));
            Assert.AreEqual(-1, Side(3, Car(30f, 3)));
        }

        [Test]
        public void SideToTake_BothSidesOpen_TakesTheOneThatStaysFree()
        {
            Assert.AreEqual(1, Side(1, Car(30f, 1), Car(70f, 0)));
            Assert.AreEqual(-1, Side(1, Car(30f, 1), Car(70f, 2)));
        }

        [Test]
        public void SideToTake_RightBehindSomebody_StillGetsOut()
        {
            Assert.AreEqual(1, Side(1, Car(7f, 1), Car(7f, 0)));
        }

        [Test]
        public void SideToTake_SomebodyAlongside_Waits()
        {
            Assert.AreEqual(0, Side(1, Car(30f, 1), Car(0f, 0, PlayerSpeed), Car(0f, 2, PlayerSpeed)));
        }

        [Test]
        public void SideToTake_Wall_StaysInLane()
        {
            Assert.AreEqual(0, Side(1, Car(60f, 0), Car(60f, 1), Car(60f, 2), Car(60f, 3)));
        }

        [Test]
        public void SideToTake_HardlyGetsAnyFurther_StaysInLane()
        {
            Assert.AreEqual(0, Side(1, Car(60f, 0), Car(60f, 1), Car(66f, 2), Car(60f, 3)));
            Assert.AreEqual(1, Side(1, Car(60f, 0), Car(60f, 1), Car(72f, 2), Car(60f, 3)));
        }

        [Test]
        public void SideToTake_OwnLaneClearLongest_StaysInIt()
        {
            // First past the closer ones, then around the one in its lane
            Assert.AreEqual(0, Side(1, Car(60f, 1), Car(20f, 0), Car(40f, 2)));
            Assert.AreEqual(1, Side(1, Car(60f, 1), Car(20f, 0)));
        }

        [Test]
        public void SideToTake_BetterChangeLater_Waits()
        {
            // The left lane is open now, but somebody faster comes up in it; the
            // right one opens in a moment
            Assert.AreEqual(0, Side(1, Car(30f, 1), Car(-18f, 0, 45f), Car(-6f, 2, 20f)));
        }

        [Test]
        public void SideToTake_OpenFor_TellsHowLongItCanKeepGoing()
        {
            Side(1, float.MaxValue, 0f, out float open);
            Assert.AreEqual(LookAheadSeconds, open, 1e-3f);

            // Changing lanes as it needs to
            Side(1, float.MaxValue, 0f, out open, Car(30f, 1));
            Assert.AreEqual(LookAheadSeconds, open, 1e-3f);

            // A wall of cars, 55 m of road at 20 m/s
            Side(1, float.MaxValue, 0f, out open, Car(60f, 0), Car(60f, 1), Car(60f, 2), Car(60f, 3));
            Assert.AreEqual(2.75f, open, 0.3f);
        }

        [Test]
        public void SideToTake_TrafficClears_ButHazardsStay()
        {
            var cars = new[] { Car(60f, 0), Car(60f, 1), Car(60f, 2), Car(60f, 3) };
            var wrecks = new[] { Hazard(120f, 0), Hazard(120f, 1), Hazard(120f, 2), Hazard(120f, 3) };

            Assert.AreEqual(0, Side(1, float.MaxValue, 2f, out float open, cars));
            Assert.AreEqual(LookAheadSeconds, open, 1e-3f);

            // Met sooner than traffic clears
            Side(1, float.MaxValue, 3.5f, out open, cars);
            Assert.Less(open, 3f);

            Side(1, float.MaxValue, 2f, out open, wrecks);
            Assert.Less(open, 3f);
        }

        [Test]
        public void SideToTake_CarOnItsWayOut_IsNoReasonToSwingAside()
        {
            RoadUser leaving = Car(36f, 1, 20f, 2);     // reached in about 1.6 s
            RoadUser tooClose = Car(18f, 1, 20f, 2);    // reached before it is out of the way

            Assert.AreEqual(0, Side(1, float.MaxValue, 2f, out _, leaving));
            Assert.AreEqual(-1, Side(1, float.MaxValue, 2f, out _, tooClose));

            // The player, whom nobody makes room for, does not count on it
            Assert.AreEqual(-1, Side(1, float.MaxValue, 0f, out _, leaving));
        }

        [Test]
        public void SideToTake_Patience_IgnoresWhatIsFarAway()
        {
            // Met after some 3 s
            RoadUser car = Car(3f * (PlayerSpeed - 20f), 1);
            Assert.AreNotEqual(0, Side(1, car));
            Assert.AreEqual(0, Side(1, 1.5f, car));
            Assert.AreNotEqual(0, Side(1, 1.5f, Car(1f * (PlayerSpeed - 20f), 1)));
        }

        #endregion

        [Test]
        public void OutOfRangeLanes_AreIgnored()
        {
            Assert.AreEqual(WayThrough.Steps, Survival(1, Car(60f, -1), Car(60f, 4)));
        }
    }
}
