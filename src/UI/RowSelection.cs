// Nightflow - Row Selection
// Works a screen of rows with the keyboard or a gamepad: the settings, the high scores

using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;
using Nightflow.Components;
using Nightflow.Input;

namespace Nightflow.UI
{
    /// <summary>
    /// What the keys work on, on a screen with tabs at the top, buttons at the bottom and
    /// maybe a page of settings for each tab between them. Up and down lead from row to
    /// row, left and right change what is selected, Enter presses it. A white border shows
    /// it, as in the pause menu.
    ///
    /// Everything goes the way of the mouse: buttons are clicked, and sliders, switches
    /// and drop-downs get a new value. So whoever listens to them needs not know.
    /// </summary>
    public class RowSelection
    {
        private readonly VisualElement tabs;
        private readonly ScrollView pages;
        private readonly VisualElement buttons;

        private VisualElement row;
        private int column;                         // of the buttons in the row
        private KeyRepeat repeat;

        /// <param name="screen">Everything that can be clicked.</param>
        /// <param name="tabs">The row of tabs. The open one has the class "active".</param>
        /// <param name="pages">One child for each tab, with the rows of its settings. Those of the others have the class "hidden". May be null.</param>
        /// <param name="buttons">The last row.</param>
        public RowSelection(VisualElement screen, VisualElement tabs, ScrollView pages, VisualElement buttons)
        {
            this.tabs = tabs;
            this.pages = pages;
            this.buttons = buttons;
            SelectTabs();

            // Whoever goes on with the keys after a click means what they clicked on
            screen.RegisterCallback<PointerDownEvent>(press => SelectAt(press.target as VisualElement),
                TrickleDown.TrickleDown);
        }

        public void SelectTabs() => Select(tabs, OpenTab);

        public void SelectButtons() => Select(buttons, 0);

        /// <summary>One frame of the open screen.</summary>
        public void Use(in MenuKeys keys)
        {
            // Enter comes first, because it presses what the screen shows as selected
            if (keys.Confirm || keys.Step != 0)
            {
                repeat = default;       // another press is the end of a held key
                if (keys.Confirm ? Press() : Move(keys.Step))
                    PlaySound();
                return;
            }

            int change = repeat.Next(keys.Side, keys.HeldSide, keys.Seconds);
            if (change == 0 || (keys.Side == 0 && !(Control is Slider)))
                return;                 // only a slider has far to go
            if (Change(change) && keys.Side != 0)
                PlaySound();            // once: a held key would rattle
        }

        /// <summary>The click of such a screen. Others only need it for what this class does not hear, such as the list of a drop-down.</summary>
        public static void PlaySound() => Audio.AudioManager.PlayInterface(SoundEffect.MenuSelect, 0.6f);

        // The next three return whether they did something that should be heard

        /// <summary>Up or down.</summary>
        private bool Move(int step)
        {
            List<VisualElement> rows = Rows();
            VisualElement next = rows[(rows.IndexOf(row) + step + rows.Count) % rows.Count];
            bool fromKeyToKey = IsKeyRow(row) && IsKeyRow(next);
            Select(next, next == tabs ? OpenTab : fromKeyToKey ? column : 0);
            ScrollTo(next);
            return true;
        }

        /// <summary>Left or right.</summary>
        private bool Change(int side)
        {
            if (BringBack())
                return true;

            switch (Control)
            {
                case Slider slider: return Set(slider, Next(slider, side));
                case Toggle toggle: return Set(toggle, side > 0);
                case DropdownField choice: return Choose(choice, Mathf.Clamp(choice.index + side, 0, choice.choices.Count - 1));
            }

            int count = Controls(row).Count;
            int next = row == tabs ? (column + side + count) % count : Mathf.Clamp(column + side, 0, count - 1);
            if (next == column)
                return false;
            Select(row, next);
            if (row == tabs)
                Click((Button)Control);
            return true;
        }

        /// <summary>Enter.</summary>
        private bool Press()
        {
            if (BringBack())
                return true;

            switch (Control)
            {
                case Toggle toggle: return Set(toggle, !toggle.value);
                case DropdownField choice: return Choose(choice, (choice.index + 1) % choice.choices.Count);
                case Button button when row != tabs || column != OpenTab:
                    Click(button);
                    return row != buttons;  // those close the screen, and that has a sound of its own
                default: return false;      // a slider, or the tab that is open
            }
        }

        #region Selection

        private VisualElement Control => Controls(row)[column];

        private int OpenTab => Controls(tabs).FindIndex(tab => tab.ClassListContains("active"));

        /// <summary>What can be selected now, from top to bottom.</summary>
        private List<VisualElement> Rows()
        {
            var rows = new List<VisualElement> { tabs };
            // Without headings, and without settings that this platform does not have
            if (pages != null)
                rows.AddRange(pages.Children().First(page => !page.ClassListContains("hidden")).Children()
                    .Where(child => child.resolvedStyle.display != DisplayStyle.None && Controls(child).Count > 0));
            rows.Add(buttons);
            return rows;
        }

        /// <summary>What there is to use in a row: one setting, or some buttons.</summary>
        private static List<VisualElement> Controls(VisualElement row)
        {
            return row.Query().Where(part => part is Button || part is Slider || part is Toggle || part is DropdownField).ToList();
        }

        private static bool IsKeyRow(VisualElement row) => row.ClassListContains("binding-row");

        private void Select(VisualElement newRow, int newColumn)
        {
            if (row != null)
                Marked.RemoveFromClassList("selected");
            row = newRow;
            column = newColumn;
            Marked.AddToClassList("selected");
        }

        /// <summary>What gets the white border: a button, or the whole row of any other setting, with its name.</summary>
        private VisualElement Marked => Control is Button ? Control : row;

        private void SelectAt(VisualElement place)
        {
            VisualElement pressed = Rows().Find(candidate => IsIn(candidate, place));
            if (pressed == null)
                return;

            int control = Controls(pressed).FindIndex(candidate => IsIn(candidate, place));
            if (control < 0 && (pressed == tabs || pressed == buttons))
                return;                 // between buttons is nothing, but in a row is the name of its setting
            Select(pressed, Mathf.Max(control, 0));
            if (pressed != buttons)
                PlaySound();            // as with the keys: those close the screen
        }

        private static bool IsIn(VisualElement whole, VisualElement part) => whole == part || whole.Contains(part);

        /// <summary>
        /// The mouse wheel can leave what is selected out of sight. Then Enter, left and
        /// right only show it again: Enter must not press what nobody sees, least of all
        /// RESET TO DEFAULTS.
        /// </summary>
        private bool BringBack()
        {
            if (row == tabs || row == buttons || pages.contentViewport.worldBound.Contains(row.worldBound.center))
                return false;
            ScrollTo(row);
            return true;
        }

        private void ScrollTo(VisualElement target)
        {
            if (target == tabs || target == buttons)
                return;     // they always show

            // With the heading above it. One that is left out has its place at the top of the page
            int place = target.parent.IndexOf(target);
            if (place > 0 && target.parent[place - 1] is Label heading && heading.resolvedStyle.display != DisplayStyle.None)
                pages.ScrollTo(heading);
            pages.ScrollTo(target);
        }

        #endregion

        #region Values

        private static bool Set<T>(BaseField<T> field, T value)
        {
            if (EqualityComparer<T>.Default.Equals(field.value, value))
                return false;
            field.value = value;
            return true;
        }

        private static bool Choose(DropdownField field, int index) => Set(field, field.choices[index]);

        /// <summary>The next full step of a slider: 5 %, or 0.1 where it goes up to 2, because that label shows no less.</summary>
        private static float Next(Slider slider, int side)
        {
            float step = slider.highValue > 1f ? 0.1f : 0.05f;
            float steps = slider.value / step;
            float next = side > 0 ? Mathf.Floor(steps + 0.01f) + 1f : Mathf.Ceil(steps - 0.01f) - 1f;
            return Mathf.Clamp(next * step, slider.lowValue, slider.highValue);
        }

        /// <summary>What a click does, for all who listen to the button, and with the look of a pressed button.</summary>
        private static void Click(Button button)
        {
            using (NavigationSubmitEvent submit = NavigationSubmitEvent.GetPooled())
            {
                submit.target = button;
                button.SendEvent(submit);
            }
        }

        #endregion
    }
}
