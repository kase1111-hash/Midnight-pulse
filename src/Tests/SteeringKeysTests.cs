// Nightflow - Steering Keys Tests
// Two keys, one wheel

using NUnit.Framework;
using Nightflow.Components;
using Nightflow.Input;
using Nightflow.Systems;

namespace Nightflow.Tests
{
    [TestFixture]
    public class SteeringKeysTests
    {
        /// <summary>
        /// One frame: how far the keys are down by now, and whether they went
        /// down since the last one.
        /// </summary>
        private static float Frame(ref SteeringKeys keys, float left, float right,
            bool leftPressed = false, bool rightPressed = false)
        {
            return keys.Axis(left, leftPressed, right, rightPressed);
        }

        [Test]
        public void OneKey_SteersItsWay()
        {
            var keys = new SteeringKeys();
            Assert.AreEqual(0f, Frame(ref keys, 0f, 0f));
            Assert.AreEqual(-1f, Frame(ref keys, 1f, 0f));
            Assert.AreEqual(0f, Frame(ref keys, 0f, 0f));
            Assert.AreEqual(1f, Frame(ref keys, 0f, 1f));
        }

        [Test]
        public void BothKeys_TheLastOnePressedSteers()
        {
            // Regression: a quick player presses the other key before the first
            // one is up again, and the car went straight on
            var keys = new SteeringKeys();
            Frame(ref keys, 1f, 0f);
            Assert.AreEqual(1f, Frame(ref keys, 1f, 1f));
            Assert.AreEqual(1f, Frame(ref keys, 1f, 1f), "for as long as both are down");
            Assert.AreEqual(1f, Frame(ref keys, 0f, 1f));

            // Rolling back and forth on them
            Assert.AreEqual(-1f, Frame(ref keys, 1f, 1f));
            Assert.AreEqual(1f, Frame(ref keys, 0f, 1f), "the one still held steers again");
            Assert.AreEqual(-1f, Frame(ref keys, 1f, 1f));
            Assert.AreEqual(-1f, Frame(ref keys, 1f, 0f));
            Assert.AreEqual(1f, Frame(ref keys, 1f, 1f));
        }

        [Test]
        public void BothKeysAtOnce_GoStraightOn()
        {
            var keys = new SteeringKeys();
            Assert.AreEqual(0f, Frame(ref keys, 1f, 1f));
            Assert.AreEqual(0f, Frame(ref keys, 1f, 1f));
            Assert.AreEqual(-1f, Frame(ref keys, 1f, 0f));
        }

        [Test]
        public void PressThatNoFrameSees_StillCounts()
        {
            // Regression: at a low frame rate a quick tap did nothing
            var keys = new SteeringKeys();
            Assert.AreEqual(1f, Frame(ref keys, 0f, 0f, rightPressed: true));
            Assert.AreEqual(0f, Frame(ref keys, 0f, 0f));
            Assert.AreEqual(-1f, Frame(ref keys, 0f, 0f, leftPressed: true));
            Assert.AreEqual(0f, Frame(ref keys, 0f, 0f));
        }

        [TestCase(1f, 0f)]
        [TestCase(1f, 1f)]
        [TestCase(0f, 0f)]
        public void PauseThatNoFrameSees_StillMakesItTwoPresses(float held, float heldOn)
        {
            // Up and down again between two frames, and then held for a frame,
            // for longer or not even until the next one
            var keys = new SteeringKeys();
            var steering = new SteeringState();
            int presses = 0;
            void Next(float down, bool pressed)
            {
                float steer = Frame(ref keys, 0f, down, rightPressed: pressed);
                if (PlayerSteering.TurnWheel(ref steering, steer, 0.05f))
                    presses++;
            }

            Next(1f, true);
            Next(held, true);
            Next(heldOn, false);
            Next(heldOn, false);
            Assert.AreEqual(2, presses);
            Assert.AreEqual((int)heldOn, steering.WheelDirection);

            // The next one is a press like any other
            Next(0f, false);
            Next(1f, true);
            Assert.AreEqual(3, presses);
        }

        [Test]
        public void Triggers_PullAgainstEachOther()
        {
            var keys = new SteeringKeys();
            Assert.AreEqual(0.3f, Frame(ref keys, 0.2f, 0.5f), 1e-6f);
            Assert.AreEqual(-0.6f, Frame(ref keys, 0.6f, 0f), 1e-6f);
        }
    }
}
