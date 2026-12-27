// Nightflow - Steering Keys Tests
// Two keys, one wheel

using NUnit.Framework;
using Nightflow.Input;

namespace Nightflow.Tests
{
    [TestFixture]
    public class SteeringKeysTests
    {
        [Test]
        public void OneKey_SteersItsWay()
        {
            var keys = new SteeringKeys();
            Assert.AreEqual(0f, keys.Axis(0f, 0f));
            Assert.AreEqual(-1f, keys.Axis(1f, 0f));
            Assert.AreEqual(0f, keys.Axis(0f, 0f));
            Assert.AreEqual(1f, keys.Axis(0f, 1f));
        }

        [Test]
        public void BothKeys_TheLastOnePressedSteers()
        {
            // Regression: a quick player presses the other key before the first
            // one is up again, and the car went straight on
            var keys = new SteeringKeys();
            keys.Axis(1f, 0f);
            Assert.AreEqual(1f, keys.Axis(1f, 1f));
            Assert.AreEqual(1f, keys.Axis(1f, 1f), "for as long as both are down");
            Assert.AreEqual(1f, keys.Axis(0f, 1f));

            // Rolling back and forth on them
            Assert.AreEqual(-1f, keys.Axis(1f, 1f));
            Assert.AreEqual(1f, keys.Axis(0f, 1f), "the one still held steers again");
            Assert.AreEqual(-1f, keys.Axis(1f, 1f));
            Assert.AreEqual(-1f, keys.Axis(1f, 0f));
            Assert.AreEqual(1f, keys.Axis(1f, 1f));
        }

        [Test]
        public void BothKeysAtOnce_GoStraightOn()
        {
            var keys = new SteeringKeys();
            Assert.AreEqual(0f, keys.Axis(1f, 1f));
            Assert.AreEqual(0f, keys.Axis(1f, 1f));
            Assert.AreEqual(-1f, keys.Axis(1f, 0f));
        }

        [Test]
        public void Triggers_PullAgainstEachOther()
        {
            var keys = new SteeringKeys();
            Assert.AreEqual(0.3f, keys.Axis(0.2f, 0.5f), 1e-6f);
            Assert.AreEqual(-0.6f, keys.Axis(0.6f, 0f), 1e-6f);
        }
    }
}
