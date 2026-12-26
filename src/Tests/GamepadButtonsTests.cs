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
            Assert.AreEqual(KeyCode.JoystickButton9, GamepadButtons.ResolveBrowser("Start"));
            Assert.AreEqual(KeyCode.JoystickButton7, GamepadButtons.ResolveXInput("Start"));
        }

        [TestCase("DPadUp", KeyCode.JoystickButton12)]
        [TestCase("DPadDown", KeyCode.JoystickButton13)]
        [TestCase("DPadLeft", KeyCode.JoystickButton14)]
        [TestCase("DPadRight", KeyCode.JoystickButton15)]
        public void DPad_IsButtonsInTheBrowser(string name, KeyCode expected)
        {
            Assert.AreEqual(expected, GamepadButtons.ResolveBrowser(name));
            Assert.AreEqual(KeyCode.None, GamepadButtons.ResolveXInput(name), "XInput reports the D-pad as an axis");
        }

        [TestCase("Unknown")]
        [TestCase("")]
        [TestCase(null)]
        public void UnknownName_ResolvesToNone(string name)
        {
            Assert.AreEqual(KeyCode.None, GamepadButtons.ResolveBrowser(name));
            Assert.AreEqual(KeyCode.None, GamepadButtons.ResolveXInput(name));
        }
    }
}
