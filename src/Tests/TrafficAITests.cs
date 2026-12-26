// Nightflow - Traffic AI Tests
// Validates how traffic speeds up and brakes: a car that cannot leave the lane
// of a wreck stops in front of it instead of driving through it.

using NUnit.Framework;
using Nightflow.Systems;

namespace Nightflow.Tests
{
    [TestFixture]
    public class TrafficAITests
    {
        [TestCase(144f)]
        [TestCase(60f)]
        [TestCase(20f)]
        [TestCase(5f)]
        public void NextSpeed_BoxedInBehindAWreck_StopsShortOfItAndStays(float fps)
        {
            const float cruiseSpeed = 30f;
            float speed = cruiseSpeed;
            float distance = 150f;

            for (int frame = 0; frame < 60f * fps; frame++)
            {
                speed = TrafficAISystem.NextSpeed(speed, cruiseSpeed, TrafficAISystem.StopSpeed(distance), 1f / fps);
                distance -= speed / fps;
            }

            Assert.AreEqual(0f, speed);
            Assert.AreEqual(9.5f, distance, 1f);
        }

        [Test]
        public void NextSpeed_ChangesLikeACar_EvenFromAStandstill()
        {
            Assert.AreEqual(0.8f, TrafficAISystem.NextSpeed(0f, 30f, float.MaxValue, 0.1f), 1e-4f);
            Assert.AreEqual(20.8f, TrafficAISystem.NextSpeed(20f, 30f, float.MaxValue, 0.1f), 1e-4f);
            Assert.AreEqual(18.8f, TrafficAISystem.NextSpeed(20f, 30f, 0f, 0.1f), 1e-4f);
        }

        [Test]
        public void NextSpeed_BrakesNoFurtherThanItHasTo()
        {
            Assert.AreEqual(14f, TrafficAISystem.NextSpeed(16f, 30f, 14f, 0.5f), 1e-4f);
        }
    }
}
