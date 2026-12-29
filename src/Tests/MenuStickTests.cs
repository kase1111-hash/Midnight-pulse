// Nightflow - Menu Stick Tests
// The left stick as a D-pad

using NUnit.Framework;
using UnityEngine;
using Nightflow.Input;
using Nightflow.Save;

namespace Nightflow.Tests
{
    [TestFixture]
    public class MenuStickTests
    {
        private static readonly InputAction[] Directions =
            { InputAction.MenuUp, InputAction.MenuDown, InputAction.MenuLeft, InputAction.MenuRight };

        /// <summary>What the next frame presses, with the stick at this place.</summary>
        private static string Frame(ref MenuStick stick, float x, float y)
        {
            stick.Read(new Vector2(x, y));
            string pressed = "";
            foreach (InputAction direction in Directions)
            {
                if (stick.WentDown(direction)) pressed += direction;
            }
            return pressed;
        }

        [Test]
        public void EveryDirection_IsItsMenuAction()
        {
            var stick = new MenuStick();
            Assert.AreEqual("MenuUp", Frame(ref stick, 0f, 1f));
            Assert.AreEqual("MenuDown", Frame(ref stick, 0f, -1f), "straight from the other side");
            Assert.AreEqual("MenuLeft", Frame(ref stick, -1f, 0f));
            Assert.AreEqual("MenuRight", Frame(ref stick, 1f, 0f));
        }

        [Test]
        public void EveryPush_CountsOnce()
        {
            var stick = new MenuStick();
            for (int push = 0; push < 3; push++)
            {
                Assert.AreEqual("", Frame(ref stick, 0f, -0.3f), "on its way");
                Assert.AreEqual("MenuDown", Frame(ref stick, 0f, -0.8f));
                Assert.AreEqual("", Frame(ref stick, 0f, -1f));
                Assert.AreEqual("", Frame(ref stick, 0.1f, -0.9f));
                Assert.AreEqual("", Frame(ref stick, 0f, 0.4f), "let go, it springs back past the middle");
                Assert.AreEqual("", Frame(ref stick, 0f, 0f));
            }
        }

        [Test]
        public void StickStillPushedFromDriving_HasToBeLetGoFirst()
        {
            var stick = new MenuStick();
            stick.Read(new Vector2(0.9f, 1f));      // full throttle in a bend; no menu asks
            Assert.AreEqual("", Frame(ref stick, 0.9f, 1f), "the menu opens");
            Assert.AreEqual("", Frame(ref stick, 0f, 0f));
            Assert.AreEqual("MenuUp", Frame(ref stick, 0f, 1f));
        }

        /// <summary>Part throttle is about half way, and no thumb holds the stick quite still there.</summary>
        [Test]
        public void TremblingHalfWay_IsOnePush()
        {
            var stick = new MenuStick();
            Assert.AreEqual("MenuUp", Frame(ref stick, 0f, 0.52f));
            foreach (float place in new[] { 0.48f, 0.52f, 0.45f, 0.55f, 0.35f, 0.7f })
                Assert.AreEqual("", Frame(ref stick, 0f, place), place.ToString());

            Assert.AreEqual("", Frame(ref stick, 0f, 0.2f), "let go");
            Assert.AreEqual("MenuUp", Frame(ref stick, 0f, 0.52f));
        }

        /// <summary>In the settings, down is the next row, but right changes it.</summary>
        [Test]
        public void SlantedPush_IsTheDirectionItTookFirst()
        {
            var stick = new MenuStick();
            Assert.AreEqual("MenuDown", Frame(ref stick, 0.3f, -0.6f));
            Assert.AreEqual("", Frame(ref stick, 0.8f, -0.6f), "even when it goes on further to the right");
            Assert.AreEqual("", Frame(ref stick, 0f, 0f));

            Assert.AreEqual("MenuRight", Frame(ref stick, 0.8f, -0.6f), "both at once: the one it is pushed further to");
            Assert.AreEqual("", Frame(ref stick, 0.6f, -0.8f));
            Assert.AreEqual("", Frame(ref stick, 0f, 0f));
        }

        [Test]
        public void Push_IsHeldUntilItIsLetGo()
        {
            var stick = new MenuStick();
            stick.Read(new Vector2(1f, 0f));
            stick.Read(new Vector2(0.4f, 0f));
            stick.Skip();
            Assert.IsTrue(stick.IsHeld(InputAction.MenuRight));
            Assert.IsFalse(stick.IsHeld(InputAction.MenuLeft));
            stick.Read(new Vector2(0.2f, 0f));
            Assert.IsFalse(stick.IsHeld(InputAction.MenuRight));
        }

        /// <summary>An arrow key next to a stick that is still pushed took two steps.</summary>
        [Test]
        public void FramesWithoutAReading_PressNothing_AndLeaveItPushed()
        {
            var stick = new MenuStick();
            Assert.AreEqual("MenuDown", Frame(ref stick, 0f, -1f));
            for (int frame = 0; frame < 3; frame++)
            {
                stick.Skip();
                Assert.IsFalse(stick.WentDown(InputAction.MenuDown));
            }
            Assert.AreEqual("", Frame(ref stick, 0f, -1f));
            Assert.AreEqual("", Frame(ref stick, 0f, 0f));
            Assert.AreEqual("MenuDown", Frame(ref stick, 0f, -1f));
        }

        [Test]
        public void OnlyTheDirections_CanBePushed()
        {
            var stick = new MenuStick();
            stick.Read(Vector2.one);
            foreach (InputAction action in new[] { InputAction.Confirm, InputAction.Cancel, InputAction.Pause, InputAction.Accelerate })
                Assert.IsFalse(stick.WentDown(action), action.ToString());
        }
    }
}
