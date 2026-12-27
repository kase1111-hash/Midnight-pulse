// Nightflow - Notification Tests
// The pop-ups on the HUD: one for each message, however often it comes

using NUnit.Framework;
using UnityEngine.UIElements;
using Nightflow.UI;

namespace Nightflow.Tests
{
    [TestFixture]
    public class NotificationTests
    {
        private VisualElement container;
        private NotificationController notifications;

        [SetUp]
        public void SetUp()
        {
            var root = new VisualElement();
            container = new VisualElement { name = "notification-container" };
            root.Add(container);
            notifications = new NotificationController();
            notifications.Initialize(root, 2f);
        }

        private void Show(string text, string value = null, string styleClass = null)
        {
            notifications.ShowNotification(text, value, styleClass);
            notifications.Update();
        }

        private string Text(int popup) => container[popup].Q<Label>(className: "notification-text").text;
        private string Value(int popup) => container[popup].Q<Label>(className: "notification-value").text;

        [Test]
        public void SameMessage_OnScreen_ShowsTheNewValue()
        {
            Show("BONUS", "+50", "bonus");
            Show("BONUS", "+80", "bonus");
            Show("BONUS", "+120", "bonus");

            Assert.AreEqual(1, container.childCount);
            Assert.AreEqual("+120", Value(0));
        }

        [Test]
        public void SameMessage_TwiceInOneFrame_IsOnePopup()
        {
            notifications.ShowNotification("BONUS", "+50");
            notifications.ShowNotification("BONUS", "+80");
            notifications.Update();

            Assert.AreEqual(1, container.childCount);
            Assert.AreEqual("+80", Value(0));
        }

        [Test]
        public void SameMessage_WhileFadingOut_IsFullyVisibleAgain()
        {
            Show("MULTIPLIER UP!");
            container[0].style.opacity = 0.5f;
            Show("MULTIPLIER UP!");

            Assert.AreEqual(1, container.childCount);
            Assert.AreEqual(1f, container[0].style.opacity.value);
        }

        [Test]
        public void OtherMessages_GetTheirOwnPopup_ThreeAtMost()
        {
            Show("A");
            Show("B");
            Show("B", null, "danger");
            Show("C");
            Assert.AreEqual(3, container.childCount);
            Assert.IsTrue(container[2].ClassListContains("danger"));

            container[0].style.opacity = 0f; // faded out: room for the next one
            notifications.Update();

            Assert.AreEqual(3, container.childCount);
            Assert.AreEqual("C", Text(2));
        }

        [Test]
        public void Value_TakesNoRoom_WhenThereIsNone()
        {
            Show("PLAIN");
            var value = container[0].Q<Label>(className: "notification-value");
            Assert.IsTrue(value.ClassListContains("hidden"));

            Show("PLAIN", "5");
            Assert.IsFalse(value.ClassListContains("hidden"));
        }
    }
}
