// Nightflow - Vehicle Contact Tests
// Validates car-to-car contact: which side two cars met on, how hard, when an
// emergency vehicle wrecks the player, and the speed for following a car.

using NUnit.Framework;
using Unity.Mathematics;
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

        private static Contact Detect(float2 offset, float2 player, float2 other)
        {
            return VehicleContact.Detect(offset, Body(PlayerHalf, player.x, player.y), Body(CarHalf, other.x, other.y));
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
                Contact hit = Detect(new float2(0.6f, 4.2f - overlap), player, other);

                Assert.IsTrue(hit.Touching);
                Assert.IsTrue(hit.EndOn, "overlap {0}", overlap);
                Assert.AreEqual(40f, hit.ClosingSpeed, 1e-3f);
            }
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
