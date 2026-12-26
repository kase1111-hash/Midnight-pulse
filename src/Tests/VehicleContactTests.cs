// Nightflow - Vehicle Contact Tests
// Validates car-to-car contact: which side two cars met on, how hard, when an
// emergency vehicle wrecks the player, and the speed for following a car.

using NUnit.Framework;
using Unity.Mathematics;
using Nightflow.Config;
using Nightflow.Systems;

namespace Nightflow.Tests
{
    [TestFixture]
    public class VehicleContactTests
    {
        // Player and traffic collision boxes (x across, y along the road)
        private static readonly float2 PlayerHalf = new float2(1f, 2.2f);
        private static readonly float2 CarHalf = new float2(0.9f, 2f);

        private static ContactBody Body(float2 half, float across, float along)
        {
            return new ContactBody { HalfSize = half, Velocity = new float2(across, along) };
        }

        private static Contact Detect(float2 offset, float2 player, float2 other, float deltaTime = 1f / 60f)
        {
            return VehicleContact.Detect(offset, Body(PlayerHalf, player.x, player.y),
                Body(CarHalf, other.x, other.y), deltaTime);
        }

        #region Detect

        [Test]
        public void Detect_NoOverlapOnEitherAxis_IsNoContact()
        {
            Assert.IsFalse(Detect(new float2(0f, 4.3f), new float2(0f, 30f), new float2(0f, 20f)).Touching);
            Assert.IsFalse(Detect(new float2(2f, 0f), new float2(3f, 30f), new float2(0f, 30f)).Touching);
        }

        [Test]
        public void Detect_NeighbouringLane_IsNoContact()
        {
            Assert.IsFalse(Detect(new float2(3.6f, 0f), new float2(0f, 60f), new float2(0f, 20f)).Touching);
        }

        [Test]
        public void Detect_InvalidOffset_IsNoContact()
        {
            Assert.IsFalse(Detect(new float2(float.NaN, 0f), new float2(0f, 30f), new float2(0f, 20f)).Touching);
            Assert.IsFalse(Detect(new float2(0f, float.NaN), new float2(0f, 30f), new float2(0f, 20f)).Touching);
        }

        [Test]
        public void Detect_CatchingACarUp_IsAFrontHitAtTheClosingSpeed()
        {
            Contact hit = Detect(new float2(0.1f, 4f), new float2(0f, 45f), new float2(0f, 20f));

            Assert.IsTrue(hit.Touching);
            Assert.IsTrue(hit.EndOn);
            Assert.AreEqual(1f, hit.Side.y);
            Assert.AreEqual(25f, hit.ClosingSpeed, 1e-4f);
            Assert.AreEqual(0.2f, hit.Depth, 1e-4f);
        }

        [Test]
        public void Detect_BeingCaughtUp_IsARearHit()
        {
            Contact hit = Detect(new float2(0f, -4f), new float2(0f, 30f), new float2(0f, 45f));

            Assert.AreEqual(-1f, hit.Side.y);
            Assert.AreEqual(15f, hit.ClosingSpeed, 1e-4f);
        }

        [Test]
        public void Detect_ChangingLanesIntoACar_IsASideHit()
        {
            Contact right = Detect(new float2(1.8f, 0.5f), new float2(4f, 30f), new float2(0f, 30f));
            Contact left = Detect(new float2(-1.8f, 0.5f), new float2(-4f, 30f), new float2(0f, 30f));

            Assert.IsFalse(right.EndOn);
            Assert.AreEqual(1f, right.Side.x);
            Assert.AreEqual(4f, right.ClosingSpeed, 1e-4f);
            Assert.AreEqual(-1f, left.Side.x);
            Assert.AreEqual(4f, left.ClosingSpeed, 1e-4f);
        }

        [TestCase(1f / 144f)]
        [TestCase(1f / 60f)]
        [TestCase(1f / 20f)]
        public void Detect_FastRearEnd_StaysARearEndAtAnyFrameRate(float deltaTime)
        {
            // 40 m/s faster than the car ahead and drifting across a little.
            // At 20 fps the boxes already overlap by up to 2 m when first seen
            float2 player = new float2(1f, 60f);
            float2 other = new float2(0f, 20f);

            for (float start = 0f; start < 1f; start += 0.1f)
            {
                float overlap = (0.01f + start * 0.99f) * 40f * deltaTime;
                Contact hit = Detect(new float2(0.6f, 4.2f - overlap), player, other, deltaTime);

                Assert.IsTrue(hit.Touching);
                Assert.IsTrue(hit.EndOn, "overlap {0}", overlap);
                Assert.AreEqual(40f, hit.ClosingSpeed, 1e-3f);
            }
        }

        // Both overlaps begin in the same frame: a corner hit at 40 m/s is a
        // bumper hit, though it is the deeper of the two
        [TestCase(1f / 60f, 3.6f)]
        [TestCase(1f / 30f, 3f)]
        public void Detect_FastCornerHit_IsARearEnd(float deltaTime, float along)
        {
            Contact hit = Detect(new float2(1.75f, along), new float2(0f, 60f), new float2(0f, 20f), deltaTime);

            Assert.IsTrue(hit.EndOn);
            Assert.AreEqual(40f, hit.ClosingSpeed, 1e-3f);
        }

        [Test]
        public void Detect_DoorTouchWhileAlongside_IsNotARearEnd()
        {
            // Their lengths have overlapped for a few frames when the doors meet
            Contact hit = Detect(new float2(1.85f, 3.3f), new float2(1f, 60f), new float2(0f, 20f), 1f / 144f);

            Assert.IsTrue(hit.Touching);
            Assert.IsFalse(hit.EndOn);
        }

        [Test]
        public void Detect_RestingContact_HasNoClosingSpeedAndUsesTheShallowSide()
        {
            Contact bumper = Detect(new float2(0f, 4.1f), new float2(0f, 30f), new float2(0f, 30f));
            Contact door = Detect(new float2(1.85f, 0f), new float2(0f, 30f), new float2(0f, 30f));

            Assert.IsTrue(bumper.EndOn);
            Assert.AreEqual(0f, bumper.ClosingSpeed, 1e-5f);
            Assert.IsFalse(door.EndOn);
            Assert.AreEqual(0f, door.ClosingSpeed, 1e-5f);
        }

        [TestCase(-0.28f)]
        [TestCase(0f)]
        [TestCase(0.05f)]
        public void Detect_RubbingDoorsWhilePassing_IsNoBumperHit(float closingAcross)
        {
            // Alongside for a while, 30 m/s faster, a few centimetres of door
            // contact left: must not turn into a 30 m/s rear-end hit
            Contact hit = Detect(new float2(-1.83f, 0.88f), new float2(-closingAcross, 52f), new float2(0f, 22f));

            Assert.IsTrue(hit.Touching);
            Assert.IsFalse(hit.EndOn);
            Assert.Less(hit.Depth, 0.1f);
            Assert.Less(hit.ClosingSpeed, VehicleContact.MinImpactSpeed);
        }

        [Test]
        public void Detect_BumperContactWhileDriftingAcross_IsNoDoorHit()
        {
            // Bumpers have just met; the player slides across behind the car
            Contact hit = Detect(new float2(0.2f, 4.15f), new float2(6f, 30f), new float2(0f, 30f));

            Assert.IsTrue(hit.EndOn);
        }

        [Test]
        public void Detect_PartingCars_NeverCountAsAnImpact()
        {
            Contact hit = Detect(new float2(0f, 4.1f), new float2(0f, 20f), new float2(0f, 30f));

            Assert.IsTrue(hit.Touching);
            Assert.Less(hit.ClosingSpeed, VehicleContact.MinImpactSpeed);
        }

        #endregion

        #region YawedHalfSize

        [Test]
        public void YawedHalfSize_StraightCar_IsUnchanged()
        {
            float2 half = VehicleContact.YawedHalfSize(PlayerHalf, 0f);

            Assert.AreEqual(PlayerHalf.x, half.x, 1e-5f);
            Assert.AreEqual(PlayerHalf.y, half.y, 1e-5f);
        }

        [Test]
        public void YawedHalfSize_Broadside_SwapsLengthAndWidth()
        {
            foreach (float yaw in new[] { math.PI * 0.5f, -math.PI * 0.5f })
            {
                float2 half = VehicleContact.YawedHalfSize(PlayerHalf, yaw);

                Assert.AreEqual(PlayerHalf.y, half.x, 1e-5f);
                Assert.AreEqual(PlayerHalf.x, half.y, 1e-5f);
            }
        }

        #endregion

        #region EmergencyRamWrecks (spec 04, collision rules)

        [Test]
        public void EmergencyRam_FastUndamagedPlayer_IsOnlyShoved()
        {
            Assert.IsFalse(VehicleContact.EmergencyRamWrecks(false, 30f, 0f, 100f));
            Assert.IsFalse(VehicleContact.EmergencyRamWrecks(false, 20f, 60f, 100f));
        }

        [Test]
        public void EmergencyRam_BrakingSlowOrDamagedPlayer_IsWrecked()
        {
            Assert.IsTrue(VehicleContact.EmergencyRamWrecks(true, 30f, 0f, 100f));
            Assert.IsTrue(VehicleContact.EmergencyRamWrecks(false, 19.9f, 0f, 100f));
            Assert.IsTrue(VehicleContact.EmergencyRamWrecks(false, 30f, 60.1f, 100f));
        }

        #endregion

        #region SideWithRoom

        [Test]
        public void Shove_FromBehind_GoesTowardTheMiddle()
        {
            Assert.AreEqual(1, VehicleContact.SideWithRoom(0, 4, 0f, 0));
            Assert.AreEqual(1, VehicleContact.SideWithRoom(1, 4, 0f, 0));
            Assert.AreEqual(-1, VehicleContact.SideWithRoom(2, 4, 0f, 0));
            Assert.AreEqual(-1, VehicleContact.SideWithRoom(3, 4, 0f, 0));
        }

        [Test]
        public void Shove_FromTheSide_GoesAwayFromIt()
        {
            Assert.AreEqual(-1, VehicleContact.SideWithRoom(1, 4, 1f, 0));
            Assert.AreEqual(1, VehicleContact.SideWithRoom(2, 4, -1f, 0));
        }

        [Test]
        public void Shove_NeverIntoABusyLane()
        {
            Assert.AreEqual(-1, VehicleContact.SideWithRoom(1, 4, 0f, 1 << 2));
            Assert.AreEqual(0, VehicleContact.SideWithRoom(1, 4, 0f, (1 << 0) | (1 << 2)));
        }

        [Test]
        public void Shove_NeverOffTheRoad()
        {
            Assert.AreEqual(0, VehicleContact.SideWithRoom(0, 4, 0f, 1 << 1));
            Assert.AreEqual(0, VehicleContact.SideWithRoom(3, 4, 0f, 1 << 2));
            Assert.AreEqual(1, VehicleContact.SideWithRoom(0, 4, 1f, 0));
            Assert.AreEqual(-1, VehicleContact.SideWithRoom(3, 4, -1f, 0));
        }

        #endregion

        #region Yielding to a siren

        [TestCase(-1f)]
        [TestCase(1f)]
        public void Yield_KeepsClearOfTheNextLane(float direction)
        {
            // Nobody steers here, so it must never put the car into another
            float reach = VehicleContact.PlayerHalfWidth +
                math.max(VehicleContact.EmergencyHalfWidth, CarHalf.x);
            float offset = VehicleDynamics.YieldOffset(1f, direction, 0f);

            Assert.AreEqual(direction, math.sign(offset));
            Assert.Greater(GameConstants.LaneWidth - math.abs(offset), reach + 0.3f);

            // Nor into a hazard on the near edge of it
            float laneEdge = GameConstants.LaneWidth * 0.5f;
            Assert.Greater(laneEdge + HazardPlacement.LaneEdgeGap,
                math.abs(offset) + VehicleContact.PlayerHalfWidth + 0.25f);
        }

        [Test]
        public void Yield_GrowsWithUrgencyAndGivesWayToTheDriver()
        {
            Assert.AreEqual(0f, VehicleDynamics.YieldOffset(0f, 1f, 0f), 1e-5f);
            Assert.Less(VehicleDynamics.YieldOffset(0.2f, 1f, 0f), VehicleDynamics.YieldOffset(0.4f, 1f, 0f));

            float steering = VehicleDynamics.YieldOffset(1f, 1f, 1f);
            Assert.Greater(steering, 0f);
            Assert.Less(steering, VehicleDynamics.YieldOffset(1f, 1f, 0f) * 0.5f);
        }

        #endregion

        #region Behind the player's bumper

        [Test]
        public void OnBumper_OnlyRightBehind()
        {
            float2 reach = new float2(1.9f, 4.7f);

            Assert.IsTrue(VehicleContact.OnBumper(new float2(0f, reach.y), reach));
            Assert.IsTrue(VehicleContact.OnBumper(new float2(1.5f, reach.y + 1.5f), reach));
            Assert.IsTrue(VehicleContact.OnBumper(new float2(reach.x + 0.05f, reach.y), reach));
            Assert.IsFalse(VehicleContact.OnBumper(new float2(reach.x + 0.2f, reach.y), reach));
            Assert.IsFalse(VehicleContact.OnBumper(new float2(0f, reach.y + 3f), reach));
            Assert.IsFalse(VehicleContact.OnBumper(new float2(0f, -reach.y), reach));

            // Doors touching: it has to drive on, not sit there
            Assert.IsFalse(VehicleContact.OnBumper(new float2(reach.x, 2f), reach));
            Assert.IsFalse(VehicleContact.OnBumper(new float2(reach.x - 0.05f, 2f), reach));
        }

        #endregion

        #region Passing a player who changes lanes

        [TestCase(1, 1, 1, 1)]      // Ahead in the same lane: over the middle
        [TestCase(0, 0, 0, 1)]
        [TestCase(3, 3, 3, -1)]
        [TestCase(1, 1, 2, -1)]     // Leaving this lane: the other way
        [TestCase(2, 2, 1, 1)]
        [TestCase(1, 2, 1, -1)]     // Coming into this lane: not across its path
        [TestCase(2, 1, 2, 1)]
        [TestCase(0, 1, 0, 1)]      // Coming into the outer lane: the only way
        [TestCase(3, 2, 3, -1)]
        [TestCase(0, 0, 1, 0)]      // Leaving the outer lane: wait
        [TestCase(3, 3, 2, 0)]
        public void PassingSide_KeepsOutOfThePlayersWay(int lane, int playerLane, int playerTarget, int expected)
        {
            Assert.AreEqual(expected, VehicleContact.PassingSide(lane, 4, playerLane, playerTarget));
        }

        #endregion

        #region FollowSpeed

        [Test]
        public void FollowSpeed_AtTheGap_MatchesTheCarAhead()
        {
            Assert.AreEqual(20f, VehicleContact.FollowSpeed(VehicleContact.FollowReach, 20f, 6f), 1e-4f);
        }

        [Test]
        public void FollowSpeed_InsideTheGap_DropsBack()
        {
            Assert.Less(VehicleContact.FollowSpeed(VehicleContact.FollowReach - 1f, 20f, 6f), 20f);
        }

        [Test]
        public void FollowSpeed_GrowsWithDistance()
        {
            float last = 0f;
            for (float distance = 5f; distance < 120f; distance += 5f)
            {
                float speed = VehicleContact.FollowSpeed(distance, 20f, 6f);
                Assert.Greater(speed, last);
                last = speed;
            }
        }

        [Test]
        public void FollowSpeed_BrakingAtThatRate_StopsShortOfTheCarAhead()
        {
            const float decel = 6f;
            const float lead = 15f;
            const float dt = 1f / 60f;
            float gap = 80f;
            float speed = 45f;

            for (int i = 0; i < 60 * 30; i++)
            {
                float allowed = VehicleContact.FollowSpeed(gap, lead, decel);
                speed = math.max(math.min(speed, allowed), speed - decel * 1.25f * dt);
                gap -= (speed - lead) * dt;
                Assert.Greater(gap, PlayerHalf.y + CarHalf.y);
            }

            Assert.AreEqual(lead, speed, 0.1f);
        }

        #endregion
    }
}
