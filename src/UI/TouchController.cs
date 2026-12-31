// Nightflow - Touch Controller
// Shows the driving buttons to players who have no keys

using UnityEngine;
using UnityEngine.UIElements;
using Nightflow.Components;
using Nightflow.Input;
using Nightflow.Save;

namespace Nightflow.UI
{
    /// <summary>
    /// Draws the buttons of TouchControls and tells it where they are. They are only on the
    /// screen for those who play with their fingers, and only while there is a car to drive.
    ///
    /// The driving buttons are no controls of UI Toolkit: they have to work for several
    /// fingers at once, and before the car moves in the same frame. In the menus the fingers
    /// belong to UI Toolkit; this only clears away what they leave behind.
    /// </summary>
    public sealed class TouchController
    {
        private const float Margin = 24f;           // units: how far a finger may miss a button
        private const float KmhPerMetrePerSecond = 3.6f;

        private static readonly (string Name, InputAction Action)[] Buttons =
        {
            ("touch-left", InputAction.SteerLeft),
            ("touch-right", InputAction.SteerRight),
            ("touch-brake", InputAction.Brake),
            ("touch-gas", InputAction.Accelerate),
            ("touch-handbrake", InputAction.Handbrake),
            ("touch-pause", InputAction.Pause)      // a control of UI Toolkit. Here only so that it does not take the wheel
        };

        private readonly VisualElement[] buttons = new VisualElement[Buttons.Length];
        private VisualElement root;
        private VisualElement controls;
        private VisualElement handbrake;
        private bool isTooFast;                     // for the handbrake
        private bool wasTouched;

        public void Initialize(VisualElement root)
        {
            this.root = root;
            controls = root.Q<VisualElement>("touch-controls");
            handbrake = root.Q<VisualElement>("touch-handbrake");
            for (int i = 0; i < Buttons.Length; i++)
                buttons[i] = root.Q<VisualElement>(Buttons[i].Name);
        }

        public void Update(in UIState state)
        {
            if (InputBindingManager.Instance != null && controls != null)
                Update(state, InputBindingManager.Instance.Touch, InputBindingManager.IsTouchUsed);
        }

        /// <param name="state">What the display shows.</param>
        /// <param name="touch">Gets the places of the buttons, and says which are held.</param>
        /// <param name="used">Whether the player uses the screen, not keys or a controller.</param>
        public void Update(in UIState state, TouchControls touch, bool used)
        {
            root.EnableInClassList("touch", used);
            if (wasTouched != touch.IsTouched)
                TakeTheMouseAway();
            wasTouched = touch.IsTouched;

            // Without a car to drive they keep their place, so that they are there at once
            bool shown = used && state.TakeoverAllowed;
            controls.EnableInClassList("hidden", !used);
            controls.EnableInClassList("invisible", !shown);
            // In the first frame after a menu the car does not listen yet. A thumb that is already on
            // the gas would begin too early then, and could not take the wheel before it was lifted
            touch.Shown = shown && !state.TakeoverNeedsRelease;
            if (!shown)
                return;

            // At speed it would only make the car spin. Its place belongs to the brake then: that is
            // what whoever presses it wants, or whoever just missed the brake
            float speed = state.SpeedKmh / KmhPerMetrePerSecond;
            if (speed < TutorialGuide.DriftAdviseSpeed)
                isTooFast = false;
            else if (speed > TutorialGuide.DriftMaxSpeed && !touch.IsHeld(InputAction.Handbrake))
                isTooFast = true;
            handbrake.EnableInClassList("waiting", isTooFast);

            touch.AnyTapDrives = state.AutopilotActive;

            float height = root.panel.visualTree.worldBound.height;
            touch.Margin = Margin / height;
            for (int i = 0; i < buttons.Length; i++)
            {
                Rect place = buttons[i].worldBound;
                if (isTooFast && Buttons[i].Action == InputAction.Brake)
                    place.xMin = handbrake.worldBound.xMin;
                else if (isTooFast && Buttons[i].Action == InputAction.Handbrake)
                    place = Rect.zero;
                touch.SetPlace(Buttons[i].Action, new Rect(
                    place.x / height, place.y / height, place.width / height, place.height / height));
                buttons[i].EnableInClassList("held", touch.IsHeld(Buttons[i].Action));
            }
        }

        /// <summary>
        /// To Unity a finger beside the buttons is a mouse as well, which stays where the finger was
        /// lifted. The button that is there in the next menu would look as if the mouse was over it.
        /// And a real mouse goes to the finger without a word to the button that it was over.
        /// </summary>
        private void TakeTheMouseAway()
        {
            var away = new Event { type = EventType.MouseLeaveWindow, mousePosition = -Vector2.one };
            using (MouseLeaveWindowEvent leave = MouseLeaveWindowEvent.GetPooled(away))
                root.panel.visualTree.SendEvent(leave);
        }
    }
}
