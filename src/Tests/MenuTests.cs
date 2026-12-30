// Nightflow - Menu Tests
// The menus as Unity lays them out, from the game's own layout and style sheet.
// The title screen: its size, PRESS START, the list and the title. All others:
// what is selected, and what the keys do with it

using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using Unity.Core;
using Unity.Entities;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using Nightflow.Components;
using Nightflow.Config;
using Nightflow.Input;
using Nightflow.Systems;
using Nightflow.Systems.Audio;
using Nightflow.Systems.UI;
using Nightflow.Tags;
using Nightflow.UI;

namespace Nightflow.Tests
{
    [TestFixture]
    public class MenuTests
    {
        private const float Height = 860f;  // of every window, in the units of the HUD
        private const float FullHd = 1080f / Height;

        private World world;
        private GameObject screen;
        private PanelSettings settings;
        private VisualElement root;
        private MenuController menu;
        private Save.SaveManager saves;
        private static readonly PropertyInfo SaveManagerInUse = typeof(Save.SaveManager).GetProperty("Instance");

        [SetUp]
        public void SetUp()
        {
            world = new World("MenuTests");
            crash = sounds = default;   // of the world of the test before
            time = 0;
            seconds = 0.02f;
        }

        [TearDown]
        public void TearDown()
        {
            world.Dispose();
            Object.DestroyImmediate(screen);
            Object.DestroyImmediate(settings);
            if (saves != null)
                Object.DestroyImmediate(saves.gameObject);
            SaveManagerInUse.SetValue(null, null);
            recordings.ForEach(Object.DestroyImmediate);
            recordings.Clear();
        }

        /// <summary>Opens the title screen in a window this wide.</summary>
        private void Open(int width)
        {
            settings = ScriptableObject.CreateInstance<PanelSettings>();
            settings.themeStyleSheet = Load<ThemeStyleSheet>("");

            screen = new GameObject("Screen");
            screen.SetActive(false);
            var document = screen.AddComponent<UIDocument>();
            document.panelSettings = settings;
            document.visualTreeAsset = Load<VisualTreeAsset>("NightflowHUD");
            screen.SetActive(true);
            root = document.rootVisualElement;
            root.style.width = width;
            root.style.height = Height;

            game = world.EntityManager.CreateEntity();
            world.EntityManager.AddComponentData(game, new GameState { CurrentMenu = MenuState.MainMenu });
            menu = new MenuController();
            menu.Initialize(root, world.EntityManager, world.EntityManager.CreateEntityQuery(typeof(ScoreSummaryDisplay)));
        }

        /// <summary>Unity rounds to whole pixels, so in windows of some sizes things move that keep still in others.</summary>
        private void Enlarge(float scale)
        {
            root.panel.GetType().GetProperty("scale", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(root.panel, scale);
            At(Vector2.zero);
        }

        private static T Load<T>(string name) where T : Object
        {
            string found = AssetDatabase.FindAssets($"{name} t:{typeof(T).Name}").FirstOrDefault();
            return found == null ? null : AssetDatabase.LoadAssetAtPath<T>(AssetDatabase.GUIDToAssetPath(found));
        }

        private void Show(bool pressStart = false, bool list = false, int selected = 0)
        {
            menu.UpdateOverlays(new UIState
            {
                ShowPressStart = pressStart, ShowMainMenuItems = list, MainMenuSelection = selected
            });
        }

        private VisualElement At(Vector2 place)
        {
            return root.panel.Pick(place);  // lays everything out first
        }

        private Rect Place(string name)
        {
            At(Vector2.zero);
            return root.Q(name).worldBound;
        }

        /// <summary>
        /// PRESS START left the layout whenever it blinked, and the list was not in it
        /// before it opened: the menu shrank and grew by a seventh, twice in three seconds.
        /// Its items moved up and down with the thicker border of the selected one.
        /// </summary>
        [Test]
        public void Menu_NeverChangesItsSize([Values(1529, 860, 397)] int width, [Values(1f, FullHd)] float scale)
        {
            string[] parts =
            {
                "main-menu-panel", "game-title", "main-menu-items", "press-start-text", "menu-hints",
                "menu-item-0", "menu-item-1", "menu-item-2", "menu-item-3", "menu-item-4"
            };
            Open(width);
            Enlarge(scale);
            Show(pressStart: true);
            Rect[] places = parts.Select(Place).ToArray();
            Assert.Greater(places[0].width, 300f);
            Assert.Greater(places[0].height, 300f);

            void AssertSamePlaces(string when)
            {
                for (int i = 0; i < parts.Length; i++)
                {
                    Rect now = Place(parts[i]);
                    Assert.Less((now.min - places[i].min).magnitude, 0.01f, $"{parts[i]}, {when}");
                    Assert.Less((now.max - places[i].max).magnitude, 0.01f, $"{parts[i]}, {when}");
                }
            }

            Show(pressStart: false);
            AssertSamePlaces("PRESS START is gone for a moment");
            for (int selected = 0; selected < 5; selected++)
            {
                Show(list: true, selected: selected);
                AssertSamePlaces($"the list is open on {selected}");
            }
        }

        [Test]
        public void PressStart_IsInTheMiddleOfTheList()
        {
            Open(1529);
            Show(pressStart: true);

            Assert.AreEqual(Place("main-menu-items").center.y, Place("press-start-text").center.y, 1.1f);
            Assert.AreEqual(Place("main-menu-panel").center.x, Place("press-start-text").center.x, 1.1f);
            Assert.AreEqual(TextAnchor.MiddleCenter, root.Q("press-start-text").resolvedStyle.unityTextAlign);
        }

        [Test]
        public void List_CanOnlyBeSeenAndPressed_WhenItIsOpen()
        {
            Open(1529);
            foreach (bool lit in new[] { true, false, true })
            {
                Show(pressStart: lit);
                foreach (Button item in root.Q("main-menu-items").Query<Button>().ToList())
                    Assert.IsNotInstanceOf<Button>(At(item.worldBound.center), item.text);
                Assert.AreEqual(lit, root.Q("press-start-text").visible);
                Assert.IsFalse(root.Q("main-menu-items").visible);
            }

            // At once: the buttons fade between their colors, but they must not come late
            Show(list: true);
            foreach (Button item in root.Q("main-menu-items").Query<Button>().ToList())
                Assert.AreSame(item, At(item.worldBound.center), item.text);
            Assert.IsFalse(root.Q("press-start-text").visible);

            Show(pressStart: true);
            At(Vector2.zero);
            Assert.IsFalse(root.Q("main-menu-items").visible, "it only follows the state");
        }

        /// <summary>What is selected is white in every other menu, but cyan here.</summary>
        [Test]
        public void List_ShowsWhatIsSelected()
        {
            Open(1529);
            root.Query().ForEach(part => part.style.transitionDuration = new List<TimeValue> { new TimeValue(0f) });
            for (int selected = 0; selected < 5; selected++)
            {
                Show(list: true, selected: selected);
                At(Vector2.zero);
                for (int i = 0; i < 5; i++)
                {
                    IResolvedStyle style = root.Q($"menu-item-{i}").resolvedStyle;
                    Assert.AreEqual(i == selected ? 3f : 2f, style.borderTopWidth);
                    Assert.AreEqual(Color.cyan, (Color)(Vector4)((Vector4)style.borderTopColor + new Vector4(0f, 0f, 0f, 1f - style.borderTopColor.a)));
                    Assert.AreEqual(i == selected ? 1f : 0.3f, style.borderTopColor.a, 0.01f);
                }
            }
        }

        /// <summary>
        /// A click on PRESS START also pressed what appeared under it, and led straight
        /// to the high scores. So the key only changes the state, and the list opens
        /// in the next frame, when the press has been handed out.
        /// </summary>
        [Test]
        public void List_OpensInTheFrameAfterTheKey()
        {
            Open(1529);
            var entities = world.EntityManager;
            Entity ui = entities.CreateEntity(), mainMenu = entities.CreateEntity();
            entities.AddComponentData(mainMenu, new MainMenuState { ShowPressStart = true });
            entities.AddComponentData(ui, new UIState());
            SystemHandle navigation = world.CreateSystem<MenuNavigationSystem>();
            VisualElement items = root.Q("main-menu-items"), leaderboard = root.Q("menu-item-1");

            void NextFrame()
            {
                navigation.Update(world.Unmanaged);
                menu.UpdateOverlays(entities.GetComponentData<UIState>(ui));
            }

            NextFrame();
            Vector2 place = Place("menu-item-1").center;
            Assert.IsTrue(root.Q("press-start-text").visible);
            Assert.IsFalse(items.visible);

            menu.LeavePressStart(mainMenu);
            menu.UpdateOverlays(entities.GetComponentData<UIState>(ui));
            Assert.AreNotSame(leaderboard, At(place), "the click is still on its way");
            Assert.IsFalse(items.visible);

            NextFrame();
            Assert.AreSame(leaderboard, At(place));
            Assert.IsTrue(items.visible);
            Assert.IsFalse(root.Q("press-start-text").visible);
        }

        [Test]
        public void Title_FitsIntoTheWindow([Values(1529, 860, 397)] int width)
        {
            Open(width);
            Show(pressStart: true);
            Rect panel = Place("main-menu-panel");

            Assert.GreaterOrEqual(panel.xMin, 0f);
            Assert.LessOrEqual(panel.xMax, width);
            Assert.Greater(Place("title-midnight").xMin, panel.xMin + 8f);
            Assert.Less(Place("title-pulse").xMax, panel.xMax + 0.5f);
            foreach (string name in new[] { "title-midnight", "title-pulse" })
            {
                var word = root.Q<Label>(name);
                float text = word.MeasureTextSize(word.text, 0f, VisualElement.MeasureMode.Undefined, 0f, VisualElement.MeasureMode.Undefined).x;
                Assert.Greater(text, 60f);
                Assert.GreaterOrEqual(word.contentRect.width, text - 1f, name + " is not cut off");
            }
        }

        /// <summary>Only its size changes, not how far its letters are apart.</summary>
        [Test]
        public void Title_LooksTheSame_InEveryWindow([Values(1529, 860, 397)] int width)
        {
            Open(width);
            Show(pressStart: true);
            Place("game-title");
            VisualElement midnight = root.Q("title-midnight"), pulse = root.Q("title-pulse");
            float size = pulse.resolvedStyle.fontSize;
            float left = midnight.LocalToWorld(midnight.contentRect.min).x;
            float right = pulse.LocalToWorld(pulse.contentRect.max).x - PulseLine.SpaceAfterWord * size;

            Assert.AreEqual(11.65f, (right - left) / size, 0.2f);
            Assert.AreEqual(width / 2f, (right + left) / 2f, 1.1f, "in the middle");
        }

        /// <summary>
        /// Without a size, a hidden menu made the title as small as it gets, and each
        /// return to it had to lay out the line for that first: a noticeable jerk.
        /// </summary>
        [Test]
        public void Title_KeepsItsSize_WhileTheMenuIsHidden()
        {
            Open(860);
            Show(pressStart: true);
            Rect place = Place("title-pulse");
            var title = root.Q("title-pulse");
            float size = title.resolvedStyle.fontSize;

            Game = new GameState { CurrentMenu = MenuState.Credits };
            Show();
            Assert.AreEqual(0f, Place("title-pulse").width, "hidden");
            Assert.AreEqual(size, title.resolvedStyle.fontSize);

            Game = new GameState { CurrentMenu = MenuState.MainMenu };
            Show(list: true);
            Assert.AreEqual(place, Place("title-pulse"));
            Assert.AreEqual(size, title.resolvedStyle.fontSize);
        }

        [Test]
        public void PulseLine_GoesFromOneEdgeOfTheMenuToTheOther([Values(1529, 860, 397)] int width)
        {
            Open(width);
            Show(pressStart: true);
            Rect panel = Place("main-menu-panel"), line = root.Q<PulseLine>().worldBound;

            Assert.AreEqual(panel.xMin, line.xMin, 3f);
            Assert.AreEqual(panel.xMax, line.xMax, 3f);
        }

        /// <summary>Its spike stands in the gap, and the words stand on the line, in every size of the title.</summary>
        [Test]
        public void PulseLine_SpikesBetweenTheWords([Values(1529, 860, 397)] int width)
        {
            Open(width);
            Show(pressStart: true);
            Rect midnight = Place("title-midnight"), pulse = Place("title-pulse");
            float size = root.Q("title-pulse").resolvedStyle.fontSize;
            var line = root.Q<PulseLine>();
            var places = line.Sections.Select(section => line.LocalToWorld(section.At)).ToList();

            Vector2 top = places.OrderBy(place => place.y).First();
            Assert.That(top.x, Is.InRange(midnight.xMax, pulse.xMin));
            Assert.That(top.y, Is.InRange(midnight.yMin - 0.4f * size, midnight.yMin + 0.2f * size), "higher than the letters");

            float rest = places[0].y;
            Assert.That(rest, Is.InRange(midnight.yMin + 1.05f * size, midnight.yMin + 1.25f * size), "below the letters");
            Assert.AreEqual(line.worldBound.xMin, places[0].x, 0.5f);
            Assert.AreEqual(line.worldBound.xMax, places[places.Count - 1].x, 0.6f);
        }

        [Test]
        public void Light_RunsAlongThePulseLine([Values(1529, 397)] int width)
        {
            Open(width);
            Show(pressStart: true);
            At(Vector2.zero);
            var line = root.Q<PulseLine>();
            // The line itself, the pieces of its light, and the dot at the head of the light
            VisualElement[] parts = line.Children().ToArray();
            VisualElement[] pieces = parts.Skip(1).Take(parts.Length - 2).ToArray();
            VisualElement dot = parts[parts.Length - 1];
            Assert.IsTrue(parts.All(part => part.generateVisualContent != null), "all of them are drawn");
            Assert.Less(pieces.Count(piece => piece.resolvedStyle.opacity > 0.5f), 12, "the menu keeps it running");

            float before = 0f;
            for (float seconds = 0.1f; seconds < 2.25f; seconds += 0.1f)
            {
                line.Run(seconds);
                At(Vector2.zero);

                float head = PulseLine.Head(seconds);
                Vector2 at = line.WorldToLocal(dot.LocalToWorld(Vector2.zero));
                Assert.Less((at - PlaceOn(line, head)).magnitude, 0.1f, $"at the head of the light at {seconds}");
                Assert.Greater(at.x, before, $"it moves on at {seconds}");
                Assert.Greater(dot.resolvedStyle.opacity, 0.1f);
                before = at.x;

                int last = Mathf.FloorToInt(head * pieces.Length) - 1;  // that its head has left
                Assert.Greater(pieces[last].resolvedStyle.opacity, 0.8f, $"lit behind it at {seconds}");
                Assert.AreEqual(0f, pieces[last + 2].resolvedStyle.opacity, $"dark before it at {seconds}");
            }

            line.Run(2.7f);
            At(Vector2.zero);
            Assert.AreEqual(0f, dot.resolvedStyle.opacity, "only the tail is still on the line");
        }

        #region Keys

        private Entity game, ui;
        private SystemHandle navigation, flow;
        private SettingsUIController settingsScreen;
        private double time;
        private float seconds;              // of a frame
        private float black, blackBefore;   // over the last two pictures

        private GameState Game
        {
            get => world.EntityManager.GetComponentData<GameState>(game);
            set => world.EntityManager.SetComponentData(game, value);
        }

        /// <summary>Opens the screen in a game that is in this state.</summary>
        private void OpenGame(GameState state)
        {
            Open(1529);
            settingsScreen = screen.AddComponent<SettingsUIController>();    // closed: a test does not start it
            root.Query().ForEach(part => part.style.transitionDuration = new List<TimeValue> { new TimeValue(0f) });

            Game = state;
            ui = world.EntityManager.CreateEntity();
            world.EntityManager.AddComponentData(ui, new UIState());
            navigation = world.CreateSystem<MenuNavigationSystem>();
            flow = world.CreateSystem<ScreenFlowSystem>();
            NextFrame();
            NextFrame();
        }

        /// <summary>
        /// One frame of the game: keys, picture, simulation. The picture still shows
        /// what the simulation left behind in the frame before.
        /// </summary>
        private void NextFrame(int step = 0, int side = 0, bool confirm = false, bool escape = false, int held = 0,
            bool cancel = false, bool pause = false)
        {
            UIState uiState = world.EntityManager.GetComponentData<UIState>(ui);
            menu.HandleMenuInput(new MenuKeys
            {
                Step = step, Side = side, HeldSide = side != 0 ? side : held, Confirm = confirm,
                Escape = escape, Cancel = cancel, Pause = pause, Seconds = seconds
            });
            menu.UpdateOverlays(uiState);
            At(Vector2.zero);

            string open = Game.CrashPhase == CrashFlowPhase.Summary ? "gameover-panel" : null;
            foreach ((MenuState menuState, string window) in Windows)
                if (menuState == Game.CurrentMenu) open = window;
            CollectionAssert.AreEqual(open == null ? new string[0] : new[] { open }, WindowsOnScreen(), "in every frame, whatever was pressed");
            VisualElement cover = root.Q("fade-overlay");
            blackBefore = black;
            black = cover.worldBound.height > 0f ? cover.resolvedStyle.opacity : 0f;
            Assert.AreEqual(Game.CrashPhase == CrashFlowPhase.None ? 0f : Game.FadeAlpha, black, 0.01f, "in the same frame");

            world.SetTime(new TimeData(time += seconds, seconds));
            if (crash != default)
                crash.Update(world.Unmanaged);
            navigation.Update(world.Unmanaged);
            flow.Update(world.Unmanaged);
            if (sounds != default)
                sounds.Update(world.Unmanaged);
        }

        private static readonly (MenuState, string)[] Windows =
        {
            (MenuState.MainMenu, "main-menu-panel"), (MenuState.ModeSelect, "mode-select-panel"), (MenuState.Leaderboard, "leaderboard-panel"),
            (MenuState.Settings, "settings-panel"), (MenuState.Credits, "credits-panel"), (MenuState.Pause, "pause-panel")
        };

        private string[] WindowsOnScreen()
        {
            return Windows.Select(each => each.Item2).Append("gameover-panel").Where(window => root.Q(window).worldBound.height > 0f).ToArray();
        }

        /// <summary>What has the white frame on the open screen: a button, a mode, or a row by the name of its setting.</summary>
        private string[] Selected()
        {
            return root.Query().ToList()
                .Where(part => part.worldBound.height > 0f && part.resolvedStyle.borderTopColor == Color.white &&
                               part.resolvedStyle.borderTopWidth > 1f && part.resolvedStyle.borderLeftWidth > 1f)
                .Select(part => (Setting(part) ?? part).name).ToArray();
        }

        private static VisualElement Setting(VisualElement row)
        {
            return row.Query().Where(part => part is Slider || part is Toggle || part is DropdownField).First();
        }

        /// <summary>
        /// UI Toolkit moves a focus of its own with the same keys, unless there is nothing
        /// that can have it.
        /// </summary>
        [Test]
        public void UnityHasNothingToMoveItsOwnFocusTo()
        {
            OpenGame(new GameState());
            CollectionAssert.IsEmpty(root.Query().Where(part => part.focusable).ToList().Select(part => $"{part.name} {part.GetType().Name}"));
        }

        #endregion

        #region Main Menu

        private static readonly MenuState[] ScreensOfItems =
            { MenuState.ModeSelect, MenuState.Leaderboard, MenuState.Settings, MenuState.Credits };

        /// <summary>Opens the list of the title screen, and goes down to one of its items.</summary>
        private void OpenMainMenu(int item = 0)
        {
            world.EntityManager.AddComponentData(world.EntityManager.CreateEntity(), new MainMenuState { InputReceived = true, ItemCount = 5 });
            OpenGame(new GameState { CurrentMenu = MenuState.MainMenu });
            settingsScreen.Initialize(root);
            for (int i = 0; i < item; i++)
                NextFrame(step: 1);
            NextFrame();
            Assert.AreEqual(item, SelectedItem());
        }

        private int SelectedItem()
        {
            return Enumerable.Range(0, 5).Single(i => root.Q($"menu-item-{i}").ClassListContains("selected"));
        }

        [Test]
        public void Main_KeysGoRoundTheList([Values(1, -1)] int step)
        {
            OpenMainMenu();
            for (int i = 1; i <= 6; i++)
            {
                NextFrame(step);
                NextFrame();
                Assert.AreEqual((i * step + 10) % 5, SelectedItem());
            }
            Assert.AreEqual(MenuState.MainMenu, Game.CurrentMenu, "nothing was pressed");
        }

        /// <summary>LEADERBOARD led to HIGH SCORES.</summary>
        [Test]
        public void Main_ItemsAreNamedLikeTheirScreens([Values(1, 2, 3)] int item)
        {
            OpenMainMenu(item);
            NextFrame(confirm: true);
            NextFrame();
            var title = root.Q(WindowsOnScreen().Single()).Q<Label>();
            Assert.AreNotEqual(MenuState.MainMenu, Game.CurrentMenu);
            Assert.AreEqual(title.text, root.Q<Button>($"menu-item-{item}").text);
        }

        /// <summary>Browsers keep Escape for leaving full screen, so Backspace has to lead back as well.</summary>
        [Test]
        public void Main_EnterOpensEveryScreen_AndEscapeOrBackspaceLeadsBack([Values(0, 1, 2, 3)] int item, [Values] bool escape)
        {
            OpenMainMenu(item);
            NextFrame(confirm: true);
            Assert.AreEqual(ScreensOfItems[item], Game.CurrentMenu);
            NextFrame();
            Assert.AreEqual(1, Selected().Length, "it opens with something selected");

            NextFrame(escape: escape, cancel: !escape);
            NextFrame();
            Assert.AreEqual(MenuState.MainMenu, Game.CurrentMenu);
            NextFrame();
            CollectionAssert.IsEmpty(Selected(), "closed");
            Assert.AreEqual(item, SelectedItem());
        }

        /// <summary>
        /// In a slow frame, down and Enter go down together. The item before still had the
        /// border when the main menu came back, and an Enter then opened another one.
        /// </summary>
        [Test]
        public void Main_ComesBackWithTheItemThatWasPressed([Values(0, 1, 2)] int item, [Values] bool escape)
        {
            OpenMainMenu(item);
            NextFrame(step: 1, confirm: true);
            Assert.AreEqual(ScreensOfItems[item + 1], Game.CurrentMenu);
            NextFrame();
            NextFrame(escape: escape, cancel: !escape);
            Assert.AreEqual(MenuState.MainMenu, Game.CurrentMenu);
            Assert.AreEqual(item + 1, SelectedItem(), "in the first picture");
        }

        /// <summary>The settings opened at once, over the main menu that was still there for a frame, and closed before it was back.</summary>
        [TestCase(MenuState.ModeSelect, "menu-item-0", "mode-back")]
        [TestCase(MenuState.Leaderboard, "menu-item-1", "leaderboard-back")]
        [TestCase(MenuState.Settings, "menu-item-2", "settings-back")]
        [TestCase(MenuState.Settings, "menu-item-2", "settings-apply")]
        [TestCase(MenuState.Credits, "menu-item-3", "credits-back")]
        public void Main_MouseLeadsToEveryScreen_AndBack(MenuState menuState, string item, string back)
        {
            OpenMainMenu();
            Click(item);
            NextFrame();
            Assert.AreEqual(menuState, Game.CurrentMenu);
            Click(back);
            NextFrame();
            Assert.AreEqual(MenuState.MainMenu, Game.CurrentMenu);
        }

        /// <summary>
        /// MAIN MENU opens it while the screen is black. A second Enter opened the mode selection
        /// then, and a double click whatever comes to stand there, before anybody could see it.
        /// In a slow game that was still so for the first press after a black picture.
        /// </summary>
        [Test]
        public void Main_CannotBePressedWhileTheScreenIsBlack([Values] bool paused, [Values] bool mouse, [Values(0.02f, 0.2f)] float frame)
        {
            OpenMainMenu();
            seconds = frame;
            crash = world.CreateSystem<GameStateSystem>();
            Entity car = world.EntityManager.CreateEntity(typeof(PlayerVehicleTag));
            world.EntityManager.AddComponentData(car, new Autopilot { Enabled = true });
            world.EntityManager.AddComponentData(car, new ScoreSession { Active = true });  // a run that only waits
            Game = new GameState { CrashPhase = paused ? CrashFlowPhase.None : CrashFlowPhase.Summary, CrashPhaseTimer = 1f };
            if (paused)
                Pause();
            NextFrame();
            if (mouse)
            {
                Click(paused ? "pause-menu-button" : "menu-button");
            }
            else
            {
                for (int i = 0; i < (paused ? 3 : 1); i++)
                    NextFrame(step: 1);
                NextFrame(confirm: true);
            }
            Assert.AreEqual(MenuState.MainMenu, Game.CurrentMenu);
            NextFrame();
            PressPlay(mouse);
            Assert.AreEqual(MenuState.MainMenu, Game.CurrentMenu, "at once");

            float seen;
            do
            {
                // A click is handed out after the next picture has been made
                seen = mouse ? blackBefore : black;
                PressPlay(mouse);
                Assert.AreEqual(seen < 0.5f ? MenuState.ModeSelect : MenuState.MainMenu, Game.CurrentMenu, $"{seen} black");
            }
            while (seen >= 0.5f);
        }

        private void PressPlay(bool mouse)
        {
            if (mouse)
                Click("menu-item-0");
            NextFrame(confirm: !mouse);
        }

        /// <summary>
        /// The windows are not quite opaque. With ten runs, the high scores reached over the
        /// AUTOPILOT sign, and it could be read right behind BACK.
        /// </summary>
        [Test]
        public void Display_ShowsNothingBehindAWindow(
            [Values(MenuState.MainMenu, MenuState.ModeSelect, MenuState.Leaderboard, MenuState.Settings, MenuState.Credits, MenuState.Pause)] MenuState open,
            [Values("hud-small", "hud-normal", "hud-large")] string size)
        {
            SaveRuns(nightflow: 10);
            if (open == MenuState.Settings)
                OpenSettings();
            else
                OpenGame(new GameState { CurrentMenu = open });
            root.Q("hud-root").AddToClassList(size);
            root.Q("autopilot-indicator").RemoveFromClassList("hidden");
            NextFrame();

            Rect window = root.Q(WindowsOnScreen().Single()).worldBound;
            string[] displays =
                { "autopilot-indicator", "score-container", "multiplier-container", "drive-panel", "lane-indicator", "damage-indicator" };
            foreach (VisualElement display in displays.Select(name => root.Q(name)))
            {
                Assert.Greater(display.worldBound.height, 10f, display.name);
                Assert.IsFalse(display.visible && display.worldBound.Overlaps(window), $"{display.name} {display.worldBound} {window}");
            }

            Game = new GameState();
            NextFrame();
            foreach (string name in displays)
                Assert.IsTrue(root.Q(name).visible, name);
        }

        /// <summary>With a transition of all properties, an element would stay for a few frames more.</summary>
        [Test]
        public void Display_VanishesBehindAWindowAtOnce()
        {
            Open(1529);
            var popUp = new VisualElement { name = "pop-up" };
            popUp.AddToClassList("notification");
            root.Q("notification-container").Add(popUp);
            At(Vector2.zero);

            foreach (VisualElement part in root.Q("center-column").Query().ToList().Concat(root.Q("bottom-bar").Query().ToList()))
                if (part.resolvedStyle.transitionDuration.Any(time => time.value > 0f))
                    CollectionAssert.IsEmpty(part.resolvedStyle.transitionProperty.Where(property => property == "all" || property == "visibility"), part.name);
        }

        #endregion

        #region Pause Menu

        private static readonly string[] PauseItems =
            { "resume-button", "restart-button", "settings-button", "pause-menu-button", "quit-button" };

        /// <summary>Opens the screen in a run that has just been paused.</summary>
        private void OpenPause()
        {
            OpenGame(new GameState { RunSuspended = true });
            Pause();
        }

        private void Pause(bool held = false)
        {
            GameState state = Game;
            GameFlowLogic.OpenPause(ref state, held);
            Game = state;
            NextFrame();
            NextFrame();
        }

        /// <summary>
        /// It opened with nothing selected, so Enter did nothing before an arrow key
        /// had been pressed.
        /// </summary>
        [Test]
        public void Pause_OpensOnResume_SoEnterAloneGoesOn()
        {
            OpenPause();
            Assert.Greater(Place("pause-panel").height, 200f);
            CollectionAssert.AreEqual(new[] { "resume-button" }, Selected());

            NextFrame(confirm: true);
            Assert.AreEqual(MenuState.None, Game.CurrentMenu);
            Assert.AreEqual(CrashFlowPhase.None, Game.CrashPhase, "the same run goes on");
            NextFrame();
            Assert.AreEqual(0f, Place("pause-panel").height, "hidden");
        }

        /// <summary>
        /// Browsers keep Escape for leaving full screen, so P pauses as well. Enter in the
        /// same frame was not meant for the menu, which nobody has seen yet.
        /// </summary>
        [Test]
        public void Pause_OpensAndClosesWithEscapeAndP([Values] bool escape)
        {
            OpenGame(new GameState { PlayerControlActive = true });
            NextFrame(escape: escape, pause: !escape, confirm: true);
            Assert.AreEqual(MenuState.Pause, Game.CurrentMenu);
            NextFrame();
            CollectionAssert.AreEqual(new[] { "resume-button" }, Selected());

            NextFrame(step: 1);
            NextFrame(escape: escape, pause: !escape);
            Assert.AreEqual(MenuState.None, Game.CurrentMenu);
            Assert.AreEqual(CrashFlowPhase.None, Game.CrashPhase, "the same run goes on");
        }

        /// <summary>Backspace and B lead back, but nothing is behind the road.</summary>
        [Test]
        public void Pause_ClosesWithBackspace_ButDoesNotOpenWithIt()
        {
            OpenGame(new GameState { PlayerControlActive = true });
            NextFrame(cancel: true);
            Assert.AreEqual(MenuState.None, Game.CurrentMenu);

            Pause();
            NextFrame(cancel: true);
            Assert.AreEqual(MenuState.None, Game.CurrentMenu);
        }

        /// <summary>S is the brake and also one step down: Enter together with it pressed RESTART.</summary>
        [TestCase(-1)]
        [TestCase(1)]
        public void Pause_EnterPressesWhatIsHighlighted_WhateverElseIsPressedWithIt(int step)
        {
            OpenPause();
            NextFrame(step, confirm: true);
            Assert.AreEqual(MenuState.None, Game.CurrentMenu);
            Assert.AreEqual(CrashFlowPhase.None, Game.CrashPhase, "the same run goes on");
        }

        /// <summary>Whoever had bound PAUSE to Enter got nothing but RESUME.</summary>
        [Test]
        public void Pause_EnterPressesWhatIsSelected_AlsoIfItPauses()
        {
            OpenPause();
            for (int i = 0; i < 3; i++)
                NextFrame(step: 1);
            NextFrame(confirm: true, pause: true);
            Assert.AreEqual(MenuState.MainMenu, Game.CurrentMenu);
        }

        /// <summary>P and then the gas right away: in a slow frame, both go down at once.</summary>
        [Test]
        public void Pause_GoesOnWithP_WhateverElseIsPressedWithIt([Values(-1, 1)] int step)
        {
            OpenPause();
            NextFrame(step, pause: true);
            Assert.AreEqual(MenuState.None, Game.CurrentMenu);
            Assert.AreEqual(CrashFlowPhase.None, Game.CrashPhase, "the same run goes on");
        }

        /// <summary>
        /// W and the stick are the gas as well. Up led from RESUME round to MAIN MENU, so
        /// whoever was on the gas again before they pressed Enter lost the run.
        /// </summary>
        [Test]
        public void Pause_GasBeforeEnter_StillGoesOn()
        {
            OpenPause();
            NextFrame(step: -1);
            NextFrame(step: -1);
            CollectionAssert.AreEqual(new[] { "resume-button" }, Selected());

            NextFrame(confirm: true);
            Assert.AreEqual(MenuState.None, Game.CurrentMenu);
            Assert.AreEqual(CrashFlowPhase.None, Game.CrashPhase, "the same run goes on");
        }

        [Test]
        public void Pause_KeysGoFromItemToItem()
        {
            OpenPause();
            string[] downAndAround = PauseItems.Skip(1).Concat(PauseItems).ToArray();
            foreach (string item in downAndAround)
            {
                NextFrame(step: 1);
                CollectionAssert.AreEqual(new[] { item }, Selected());
            }
            foreach (string item in PauseItems.Reverse().Skip(1))
            {
                NextFrame(step: -1);
                CollectionAssert.AreEqual(new[] { item }, Selected());
            }
            Assert.AreEqual(MenuState.Pause, Game.CurrentMenu, "nothing was pressed");
        }

        [TestCase("resume-button", MenuState.None, CrashFlowPhase.None)]
        [TestCase("restart-button", MenuState.None, CrashFlowPhase.Reset)]
        [TestCase("settings-button", MenuState.Settings, CrashFlowPhase.None)]
        [TestCase("pause-menu-button", MenuState.MainMenu, CrashFlowPhase.Reset)]
        [TestCase("quit-button", MenuState.Pause, CrashFlowPhase.None)]     // in the editor it ends the play mode only
        public void Pause_EveryItemDoesWhatItSays(string item, MenuState menuAfter, CrashFlowPhase phaseAfter)
        {
            OpenPause();
            foreach (string above in PauseItems.TakeWhile(other => other != item))
                NextFrame(step: 1);
            CollectionAssert.AreEqual(new[] { item }, Selected());

            NextFrame(confirm: true);
            Assert.AreEqual(menuAfter, Game.CurrentMenu);
            Assert.AreEqual(phaseAfter, Game.CrashPhase);
        }

        [Test]
        public void Pause_KeepsItsPlaceForTheSettings_ButTheNextOneOpensOnResume()
        {
            OpenPause();
            NextFrame(step: 1);
            NextFrame(step: 1);
            NextFrame(confirm: true);
            Assert.AreEqual(MenuState.Settings, Game.CurrentMenu);
            NextFrame();
            Assert.AreEqual(MenuState.Pause, Game.CurrentMenu, "back from the settings");
            NextFrame();
            Assert.Greater(Place("pause-panel").height, 200f);
            CollectionAssert.AreEqual(new[] { "settings-button" }, Selected());

            GameState state = Game;
            GameFlowLogic.ResumeFromPause(ref state);
            Game = state;
            NextFrame();
            NextFrame();
            Pause();
            CollectionAssert.AreEqual(new[] { "resume-button" }, Selected());
        }

        /// <summary>
        /// UI Toolkit moves its focus for as long as a key is down. Whoever paused with W
        /// down saw it race through the menu, and Enter could end the run.
        /// </summary>
        [Test]
        public void Pause_UnityDoesNotMoveThroughItToo()
        {
            OpenPause();
            SizeWindow();
            for (int i = 0; i < 7; i++)
            {
                using (NavigationMoveEvent move = NavigationMoveEvent.GetPooled(Vector2.up))
                    root.panel.visualTree.SendEvent(move);
                At(Vector2.zero);
                Assert.IsNull(root.focusController.focusedElement);
                CollectionAssert.AreEqual(new[] { "resume-button" }, Selected());
            }
        }

        [Test]
        public void Pause_ThatWaitedForASlide_LeavesTheKeysToTheCarForAMoment()
        {
            OpenPause();
            Game = new GameState { RunSuspended = true };
            NextFrame();
            Pause(held: true);
            NextFrame(step: 1, confirm: true);
            CollectionAssert.AreEqual(new[] { "resume-button" }, Selected());
            Assert.AreEqual(MenuState.Pause, Game.CurrentMenu);

            GameState state = Game;
            GameFlowLogic.UpdateHeldPause(ref state, false, GameFlowLogic.HeldPauseResumeGuard);
            Game = state;
            NextFrame(confirm: true);
            Assert.AreEqual(MenuState.None, Game.CurrentMenu);
        }

        #endregion

        #region Settings

        private static readonly string[][] SettingsOnTabs =
        {
            new[]
            {
                "bind-accelerate-primary", "bind-brake-primary", "bind-steer-left-primary", "bind-steer-right-primary",
                "bind-handbrake-primary", "bind-pause-primary", "slider-sensitivity", "slider-deadzone",
                "toggle-invert-steering", "toggle-vibration", "reset-controls"
            },
            new[]
            {
                "slider-master", "slider-music", "slider-sfx", "slider-engine", "slider-ambient", "slider-interface",
                "toggle-mute-bg"
            },
            new[]
            {
                "toggle-fullscreen", "toggle-vsync", "dropdown-quality", "toggle-fps", "toggle-speedometer",
                "toggle-damage", "dropdown-hud-scale"
            },
            new[]
            {
                "dropdown-speed-unit", "toggle-camera-shake", "slider-shake-intensity", "toggle-motion-blur",
                "toggle-tutorials"
            }
        };

        private static readonly string[] Tabs = { "tab-controls", "tab-audio", "tab-display", "tab-gameplay" };

        /// <summary>Opens the settings from the pause menu, on this tab.</summary>
        private void OpenSettings(int tab = 0)
        {
            OpenPause();
            settingsScreen.Initialize(root);
            NextFrame(step: 1);
            NextFrame(step: 1);
            NextFrame(confirm: true);
            Assert.AreEqual(MenuState.Settings, Game.CurrentMenu);
            NextFrame();
            for (int i = 0; i < tab; i++)
                NextFrame(side: 1);
            CollectionAssert.AreEqual(new[] { Tabs[tab] }, Selected());
        }

        /// <summary>Opens the settings and goes down to one of them.</summary>
        private T OpenSetting<T>(string name) where T : VisualElement
        {
            int tab = System.Array.FindIndex(SettingsOnTabs, settings => settings.Contains(name));
            OpenSettings(tab);
            for (int i = 0; i <= System.Array.IndexOf(SettingsOnTabs[tab], name); i++)
                NextFrame(step: 1);
            CollectionAssert.AreEqual(new[] { name }, Selected());
            return root.Q<T>(name);
        }

        /// <summary>
        /// Nothing was marked, and the arrow keys went wherever UI Toolkit found the next
        /// thing, also out of the part of the list that shows.
        /// </summary>
        [Test]
        public void Settings_KeysGoThroughEveryRow_AndItAlwaysShows([Values(1, -1)] int step, [Values(0, 1, 2, 3)] int tab)
        {
            OpenSettings(tab);
            VisualElement list = root.Q<ScrollView>("settings-content").contentViewport;
            IEnumerable<string> rows = SettingsOnTabs[tab].Append("settings-apply");
            foreach (string name in (step > 0 ? rows : rows.Reverse()).Append(Tabs[tab]))
            {
                NextFrame(step);
                CollectionAssert.AreEqual(new[] { name }, Selected());

                VisualElement selected = root.Q(name);
                if (!list.Contains(selected))
                    continue;
                VisualElement row = selected.parent.ClassListContains("tab-content") ? selected : selected.parent;
                AssertShows(row, list);
                int place = row.parent.IndexOf(row);
                if (place > 0 && row.parent[place - 1] is Label heading)
                    AssertShows(heading, list);
                Assert.AreEqual(0f, root.Q<ScrollView>("settings-content").horizontalScroller.worldBound.height, "too wide");
            }
        }

        private static void AssertShows(VisualElement part, VisualElement list)
        {
            string name = $"{part} {part.Q<Label>()?.text}";
            Assert.GreaterOrEqual(part.worldBound.yMin, list.worldBound.yMin, name);
            Assert.LessOrEqual(part.worldBound.yMax, list.worldBound.yMax, name);
            Assert.GreaterOrEqual(part.worldBound.xMin, list.worldBound.xMin, name);
            Assert.LessOrEqual(part.worldBound.xMax, list.worldBound.xMax, name);
        }

        /// <summary>The frame always takes its room, or everything would jump with every key.</summary>
        [Test]
        public void Settings_NothingMovesWithTheSelection([Values(0, 1, 2, 3)] int tab, [Values(1f, FullHd)] float scale)
        {
            OpenSettings(tab);
            Enlarge(scale);
            VisualElement page = root.Q("settings-content").Q("unity-content-container");
            Dictionary<VisualElement, Rect> Places()
            {
                return root.Q("settings-panel").Query().Where(part => part.worldBound.height > 0f && (part is Label || part is Button || part is Toggle || part is Slider)).ToList()
                    .ToDictionary(part => part, part => page.Contains(part) ? page.WorldToLocal(part.worldBound) : part.worldBound);
            }

            Dictionary<VisualElement, Rect> places = Places();
            Assert.Greater(places.Count, 15);
            for (int i = 0; i < SettingsOnTabs[tab].Length + 2; i++)
            {
                NextFrame(step: 1);
                foreach (KeyValuePair<VisualElement, Rect> now in Places())
                    Assert.Less((now.Value.position - places[now.Key].position).magnitude, 0.01f, $"{now.Key.name} {(now.Key as TextElement)?.text}, {Selected()[0]} selected");
            }
        }

        [Test]
        public void Settings_LeftAndRight_OpenTheNextTab()
        {
            OpenSettings();
            foreach (int side in new[] { 1, 1, 1, 1, -1, -1, -1, -1 })
            {
                int before = System.Array.FindIndex(Tabs, tab => root.Q(tab).ClassListContains("active"));
                NextFrame(side: side);
                int open = (before + side + Tabs.Length) % Tabs.Length;
                CollectionAssert.AreEqual(new[] { Tabs[open] }, Selected());
                for (int tab = 0; tab < Tabs.Length; tab++)
                {
                    Assert.AreEqual(tab == open, root.Q(Tabs[tab]).ClassListContains("active"));
                    Assert.AreEqual(tab == open, root.Q(SettingsOnTabs[tab][0]).worldBound.height > 0f, Tabs[tab]);
                }
            }
            NextFrame(confirm: true);
            CollectionAssert.AreEqual(new[] { Tabs[0] }, Selected(), "it is open already");
            Assert.AreEqual(MenuState.Settings, Game.CurrentMenu);
        }

        /// <summary>The white border goes on into the rows, so the open tab needs a look of its own.</summary>
        [Test]
        public void Settings_OpenTabLooksOpen([Values(0, 1, 2, 3)] int tab)
        {
            OpenSettings(tab);
            AssertLooksOpen(Tabs, tab);
            NextFrame(step: 1);
            AssertLooksOpen(Tabs, tab);
        }

        private void AssertLooksOpen(string[] buttons, int open)
        {
            for (int i = 0; i < buttons.Length; i++)
                Assert.AreEqual(i == open ? 0.2f : 0f, root.Q(buttons[i]).resolvedStyle.backgroundColor.a, 0.01f, buttons[i]);
        }

        [Test]
        public void Settings_EveryTabStartsAtItsTop()
        {
            OpenSettings();
            var list = root.Q<ScrollView>("settings-content");
            foreach (string _ in SettingsOnTabs[0])
                NextFrame(step: 1);
            Assert.Greater(list.scrollOffset.y, 0f, "down at the last one");
            NextFrame(step: 1);
            NextFrame(step: 1);
            NextFrame(side: 1);
            Assert.AreEqual(0f, list.scrollOffset.y);
        }

        /// <summary>It was as high as what is on the tab, so the tabs jumped up and down.</summary>
        [Test]
        public void Settings_KeepTheirSizeOnEveryTab()
        {
            OpenSettings();
            Rect panel = Place("settings-panel");
            for (int tab = 0; tab < Tabs.Length; tab++)
            {
                NextFrame(side: 1);
                Assert.AreEqual(panel, Place("settings-panel"));
            }
        }

        /// <summary>The drop-downs were so low that "High" lost the lower part of its g.</summary>
        [Test]
        public void Settings_NoTextIsCutOff([Values(0, 1, 2, 3)] int tab)
        {
            OpenSettings(tab);
            List<TextElement> texts = root.Q("settings-panel").Query<TextElement>()
                .Where(part => part.worldBound.height > 0f && !string.IsNullOrEmpty(part.text)).ToList();
            Assert.Greater(texts.Count, 10);
            foreach (TextElement part in texts)
            {
                Vector2 needs = part.MeasureTextSize(part.text, 0f, VisualElement.MeasureMode.Undefined, 0f, VisualElement.MeasureMode.Undefined);
                Assert.GreaterOrEqual(part.contentRect.width, needs.x - 1f, part.text);
                Assert.GreaterOrEqual(part.contentRect.height, needs.y - 1f, part.text);
            }
        }

        /// <summary>A browser has no use for two of them.</summary>
        [Test]
        public void Settings_KeysPassWhatThePlatformDoesNotHave()
        {
            OpenSettings(tab: 2);
            root.Q("toggle-fullscreen").parent.style.display = DisplayStyle.None;
            root.Q("toggle-vsync").parent.style.display = DisplayStyle.None;
            NextFrame();
            NextFrame(step: 1);
            CollectionAssert.AreEqual(new[] { "dropdown-quality" }, Selected());
        }

        [Test]
        public void Settings_EveryActionHasTwoKeysSideBySide()
        {
            OpenSetting<Button>("bind-accelerate-primary");
            NextFrame(side: 1);
            CollectionAssert.AreEqual(new[] { "bind-accelerate-alt" }, Selected());
            NextFrame(side: 1);
            CollectionAssert.AreEqual(new[] { "bind-accelerate-alt" }, Selected(), "the last one");
            NextFrame(step: 1);
            CollectionAssert.AreEqual(new[] { "bind-brake-alt" }, Selected(), "straight down");
            NextFrame(side: -1);
            CollectionAssert.AreEqual(new[] { "bind-brake-primary" }, Selected());
            NextFrame(side: -1);
            CollectionAssert.AreEqual(new[] { "bind-brake-primary" }, Selected(), "the first one");
        }

        /// <summary>APPLY and BACK are two in a row as well, but whoever comes down to them means APPLY.</summary>
        [Test]
        public void Settings_SecondKey_DoesNotLeadToBack()
        {
            OpenSetting<Button>("bind-pause-primary");
            NextFrame(side: 1);
            CollectionAssert.AreEqual(new[] { "bind-pause-alt" }, Selected());
            foreach (string name in SettingsOnTabs[0].SkipWhile(name => name != "bind-pause-primary").Skip(1).Append("settings-apply"))
            {
                NextFrame(step: 1);
                CollectionAssert.AreEqual(new[] { name }, Selected());
            }
        }

        [Test]
        public void Settings_EnterPressesTheSelectedButton_Once([Values("bind-pause-primary", "reset-controls")] string name)
        {
            var button = OpenSetting<Button>(name);
            int presses = 0;
            button.clicked += () => presses++;
            NextFrame(confirm: true);
            Assert.AreEqual(1, presses);
            NextFrame();
            Assert.AreEqual(1, presses);
            CollectionAssert.AreEqual(new[] { name }, Selected());
        }

        [Test]
        public void Settings_EnterPressesWhatIsHighlighted_WhateverElseIsPressedWithIt([Values(-1, 1)] int step)
        {
            var speedometer = OpenSetting<Toggle>("toggle-speedometer");
            bool before = speedometer.value;
            NextFrame(step, confirm: true);
            Assert.AreEqual(!before, speedometer.value);
            CollectionAssert.AreEqual(new[] { "toggle-speedometer" }, Selected());
        }

        [Test]
        public void Settings_LeftAndRight_MoveASliderByFullSteps()
        {
            var music = OpenSetting<Slider>("slider-music");
            var label = root.Q<Label>("value-music");
            music.value = 0.72f;
            foreach (string percent in new[] { "75%", "80%", "85%", "90%", "95%", "100%", "100%" })
            {
                NextFrame(side: 1);
                Assert.AreEqual(percent, label.text);
            }
            NextFrame(side: -1);
            Assert.AreEqual("95%", label.text);

            music.value = 0.03f;
            NextFrame(side: -1);
            Assert.AreEqual("0%", label.text);
            NextFrame(side: -1);
            Assert.AreEqual("0%", label.text);
        }

        /// <summary>Its label has one digit after the point, so smaller steps would not show.</summary>
        [Test]
        public void Settings_EveryStepOfTheSensitivityShows()
        {
            var sensitivity = OpenSetting<Slider>("slider-sensitivity");
            sensitivity.value = 0.5f;
            var texts = new List<string>();
            for (int i = 0; i < 15; i++)
            {
                NextFrame(side: 1);
                texts.Add(root.Q<Label>("value-sensitivity").text);
            }
            CollectionAssert.AllItemsAreUnique(texts);
            Assert.AreEqual(2f, sensitivity.value);
        }

        [Test]
        public void Settings_HeldKey_MovesASliderAllTheWay_ButOnlyThatSlider()
        {
            var music = OpenSetting<Slider>("slider-music");
            var sfx = root.Q<Slider>("slider-sfx");
            music.value = sfx.value = 0f;
            NextFrame(side: 1);
            for (int i = 0; i < 100; i++)
                NextFrame(held: 1);
            Assert.AreEqual(1f, music.value);

            NextFrame(step: 1, held: 1);
            for (int i = 0; i < 100; i++)
                NextFrame(held: 1);
            CollectionAssert.AreEqual(new[] { "slider-sfx" }, Selected());
            Assert.AreEqual(0f, sfx.value, "the key was meant for the one before");
        }

        /// <summary>Whoever steers right as they open the settings, or holds the key too long, must not race through the tabs.</summary>
        [Test]
        public void Settings_HeldKey_MovesNothingElse([Values("tab-controls", "dropdown-speed-unit")] string name)
        {
            if (name == Tabs[0])
                OpenSettings();
            else
                OpenSetting<VisualElement>(name);
            for (int i = 0; i < 100; i++)
                NextFrame(held: 1);
            CollectionAssert.AreEqual(new[] { name }, Selected(), "held since before");

            NextFrame(side: 1);
            string[] afterOnePress = Selected();
            int choice = root.Q<DropdownField>("dropdown-speed-unit").index;
            for (int i = 0; i < 100; i++)
                NextFrame(held: 1);
            CollectionAssert.AreEqual(afterOnePress, Selected());
            Assert.AreEqual(choice, root.Q<DropdownField>("dropdown-speed-unit").index);
        }

        [Test]
        public void Settings_SwitchGoesToTheSideOfTheKey_AndEnterFlipsIt()
        {
            var motionBlur = OpenSetting<Toggle>("toggle-motion-blur");
            foreach (int side in new[] { -1, -1, 1, 1, -1 })
            {
                NextFrame(side: side);
                Assert.AreEqual(side > 0, motionBlur.value);
            }
            NextFrame(confirm: true);
            Assert.IsTrue(motionBlur.value);
            NextFrame(confirm: true);
            Assert.IsFalse(motionBlur.value);
        }

        [Test]
        public void Settings_ChoiceChangesInPlace()
        {
            var quality = OpenSetting<DropdownField>("dropdown-quality");
            int last = quality.choices.Count - 1;
            quality.index = 0;
            NextFrame(side: -1);
            Assert.AreEqual(0, quality.index);
            for (int i = 1; i <= last; i++)
            {
                NextFrame(side: 1);
                Assert.AreEqual(quality.choices[i], quality.value);
            }
            NextFrame(side: 1);
            Assert.AreEqual(last, quality.index);
            NextFrame(confirm: true);
            Assert.AreEqual(0, quality.index, "Enter goes round");
            Assert.IsFalse(settingsScreen.IsListOpen);
        }

        /// <summary>In between there was a frame without any menu, with the mouse as well.</summary>
        [Test]
        public void Settings_ApplyAndBack_LeadBackToTheMenuBefore([Values(0, 1)] int column, [Values] bool mouse)
        {
            OpenSettings(tab: 1);
            NextFrame(step: -1);
            CollectionAssert.AreEqual(new[] { "settings-apply" }, Selected());
            for (int i = 0; i < column; i++)
                NextFrame(side: 1);
            string button = column == 0 ? "settings-apply" : "settings-back";
            CollectionAssert.AreEqual(new[] { button }, Selected());

            if (mouse)
                Click(button);
            else
                NextFrame(confirm: true);
            Assert.IsFalse(settingsScreen.IsOpen);
            NextFrame();
            NextFrame();
            Assert.AreEqual(MenuState.Pause, Game.CurrentMenu);
            CollectionAssert.AreEqual(new[] { "settings-button" }, Selected());

            NextFrame(confirm: true);
            NextFrame();
            CollectionAssert.AreEqual(new[] { "tab-controls" }, Selected(), "they always open the same way");
        }

        [Test]
        public void Settings_EscapeLeadsBack()
        {
            OpenSettings();
            NextFrame(escape: true);
            NextFrame();
            Assert.IsFalse(settingsScreen.IsOpen);
            Assert.AreEqual(MenuState.Pause, Game.CurrentMenu);
        }

        /// <summary>A click opens the list of a drop-down, and Unity works that with the same keys.</summary>
        [Test]
        public void Settings_LeaveTheKeysToAnOpenList()
        {
            var quality = OpenSetting<DropdownField>("dropdown-quality");
            string choice = quality.value;
            VisualElement list = OpenList(quality);

            NextFrame(step: 1);
            NextFrame(side: 1);
            NextFrame(confirm: true);
            NextFrame(escape: true);
            CollectionAssert.AreEqual(new[] { "dropdown-quality" }, Selected());
            Assert.AreEqual(choice, quality.value);
            Assert.IsTrue(settingsScreen.IsOpen);

            list.RemoveFromHierarchy();
            Assert.IsFalse(settingsScreen.IsListOpen);
            NextFrame(step: 1);
            CollectionAssert.AreEqual(new[] { "toggle-fps" }, Selected());
        }

        private static IEnumerable<string> Dropdowns => SettingsOnTabs.SelectMany(settings => settings).Where(name => name.StartsWith("dropdown-"));

        /// <summary>Opens the list of a drop-down. A click does that with the panel's next update, and there is none in a test.</summary>
        private VisualElement OpenList(DropdownField field)
        {
            SizeWindow();
            using (NavigationSubmitEvent submit = NavigationSubmitEvent.GetPooled())
            {
                submit.target = field;
                field.SendEvent(submit);
            }
            At(Vector2.zero);
            Assert.IsTrue(settingsScreen.IsListOpen);
            return root.panel.visualTree.Q(className: GenericDropdownMenu.ussClassName);
        }

        private static List<VisualElement> Entries(VisualElement list) => list.Query(className: GenericDropdownMenu.itemUssClassName).ToList();

        /// <summary>
        /// Unity adds the lists to the panel, outside the HUD document, whose style sheet did
        /// not reach them: they were almost white, with a blue bar, and their text was smaller.
        /// </summary>
        [Test]
        public void Settings_ListLooksLikeItsField([ValueSource(nameof(Dropdowns))] string name)
        {
            var field = OpenSetting<DropdownField>(name);
            VisualElement list = OpenList(field);
            VisualElement frame = list.Q(className: GenericDropdownMenu.containerOuterUssClassName);
            Color background = frame.resolvedStyle.backgroundColor;
            Assert.AreEqual(1f, background.a, "what is behind it does not show");
            Assert.Less(background.maxColorComponent, 0.1f);
            Assert.AreEqual(Color.cyan, frame.resolvedStyle.borderTopColor);
            foreach (VisualElement part in frame.Query().Where(part => part != frame && part.worldBound.height > 0f).ToList())
                Assert.AreEqual(0f, part.resolvedStyle.backgroundColor.a, part.ToString());

            IResolvedStyle text = field.Q<TextElement>().resolvedStyle;
            CollectionAssert.AreEqual(field.choices, Entries(list).Select(entry => entry.Q<Label>().text));
            PointAt(Entries(list)[field.index].worldBound.center);  // Unity makes its text and its check mark white
            foreach (VisualElement entry in Entries(list))
            {
                Label label = entry.Q<Label>();
                Assert.AreEqual(text.color, label.resolvedStyle.color);
                Assert.AreEqual(text.fontSize, label.resolvedStyle.fontSize);
                VisualElement check = entry.Q(className: GenericDropdownMenu.checkmarkUssClassName);
                Assert.AreEqual(text.color, check.resolvedStyle.unityBackgroundImageTintColor);
                Assert.AreEqual(label.text == field.value, check.visible);
            }
        }

        [Test]
        public void Settings_ListStandsRightUnderItsField([ValueSource(nameof(Dropdowns))] string name, [Values(1f, FullHd, 540f / Height)] float scale)
        {
            var field = OpenSetting<DropdownField>(name);
            Enlarge(scale);
            float pixel = 1f / scale + 0.01f;
            VisualElement list = OpenList(field);
            VisualElement frame = list.Q(className: GenericDropdownMenu.containerOuterUssClassName);
            AssertShows(frame, root.Q("settings-panel"));
            Rect input = field.Q(className: "unity-base-popup-field__input").worldBound;
            Assert.AreEqual(input.xMin, frame.worldBound.xMin, pixel);
            Assert.AreEqual(input.xMax, frame.worldBound.xMax, pixel);
            Assert.Greater(frame.worldBound.yMin, input.yMax);
            Assert.Less(frame.worldBound.yMin, input.yMax + 5f);

            Rect text = field.Q<TextElement>().worldBound, arrow = field.Q(className: "unity-base-popup-field__arrow").worldBound;
            foreach (VisualElement entry in Entries(list))
            {
                AssertShows(entry, list.Q("unity-content-viewport"));
                Label label = entry.Q<Label>();
                Assert.AreEqual(text.xMin, label.worldBound.xMin, pixel);
                Assert.AreEqual(arrow.center.x, entry.Q(className: GenericDropdownMenu.checkmarkUssClassName).worldBound.center.x, 2f);
                Assert.GreaterOrEqual(entry.worldBound.height, label.worldBound.height, "the text fits");
            }
        }

        [Test]
        public void Settings_ListMarksWhatTheMouseIsOn_AndAClickChoosesIt([ValueSource(nameof(Dropdowns))] string name)
        {
            var field = OpenSetting<DropdownField>(name);
            VisualElement list = OpenList(field);
            List<VisualElement> entries = Entries(list);
            float[] Marks() => entries.Select(entry => entry.resolvedStyle.backgroundColor.a).ToArray();
            Assert.AreEqual(0f, Marks().Max());
            for (int i = 0; i < entries.Count; i++)
            {
                PointAt(entries[i].worldBound.center);
                Assert.AreEqual(0.1f, Marks()[i], 0.01f, "as strong as on the field");
                Assert.AreEqual(1, Marks().Count(mark => mark > 0f), "only this one");
            }

            int other = field.index == 0 ? 1 : 0;
            Vector2 place = entries[other].worldBound.center;
            PointAt(place);
            Press(EventType.MouseDown, place);
            Press(EventType.MouseUp, place);
            Assert.AreEqual(field.choices[other], field.value);
            Assert.IsFalse(settingsScreen.IsListOpen);
            CollectionAssert.AreEqual(new[] { name }, Selected());
        }

        /// <summary>
        /// The first step led to the top or the bottom, wherever the choice was. Before it nothing is
        /// marked: the mouse button that opened the list would choose that when it is let go.
        /// </summary>
        [Test]
        public void Settings_StepsInAList_GoOnFromTheChoice([ValueSource(nameof(Dropdowns))] string name, [Values(1, -1)] int step)
        {
            var field = OpenSetting<DropdownField>(name);
            int last = field.choices.Count - 1;
            for (int choice = 0; choice <= last; choice++)
            {
                field.index = choice;
                List<VisualElement> entries = Entries(OpenList(field));
                CollectionAssert.IsEmpty(Marked(entries));
                for (int i = 1; i <= last + 1; i++)
                {
                    StepInList(step);
                    CollectionAssert.AreEqual(new[] { Mathf.Clamp(choice + i * step, 0, last) }, Marked(entries));
                }
                SendToList(NavigationSubmitEvent.GetPooled());
                Assert.AreEqual(step > 0 ? last : 0, field.index);
            }
        }

        [Test]
        public void Settings_StepsInAList_GoOnFromTheMouse([Values(1, -1)] int step)
        {
            var field = OpenSetting<DropdownField>("dropdown-quality");
            field.index = 3;
            List<VisualElement> entries = Entries(OpenList(field));
            PointAt(entries[1].worldBound.center);
            StepInList(step);
            CollectionAssert.AreEqual(new[] { 1 + step }, Marked(entries));
        }

        /// <summary>
        /// In the frame in which a list opens, the keys are not for it yet. One that was held down in it
        /// led to more and more steps, and the game never came out of that frame.
        /// </summary>
        [Test]
        public void Settings_KeyInTheFrameInWhichAListOpens_IsNotForIt([ValueSource(nameof(Dropdowns))] string name, [Values(1, -1)] int step)
        {
            var field = OpenSetting<DropdownField>(name);
            field.index = step > 0 ? 0 : field.choices.Count - 1;   // one step too many is enough to notice, and comes to an end
            List<VisualElement> entries = Entries(OpenList(field));
            using (NavigationMoveEvent key = NavigationMoveEvent.GetPooled(new Vector2(0f, -step)))
            {
                key.target = root.panel.visualTree;
                key.target.SendEvent(key);
            }
            CollectionAssert.IsEmpty(Marked(entries));

            StepInList(step);
            CollectionAssert.AreEqual(new[] { field.index + step }, Marked(entries));
        }

        /// <summary>Unity marks nothing in a list in which every entry is disabled. Every step would lead to more of them there.</summary>
        [Test]
        public void Settings_StepsInAList_DoNotLeadToMoreOfThem()
        {
            var field = OpenSetting<DropdownField>("dropdown-quality");
            field.index = 0;    // to one more each, which ends at Unity's limit of 500. With any other choice it would never end
            Entries(OpenList(field)).ForEach(entry => entry.SetEnabled(false));
            int steps = 0;
            root.panel.visualTree.RegisterCallback<NavigationMoveEvent>(_ => steps++, TrickleDown.TrickleDown);
            StepInList(1);
            Assert.AreEqual(2, steps, "the key, and the one that goes on from the choice");
        }

        private void StepInList(int step) => SendToList(NavigationMoveEvent.GetPooled(new Vector2(0f, -step)));

        private int[] Marked(List<VisualElement> entries)
        {
            At(Vector2.zero);
            return Enumerable.Range(0, entries.Count).Where(i => entries[i].resolvedStyle.backgroundColor.a > 0f).ToArray();
        }

        /// <summary>After a turn of the mouse wheel nobody could see what Enter would press.</summary>
        [Test]
        public void Settings_KeysOnlyShowWhatTheWheelHasHidden()
        {
            var reset = OpenSetting<Button>("reset-controls");
            int presses = 0;
            reset.clicked += () => presses++;
            HideWithTheWheel(reset);
            NextFrame(confirm: true);
            Assert.AreEqual(0, presses);
            AssertShows(reset, root.Q<ScrollView>("settings-content").contentViewport);
            NextFrame(confirm: true);
            Assert.AreEqual(1, presses);

            var deadzone = root.Q<Slider>("slider-deadzone");
            for (int i = 0; i < 3; i++)
                NextFrame(step: -1);
            CollectionAssert.AreEqual(new[] { "slider-deadzone" }, Selected());
            float before = deadzone.value;
            HideWithTheWheel(deadzone);
            NextFrame(side: 1);
            Assert.AreEqual(before, deadzone.value);
            AssertShows(deadzone.parent, root.Q<ScrollView>("settings-content").contentViewport);
            NextFrame(side: 1);
            Assert.Greater(deadzone.value, before);
        }

        private void HideWithTheWheel(VisualElement setting)
        {
            var list = root.Q<ScrollView>("settings-content");
            list.scrollOffset = Vector2.zero;
            At(Vector2.zero);
            Assert.Greater(setting.worldBound.yMin, list.contentViewport.worldBound.yMax);
        }

        /// <summary>The mouse and the keys work on the same thing.</summary>
        [Test]
        public void Settings_PressSelectsWhatItIsOn()
        {
            OpenSettings();
            SizeWindow();
            // The keys would scroll up to the heading of the first one
            root.Q<ScrollView>("settings-content").scrollOffset = new Vector2(0f, 45f);
            At(Vector2.zero);

            foreach (string name in new[]
                     {
                         "bind-accelerate-primary", "bind-brake-alt", "bind-handbrake-primary", "tab-gameplay", "toggle-camera-shake", "slider-shake-intensity",
                         "tab-audio", "slider-music", "slider-master", "settings-back"
                     })
            {
                Vector2 place = root.Q(name).worldBound.center;
                Press(EventType.MouseDown, place);
                CollectionAssert.AreEqual(new[] { name }, Selected());
                Assert.AreEqual(place, root.Q(name).worldBound.center, "it stays under the mouse");
                Press(EventType.MouseUp, place);
            }
            Assert.IsFalse(settingsScreen.IsOpen, "BACK");
        }

        /// <summary>Between the buttons is nothing, but the name of a setting is a part of it.</summary>
        [Test]
        public void Settings_PressBesideAButton_ChangesNothing()
        {
            OpenSettings(tab: 1);
            SizeWindow();
            Press(EventType.MouseDown, root.Q("slider-music").parent.Q<Label>().worldBound.center);
            CollectionAssert.AreEqual(new[] { "slider-music" }, Selected());

            Rect buttons = root.Q("settings-buttons").worldBound, apply = root.Q("settings-apply").worldBound;
            Assert.Greater(apply.yMin, buttons.yMin + 2f);
            Press(EventType.MouseDown, new Vector2(apply.center.x, buttons.yMin + 1f));
            CollectionAssert.AreEqual(new[] { "slider-music" }, Selected());
        }

        /// <summary>The window has no size in a test, so nothing would be above anything, nor under the mouse.</summary>
        private void SizeWindow()
        {
            VisualElement window = root.panel.visualTree;
            window.style.width = root.style.width;
            window.style.height = root.style.height;
            At(Vector2.zero);
        }

        private void Press(EventType type, Vector2 place)
        {
            var mouse = new Event { type = type, mousePosition = place, clickCount = 1 };
            if (type == EventType.MouseDown)
                using (PointerDownEvent down = PointerDownEvent.GetPooled(mouse))
                    root.panel.visualTree.SendEvent(down);
            else
                using (PointerUpEvent up = PointerUpEvent.GetPooled(mouse))
                    root.panel.visualTree.SendEvent(up);
            At(Vector2.zero);
            Assert.AreEqual(1, WindowsOnScreen().Length, "still one, until the next frame");
        }

        private void PointAt(Vector2 place)
        {
            using (PointerMoveEvent move = PointerMoveEvent.GetPooled(new Event { type = EventType.MouseMove, mousePosition = place }))
                root.panel.visualTree.SendEvent(move);
            At(Vector2.zero);
        }

        private void Click(string name)
        {
            SizeWindow();
            Vector2 place = root.Q(name).worldBound.center;
            Press(EventType.MouseDown, place);
            Press(EventType.MouseUp, place);
        }

        #endregion

        #region Mode Selection

        private static readonly string[] Modes = { "mode-nightflow", "mode-redline", "mode-ghost", "mode-freeflow" };
        private Entity modeOfTheRun;

        private GameMode ModeOfTheRun => world.EntityManager.GetComponentData<GameModeState>(modeOfTheRun).CurrentMode;

        private void OpenModes()
        {
            modeOfTheRun = world.EntityManager.CreateEntity();
            world.EntityManager.AddComponentData(modeOfTheRun, new GameModeState());
            OpenGame(new GameState { CurrentMenu = MenuState.ModeSelect });
        }

        private void AssertModes(int chosen, string selected)
        {
            CollectionAssert.AreEqual(new[] { Modes[chosen] }, Modes.Where(card => root.Q(card).ClassListContains("selected")));
            CollectionAssert.AreEqual(new[] { selected }, Selected());
            for (int i = 0; i < Modes.Length; i++)
                Assert.AreEqual(i == chosen ? 1f : 0.5f, root.Q(Modes[i]).resolvedStyle.borderTopColor.a, 0.01f, Modes[i]);
        }

        [Test]
        public void Modes_LeftAndRightChoose_AndEnterStarts([Values(1, -1)] int side)
        {
            OpenModes();
            for (int i = 0; i <= 5; i++)
            {
                if (i > 0)
                    NextFrame(side: side);
                int chosen = (i * side + 8) % 4;
                AssertModes(chosen, Modes[chosen]);
            }
            NextFrame(confirm: true);
            Assert.AreEqual(MenuState.None, Game.CurrentMenu);
            Assert.AreEqual(side > 0 ? GameMode.Redline : GameMode.Freeflow, ModeOfTheRun);
        }

        /// <summary>BACK could only be clicked.</summary>
        [Test]
        public void Modes_UpAndDownLeadToTheButtons_AndToTheModesAgain([Values(1, -1)] int step)
        {
            OpenModes();
            NextFrame(side: 1);
            NextFrame(step);
            AssertModes(1, "mode-start");
            NextFrame(side: -1);
            AssertModes(1, "mode-start");
            NextFrame(side: 1);
            AssertModes(1, "mode-back");
            NextFrame(side: 1);
            AssertModes(1, "mode-back");
            NextFrame(step);
            AssertModes(1, "mode-redline");

            NextFrame(step);
            NextFrame(confirm: true);
            Assert.AreEqual(MenuState.None, Game.CurrentMenu);
            Assert.AreEqual(GameMode.Redline, ModeOfTheRun);
        }

        [Test]
        public void Modes_TwoDirectionsAtOnce_AreOneStep()
        {
            OpenModes();
            NextFrame(step: 1, side: 1);
            AssertModes(0, "mode-start");
            NextFrame(step: 1, side: 1);
            AssertModes(0, "mode-nightflow");
        }

        /// <summary>
        /// Whoever starts a run steers right away, and in a slow browser both keys fall
        /// into one frame. Enter and D started the mode next to the selected one.
        /// </summary>
        [Test]
        public void Modes_EnterPressesWhatIsHighlighted_WhateverElseIsPressedWithIt(
            [Values("mode-redline", "mode-start", "mode-back")] string highlighted, [Values(-1, 1)] int way, [Values] bool sideways)
        {
            OpenModes();
            NextFrame(side: 1);
            if (highlighted != "mode-redline")
                NextFrame(step: 1);
            if (highlighted == "mode-back")
                NextFrame(side: 1);
            AssertModes(1, highlighted);

            NextFrame(step: sideways ? 0 : way, side: sideways ? way : 0, confirm: true);
            Assert.AreEqual(highlighted == "mode-back" ? MenuState.MainMenu : MenuState.None, Game.CurrentMenu);
            Assert.AreEqual(highlighted == "mode-back" ? GameMode.Nightflow : GameMode.Redline, ModeOfTheRun);
        }

        [Test]
        public void Modes_EscapeLeadsBack_AlsoTogetherWithEnter()
        {
            OpenModes();
            NextFrame(escape: true, confirm: true);
            Assert.AreEqual(MenuState.MainMenu, Game.CurrentMenu);
        }

        [Test]
        public void Modes_BackLeadsBack_AndTheyOpenOnTheModeAgain()
        {
            OpenModes();
            NextFrame(side: -1);
            NextFrame(step: 1);
            NextFrame(side: 1);
            NextFrame(confirm: true);
            Assert.AreEqual(MenuState.MainMenu, Game.CurrentMenu);

            OpenAgain(MenuState.ModeSelect);
            AssertModes(3, "mode-freeflow");
        }

        [Test]
        public void Modes_KeysGoOnFromTheCardThatWasClicked()
        {
            OpenModes();
            SizeWindow();
            NextFrame(step: 1);
            Vector2 ghost = root.Q("mode-ghost").worldBound.center;
            Press(EventType.MouseDown, ghost);
            Press(EventType.MouseUp, ghost);
            NextFrame();
            AssertModes(2, "mode-ghost");
            Press(EventType.MouseUp, Vector2.zero);     // the card under the mouse is bright, too
            NextFrame(side: 1);
            AssertModes(3, "mode-freeflow");
        }

        /// <summary>They opened on NIGHTFLOW after every start of the game, and every reload of the page.</summary>
        [TestCase(0, 0)]
        [TestCase(1, 1)]
        [TestCase(2, 2)]
        [TestCase(3, 3)]
        [TestCase(9, 3)]    // saved by a later version
        public void Modes_OpenOnTheOneThatWasPlayedLast(int saved, int mode)
        {
            var data = new Save.NightflowSaveData();
            data.Settings.Gameplay.LastPlayedMode = (Save.GameMode)saved;
            HaveSaved(JsonUtility.FromJson<Save.NightflowSaveData>(JsonUtility.ToJson(data)));
            typeof(Save.SaveManager).GetMethod("ValidateSaveData", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(saves, null);

            OpenModes();
            AssertModes(mode, Modes[mode]);
            NextFrame(side: 1);
            AssertModes((mode + 1) % 4, Modes[(mode + 1) % 4]);
            NextFrame(side: -1);
            NextFrame(confirm: true);
            Assert.AreEqual((GameMode)mode, ModeOfTheRun);
        }

        /// <summary>The page can be closed at any time, so this does not wait for the next regular save.</summary>
        [Test]
        public void Modes_StartSavesTheModeAtOnce_ButOnlyAnotherOne([Values(1, 2, 3)] int mode)
        {
            HaveSaved(new Save.NightflowSaveData());
            Save.GameplaySettings gameplay = saves.GetSettings().Gameplay;
            OpenModes();
            for (int i = 0; i < mode; i++)
                NextFrame(side: 1);
            NextFrame(escape: true);
            Assert.AreEqual(Save.GameMode.Nightflow, gameplay.LastPlayedMode, "nothing was played");
            Assert.IsFalse(SavesNow());

            OpenAgain(MenuState.ModeSelect);
            NextFrame(confirm: true);
            Assert.AreEqual(ModeOfTheRun.ToString(), gameplay.LastPlayedMode.ToString());
            Assert.AreEqual((GameMode)mode, ModeOfTheRun);
            Assert.IsTrue(SavesNow());

            OpenAgain(MenuState.ModeSelect);
            NextFrame(confirm: true);
            Assert.IsFalse(SavesNow());
        }

        /// <summary>Whether the next update of the SaveManager would write the file. It does not come in a test, so this takes its place.</summary>
        private bool SavesNow()
        {
            FieldInfo Field(string name) => typeof(Save.SaveManager).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
            bool now = (bool)Field("isDirty").GetValue(saves) && (float)Field("autoSaveTimer").GetValue(saves) >= (float)Field("autoSaveInterval").GetValue(saves);
            Field("isDirty").SetValue(saves, false);
            Field("autoSaveTimer").SetValue(saves, 0f);
            return now;
        }

        #endregion

        #region High Scores and Credits

        private void OpenScreen(MenuState menuState)
        {
            OpenGame(new GameState { CurrentMenu = menuState });
        }

        /// <summary>From the main menu, so that it reads its runs again.</summary>
        private void OpenAgain(MenuState menuState)
        {
            Game = new GameState { CurrentMenu = MenuState.MainMenu };
            NextFrame();
            Game = new GameState { CurrentMenu = menuState };
            NextFrame();
            NextFrame();
        }

        /// <summary>What is saved on this machine. The game does not start this SaveManager, so it leaves the files alone.</summary>
        private void HaveSaved(Save.NightflowSaveData data)
        {
            if (saves == null)
                saves = new GameObject("Saves").AddComponent<Save.SaveManager>();
            SaveManagerInUse.SetValue(null, saves);
            typeof(Save.SaveManager).GetField("saveData", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(saves, data);
        }

        private void SaveRuns(int nightflow, int redline = 0)
        {
            var runs = new Save.LeaderboardData();
            for (int i = 0; i < nightflow; i++)
                runs.NightflowScores.Add(new Save.HighScoreEntry("ACE", 1234567 - i, Save.GameMode.Nightflow));
            for (int i = 0; i < redline; i++)
                runs.RedlineScores.Add(new Save.HighScoreEntry("ZED", 5 - i, Save.GameMode.Redline));
            runs.AllScores.AddRange(runs.NightflowScores.Concat(runs.RedlineScores));
            HaveSaved(new Save.NightflowSaveData { Leaderboard = runs });
        }

        private List<VisualElement> Runs()
        {
            return root.Query(className: "leaderboard-entry").Where(row => row.visible).ToList();
        }

        /// <summary>Enter did nothing before an arrow key had been pressed.</summary>
        [TestCase(MenuState.Leaderboard, "leaderboard-back")]
        [TestCase(MenuState.Credits, "credits-back")]
        public void HighScoresAndCredits_OpenOnBack_SoEnterAloneLeaves(MenuState menuState, string back)
        {
            OpenScreen(menuState);
            CollectionAssert.AreEqual(new[] { back }, Selected());
            if (menuState == MenuState.Leaderboard)
                Assert.Greater(root.Q("leaderboard-entries").childCount, 0, "the runs, or that there are none");
            foreach (int side in new[] { 1, -1 })
            {
                NextFrame(side: side);
                CollectionAssert.AreEqual(new[] { back }, Selected(), "nothing beside it");
            }

            NextFrame(confirm: true);
            Assert.AreEqual(MenuState.MainMenu, Game.CurrentMenu);
        }

        private static readonly string[] Filters = { "filter-all", "filter-nightflow", "filter-redline" };

        /// <summary>No key led to them.</summary>
        [Test]
        public void HighScores_FiltersOpenWithTheKeys([Values(1, -1)] int step, [Values(1f, FullHd)] float scale)
        {
            OpenScreen(MenuState.Leaderboard);
            Enlarge(scale);
            Rect[] places = Filters.Select(Place).ToArray();
            NextFrame(step);
            int open = 0;
            foreach (int side in new[] { 0, 1, 1, 1, -1, -1, -1 })
            {
                NextFrame(side: side);
                open = (open + side + Filters.Length) % Filters.Length;
                CollectionAssert.AreEqual(new[] { Filters[open] }, Selected());
                CollectionAssert.AreEqual(new[] { Filters[open] }, Filters.Where(filter => root.Q(filter).ClassListContains("active")));
                CollectionAssert.AreEqual(places, Filters.Select(Place), "the frame always takes its room");
                AssertLooksOpen(Filters, open);
            }
            NextFrame(confirm: true);
            CollectionAssert.AreEqual(new[] { Filters[open] }, Selected());
            Assert.AreEqual(MenuState.Leaderboard, Game.CurrentMenu, "it is open already");

            NextFrame(step);
            CollectionAssert.AreEqual(new[] { "leaderboard-back" }, Selected());
            AssertLooksOpen(Filters, open);
        }

        /// <summary>The bar with the filters is much wider than they are.</summary>
        [Test]
        public void HighScores_PressBesideTheFilters_ChangesNothing()
        {
            OpenScreen(MenuState.Leaderboard);
            SizeWindow();
            Press(EventType.MouseDown, Place("filter-redline").center);
            Press(EventType.MouseUp, Place("filter-redline").center);
            CollectionAssert.AreEqual(new[] { "filter-redline" }, Selected());

            Rect bar = Place("leaderboard-filters"), first = Place("filter-all");
            Assert.Greater(first.xMin, bar.xMin + 10f);
            Press(EventType.MouseDown, new Vector2(bar.xMin + 5f, bar.center.y));
            CollectionAssert.AreEqual(new[] { "filter-redline" }, Selected());
        }

        /// <summary>
        /// With six runs or more, Unity squeezed the whole screen together: it was higher than
        /// the window. Borders are at least a pixel thick, so small windows need more room.
        /// </summary>
        [Test]
        public void HighScores_TenRunsFitOnTheScreen([Values(1f, FullHd, 400f / Height)] float scale)
        {
            OpenScreen(MenuState.MainMenu);
            Enlarge(scale);
            string[] parts = { "leaderboard-header", "leaderboard-filters", "filter-all", "leaderboard-table-header", "leaderboard-footer", "leaderboard-back" };
            float[] Heights(int runs)
            {
                SaveRuns(runs);
                OpenAgain(MenuState.Leaderboard);
                return parts.Select(part => Place(part).height).ToArray();
            }

            float[] natural = Heights(runs: 1), full = Heights(runs: 12);
            for (int i = 0; i < parts.Length; i++)
                Assert.AreEqual(natural[i], full[i], 1.01f / scale, parts[i]);     // a pixel
            Assert.Greater(Place("leaderboard-panel").yMin, 10f);
            Assert.Less(Place("leaderboard-panel").yMax, Height - 10f);

            Assert.AreEqual(10, Runs().Count);
            foreach (VisualElement row in Runs())
                row.Query<Label>().ForEach(label =>
                {
                    Assert.GreaterOrEqual(label.worldBound.yMin, row.worldBound.yMin, label.text);
                    Assert.LessOrEqual(label.worldBound.yMax, row.worldBound.yMax, label.text);
                });
        }

        /// <summary>
        /// The screen was only as high and as wide as its runs, so a filter with fewer
        /// of them moved all filters away from under the mouse.
        /// </summary>
        [Test]
        public void HighScores_KeepTheirSizeWithEveryFilter([Values(0, 1, 3, 10)] int nightflow, [Values(0, 2)] int redline,
            [Values(1f, FullHd)] float scale)
        {
            SaveRuns(nightflow, redline);
            OpenScreen(MenuState.Leaderboard);
            Enlarge(scale);
            string[] parts = Filters.Append("leaderboard-panel").Append("leaderboard-table-header").Append("leaderboard-back").ToArray();
            Rect[] places = parts.Select(Place).ToArray();
            NextFrame(step: 1);
            foreach (int runs in new[] { Mathf.Min(nightflow + redline, 10), nightflow, redline })
            {
                CollectionAssert.AreEqual(places, parts.Select(Place));
                CollectionAssert.AreEqual(Enumerable.Range(1, runs).Select(rank => rank.ToString()), Runs().Select(row => row.Q<Label>().text));

                var message = root.Q(className: "leaderboard-message");
                Assert.AreEqual(runs == 0, message != null, "that there are none");
                if (message != null)
                    Assert.LessOrEqual(message.worldBound.yMax, Place("leaderboard-entries").yMax + 0.01f);
                NextFrame(side: 1);
            }
        }

        [Test]
        public void HighScores_KeepTheFilter_ButOpenOnBackAgain()
        {
            OpenScreen(MenuState.Leaderboard);
            NextFrame(step: 1);
            NextFrame(side: 1);
            CollectionAssert.AreEqual(new[] { "filter-nightflow" }, Selected());

            OpenAgain(MenuState.Leaderboard);
            CollectionAssert.AreEqual(new[] { "leaderboard-back" }, Selected());
            NextFrame(step: 1);
            CollectionAssert.AreEqual(new[] { "filter-nightflow" }, Selected());
        }

        #endregion

        #region Game Over

        private static readonly Autopilot Nothing = default;
        private static readonly Autopilot Gas = new Autopilot { HumanInputDetected = true, HumanThrottle = 1f };
        private static readonly Autopilot Brake = new Autopilot { HumanInputDetected = true, HumanSteer = 0.2f };

        private SystemHandle crash;
        private Entity driver;

        /// <summary>Opens the screen after a crash, with the panel that has just come up.</summary>
        private void OpenGameOver()
        {
            crash = world.CreateSystem<GameStateSystem>();
            driver = world.EntityManager.CreateEntity(typeof(PlayerVehicleTag), typeof(Autopilot));
            OpenGame(new GameState { CrashPhase = CrashFlowPhase.Summary });
            CollectionAssert.AreEqual(new[] { "retry-button" }, Selected());
        }

        /// <summary>What the player does with the car, for as long as these frames take.</summary>
        private void Drive(Autopilot controls, float seconds)
        {
            world.EntityManager.SetComponentData(driver, controls);
            for (float passed = 0f; passed < seconds; passed += 0.02f)
                NextFrame();
        }

        [Test]
        public void GameOver_OpensOnRetry_SoEnterAloneStartsAgain()
        {
            OpenGameOver();
            Drive(Nothing, seconds: 0.6f);
            NextFrame(confirm: true);
            Assert.AreEqual(CrashFlowPhase.Reset, Game.CrashPhase);
            Assert.AreEqual(MenuState.None, Game.CurrentMenu);
        }

        /// <summary>No key led to it.</summary>
        [Test]
        public void GameOver_DownLeadsToTheMainMenu_AndUpBack()
        {
            OpenGameOver();
            Drive(Nothing, seconds: 0.6f);
            foreach (int step in new[] { -1, 1, 1, -1, -1, 1 })
            {
                NextFrame(step);
                CollectionAssert.AreEqual(new[] { step > 0 ? "menu-button" : "retry-button" }, Selected());
            }
            NextFrame(confirm: true);
            Assert.AreEqual(MenuState.MainMenu, Game.CurrentMenu);
        }

        /// <summary>Down is the brake as well.</summary>
        [Test]
        public void GameOver_EnterPressesWhatIsHighlighted_WhateverElseIsPressedWithIt([Values(-1, 1)] int step)
        {
            OpenGameOver();
            Drive(Nothing, seconds: 0.6f);
            NextFrame(step, confirm: true);
            Assert.AreEqual(CrashFlowPhase.Reset, Game.CrashPhase);
            Assert.AreEqual(MenuState.None, Game.CurrentMenu);
        }

        [Test]
        public void GameOver_AlwaysOpensOnRetry()
        {
            OpenGameOver();
            Drive(Nothing, seconds: 0.6f);
            NextFrame(step: 1);
            NextFrame(escape: true);
            Assert.AreEqual(CrashFlowPhase.Reset, Game.CrashPhase, "Escape drives on, whatever is selected");
            NextFrame();
            Game = new GameState { CrashPhase = CrashFlowPhase.Summary };
            NextFrame();
            NextFrame();
            CollectionAssert.AreEqual(new[] { "retry-button" }, Selected());
        }

        /// <summary>Whoever still brakes or pulls the handbrake as the panel comes up did not choose anything on it.</summary>
        [Test]
        public void GameOver_LeavesTheKeysToTheCarForAMoment()
        {
            OpenGameOver();
            NextFrame(step: 1);
            CollectionAssert.AreEqual(new[] { "retry-button" }, Selected());
            NextFrame(confirm: true);
            Assert.AreEqual(CrashFlowPhase.Summary, Game.CrashPhase);
        }

        /// <summary>Whoever wants a break after a crash does not want to be driving.</summary>
        [Test]
        public void GameOver_StaysOpenForThePauseKey()
        {
            OpenGameOver();
            Drive(Nothing, seconds: 0.6f);
            NextFrame(cancel: true, pause: true);
            Assert.AreEqual(CrashFlowPhase.Summary, Game.CrashPhase);
            Assert.AreEqual(MenuState.None, Game.CurrentMenu);
        }

        /// <summary>
        /// A stick on its way down is the brake long before it is a step down. It closed
        /// the panel before MAIN MENU could be selected.
        /// </summary>
        [Test]
        public void GameOver_StaysOpenForTheBrake()
        {
            OpenGameOver();
            Drive(Nothing, seconds: 3f);
            Drive(Brake, seconds: 1f);
            NextFrame(step: 1);
            CollectionAssert.AreEqual(new[] { "menu-button" }, Selected());
        }

        [Test]
        public void GameOver_WaitsOnMainMenu()
        {
            OpenGameOver();
            Drive(Nothing, seconds: 1f);
            NextFrame(step: 1);
            for (int i = 0; i < 5; i++)
            {
                Drive(Gas, seconds: 1f);
                Drive(Nothing, seconds: 1f);
            }
            Assert.AreEqual(CrashFlowPhase.Summary, Game.CrashPhase);
            CollectionAssert.AreEqual(new[] { "menu-button" }, Selected());

            // Up is the gas: the press that leads back to RETRY does not drive on yet
            world.EntityManager.SetComponentData(driver, Gas);
            NextFrame(step: -1);
            Drive(Gas, seconds: 3f);
            Assert.AreEqual(CrashFlowPhase.Summary, Game.CrashPhase);
            CollectionAssert.AreEqual(new[] { "retry-button" }, Selected());
            Drive(Nothing, seconds: 0.1f);
            Drive(Gas, seconds: 0.1f);
            Assert.AreNotEqual(CrashFlowPhase.Summary, Game.CrashPhase);
        }

        [Test]
        public void GameOver_OnRetry_GoesOnByItself_OrWithTheGas([Values] bool gas)
        {
            OpenGameOver();
            Drive(Nothing, seconds: GameConstants.CrashSummaryMinDuration);
            Assert.AreEqual(CrashFlowPhase.Summary, Game.CrashPhase);
            Drive(gas ? Gas : Nothing, seconds: 0.1f);
            Assert.AreEqual(!gas, Game.CrashPhase == CrashFlowPhase.Summary);
            Drive(Nothing, seconds: GameConstants.CrashSummaryAutoDismissDuration);
            Assert.AreNotEqual(CrashFlowPhase.Summary, Game.CrashPhase);
        }

        #endregion

        #region Sounds

        private readonly List<Object> recordings = new List<Object>();
        private SystemHandle sounds;
        private Audio.AudioManager speaker;
        private MethodInfo playRequests;

        /// <summary>
        /// From here on, Heard tells what AudioManager has played: whatever the menus ask it for,
        /// and what UIAudioSystem does when one of them opens or closes.
        /// </summary>
        private void Listen()
        {
            AudioClip Record(SoundEffect sound)
            {
                var clip = AudioClip.Create(sound.ToString(), 1, 1, 44100, false);
                recordings.Add(clip);
                return clip;
            }
            var clips = ScriptableObject.CreateInstance<Audio.AudioClipCollection>();
            recordings.Add(clips);
            clips.menuSelect = Record(SoundEffect.MenuSelect);
            clips.menuBack = Record(SoundEffect.MenuBack);
            clips.pauseSound = Record(SoundEffect.Pause);
            clips.unpauseSound = Record(SoundEffect.Unpause);

            const BindingFlags Own = BindingFlags.Static | BindingFlags.Instance | BindingFlags.NonPublic;
            speaker = screen.AddComponent<Audio.AudioManager>();    // a test does not start it
            FieldInfo Field(string name) => speaker.GetType().GetField(name, Own);
            speaker.GetType().GetMethod("CreateSources", Own).Invoke(speaker, null);
            playRequests = speaker.GetType().GetMethod("PlayRequests", Own);
            Field("_requestQuery").SetValue(speaker, world.EntityManager.CreateEntityQuery(typeof(OneShotAudioRequest)));
            Field("_config").SetValue(speaker, new AudioConfig { UIVolume = 1f / (float)Field("InterfaceLevel").GetValue(null) });
            Field("_bank").SetValue(speaker, new Audio.SoundBank(clips));
            Field("_running").SetValue(speaker, true);
            Field("_instance").SetValue(null, speaker);

            world.EntityManager.CreateEntity(typeof(OneShotAudioRequest));
            sounds = world.CreateSystem<UIAudioSystem>();
            NextFrame();
            CollectionAssert.IsEmpty(Heard());
        }

        /// <summary>All sounds since the last time.</summary>
        private List<string> Heard()
        {
            playRequests.Invoke(speaker, null);
            var heard = new List<string>();
            foreach (AudioSource voice in speaker.GetComponentsInChildren<AudioSource>().Where(voice => voice.clip != null))
            {
                heard.Add(Sound(voice.clip.name, voice.volume));
                voice.clip = null;
            }
            return heard;
        }

        /// <summary>What opens or closes has the volume 1, and what changes on a screen 0.6.</summary>
        private static string Sound(object name, float volume) => $"{name} {volume:0.0}";

        /// <summary>RETRY was silent, because it neither opens nor closes a menu, and so was the mode that is already selected.</summary>
        [TestCase(MenuState.MainMenu, "menu-item-0", SoundEffect.MenuSelect)]
        [TestCase(MenuState.MainMenu, "menu-item-1", SoundEffect.MenuSelect)]
        [TestCase(MenuState.MainMenu, "menu-item-2", SoundEffect.MenuSelect)]
        [TestCase(MenuState.MainMenu, "menu-item-3", SoundEffect.MenuSelect)]
        [TestCase(MenuState.ModeSelect, "mode-nightflow", SoundEffect.MenuSelect, 0.6f)]
        [TestCase(MenuState.ModeSelect, "mode-redline", SoundEffect.MenuSelect, 0.6f)]
        [TestCase(MenuState.ModeSelect, "mode-start", SoundEffect.MenuSelect)]
        [TestCase(MenuState.ModeSelect, "mode-back", SoundEffect.MenuBack)]
        [TestCase(MenuState.Leaderboard, "filter-redline", SoundEffect.MenuSelect, 0.6f)]
        [TestCase(MenuState.Leaderboard, "leaderboard-back", SoundEffect.MenuBack)]
        [TestCase(MenuState.Credits, "credits-back", SoundEffect.MenuBack)]
        [TestCase(MenuState.Settings, "tab-audio", SoundEffect.MenuSelect, 0.6f)]
        [TestCase(MenuState.Settings, "bind-brake-primary", SoundEffect.MenuSelect, 0.6f)]
        [TestCase(MenuState.Settings, "settings-apply", SoundEffect.MenuBack)]
        [TestCase(MenuState.Settings, "settings-back", SoundEffect.MenuBack)]
        [TestCase(MenuState.Pause, "resume-button", SoundEffect.Unpause)]
        [TestCase(MenuState.Pause, "restart-button", SoundEffect.Unpause)]
        [TestCase(MenuState.Pause, "settings-button", SoundEffect.MenuSelect)]
        [TestCase(MenuState.Pause, "pause-menu-button", SoundEffect.MenuBack)]
        [TestCase(MenuState.None, "retry-button", SoundEffect.MenuSelect)]
        [TestCase(MenuState.None, "menu-button", SoundEffect.MenuBack)]
        public void EveryButton_IsHeardOnce(MenuState menuState, string button, SoundEffect sound, float volume = 1f)
        {
            switch (menuState)
            {
                case MenuState.MainMenu: OpenMainMenu(); break;
                case MenuState.ModeSelect: OpenModes(); break;
                case MenuState.Settings: OpenSettings(); break;
                case MenuState.Pause: OpenPause(); settingsScreen.Initialize(root); break;
                case MenuState.None: OpenGameOver(); break;
                default: OpenScreen(menuState); break;
            }
            Listen();
            Click(button);
            NextFrame();
            NextFrame();
            CollectionAssert.AreEqual(new[] { Sound(sound, volume) }, Heard());
        }

        /// <summary>The keys press a button with an event of UI Toolkit that also chooses from an open list.</summary>
        [Test]
        public void Settings_EnterOnAButton_IsHeardOnce([Values("bind-brake-primary", "reset-controls")] string button)
        {
            OpenSetting<Button>(button);
            Listen();
            NextFrame(confirm: true);
            NextFrame();
            CollectionAssert.AreEqual(new[] { Sound("MenuSelect", 0.6f) }, Heard());
        }

        /// <summary>Only the click that asks for it was heard.</summary>
        [Test]
        public void Settings_NewKey_IsHeardOnce()
        {
            OpenSettings();
            Listen();
            typeof(SettingsUIController).GetMethod("OnKeyRebound", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(settingsScreen, new object[] { Save.InputAction.Brake, KeyCode.K });
            CollectionAssert.AreEqual(new[] { Sound("MenuSelect", 0.6f) }, Heard());
        }

        /// <summary>Nobody presses RETRY when time or the gas closes it. The gas is up as well, but up leads nowhere from there.</summary>
        [TestCase("Enter", 1)]
        [TestCase("Escape", 1)]
        [TestCase("gas", 0)]
        [TestCase("time", 0)]
        public void GameOver_IsHeardOnce_ButOnlyIfAKeyClosesIt(string how, int times)
        {
            OpenGameOver();
            Listen();
            Drive(Nothing, seconds: how == "time" ? GameConstants.CrashSummaryAutoDismissDuration : GameConstants.CrashSummaryMinDuration);
            NextFrame(step: how == "gas" ? -1 : 0, confirm: how == "Enter", escape: how == "Escape");
            Drive(how == "gas" ? Gas : Nothing, seconds: 0.1f);
            Assert.AreNotEqual(CrashFlowPhase.Summary, Game.CrashPhase);
            CollectionAssert.AreEqual(Enumerable.Repeat(Sound("MenuSelect", 1f), times), Heard());
        }

        /// <summary>RowSelection hears nothing from the lists, which are not on its screen.</summary>
        [Test]
        public void Settings_ChoiceFromAList_IsHeardOnce([ValueSource(nameof(Dropdowns))] string name,
            [Values("mouse", "Enter", "arrow key, then the mouse beside the list")] string how, [Values] bool another)
        {
            var field = OpenSetting<DropdownField>(name);
            Listen();
            VisualElement list = OpenList(field);
            int choice = (field.index + (another ? 1 : 0)) % field.choices.Count;
            if (how == "mouse")
            {
                Vector2 place = Entries(list)[choice].worldBound.center;
                PointAt(place);
                Press(EventType.MouseDown, place);
                CollectionAssert.IsEmpty(Heard(), "not before it is chosen");
                Press(EventType.MouseUp, place);
            }
            else
            {
                for (int i = 0; i < field.choices.Count; i++)
                    StepInList(-1);
                for (int i = 0; i < choice; i++)
                    StepInList(1);
                CollectionAssert.IsEmpty(Heard(), "not before it is chosen");
                if (how == "Enter")
                    SendToList(NavigationSubmitEvent.GetPooled());
                else
                    Press(EventType.MouseUp, Vector2.zero);     // down since the click that opened the list
            }
            Assert.AreEqual(field.choices[choice], field.value);
            AssertListClosed(heard: 1);
        }

        /// <summary>Enter alone keeps what was chosen before.</summary>
        [Test]
        public void Settings_EnterInAListWithNothingMarked_IsHeardOnce()
        {
            var field = OpenSetting<DropdownField>("dropdown-quality");
            string before = field.value;
            Listen();
            OpenList(field);
            SendToList(NavigationSubmitEvent.GetPooled());
            Assert.AreEqual(before, field.value);
            AssertListClosed(heard: 1);
        }

        [Test]
        public void Settings_EscapeInAList_AndAClickBesideIt_AreNotHeard()
        {
            var field = OpenSetting<DropdownField>("dropdown-quality");
            Listen();
            OpenList(field);
            Press(EventType.MouseDown, Vector2.zero);
            Press(EventType.MouseUp, Vector2.zero);
            SendToList(NavigationCancelEvent.GetPooled());
            AssertListClosed(heard: 0);
        }

        private void AssertListClosed(int heard)
        {
            Assert.IsFalse(settingsScreen.IsListOpen);
            NextFrame();
            CollectionAssert.AreEqual(Enumerable.Repeat(Sound("MenuSelect", 0.6f), heard), Heard());
        }

        private void SendToList(EventBase key)
        {
            using (key)
            {
                key.target = root.panel.visualTree.Q(className: GenericDropdownMenu.ussClassName).Q<ScrollView>().contentContainer;
                key.target.SendEvent(key);
            }
        }

        #endregion

        /// <summary>The place on the line that the light reaches after this part of its way.</summary>
        private static Vector2 PlaceOn(PulseLine line, float part)
        {
            float way = part * line.Sections[line.Sections.Count - 1].Way;
            int next = 1;
            while (line.Sections[next].Way < way)
                next++;
            PulseLine.Section a = line.Sections[next - 1], b = line.Sections[next];
            return Vector2.Lerp(a.At, b.At, Mathf.InverseLerp(a.Way, b.Way, way));
        }
    }
}
