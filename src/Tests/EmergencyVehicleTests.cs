// Nightflow - Emergency Vehicle Tests
// Validates the speed an emergency vehicle drives at: always fast enough to get
// past the player, however fast the run has become.

using NUnit.Framework;
using Nightflow.Systems;

namespace Nightflow.Tests
{
    [TestFixture]
    public class EmergencyVehicleTests
    {
        [Test]
        public void CruiseSpeed_SlowPlayer_KeepsItsOwnSpeed()
        {
            Assert.AreEqual(45f, EmergencyVehicleSystem.CruiseSpeed(0f, 0f), 1e-4f);
            Assert.AreEqual(45f, EmergencyVehicleSystem.CruiseSpeed(30f, 0f), 1e-4f);
        }

        [Test]
        public void CruiseSpeed_IsAlwaysFasterThanThePlayer()
        {
            for (float speed = 0f; speed <= 150f; speed += 5f)
            {
                float margin = EmergencyVehicleSystem.CruiseSpeed(speed, 0f) - speed;
                Assert.GreaterOrEqual(margin, 12f - 1e-3f, "at {0} m/s", speed);
                Assert.GreaterOrEqual(margin, speed * 0.25f - 1e-3f, "at {0} m/s", speed);
            }
        }

        [Test]
        public void CruiseSpeed_FurtherBack_MakesUpForLostTime()
        {
            float near = EmergencyVehicleSystem.CruiseSpeed(60f, 0f);

            // Nothing while it is close, and nothing extra once it has passed
            Assert.AreEqual(near, EmergencyVehicleSystem.CruiseSpeed(60f, 40f), 1e-4f);
            Assert.AreEqual(near, EmergencyVehicleSystem.CruiseSpeed(60f, -50f), 1e-4f);

            // From 60 m on 1 m/s more for every 4 m, up to 30 m/s
            Assert.AreEqual(near, EmergencyVehicleSystem.CruiseSpeed(60f, 60f), 1e-3f);
            Assert.AreEqual(near + 5f, EmergencyVehicleSystem.CruiseSpeed(60f, 80f), 1e-3f);
            Assert.AreEqual(near + 30f, EmergencyVehicleSystem.CruiseSpeed(60f, 180f), 1e-3f);
            Assert.AreEqual(near + 30f, EmergencyVehicleSystem.CruiseSpeed(60f, 1000f), 1e-3f);
        }
    }
}
