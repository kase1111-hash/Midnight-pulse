// Nightflow - Menu Tests, Phones
// The display, the menus and the driving buttons on small screens, as Unity lays them
// out in the windows that browsers have on phones and tablets

using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using Unity.Entities;
using UnityEngine;
using UnityEngine.UIElements;
using Nightflow.Components;
using Nightflow.Input;
using Nightflow.Systems;
using Nightflow.Tags;
using Nightflow.UI;

namespace Nightflow.Tests
{
    public partial class MenuTests
    {
        #region Phones

        private const float Fingertip = 44f;            // CSS pixels, or in the smallest windows ...
        private const float FingertipUnits = 56f;       // ... units of the display
        private const float SmallestLetters = 11f;
        private const float SmallestLettersUnits = 14f;
        private const float RealPixels = 1.5f;          // of a CSS pixel: the page draws no more

        private const BindingFlags Hidden = BindingFlags.Static | BindingFlags.Instance | BindingFlags.NonPublic;
        private static readonly PropertyInfo InputInUse = typeof(InputBindingManager).GetProperty("Instance");

        /// <summary>
        /// What browsers leave for a page, in CSS pixels: small and large phones, in both
        /// directions and in full screen, phones that unfold, tablets.
        /// </summary>
        private static readonly Vector2Int[] PhoneWindows =
        {
            new Vector2Int(640, 288), new Vector2Int(667, 290), new Vector2Int(750, 340), new Vector2Int(844, 390),
            new Vector2Int(915, 412), new Vector2Int(932, 430),
            new Vector2Int(320, 480), new Vector2Int(360, 560), new Vector2Int(390, 664), new Vector2Int(360, 800),
            new Vector2Int(412, 915), new Vector2Int(430, 932),
            new Vector2Int(673, 700), new Vector2Int(852, 760), new Vector2Int(829, 690),
            new Vector2Int(820, 1180), new Vector2Int(1180, 820), new Vector2Int(1133, 620), new Vector2Int(1366, 1024)
        };

        /// <summary>... and windows with too little room for letters of the usual size: half of a screen, beside another app.</summary>
        private static readonly Vector2Int[] SmallestWindows =
        {
            new Vector2Int(412, 364), new Vector2Int(450, 332), new Vector2Int(667, 240), new Vector2Int(280, 653)
        };

        private static IEnumerable<Vector2Int> AllWindows => PhoneWindows.Concat(SmallestWindows);

        private static readonly (string Button, Save.InputAction Action)[] DrivingButtons =
        {
            ("touch-left", Save.InputAction.SteerLeft), ("touch-right", Save.InputAction.SteerRight),
            ("touch-gas", Save.InputAction.Accelerate), ("touch-brake", Save.InputAction.Brake),
            ("touch-handbrake", Save.InputAction.Handbrake)
        };

        private static readonly Vector2Int APhone = new Vector2Int(750, 340);
        private static readonly Vector2Int Regular = new Vector2Int(1529, 860);     // as NightflowSetupWizard makes it

        private InputBindingManager input;
        private PhoneLayout phone;
        private TouchController buttons;
        private HUDController display;
        private float cssPixels;                        // of a unit of the display

        [TearDown]
        public void PutPhoneAway()
        {
            InputInUse.SetValue(null, null);
        }

        /// <summary>From here on the game is on a phone whose window has this size, for a player who uses their fingers.</summary>
        private void HoldPhone(Vector2Int window)
        {
            input = screen.AddComponent<InputBindingManager>();     // a test does not start it
            typeof(InputBindingManager).GetMethod("InitializeBindings", Hidden).Invoke(input, null);
            InputInUse.SetValue(null, input);
            UseNow(Save.InputMode.Touch);

            // As in every browser
            root.Q("menu-item-4").style.display = root.Q("quit-button").style.display = DisplayStyle.None;
            root.Q("toggle-fullscreen").parent.style.display = root.Q("toggle-vsync").parent.style.display = DisplayStyle.None;

            settings.referenceResolution = Regular;
            phone = new PhoneLayout();
            phone.Initialize(root, settings);
            buttons = new TouchController();
            buttons.Initialize(root);
            display = new HUDController();
            display.Initialize(root, 10f, 0.3f, 2f, new[] { 100f, 160f, 220f, 280f, 340f }, null);
            Turn(window);
        }

        private void Turn(Vector2Int window, float realPixels = RealPixels)
        {
            phone.Update(true, Mathf.RoundToInt(window.x * realPixels), Mathf.RoundToInt(window.y * realPixels), realPixels);
            float units = settings.referenceResolution.y;
            cssPixels = window.y / units;
            root.style.width = window.x / cssPixels;
            root.style.height = units;
            SizeWindow();
            Enlarge(cssPixels * realPixels);
        }

        private void UseNow(Save.InputMode mode)
        {
            typeof(InputBindingManager).GetField("detectedInputMode", Hidden).SetValue(input, mode);
        }

        /// <summary>What the display shows, and with it the buttons.</summary>
        private void Display(UIState state)
        {
            for (int i = 0; i < 3; i++)     // the places of the buttons are known one frame later
            {
                display.Update(state, 1f);
                buttons.Update(state);
                menu.UpdateOverlays(state);
                At(Vector2.zero);
            }
        }

        private void DriveOnAPhone(Vector2Int window, UIState state)
        {
            OpenGame(new GameState { PlayerControlActive = true });
            HoldPhone(window);
            Display(state);
        }

        private static bool IsOnScreen(VisualElement part)
        {
            for (VisualElement each = part; each != null; each = each.hierarchy.parent)
            {
                if (each.resolvedStyle.display == DisplayStyle.None || each.resolvedStyle.visibility == Visibility.Hidden ||
                    each.resolvedStyle.opacity < 0.01f)
                    return false;
            }
            return part.worldBound.height > 0f;
        }

        private List<VisualElement> OnScreen(System.Func<VisualElement, bool> kind)
        {
            return root.Query().ToList().Where(part => kind(part) && IsOnScreen(part)).ToList();
        }

        private static bool TakesAFinger(VisualElement part)
        {
            return (part is Button || part is Toggle || part is Slider || part is DropdownField ||
                    part.ClassListContains("mode-card") || part.ClassListContains("touch-button")) &&
                   part.GetFirstAncestorOfType<Scroller>() == null;     // a finger pulls the page itself
        }

        /// <summary>The part of it that is not scrolled out of the list that it is in.</summary>
        private static Rect Visible(VisualElement part)
        {
            Rect place = part.worldBound;
            Rect list = part.GetFirstAncestorOfType<ScrollView>()?.contentViewport.worldBound ?? place;
            return Rect.MinMaxRect(place.xMin, Mathf.Max(place.yMin, list.yMin), place.xMax,
                Mathf.Max(Mathf.Max(place.yMin, list.yMin), Mathf.Min(place.yMax, list.yMax)));
        }

        private void AssertInsideTheWindow(VisualElement part)
        {
            Rect place = Visible(part), window = root.worldBound;
            if (place.height <= 0f)
                return;     // further down on the page
            Assert.IsTrue(place.xMin >= window.xMin - 0.5f && place.xMax <= window.xMax + 0.5f &&
                          place.yMin >= window.yMin - 0.5f && place.yMax <= window.yMax + 0.5f, $"{part.name} {place} {window}");
        }

        private static void AssertApart(List<VisualElement> parts)
        {
            for (int i = 0; i < parts.Count; i++)
            {
                for (int j = i + 1; j < parts.Count; j++)
                {
                    Rect one = Visible(parts[i]), other = Visible(parts[j]);
                    float wide = Mathf.Min(one.xMax, other.xMax) - Mathf.Max(one.xMin, other.xMin);
                    float high = Mathf.Min(one.yMax, other.yMax) - Mathf.Max(one.yMin, other.yMin);
                    Assert.IsFalse(wide > 0.5f && high > 0.5f, $"{parts[i].name} {one} and {parts[j].name} {other}");
                }
            }
        }

        private void AssertReadable()
        {
            foreach (TextElement part in OnScreen(part => part is TextElement text && !string.IsNullOrEmpty(text.text)).Cast<TextElement>())
            {
                string which = $"{part.name} '{part.text}'";
                AssertInsideTheWindow(part);
                float least = Mathf.Min(SmallestLetters, SmallestLettersUnits * cssPixels);
                Assert.GreaterOrEqual(part.resolvedStyle.fontSize * cssPixels, least - 0.1f, which);
                if (part.resolvedStyle.whiteSpace == WhiteSpace.NoWrap)
                {
                    float needed = part.MeasureTextSize(part.text, 0f, VisualElement.MeasureMode.Undefined,
                        0f, VisualElement.MeasureMode.Undefined).x;
                    Assert.LessOrEqual(needed, part.contentRect.width + 1.5f, which);
                }
            }
        }

        private void AssertAFingerCanPressAll()
        {
            List<VisualElement> all = OnScreen(TakesAFinger);
            Assert.IsNotEmpty(all);
            foreach (VisualElement part in all)
            {
                // Beside a setting is nothing else that a finger could hit
                bool setting = part.GetFirstAncestorOfType<ScrollView>() != null;
                float least = Mathf.Min(Fingertip, FingertipUnits * cssPixels) * (setting ? 0.85f : 1f);
                float rounding = 1f / RealPixels + 0.01f;
                Assert.GreaterOrEqual(part.worldBound.width * cssPixels, least - rounding, $"width of {part.name}");
                Assert.GreaterOrEqual(part.worldBound.height * cssPixels, least - rounding, $"height of {part.name}");
                AssertInsideTheWindow(part);
            }
            AssertApart(all);
        }

        // ------------------------------------------------------------ Menus

        [Test]
        public void Phone_EveryMenuFits_WithButtonsForFingers(
            [Values(MenuState.MainMenu, MenuState.ModeSelect, MenuState.Leaderboard, MenuState.Credits, MenuState.Pause)] MenuState open,
            [ValueSource(nameof(AllWindows))] Vector2Int window)
        {
            SaveRuns(nightflow: 7, redline: 3);
            OpenGame(new GameState { CurrentMenu = open });
            HoldPhone(window);
            Display(new UIState { ShowMainMenuItems = true, AutopilotActive = true });

            AssertAFingerCanPressAll();
            AssertReadable();
            Assert.IsFalse(IsOnScreen(root.Q("score-container")), "nothing of the display behind it");
            Assert.IsFalse(IsOnScreen(root.Q("touch-controls")));
        }

        [Test]
        public void Phone_EverySettingFits_WithControlsForFingers([Values(0, 1, 2, 3)] int tab,
            [ValueSource(nameof(AllWindows))] Vector2Int window)
        {
            OpenSettings(tab);
            HoldPhone(window);
            Display(new UIState { AutopilotActive = true });

            AssertAFingerCanPressAll();
            AssertReadable();
            // Pulling a page that starts under the finger with a slider would move the slider
            var page = root.Q<ScrollView>("settings-content");
            bool scrolls = IsOnScreen(page.verticalScroller);
            Assert.IsFalse(scrolls && (window.y > 480 || root.ClassListContains("short")), $"{page.contentContainer.layout.height} units in {page.contentViewport.layout.height}");
        }

        /// <summary>An open list is not part of the document, and is laid out by the style sheets of the panel.</summary>
        [Test]
        public void Phone_EveryEntryOfAListCanBePressed([Values("dropdown-quality", "dropdown-speed-unit")] string name,
            [ValueSource(nameof(AllWindows))] Vector2Int window)
        {
            OpenSettings(System.Array.FindIndex(SettingsOnTabs, settings => settings.Contains(name)));
            HoldPhone(window);
            Display(new UIState());
            var field = root.Q<DropdownField>(name);
            VisualElement list = OpenList(field);
            Rect inside = list.Q<ScrollView>().contentViewport.worldBound;

            Assert.AreEqual(field.choices.Count, Entries(list).Count);
            foreach (VisualElement entry in Entries(list))
            {
                Rect place = entry.worldBound;
                string which = $"{entry.Q<Label>().text} {place} in {inside}";
                Assert.GreaterOrEqual(place.height * cssPixels, Mathf.Min(Fingertip, FingertipUnits * cssPixels) * 0.85f - 0.5f, which);
                Assert.IsTrue(place.yMin >= inside.yMin - 0.5f && place.yMax <= inside.yMax + 0.5f, which);
                AssertInsideTheWindow(entry);
            }
        }

        /// <summary>Held sideways, two buttons stand side by side. Down on RESUME led to RESTART beside it, not to SETTINGS below it.</summary>
        [Test]
        public void Phone_KeysLeadToTheNextButton_InThatDirection(
            [Values(MenuState.MainMenu, MenuState.Pause, MenuState.None)] MenuState open, [Values] bool sideways)
        {
            if (open == MenuState.MainMenu)
                OpenMainMenu();
            else if (open == MenuState.Pause)
                OpenGame(new GameState { CurrentMenu = open });
            else
                OpenGameOver();
            HoldPhone(sideways ? APhone : new Vector2Int(APhone.y, APhone.x));
            for (int i = 0; i < 30; i++)
                NextFrame();    // the crash summary does not listen at once
            UseNow(Save.InputMode.Gamepad);
            void Press(int step, int side)
            {
                NextFrame(step, side);
                NextFrame();
                Display(world.EntityManager.GetComponentData<UIState>(ui));
            }
            string Button() => open == MenuState.MainMenu ? $"menu-item-{SelectedItem()}" : Selected().Single();
            Vector2 Where() => Place(Button()).center;

            Press(0, 0);
            string start = Button();
            Vector2 before = Where();
            Press(1, 0);
            bool oneRow = sideways && open == MenuState.None;
            Assert.AreEqual((!oneRow, oneRow), (Where().y > before.y + 1f, Where().x > before.x + 1f), $"down: {start}, {Button()}");
            Press(-1, 0);
            Assert.AreEqual(start, Button(), "and back");

            Press(0, -1);
            Assert.AreEqual(start, Button(), "nothing is to the left of it");
            Press(0, 1);
            Assert.AreEqual((sideways, false), (Where().x > before.x + 1f, Mathf.Abs(Where().y - before.y) > 1f), $"right: {start}, {Button()}");
            string beside = Button();
            Press(0, 1);
            Assert.AreEqual(beside, Button(), "nor to the right of that");
            Press(0, -1);
            Assert.AreEqual(start, Button(), "and back");
        }

        /// <summary>Held sideways, the heading INPUT OPTIONS is left out. The list jumped to its top on the way past it.</summary>
        [Test]
        public void Phone_SettingsStandStill_WhileTheNextOneShows([Values(1, -1)] int step)
        {
            OpenSettings();
            HoldPhone(APhone);
            UseNow(Save.InputMode.Gamepad);
            Display(new UIState());
            var list = root.Q<ScrollView>("settings-content");
            // Places are rounded to real pixels
            bool Shows(VisualElement part) => part.worldBound.yMin > list.contentViewport.worldBound.yMin - 0.5f &&
                                              part.worldBound.yMax < list.contentViewport.worldBound.yMax + 0.5f;
            IEnumerable<string> rows = SettingsOnTabs[0];
            if (step < 0)
            {
                NextFrame(step);    // past APPLY
                rows = rows.Reverse();
            }

            int still = 0, moved = 0;
            foreach (string name in rows)
            {
                VisualElement control = root.Q(name);
                VisualElement row = control.parent.ClassListContains("tab-content") ? control : control.parent;
                int place = row.parent.IndexOf(row);
                bool shows = Shows(row) && !(place > 0 && row.parent[place - 1] is Label heading && IsOnScreen(heading) && !Shows(heading));
                float before = list.scrollOffset.y;

                NextFrame(step);
                CollectionAssert.AreEqual(new[] { name }, Selected());
                Assert.IsTrue(Shows(row), name);
                if (shows)
                {
                    still++;
                    Assert.AreEqual(before, list.scrollOffset.y, 0.01f, name);
                }
                else
                {
                    moved++;
                }
            }
            Assert.Greater(still, 5);
            Assert.Greater(moved, 0);
        }

        [Test]
        public void Phone_GameOverFits([ValueSource(nameof(AllWindows))] Vector2Int window)
        {
            var summary = world.EntityManager.CreateEntity();
            world.EntityManager.AddComponentData(summary, new ScoreSummaryDisplay
            {
                FinalScore = 1234567, TotalDistance = 123450, MaxSpeed = 345, ClosePasses = 140, HazardsDodged = 60,
                IsNewHighScore = true, EndReason = CrashReason.VehicleCollision
            });
            OpenGameOver();
            HoldPhone(window);
            Display(new UIState());

            AssertAFingerCanPressAll();
            AssertReadable();
        }

        /// <summary>The first press of a finger closes TAP TO START, and the next one presses an item.</summary>
        [Test]
        public void Phone_IsStartedWithTaps()
        {
            world.EntityManager.AddComponentData(world.EntityManager.CreateEntity(), new MainMenuState { ItemCount = 5 });
            OpenGame(new GameState { CurrentMenu = MenuState.MainMenu });
            HoldPhone(APhone);
            Show(pressStart: true);
            Assert.AreEqual("TAP TO START", root.Q<Label>("press-start-text").text);

            NextFrame();
            Assert.IsFalse(IsStarted());
            Hold(root.worldBound.center);
            NextFrame();
            Assert.IsTrue(IsStarted());
            Hold();

            Show(list: true);
            Tap("menu-item-0");
            NextFrame();
            Assert.AreEqual(MenuState.ModeSelect, Game.CurrentMenu);
            Tap("mode-start");
            NextFrame();
            Assert.AreEqual(MenuState.None, Game.CurrentMenu);
        }

        /// <summary>To Unity a finger beside the buttons is a mouse as well. What came to the place of that tap looked as if it was selected.</summary>
        [Test]
        public void Phone_TapLeavesNoMouseBehind()
        {
            OpenGame(new GameState { CurrentMenu = MenuState.MainMenu });
            HoldPhone(APhone);
            var open = new UIState { ShowMainMenuItems = true };
            Display(open);
            Vector2 place = Place("menu-item-1").center;
            Hold(place);
            Display(new UIState { ShowPressStart = true });
            Tap(place);
            Display(open);
            Assert.IsTrue(IsMouseOver("menu-item-1"), "in the frame of the tap");

            Hold();
            Display(open);
            Assert.IsFalse(IsMouseOver("menu-item-1"));
        }

        /// <summary>
        /// Unity moves the mouse to a finger, but does not tell what the mouse was over: on a laptop
        /// with a touch screen that looked as if it was selected from then on.
        /// </summary>
        [Test]
        public void Finger_TakesTheMouseAway_FromWhatItWasOver()
        {
            OpenGame(new GameState { CurrentMenu = MenuState.MainMenu });
            HoldPhone(APhone);
            var open = new UIState { ShowMainMenuItems = true };
            Display(open);
            PointAt(Place("menu-item-1").center);
            Assert.IsTrue(IsMouseOver("menu-item-1"));

            Vector2 beside = Vector2.one;
            Hold(beside);
            Display(open);
            Tap(beside);
            Assert.IsFalse(IsMouseOver("menu-item-1"), "while the finger is there");

            Hold();
            Display(open);
            Assert.IsFalse(IsMouseOver("menu-item-1"), "afterwards");
        }

        /// <summary>
        /// The list opens under the finger, and Unity never tells the field that the finger has
        /// left it. It stayed lit until the next tap.
        /// </summary>
        [Test]
        public void Phone_FieldIsNotLit_ByTheFingerThatOpensItsList()
        {
            OpenSettings(System.Array.FindIndex(SettingsOnTabs, settings => settings.Contains("dropdown-quality")));
            HoldPhone(APhone);
            Display(new UIState());
            SizeWindow();
            VisualElement field = root.Q("dropdown-quality").Q(className: "unity-base-popup-field__input");
            Color usual = field.resolvedStyle.backgroundColor;

            Vector2 place = Place("dropdown-quality").center;
            Hold(place);
            Display(new UIState());
            using (PointerDownEvent down = PointerDownEvent.GetPooled(new Touch { position = place, tapCount = 1 }))
                root.panel.visualTree.SendEvent(down);
            At(Vector2.zero);
            Assert.IsTrue(IsMouseOver("dropdown-quality"));
            Assert.AreEqual(usual, field.resolvedStyle.backgroundColor);
        }

        private bool IsMouseOver(string name)
        {
            const int hover = 2;
            Assert.IsTrue(IsOnScreen(root.Q(name)));
            return ((int)typeof(VisualElement).GetProperty("pseudoStates", Hidden).GetValue(root.Q(name)) & hover) != 0;
        }

        private bool IsStarted()
        {
            using var query = world.EntityManager.CreateEntityQuery(typeof(MainMenuState));
            return query.GetSingleton<MainMenuState>().InputReceived;
        }

        [Test]
        public void Phone_WordsAreForFingers_AndForKeysOnceOneIsPressed()
        {
            OpenSettings();
            HoldPhone(APhone);
            Display(new UIState());
            CollectionAssert.IsNotEmpty(OnScreen(part => part.ClassListContains("for-fingers")));
            CollectionAssert.IsEmpty(OnScreen(part => part.ClassListContains("for-keys")));
            NextFrame(step: 1);
            CollectionAssert.AreEqual(new[] { "slider-sensitivity" }, Selected(), "nothing to select before it");

            UseNow(Save.InputMode.Gamepad);
            Display(new UIState());
            CollectionAssert.IsEmpty(OnScreen(part => part.ClassListContains("for-fingers")));
            CollectionAssert.IsNotEmpty(OnScreen(part => part.ClassListContains("for-keys")));
        }

        // ------------------------------------------------------------ Driving

        /// <summary>One finger that comes down here, or none. In units of the display.</summary>
        private string Hold(Vector2? place = null)
        {
            const float frameTime = 1f / 60f;
            Vector2 window = root.worldBound.size;
            var touches = new List<Touch>();
            input.Touch.Read(touches.ToArray(), 0, window, frameTime);
            if (place is Vector2 at)
                touches.Add(new Touch { position = new Vector2(at.x, window.y - at.y), phase = TouchPhase.Began });
            input.Touch.Read(touches.ToArray(), touches.Count, window, frameTime);
            return string.Join(" ", DrivingButtons.Select(button => button.Action).Where(input.Touch.IsHeld));
        }

        /// <summary>A finger presses this, for Unity's own controls.</summary>
        private void Tap(string name)
        {
            At(Vector2.zero);
            Tap(root.Q(name).worldBound.center);
        }

        private void Tap(Vector2 place)
        {
            var finger = new Touch { position = place, phase = TouchPhase.Began, tapCount = 1 };
            using (PointerDownEvent down = PointerDownEvent.GetPooled(finger))
                root.panel.visualTree.SendEvent(down);
            finger.phase = TouchPhase.Ended;
            using (PointerUpEvent up = PointerUpEvent.GetPooled(finger))
                root.panel.visualTree.SendEvent(up);
            At(Vector2.zero);
        }

        private static readonly string[] AlwaysThere =
            { "score-container", "multiplier-container", "damage-indicator", "drive-panel", "touch-pause" };
        private static readonly string[] Signs =
            { "warning-indicator", "tutorial-hint", "autopilot-indicator", "boost-indicator", "emergency-behind", "pop-up" };

        private static readonly UIState Slow = new UIState
        {
            TakeoverAllowed = true, EmergencyDistance = float.MaxValue, SpeedKmh = 105f, Score = 1234567f, Multiplier = 12.5f,
            DistanceKm = 123.45f, DamageTotal = 0.9f, WarningPriority = 2, WarningFlash = true     // CRITICAL DAMAGE is the longest
        };

        /// <summary>
        /// Whatever the display says, it says it beside the buttons and not over another
        /// display. The line with the frame rate moves everything down.
        /// </summary>
        [Test]
        public void Phone_DisplayAndButtonsAreApart([ValueSource(nameof(AllWindows))] Vector2Int window,
            [Values("a warning", "a siren", "the autopilot")] string and, [Values] bool frameRate)
        {
            UIState state = Slow;
            string sign = and == "a warning" ? "warning-indicator" : and == "a siren" ? "emergency-behind" : "autopilot-indicator";
            if (and == "a siren")
                (state.EmergencyDistance, state.WarningPriority) = (40f, 3);
            bool autopilot = state.AutopilotActive = and == "the autopilot";
            state.SpeedTier = autopilot ? 2 : 0;    // BOOST is beside its sign
            DriveOnAPhone(window, state);
            root.Q("perf-panel").EnableInClassList("hidden", !frameRate);
            var popUps = new NotificationController();
            popUps.Initialize(root, 2f);
            popUps.ShowNotification("MULTIPLIER UP!", null, "bonus");
            popUps.Update();
            root.Q("notification-container")[0].name = "pop-up";

            foreach (TutorialHint hint in System.Enum.GetValues(typeof(TutorialHint)))
            {
                string Words(string line) => (string)typeof(TutorialController).GetMethod(line, Hidden).Invoke(null, new object[] { hint });
                root.Q("tutorial-hint").EnableInClassList("hidden", autopilot || hint == TutorialHint.None);
                root.Q<Label>("tutorial-title").text = Words("Title");
                root.Q<Label>("tutorial-detail").text = Words("Detail");
                At(Vector2.zero);

                List<VisualElement> boxes = OnScreen(part => AlwaysThere.Contains(part.name) || Signs.Contains(part.name) ||
                    part.ClassListContains("touch-button"));
                string[] names = boxes.Select(box => box.name).ToArray();
                CollectionAssert.IsSubsetOf(AlwaysThere.Append(sign).Append("pop-up").Concat(DrivingButtons.Select(button => button.Button)), names);
                Assert.AreEqual(!autopilot && hint != TutorialHint.None, names.Contains("tutorial-hint"));
                Assert.AreEqual(and != "a siren" || !root.ClassListContains("small"), names.Contains("warning-indicator"));
                boxes.ForEach(AssertInsideTheWindow);
                AssertApart(boxes);
                AssertReadable();
            }

            // The boxes below the line may reach into it, but no letter does. What has no
            // room in the line itself is cut off, but not the first three
            VisualElement line = root.Q("perf-panel");
            Assert.AreEqual(frameRate, IsOnScreen(line));
            foreach (TextElement part in OnScreen(part => part is TextElement && frameRate).Cast<TextElement>())
            {
                if (!line.Contains(part))
                    Assert.GreaterOrEqual(part.worldBound.center.y - 0.37f * part.resolvedStyle.fontSize, line.worldBound.yMax, part.name);
                else if (new[] { "perf-fps", "perf-frametime", "perf-minmax" }.Contains(part.name))
                    Assert.LessOrEqual(part.worldBound.yMax, line.worldBound.yMax + 0.5f, part.name);
            }
        }

        /// <summary>In whole pixels, two of them were wider than their place in some windows, and stood in one column.</summary>
        [Test]
        public void Phone_CornersOfTheCarStandTwoByTwo_InTheirBox([Values(1f, 1.25f, 1.5f)] float realPixels)
        {
            DriveOnAPhone(APhone, Slow);
            for (int size = 288; size <= 860; size += 11)
            {
                foreach (Vector2Int window in new[] { new Vector2Int(size * 2, size), new Vector2Int(size, size * 3 / 2) })
                {
                    Turn(window, realPixels);
                    At(Vector2.zero);
                    Rect[] corners = new[] { "front-left", "front-right", "rear-left", "rear-right" }.Select(name => Place("damage-" + name)).ToArray();
                    Rect box = Place("damage-indicator");
                    Assert.IsTrue(corners[0].yMin == corners[1].yMin && corners[2].yMin == corners[3].yMin &&
                                  corners[0].xMax < corners[1].xMin && corners[0].yMax < corners[2].yMin &&
                                  corners[3].yMax < box.yMax && corners[3].xMax < box.xMax, $"{window} {string.Join(" ", corners)} in {box}");
                }
            }
        }

        [Test]
        public void Phone_ButtonsAreLargeEnough_AndLeaveTheCarFree([ValueSource(nameof(AllWindows))] Vector2Int window)
        {
            DriveOnAPhone(window, Slow);
            AssertAFingerCanPressAll();

            // The camera has it between three and four fifths of the height, a fifth of that wide,
            // and everything gets smaller towards the middle where the view is higher
            Rect whole = root.worldBound;
            float size = Mathf.Tan(0.5f * 55f * Mathf.Deg2Rad) /
                         Mathf.Tan(0.5f * Rendering.CameraSyncBridge.FieldOfView(55f, whole.width / whole.height) * Mathf.Deg2Rad);
            var car = Rect.MinMaxRect(
                whole.center.x - 0.11f * size * whole.height, whole.center.y + 0.1f * size * whole.height,
                whole.center.x + 0.11f * size * whole.height, whole.center.y + 0.31f * size * whole.height);
            foreach (VisualElement button in OnScreen(TakesAFinger))
                Assert.IsFalse(button.worldBound.Overlaps(car), $"{button.name} {button.worldBound} {car}");
        }

        /// <summary>To a thumb each of the two groups is one control: it slides from button to button.</summary>
        [Test]
        public void Phone_ArrowsAreSideBySide_AndSoAreThePedals([ValueSource(nameof(AllWindows))] Vector2Int window)
        {
            DriveOnAPhone(window, Slow);
            Rect[] arrows = { Place("touch-left"), Place("touch-right") };
            Rect[] pedals = { Place("touch-handbrake"), Place("touch-brake"), Place("touch-gas") };
            foreach (Rect[] group in new[] { arrows, pedals })
            {
                for (int i = 1; i < group.Length; i++)
                {
                    Assert.AreEqual(6f, group[i].xMin - group[i - 1].xMax, 1.5f);
                    Assert.AreEqual((group[0].yMin, group[0].yMax), (group[i].yMin, group[i].yMax));
                }
            }

            // One for each hand, near its edge. Whoever misses the right arrow by a little must not get the handbrake
            float width = root.worldBound.width;
            Assert.Less(arrows[0].xMin, 16f);
            Assert.Less(width - pedals[2].xMax, 16f);
            Assert.Less(arrows[1].xMax, width / 2f - 12f);
            Assert.Greater(pedals[0].xMin, width / 2f);
            Assert.Greater(pedals[0].xMin - arrows[1].xMax, 22f);
            Assert.AreEqual(pedals.Max(p => p.width), pedals[2].width, "the gas is used most of the time");
        }

        [Test]
        public void Phone_EveryButtonDoesWhatItSays([ValueSource(nameof(AllWindows))] Vector2Int window)
        {
            DriveOnAPhone(window, Slow);
            foreach ((string button, Save.InputAction action) in DrivingButtons)
            {
                Rect place = Place(button);
                Assert.AreEqual(action.ToString(), Hold(place.center));
                Assert.AreEqual(action.ToString(), Hold(place.min + new Vector2(2f, 2f)), $"{button}, upper left corner");
                Assert.AreEqual(action.ToString(), Hold(place.max - new Vector2(2f, 2f)), $"{button}, lower right corner");
            }
            Rect last = Place("touch-handbrake");
            float beside = Mathf.Max(last.xMin - 20f, root.worldBound.width / 2f + 1f);
            Assert.AreEqual("Handbrake", Hold(new Vector2(beside, last.center.y)), "a near miss");
        }

        /// <summary>From the finger to the car, by the way that keys and controllers take as well.</summary>
        [Test]
        public void Phone_ButtonsDriveTheCar()
        {
            DriveOnAPhone(APhone, Slow);
            var saved = new Save.NightflowSaveData();
            saved.Settings.Controls.InvertSteering = true;      // for sticks and wheels only
            HaveSaved(saved);
            EntityManager entities = world.EntityManager;
            Entity car = entities.CreateEntity(typeof(PlayerVehicleTag), typeof(PlayerInput), typeof(Autopilot));
            SystemHandle system = world.CreateSystem<InputSystem>();
            PlayerInput Press(string button)
            {
                Hold(button == null ? (Vector2?)null : Place(button).center);
                system.Update(world.Unmanaged);
                return entities.GetComponentData<PlayerInput>(car);
            }

            Assert.AreEqual(-1f, Press("touch-left").Steer);
            Assert.AreEqual(0f, Press("touch-left").Steer, "up and down again before any frame could see it up");
            Assert.AreEqual(-1f, Press(null).Steer, "so that this tap counts, too");
            Assert.AreEqual(0f, Press(null).Steer);
            Assert.AreEqual(1f, Press("touch-right").Steer);
            Assert.AreEqual(1f, Press("touch-gas").Throttle);
            Assert.AreEqual(1f, Press("touch-brake").Brake);
            Assert.IsTrue(Press("touch-handbrake").Handbrake);
            PlayerInput none = Press(null);
            Assert.AreEqual((0f, 0f, 0f, false), (none.Steer, none.Throttle, none.Brake, none.Handbrake));
        }

        [Test]
        public void Phone_HeldButtonsLookHeld()
        {
            DriveOnAPhone(APhone, Slow);
            Hold(Place("touch-gas").center);
            Display(Slow);
            CollectionAssert.AreEqual(new[] { "touch-gas" }, OnScreen(part => part.ClassListContains("held")).Select(part => part.name));
            Hold();
            Display(Slow);
            CollectionAssert.IsEmpty(OnScreen(part => part.ClassListContains("held")));
        }

        /// <summary>At speed the handbrake only makes the car spin. Whoever presses it then wants to slow down.</summary>
        [Test]
        public void Phone_Handbrake_OnlyBrakes_WhileTheCarIsTooFast()
        {
            DriveOnAPhone(APhone, Slow);
            VisualElement handbrake = root.Q("touch-handbrake");
            Rect place = handbrake.worldBound;
            Assert.AreEqual(1f, handbrake.resolvedStyle.opacity);

            UIState state = Slow;
            state.SpeedKmh = 160f;
            Hold(place.center);
            Display(state);
            Assert.AreEqual(1f, handbrake.resolvedStyle.opacity, "not under the finger");
            Hold();
            Display(state);
            Assert.Less(handbrake.resolvedStyle.opacity, 0.5f);
            Assert.AreEqual(place, handbrake.worldBound, "the pedals never move");
            Assert.AreEqual("Brake", Hold(place.center));
            Display(state);
            Assert.IsTrue(root.Q("touch-brake").ClassListContains("held"), "so that is what lights up");
            Assert.IsFalse(handbrake.ClassListContains("held"));
            Assert.AreEqual("", Hold(new Vector2(place.xMin - 26f, place.center.y)), "too far beside it");
            Assert.AreEqual("Brake", Hold(Place("touch-brake").center));
            Assert.AreEqual("Accelerate", Hold(Place("touch-gas").center));

            // At a speed between the two limits it does not change to and fro
            foreach ((float speed, bool waiting) in new[] { (37f, true), (35.5f, false), (37f, false), (38.5f, true) })
            {
                state.SpeedKmh = speed * 3.6f;
                Display(state);
                Assert.AreEqual(waiting, handbrake.ClassListContains("waiting"), $"{speed} m/s");
            }

            Display(Slow);
            Assert.AreEqual(1f, handbrake.resolvedStyle.opacity);
            Assert.AreEqual("Handbrake", Hold(place.center));
        }

        /// <summary>Whoever only wants the wheel back can tap anywhere, also on the sign that says so.</summary>
        [Test]
        public void Phone_AnyTapTakesOverFromTheAutopilot()
        {
            UIState state = Slow;
            state.AutopilotActive = true;
            DriveOnAPhone(APhone, state);
            Vector2 sign = Place("autopilot-indicator").center;
            Assert.AreEqual("AUTOPILOT\nTAP TO DRIVE", root.Q<Label>("autopilot-text").text);
            Assert.AreEqual("Accelerate", Hold(sign));
            Assert.AreEqual("", Hold(Place("touch-pause").center));

            Display(Slow);
            Assert.AreEqual("", Hold(sign));
        }

        /// <summary>
        /// A tap closes the menu after the car has got its orders for this frame, but the display
        /// learns of it at once.
        /// </summary>
        [Test]
        public void Phone_ThumbAlreadyOnTheGas_TakesTheWheel_AfterAMenu()
        {
            UIState state = Slow;
            state.AutopilotActive = true;
            DriveOnAPhone(APhone, state);
            Vector2 window = root.worldBound.size, gas = Place("touch-gas").center;
            var thumb = new[] { new Touch { position = new Vector2(gas.x, window.y - gas.y), phase = TouchPhase.Stationary } };
            Display(new UIState());
            input.Touch.Read(thumb, 1, window, 1f / 60f);
            Assert.IsFalse(input.Touch.IsHeld(Save.InputAction.Accelerate));

            bool armed = false, takesTheWheel = false;
            for (int frame = 0; frame < 3 && !takesTheWheel; frame++)
            {
                state.TakeoverNeedsRelease = !armed;
                Display(state);
                input.Touch.Read(thumb, 1, window, 1f / 60f);
                takesTheWheel = GameFlowLogic.TakeoverIntent(input.Touch.IsHeld(Save.InputAction.Accelerate), false, ref armed);
            }
            Assert.IsTrue(takesTheWheel);
        }

        [Test]
        public void Phone_ButtonsAreOnlyThereWhileThereIsACarToDrive()
        {
            DriveOnAPhone(APhone, Slow);
            Vector2 gas = Place("touch-gas").center, pause = Place("touch-pause").center;
            Assert.AreEqual("Accelerate", Hold(gas));
            Assert.AreEqual("touch-pause", At(pause).name);

            Display(new UIState());
            Assert.AreEqual("", Hold(gas));
            CollectionAssert.IsEmpty(OnScreen(TakesAFinger));
            Assert.AreNotEqual("touch-pause", At(pause)?.name);
        }

        [Test]
        public void Phone_PauseButton_OpensThePauseMenu()
        {
            DriveOnAPhone(APhone, Slow);
            Tap("touch-pause");
            Assert.AreEqual(MenuState.Pause, Game.CurrentMenu);
            NextFrame();
            Display(new UIState());
            CollectionAssert.AreEqual(new[] { "resume-button" }, Selected());

            Tap("resume-button");
            NextFrame();
            Assert.AreEqual(MenuState.None, Game.CurrentMenu);
        }

        [Test]
        public void Phone_PauseButton_WaitsAMomentAfterThePause()
        {
            DriveOnAPhone(APhone, Slow);
            Game = new GameState { PlayerControlActive = true, PauseCooldown = 3f };
            Display(Slow);
            Assert.IsTrue(root.Q("touch-pause").ClassListContains("waiting"));
            Tap("touch-pause");
            Assert.AreEqual(MenuState.None, Game.CurrentMenu);

            Game = new GameState { PlayerControlActive = true };
            Display(Slow);
            Assert.IsFalse(root.Q("touch-pause").ClassListContains("waiting"));
        }

        /// <summary>The menu cannot open while the car slides. The button shows that the tap has been understood.</summary>
        [Test]
        public void Phone_PauseButton_StaysLit_UntilTheMenuCanOpen()
        {
            DriveOnAPhone(APhone, Slow);
            Game = new GameState { PlayerControlActive = true, PlayerLosingControl = true };
            Tap("touch-pause");
            Display(Slow);
            Assert.AreEqual(MenuState.None, Game.CurrentMenu);
            Assert.IsTrue(Game.PauseRequested);
            Assert.IsTrue(root.Q("touch-pause").ClassListContains("queued"));

            Tap("touch-pause");
            Assert.IsTrue(Game.PauseRequested, "a second tap does not take it back");
            Game = new GameState { PlayerControlActive = true };
            Display(Slow);
            Assert.IsFalse(root.Q("touch-pause").ClassListContains("queued"));
        }

        /// <summary>Whoever answers a call or turns the phone has no thumb on the arrows, however short the last pause is ago.</summary>
        [Test]
        public void Phone_PausesAtOnce_WhenThePlayerIsGone()
        {
            var justPaused = new GameState { PlayerControlActive = true, PauseCooldown = 3f };
            DriveOnAPhone(APhone, Slow);
            Game = justPaused;
            menu.PauseUnattended(Slow);
            Assert.AreEqual(MenuState.Pause, Game.CurrentMenu);
            menu.PauseUnattended(Slow);
            Assert.AreEqual(MenuState.Pause, Game.CurrentMenu, "still");

            Game = new GameState { PlayerControlActive = true, PlayerLosingControl = true, PauseCooldown = 3f };
            menu.PauseUnattended(Slow);
            Assert.AreEqual(MenuState.None, Game.CurrentMenu);
            Assert.IsTrue(Game.PauseRequested, "as soon as the car is back in hand");

            Game = new GameState { CurrentMenu = MenuState.Settings };
            menu.PauseUnattended(Slow);
            Assert.AreEqual(MenuState.Settings, Game.CurrentMenu);

            Game = new GameState { CrashPhase = CrashFlowPhase.Impact };
            menu.PauseUnattended(Slow);
            Assert.AreEqual(MenuState.None, Game.CurrentMenu);

            Game = justPaused;
            menu.PauseUnattended(new UIState { AutopilotActive = true });
            Assert.AreEqual(MenuState.None, Game.CurrentMenu, "the autopilot needs nobody");
            UseNow(Save.InputMode.Keyboard);
            menu.PauseUnattended(Slow);
            Assert.AreEqual(MenuState.None, Game.CurrentMenu, "a look at another tab, with the hands on the keys");
        }

        /// <summary>
        /// Times of the last key, gamepad, wheel and touch. Laptops and tablets have more than one of
        /// them, and the buttons come and go with the fingers.
        /// </summary>
        [TestCase(0f, 0f, 0f, 0f, Save.InputMode.Keyboard, Save.InputMode.Keyboard)]
        [TestCase(0f, 0f, 0f, 5f, Save.InputMode.Keyboard, Save.InputMode.Touch)]
        [TestCase(4f, 3f, 0f, 5f, Save.InputMode.Gamepad, Save.InputMode.Touch)]
        [TestCase(5f, 0f, 0f, 5f, Save.InputMode.Touch, Save.InputMode.Touch)]
        [TestCase(9f, 0f, 0f, 5f, Save.InputMode.Touch, Save.InputMode.Keyboard)]
        [TestCase(0f, 9f, 0f, 5f, Save.InputMode.Touch, Save.InputMode.Gamepad)]
        [TestCase(0f, 0f, 9f, 5f, Save.InputMode.Touch, Save.InputMode.Wheel)]
        [TestCase(3f, 9f, 0f, 0f, Save.InputMode.Keyboard, Save.InputMode.Gamepad)]
        [TestCase(9f, 3f, 0f, 0f, Save.InputMode.Gamepad, Save.InputMode.Keyboard)]
        public void Player_UsesWhatTheyTouchedLast(float key, float pad, float wheel, float finger, Save.InputMode before, Save.InputMode now)
        {
            Assert.AreEqual(now, InputBindingManager.NewestInput(key, pad, wheel, finger, before));
        }

        /// <summary>The hints name the buttons as they are labelled.</summary>
        [Test]
        public void Phone_HintsNameTheButtons()
        {
            DriveOnAPhone(APhone, Slow);
            string Title(TutorialHint hint) =>
                (string)typeof(TutorialController).GetMethod("Title", Hidden).Invoke(null, new object[] { hint });
            string Label(string button) => root.Q(button).Q<Label>().text.Replace("\n", "");

            StringAssert.StartsWith($"HOLD {Label("touch-gas")}", Title(TutorialHint.Accelerate));
            StringAssert.StartsWith($"HOLD {Label("touch-brake")}", Title(TutorialHint.Brake));
            StringAssert.StartsWith($"HOLD {Label("touch-handbrake")}", Title(TutorialHint.Drift));

            UseNow(Save.InputMode.Keyboard);
            StringAssert.StartsWith("W", Title(TutorialHint.Accelerate));
        }

        // ------------------------------------------------------------ The size of all this

        [Test]
        public void Phone_LettersAreNeverTooSmall_NorTheWindowTooSmallForTheDisplay([ValueSource(nameof(PhoneWindows))] Vector2Int window)
        {
            int units = PhoneLayout.UnitsHigh(window, Regular.y);
            float unit = (float)window.y / units;
            Assert.GreaterOrEqual(unit, 0.795f);
            Assert.GreaterOrEqual(window.x / unit, 399f);
            Assert.GreaterOrEqual(units, 359);
        }

        /// <summary>Another app, the bars of the browser and a page around the game can leave less than that. Small letters are better than half a display.</summary>
        [TestCase(667, 240, 360)]
        [TestCase(280, 653, 933)]
        [TestCase(412, 364, 490)]
        [TestCase(560, 300, 429)]
        public void Phone_TinyWindow_StillShowsEverything(int width, int height, int units)
        {
            Assert.AreEqual(units, PhoneLayout.UnitsHigh(new Vector2Int(width, height), Regular.y), 1);
        }

        /// <summary>The style sheet has one arrangement for each of these. An open list of a drop-down is not part of the document.</summary>
        [TestCase(640, 288, 360, "handheld small short")]
        [TestCase(750, 340, 425, "handheld small short")]
        [TestCase(1133, 620, 775, "handheld small short")]
        [TestCase(320, 480, 600, "handheld small narrow")]
        [TestCase(390, 664, 830, "handheld small narrow")]
        [TestCase(412, 915, 1066, "handheld small narrow")]
        [TestCase(412, 364, 490, "handheld small narrow")]
        [TestCase(560, 300, 429, "handheld small short")]
        [TestCase(820, 1180, 860, "handheld small narrow")]
        [TestCase(673, 700, 860, "handheld small narrow")]
        [TestCase(852, 760, 860, "handheld small short")]
        [TestCase(829, 690, 860, "handheld small short")]
        [TestCase(1024, 768, 860, "handheld")]
        [TestCase(1180, 820, 860, "handheld")]
        [TestCase(1366, 1024, 860, "handheld")]
        public void Phone_Window_DecidesTheArrangement(int width, int height, int units, string classes)
        {
            OpenGame(new GameState());
            HoldPhone(new Vector2Int(width, height));
            Assert.AreEqual(units, settings.referenceResolution.y, 1);
            foreach (VisualElement whole in new[] { root, root.panel.visualTree })
                Assert.AreEqual(classes, string.Join(" ", new[] { "handheld", "small", "short", "narrow" }.Where(whole.ClassListContains)));
        }

        /// <summary>
        /// On a phone held upright the car filled half of the window, and the next lane was out
        /// of sight. Wider windows show what they always did.
        /// </summary>
        [Test]
        public void Phone_HeldUpright_ShowsTheRoadBesideTheCar([Values(55f, 95f)] float angle)
        {
            float Wide(float widthByHeight) => widthByHeight *
                Mathf.Tan(0.5f * Rendering.CameraSyncBridge.FieldOfView(angle, widthByHeight) * Mathf.Deg2Rad);

            Assert.AreEqual(angle, Rendering.CameraSyncBridge.FieldOfView(angle, 16f / 9f));
            Assert.AreEqual(angle, Rendering.CameraSyncBridge.FieldOfView(angle, 0.6f));
            Assert.AreEqual(Wide(0.6f), Wide(412f / 915f), 1e-3f);
            Assert.AreEqual(Wide(0.6f), Wide(0.59f), 1e-3f, "without a jump");
        }

        [Test]
        public void Phone_IsTurned_ForOneFrame()
        {
            OpenGame(new GameState { PlayerControlActive = true });
            HoldPhone(APhone);
            Assert.IsFalse(phone.Turned, "it has just been picked up");
            Assert.IsTrue(root.ClassListContains("short"));

            Turn(new Vector2Int(APhone.y, APhone.x));
            Assert.IsTrue(phone.Turned);
            Assert.IsTrue(root.ClassListContains("narrow"));
            Assert.IsFalse(root.ClassListContains("short"));
            Turn(new Vector2Int(APhone.y, APhone.x));
            Assert.IsFalse(phone.Turned);
            Turn(new Vector2Int(APhone.y, APhone.x - 60));
            Assert.IsFalse(phone.Turned, "the bars of the browser come and go");
        }

        [Test]
        public void Computer_HasNoneOfThis([Values(1529, 860, 397)] int width)
        {
            OpenGame(new GameState { PlayerControlActive = true });
            HoldPhone(APhone);
            UseNow(Save.InputMode.Keyboard);
            phone.Update(false, width, (int)Height, 1f);
            Display(Slow);

            Assert.AreEqual(Regular, settings.referenceResolution);
            foreach (string name in new[] { "handheld", "small", "short", "narrow", "touch" })
                Assert.IsFalse(root.ClassListContains(name) || root.panel.visualTree.ClassListContains(name), name);
            CollectionAssert.IsEmpty(OnScreen(part => TakesAFinger(part) || part.ClassListContains("for-fingers")));
            Assert.AreEqual(DisplayStyle.None, root.Q("touch-controls").resolvedStyle.display, "not even laid out");
            Assert.AreEqual("", Hold(new Vector2(100f, 800f)));
        }

        #endregion
    }
}
