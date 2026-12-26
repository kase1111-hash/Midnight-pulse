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
            int blocker = WayThrough.FindBlocker(users, 0f, PlayerSpeed, lane);
            users.Dispose();
            return blocker;
        }

        private static int Survival(int lane, params RoadUser[] road)
        {
            var users = new NativeArray<RoadUser>(road, Allocator.Temp);
            int steps = WayThrough.Survival(users, 0f, PlayerSpeed, lane, -1);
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

        [Test]
        public void OutOfRangeLanes_AreIgnored()
        {
            Assert.AreEqual(WayThrough.Steps, Survival(1, Car(60f, -1), Car(60f, 4)));
        }
    }
}
