// Nightflow - Menu Tests
// The menus as Unity lays them out, from the game's own layout and style sheet.
// The title screen: its size, PRESS START, the list and the title. The pause
// menu: what is selected, and which keys count

using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Unity.Entities;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using Nightflow.Components;
using Nightflow.Systems;
using Nightflow.Systems.UI;
using Nightflow.UI;

namespace Nightflow.Tests
{
    [TestFixture]
    public class MenuTests
    {
        private const float Height = 860f;  // of every window, in the units of the HUD

        private World world;
        private GameObject screen;
        private PanelSettings settings;
        private VisualElement root;
        private MenuController menu;

        [SetUp]
        public void SetUp()
        {
            world = new World("MenuTests");
        }

        [TearDown]
        public void TearDown()
        {
            world.Dispose();
            Object.DestroyImmediate(screen);
            Object.DestroyImmediate(settings);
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

            menu = new MenuController();
            menu.Initialize(root, world.EntityManager,
                world.EntityManager.CreateEntityQuery(typeof(UIState)),
                world.EntityManager.CreateEntityQuery(typeof(ScoreSummaryDisplay)));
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
                ShowMainMenu = true, ShowPressStart = pressStart, ShowMainMenuItems = list, MainMenuSelection = selected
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
        /// </summary>
        [Test]
        public void Menu_NeverChangesItsSize([Values(1529, 860, 397)] int width)
        {
            string[] parts = { "main-menu-panel", "game-title", "main-menu-items", "press-start-text", "menu-hints" };
            Open(width);
            Show(pressStart: true);
            Rect[] places = parts.Select(Place).ToArray();
            Assert.Greater(places[0].width, 300f);
            Assert.Greater(places[0].height, 300f);

            Show(pressStart: false);
            CollectionAssert.AreEqual(places, parts.Select(Place), "PRESS START is gone for a moment");
            for (int selected = 0; selected < 5; selected++)
            {
                Show(list: true, selected: selected);
                CollectionAssert.AreEqual(places, parts.Select(Place), "the list is open");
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
            entities.AddComponentData(entities.CreateEntity(), new GameState { CurrentMenu = MenuState.MainMenu });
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

            menu.UpdateOverlays(new UIState { ShowCredits = true });
            Assert.AreEqual(0f, Place("title-pulse").width, "hidden");
            Assert.AreEqual(size, title.resolvedStyle.fontSize);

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

        #region Pause Menu

        private static readonly string[] PauseItems =
            { "resume-button", "restart-button", "settings-button", "pause-menu-button", "quit-button" };

        private Entity game, ui;
        private SystemHandle flow;

        private GameState Game
        {
            get => world.EntityManager.GetComponentData<GameState>(game);
            set => world.EntityManager.SetComponentData(game, value);
        }

        /// <summary>Opens the screen in a run that has just been paused.</summary>
        private void OpenPause()
        {
            Open(1529);
            screen.AddComponent<SettingsUIController>();    // closed: a test does not start it
            foreach (string item in PauseItems)
                root.Q(item).style.transitionDuration = new List<TimeValue> { new TimeValue(0f) };

            var entities = world.EntityManager;
            game = entities.CreateEntity();
            ui = entities.CreateEntity();
            entities.AddComponentData(game, new GameState { RunSuspended = true });
            entities.AddComponentData(ui, new UIState());
            flow = world.CreateSystem<ScreenFlowSystem>();
            NextFrame();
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
        /// One frame of the game: keys, picture, simulation. The picture still shows
        /// what the simulation left behind in the frame before.
        /// </summary>
        private void NextFrame(int step = 0, bool confirm = false)
        {
            UIState uiState = world.EntityManager.GetComponentData<UIState>(ui);
            menu.HandleMenuInput();     // a test cannot press keys, so it hands them over itself
            if (step != 0 || confirm)
                menu.UsePauseMenu(Game, step, confirm);
            menu.UpdateOverlays(uiState);
            At(Vector2.zero);
            flow.Update(world.Unmanaged);
        }

        /// <summary>The items that look selected.</summary>
        private string[] Selected()
        {
            return PauseItems.Where(item => root.Q(item).resolvedStyle.borderTopColor == Color.white).ToArray();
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
            VisualElement window = root.panel.visualTree;   // has no size in a test, so nothing would be above anything
            window.style.width = root.style.width;
            window.style.height = root.style.height;
            At(Vector2.zero);
            for (int i = 0; i < 7; i++)
            {
                using (NavigationMoveEvent move = NavigationMoveEvent.GetPooled(Vector2.up))
                    window.SendEvent(move);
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
