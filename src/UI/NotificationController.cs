// Nightflow - Notification Controller
// Manages notification queue, display, and lifecycle

using UnityEngine.UIElements;
using System.Collections.Generic;

namespace Nightflow.UI
{
    /// <summary>
    /// Manages the notification toast queue: enqueue, display, and fade-out lifecycle.
    /// A message that is still on screen does not get a second pop-up: it shows the
    /// new value and stays for its full time again.
    /// </summary>
    public class NotificationController
    {
        private const int MaxVisible = 3;

        private struct NotificationData
        {
            public string Text;
            public string Value;
            public string StyleClass;
            public float Duration;
        }

        private class ActiveNotification
        {
            public string Text;
            public string StyleClass;
            public VisualElement Element;
            public Label ValueLabel;
            public IVisualElementScheduledItem FadeOut;
        }

        private float notificationDuration;
        private VisualElement notificationContainer;
        private Queue<NotificationData> pendingNotifications = new Queue<NotificationData>();
        private List<ActiveNotification> activeNotifications = new List<ActiveNotification>();

        public void Initialize(VisualElement root, float duration)
        {
            notificationDuration = duration;
            notificationContainer = root.Q<VisualElement>("notification-container");
        }

        public void Update()
        {
            // Remove expired notifications
            for (int i = activeNotifications.Count - 1; i >= 0; i--)
            {
                var notification = activeNotifications[i].Element;
                if (notification.resolvedStyle.opacity < 0.1f)
                {
                    notification.RemoveFromHierarchy();
                    activeNotifications.RemoveAt(i);
                }
            }

            while (pendingNotifications.Count > 0)
            {
                var data = pendingNotifications.Peek();
                var shown = activeNotifications.Find(n => n.Text == data.Text && n.StyleClass == data.StyleClass);
                if (shown == null && activeNotifications.Count >= MaxVisible) break;

                pendingNotifications.Dequeue();
                if (shown != null)
                    ShowAgain(shown, data);
                else
                    CreateNotificationElement(data);
            }
        }

        public void ShowNotification(string text, string value = null, string styleClass = null)
        {
            pendingNotifications.Enqueue(new NotificationData
            {
                Text = text,
                Value = value,
                StyleClass = styleClass,
                Duration = notificationDuration
            });
        }

        private void CreateNotificationElement(NotificationData data)
        {
            if (notificationContainer == null) return;

            var notification = new VisualElement();
            notification.AddToClassList("notification");

            if (!string.IsNullOrEmpty(data.StyleClass))
            {
                notification.AddToClassList(data.StyleClass);
            }

            var textLabel = new Label(data.Text);
            textLabel.AddToClassList("notification-text");
            notification.Add(textLabel);

            var valueLabel = new Label();
            valueLabel.AddToClassList("notification-value");
            SetValue(valueLabel, data.Value);
            notification.Add(valueLabel);

            notificationContainer.Add(notification);

            var fadeOut = notification.schedule.Execute(() =>
            {
                notification.style.opacity = 0f;
            }).StartingIn((long)(data.Duration * 1000));

            activeNotifications.Add(new ActiveNotification
            {
                Text = data.Text,
                StyleClass = data.StyleClass,
                Element = notification,
                ValueLabel = valueLabel,
                FadeOut = fadeOut
            });
        }

        private static void ShowAgain(ActiveNotification shown, NotificationData data)
        {
            SetValue(shown.ValueLabel, data.Value);
            shown.Element.style.opacity = 1f; // it may be fading out already
            shown.FadeOut.ExecuteLater((long)(data.Duration * 1000));
        }

        private static void SetValue(Label label, string value)
        {
            label.text = value;
            label.EnableInClassList("hidden", string.IsNullOrEmpty(value));
        }
    }
}
