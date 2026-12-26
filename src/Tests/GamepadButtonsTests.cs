// Nightflow - Gamepad Buttons Tests
// Browsers number pad buttons differently from XInput on Windows

using NUnit.Framework;
using UnityEngine;
using Nightflow.Input;

namespace Nightflow.Tests
{
    [TestFixture]
    public class GamepadButtonsTests
    {
        [Test]
        public void StartButton_DiffersBetweenBrowserAndXInput()
        {
            Assert.AreEqual(9, GamepadButtons.BrowserIndex("Start"));
            Assert.AreEqual(KeyCode.JoystickButton7, GamepadButtons.ResolveXInput("Start"));
        }

        [TestCase("LeftTrigger", 6)]
        [TestCase("RightTrigger", 7)]
        [TestCase("DPadUp", 12)]
        [TestCase("DPadDown", 13)]
        [TestCase("DPadLeft", 14)]
        [TestCase("DPadRight", 15)]
        public void TriggersAndDPad_AreButtonsInTheBrowser(string name, int expected)
        {
            Assert.AreEqual(expected, GamepadButtons.BrowserIndex(name));
            Assert.AreEqual(KeyCode.None, GamepadButtons.ResolveXInput(name), "XInput reports them as axes");
        }

        [TestCase("Unknown")]
        [TestCase("")]
        [TestCase(null)]
        public void UnknownName_ResolvesToNone(string name)
        {
            Assert.AreEqual(-1, GamepadButtons.BrowserIndex(name));
            Assert.AreEqual(KeyCode.None, GamepadButtons.ResolveXInput(name));
        }
    }
}
