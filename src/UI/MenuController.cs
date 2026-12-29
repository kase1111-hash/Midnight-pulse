// Nightflow - Menu Controller
// Handles overlays, button callbacks, menu navigation, and game state transitions

using UnityEngine;
using UnityEngine.UIElements;
using Unity.Entities;
using System.Collections.Generic;
using Nightflow.Components;
using Nightflow.Input;
using Nightflow.Systems.UI;
using Nightflow.Utilities;

namespace Nightflow.UI
{
    /// <summary>
    /// Manages all menu overlays (main menu, pause, game over, mode select,
    /// credits, leaderboard) and their button callbacks.
    ///
    /// Every transition goes through the static helpers on ScreenFlowSystem /
    /// MenuNavigationSystem so managed UI and ECS agree on the flow. Menus are
    /// overlays: the car keeps driving on autopilot underneath all of them.
    /// </summary>
    public class MenuController
    {
        // Overlays
        private VisualElement pauseOverlay;
        private VisualElement gameOverOverlay;
        private VisualElement fadeOverlay;
        private VisualElement mainMenuOverlay;
        private VisualElement creditsOverlay;
        private VisualElement modeSelectOverlay;
        private VisualElement leaderboardOverlay;
        private readonly LeaderboardController leaderboard = new LeaderboardController();
        private Label crashTitle;
        private Label highscoreLabel;

        // Main menu elements
        private Label titleMidnight;
        private Label titlePulse;
        private PulseLine pulseLine;
        private Label pressStartText;
        private VisualElement mainMenuItems;
        private List<VisualElement> menuItemElements = new List<VisualElement>();

        // Pause menu elements
        private List<VisualElement> pauseItemElements = new List<VisualElement>();

        // RETRY and MAIN MENU
        private List<VisualElement> gameOverItemElements = new List<VisualElement>();

        // The modes, and START and BACK below them
        private VisualElement modeGrid;
        private List<VisualElement> modeButtonElements = new List<VisualElement>();

        // Score summary labels
        private Label summaryDistance;
        private Label summaryNearMisses;
        private Label summaryPerfectDodges;
        private Label summaryMaxMultiplier;
        private Label summaryMaxSpeed;
        private Label summaryFinalScore;

        // ECS references
        private EntityManager entityManager;
        private EntityQuery uiStateQuery;
        private EntityQuery scoreSummaryQuery;

        // Mode selection state
        private const int ModeCount = 4;
        private const int OnModes = -1;             // neither START nor BACK is selected
        #if UNITY_WEBGL && !UNITY_EDITOR
        // Of the main menu and the pause menu. A web page has nothing to quit to, so
        // their last item (QUIT) is hidden
        private const int MenuItemCount = 4;
        #else
        private const int MenuItemCount = 5;
        #endif
        private const float TitleSize = 72f;        // font size; it only gets smaller, in a narrow window
        private const float TitleWidth = 11.6f;     // in font sizes
        private const float TitleMargins = 84f;     // frame and padding of the menu, and 8 on both sides of the title
        private const float GameOverGuard = 0.5f;   // seconds
        private int lastRebindFrame = -1;
        private int selectedModeIndex;
        private int selectedModeButton = OnModes;
        private int selectedPauseItem;
        private int selectedGameOverItem;

        // Settings overlay bookkeeping (settings can open from main menu or pause)
        private SettingsUIController settingsController;
        private MenuState menuBeforeSettings = MenuState.None;

        // Root element (for button queries)
        private VisualElement root;

        public void Initialize(VisualElement root, EntityManager em, EntityQuery uiQuery, EntityQuery summaryQuery)
        {
            this.root = root;
            entityManager = em;
            uiStateQuery = uiQuery;
            scoreSummaryQuery = summaryQuery;

            // Overlays
            pauseOverlay = root.Q<VisualElement>("pause-overlay");
            gameOverOverlay = root.Q<VisualElement>("gameover-overlay");
            fadeOverlay = root.Q<VisualElement>("fade-overlay");
            if (fadeOverlay != null)
            {
                // The fade is visual only: never swallow clicks meant for the
                // summary above it or the menu fading in beneath it
                fadeOverlay.pickingMode = PickingMode.Ignore;
            }
            mainMenuOverlay = root.Q<VisualElement>("main-menu-overlay");
            creditsOverlay = root.Q<VisualElement>("credits-overlay");
            modeSelectOverlay = root.Q<VisualElement>("mode-select-overlay");
            leaderboardOverlay = root.Q<VisualElement>("leaderboard-overlay");
            leaderboard.Initialize(root);
            crashTitle = root.Q<Label>("gameover-title");
            highscoreLabel = root.Q<Label>("highscore-text");

            // Main menu elements
            titleMidnight = root.Q<Label>("title-midnight");
            titlePulse = root.Q<Label>("title-pulse");
            if (mainMenuOverlay != null && titleMidnight != null && titlePulse != null)
            {
                pulseLine = new PulseLine(titleMidnight, titlePulse);
                titleMidnight.parent.Insert(0, pulseLine);      // behind the words
                mainMenuOverlay.RegisterCallback<GeometryChangedEvent>(change => FitTitle(change.newRect.width));
            }
            pressStartText = root.Q<Label>("press-start-text");
            mainMenuItems = root.Q<VisualElement>("main-menu-items");
            if (mainMenuItems != null)
            {
                mainMenuItems.Query<VisualElement>(className: "main-menu-item").ForEach(item => menuItemElements.Add(item));
            }

            pauseOverlay?.Query<Button>().ForEach(item => pauseItemElements.Add(item));
            gameOverOverlay?.Query<Button>().ForEach(item => gameOverItemElements.Add(item));
            modeGrid = root.Q<VisualElement>("mode-grid");
            modeSelectOverlay?.Query<Button>().ForEach(item => modeButtonElements.Add(item));

            // Score summary
            summaryDistance = root.Q<Label>("summary-distance");
            summaryNearMisses = root.Q<Label>("summary-nearmisses");
            summaryPerfectDodges = root.Q<Label>("summary-perfectdodges");
            summaryMaxMultiplier = root.Q<Label>("summary-maxmultiplier");
            summaryMaxSpeed = root.Q<Label>("summary-maxspeed");
            summaryFinalScore = root.Q<Label>("summary-finalscore");

            SetupButtons();
            HideAllOverlays();
        }

        private void SetupButtons()
        {
            // Pause menu buttons
            var resumeButton = root.Q<Button>("resume-button");
            var restartButtonPause = root.Q<Button>("restart-button");
            var settingsButton = root.Q<Button>("settings-button");
            var mainMenuButtonPause = root.Q<Button>("pause-menu-button");
            var quitButtonPause = root.Q<Button>("quit-button");

            if (resumeButton != null) resumeButton.clicked += OnResumeClicked;
            if (restartButtonPause != null) restartButtonPause.clicked += OnRestartClicked;
            if (settingsButton != null) settingsButton.clicked += OnSettingsClicked;
            // Leaves the run for the title screen (abandoned under a quick fade)
            if (mainMenuButtonPause != null) mainMenuButtonPause.clicked += OnMainMenuClicked;
            if (quitButtonPause != null) quitButtonPause.clicked += OnQuitClicked;

            // Game over buttons
            var retryButton = root.Q<Button>("retry-button");
            var menuButton = root.Q<Button>("menu-button");

            if (retryButton != null) retryButton.clicked += OnRestartClicked;
            if (menuButton != null) menuButton.clicked += OnMainMenuClicked;

            // Main menu buttons
            var playButton = root.Q<Button>("menu-item-0");
            var leaderboardButton = root.Q<Button>("menu-item-1");
            var settingsMenuButton = root.Q<Button>("menu-item-2");
            var creditsButton = root.Q<Button>("menu-item-3");
            var quitMenuButton = root.Q<Button>("menu-item-4");

            if (playButton != null) playButton.clicked += OnPlayClicked;
            if (leaderboardButton != null) leaderboardButton.clicked += OnLeaderboardClicked;
            if (settingsMenuButton != null) settingsMenuButton.clicked += OnSettingsClicked;
            if (creditsButton != null) creditsButton.clicked += OnCreditsClicked;
            if (quitMenuButton != null) quitMenuButton.clicked += OnQuitClicked;

            // Credits back button
            var creditsBackButton = root.Q<Button>("credits-back");
            if (creditsBackButton != null) creditsBackButton.clicked += OnCreditsBackClicked;

            // Settings back button
            var settingsBackButton = root.Q<Button>("settings-back");
            if (settingsBackButton != null) settingsBackButton.clicked += OnSettingsBackClicked;

            // Mode select buttons
            var modeStartButton = root.Q<Button>("mode-start");
            var modeBackButton = root.Q<Button>("mode-back");
            if (modeStartButton != null) modeStartButton.clicked += OnModeStartClicked;
            if (modeBackButton != null) modeBackButton.clicked += OnModeBackClicked;

            // Mode cards
            var modeNightflow = root.Q<VisualElement>("mode-nightflow");
            var modeRedline = root.Q<VisualElement>("mode-redline");
            var modeGhost = root.Q<VisualElement>("mode-ghost");
            var modeFreeflow = root.Q<VisualElement>("mode-freeflow");
            if (modeNightflow != null) modeNightflow.RegisterCallback<ClickEvent>(e => SelectMode(0));
            if (modeRedline != null) modeRedline.RegisterCallback<ClickEvent>(e => SelectMode(1));
            if (modeGhost != null) modeGhost.RegisterCallback<ClickEvent>(e => SelectMode(2));
            if (modeFreeflow != null) modeFreeflow.RegisterCallback<ClickEvent>(e => SelectMode(3));

            // Leaderboard back button
            var leaderboardBackButton = root.Q<Button>("leaderboard-back");
            if (leaderboardBackButton != null) leaderboardBackButton.clicked += OnLeaderboardBackClicked;

            // This class reads the keys of all menus itself. UI Toolkit must not
            // focus anything in them, or Enter would also press whatever it had
            // focused, and nobody saw what that was in the settings. It also takes
            // keys that are still held: whoever paused with W down saw the focus
            // race through the pause menu.
            root.Query().ForEach(element => element.focusable = false);

            #if UNITY_WEBGL && !UNITY_EDITOR
            if (quitMenuButton != null) quitMenuButton.style.display = DisplayStyle.None;
            if (quitButtonPause != null) quitButtonPause.style.display = DisplayStyle.None;
            #endif
        }

        public void HandleMenuInput()
        {
            // A key pressed to rebind an action (or Escape to cancel) must not
            // also work the menu
            var bindings = InputBindingManager.Instance;
            if (bindings != null && bindings.IsRebinding)
            {
                lastRebindFrame = Time.frameCount;
                return;
            }
            if (lastRebindFrame >= 0 && Time.frameCount - lastRebindFrame <= 1)
                return;

            HandleMenuInput(MenuKeys.Read());
        }

        /// <summary>One frame of the menus with these keys.</summary>
        public void HandleMenuInput(in MenuKeys keys)
        {
            var gameStateQuery = entityManager.CreateEntityQuery(typeof(Components.GameState));
            if (gameStateQuery.IsEmpty)
            {
                gameStateQuery.Dispose();
                return;
            }

            var entity = gameStateQuery.GetSingletonEntity();
            var gameState = entityManager.GetComponentData<Components.GameState>(entity);

            // Settings closed through its own Back/Apply buttons: restore the
            // menu it was opened from (main menu or pause)
            bool listOpen = false;
            if (gameState.CurrentMenu == MenuState.Settings)
            {
                var settings = GetSettingsController();
                if (settings == null || !settings.IsVisible)
                {
                    RestoreMenuAfterSettings(ref gameState, entity);
                }
                else
                {
                    listOpen = settings.IsListOpen;     // Escape closes only the list then
                }
            }

            if (gameState.CurrentMenu == MenuState.None)
                selectedPauseItem = 0;  // every pause opens on RESUME
            if (gameState.CurrentMenu != MenuState.ModeSelect)
                selectedModeButton = OnModes;
            if (gameState.CrashPhase != CrashFlowPhase.Summary)
                selectedGameOverItem = 0;

            bool backOrPause = !listOpen && IsBackOrPause(keys, gameState);
            if (backOrPause)
            {
                HandleEscapeKey(ref gameState, entity);
            }

            if (gameState.CurrentMenu == MenuState.MainMenu)
            {
                HandleMainMenuInput(keys);
            }
            else if (!backOrPause && !listOpen)     // the key that has just opened or left a menu is spent
            {
                switch (gameState.CurrentMenu)
                {
                    case MenuState.ModeSelect:
                        HandleModeSelectInput(keys);
                        break;
                    case MenuState.Pause:
                        UsePauseMenu(gameState, keys);
                        break;
                    case MenuState.Settings:
                        GetSettingsController().UseKeys(keys);
                        break;
                    case MenuState.Leaderboard:
                        leaderboard.UseKeys(keys);
                        break;
                    case MenuState.Credits:
                        if (keys.Confirm) OnCreditsBackClicked();
                        break;
                    case MenuState.None when gameState.CrashPhase == CrashFlowPhase.Summary:
                        UseGameOver(ref gameState, entity, keys);
                        break;
                }
            }

            gameStateQuery.Dispose();
        }

        /// <summary>
        /// Escape always counts. Browsers keep Escape for leaving full screen,
        /// so the Pause binding (P) also pauses, and the Cancel binding
        /// (Backspace) also goes back in menus.
        /// </summary>
        private static bool IsBackOrPause(in MenuKeys keys, in Components.GameState gameState)
        {
            if (keys.Escape)
                return true;
            if (gameState.CrashPhase == CrashFlowPhase.Summary)
                return false;

            bool pauseApplies = gameState.CurrentMenu == MenuState.None || gameState.CurrentMenu == MenuState.Pause;
            return (pauseApplies && keys.Pause) || (gameState.CurrentMenu != MenuState.None && keys.Cancel);
        }

        /// <summary>
        /// Left/Right (or A/D) cycles the mode cards; Enter starts. Up and down lead
        /// to START and BACK, and from there to the cards again. Driving keys are
        /// safe to reuse here: while a menu is open they never reach the car.
        /// </summary>
        private void HandleModeSelectInput(in MenuKeys keys)
        {
            // Before any step, because it presses what the screen highlights: Enter on
            // START together with the wheel (D, also a step to the right) would press BACK
            if (keys.Confirm)
            {
                if (selectedModeButton == 1)
                    OnModeBackClicked();
                else
                    OnModeStartClicked();
                return;
            }

            int before = selectedModeButton;
            if (keys.Step != 0)
                selectedModeButton = before == OnModes ? 0 : OnModes;
            else if (before != OnModes)
                selectedModeButton = Mathf.Clamp(before + keys.Side, 0, modeButtonElements.Count - 1);
            else if (keys.Side != 0)
                SelectMode((selectedModeIndex + keys.Side + ModeCount) % ModeCount);

            if (selectedModeButton != before)
                Audio.AudioManager.PlayInterface(SoundEffect.MenuSelect, 0.6f);
        }

        private void ActivateMainMenuItem(int index)
        {
            switch (index)
            {
                case 0: OnPlayClicked(); break;
                case 1: OnLeaderboardClicked(); break;
                case 2: OnSettingsClicked(); break;
                case 3: OnCreditsClicked(); break;
                case 4: OnQuitClicked(); break;
            }
        }

        /// <summary>
        /// One frame of the pause menu. RESUME is selected first, so Enter alone goes
        /// back to the run. Down leads round to it again, but up stops there: W and
        /// the stick are the gas as well, and whoever is on it again when they press
        /// Enter wants to drive on, not to land on MAIN MENU.
        /// </summary>
        private void UsePauseMenu(in Components.GameState gameState, in MenuKeys keys)
        {
            // It has just opened by itself after a slide: these keys were meant for the car
            if (gameState.PauseResumeGuard > 0f)
                return;

            // Before any step, because it presses what the screen highlights: Enter
            // together with the brake (S, also a step down) would press RESTART
            if (keys.Confirm)
            {
                ActivatePauseItem(selectedPauseItem);
                return;
            }

            int next = Mathf.Max(selectedPauseItem + keys.Step, 0) % MenuItemCount;
            if (next != selectedPauseItem)
            {
                Audio.AudioManager.PlayInterface(SoundEffect.MenuSelect, 0.6f);
                selectedPauseItem = next;
            }
        }

        private void ActivatePauseItem(int index)
        {
            switch (index)
            {
                case 0: OnResumeClicked(); break;
                case 1: OnRestartClicked(); break;
                case 2: OnSettingsClicked(); break;
                case 3: OnMainMenuClicked(); break;
                case 4: OnQuitClicked(); break;
            }
        }

        /// <summary>
        /// One frame of the game-over panel. RETRY is selected first, down leads to MAIN
        /// MENU. No way leads round: up is the gas as well, and whoever is on it wants to
        /// drive on.
        /// </summary>
        private void UseGameOver(ref Components.GameState gameState, Entity gameStateEntity, in MenuKeys keys)
        {
            // For a moment the keys are still the brake and the handbrake of the wreck
            if (gameState.CrashPhaseTimer < GameOverGuard)
                return;

            if (keys.Confirm)
            {
                if (selectedGameOverItem == 0)
                    OnRestartClicked();
                else
                    OnMainMenuClicked();
                return;
            }

            int next = Mathf.Clamp(selectedGameOverItem + keys.Step, 0, gameOverItemElements.Count - 1);
            if (next != selectedGameOverItem)
                Audio.AudioManager.PlayInterface(SoundEffect.MenuSelect, 0.6f);

            // Both time and the gas dismiss the panel, but not while MAIN MENU is selected,
            // nor in the frame in which up, the same key, leads back to RETRY
            if (next > 0 || selectedGameOverItem > 0)
            {
                ScreenFlowSystem.HoldSummary(ref gameState);
                entityManager.SetComponentData(gameStateEntity, gameState);
            }
            selectedGameOverItem = next;
        }

        private void HandleEscapeKey(ref Components.GameState gameState, Entity gameStateEntity)
        {
            if (gameState.CurrentMenu == MenuState.Credits)
            {
                OnCreditsBackClicked();
                return;
            }
            if (gameState.CurrentMenu == MenuState.Settings)
            {
                OnSettingsBackClicked();
                return;
            }
            if (gameState.CurrentMenu == MenuState.Leaderboard)
            {
                OnLeaderboardBackClicked();
                return;
            }
            if (gameState.CurrentMenu == MenuState.ModeSelect)
            {
                OnModeBackClicked();
                return;
            }

            if (gameState.CurrentMenu == MenuState.MainMenu)
            {
                return;
            }

            if (gameState.CrashPhase == CrashFlowPhase.Summary)
            {
                ScreenFlowSystem.DismissSummary(ref gameState);
                entityManager.SetComponentData(gameStateEntity, gameState);
                return;
            }

            if (gameState.CurrentMenu == MenuState.None || gameState.CurrentMenu == MenuState.Pause)
            {
                // Pausing never stops the car: the autopilot drives under the menu
                if (ScreenFlowSystem.TryTogglePause(ref gameState))
                {
                    entityManager.SetComponentData(gameStateEntity, gameState);
                }
            }
        }

        /// <summary>
        /// After the first key or click. MenuNavigationSystem opens the list for the next
        /// frame. By then the press of a click has been handed out: it must not also reach
        /// the item that appears under it, and its release alone does nothing there.
        /// </summary>
        public void LeavePressStart(Entity mainMenuEntity)
        {
            var mainMenuState = entityManager.GetComponentData<MainMenuState>(mainMenuEntity);
            mainMenuState.InputReceived = true;
            entityManager.SetComponentData(mainMenuEntity, mainMenuState);
        }

        private void HandleMainMenuInput(in MenuKeys keys)
        {
            var mainMenuQuery = entityManager.CreateEntityQuery(typeof(MainMenuState));
            if (mainMenuQuery.IsEmpty)
            {
                mainMenuQuery.Dispose();
                return;
            }

            var mainMenuEntity = mainMenuQuery.GetSingletonEntity();
            var mainMenuState = entityManager.GetComponentData<MainMenuState>(mainMenuEntity);

            if (!mainMenuState.InputReceived)
            {
                bool anyInput = UnityEngine.Input.anyKeyDown ||
                                UnityEngine.Input.GetMouseButtonDown(0) ||
                                UnityEngine.Input.GetMouseButtonDown(1);

                if (anyInput)
                    LeavePressStart(mainMenuEntity);
            }
            else
            {
                // Keyboard/gamepad navigation: Up/Down (or W/S) moves, Enter activates.
                // The "press start" key above is consumed first so it never activates an item.
                int itemCount = mainMenuState.ItemCount > 0
                    ? Mathf.Min(mainMenuState.ItemCount, MenuItemCount)
                    : MenuItemCount;

                if (keys.Step != 0)
                {
                    mainMenuState.SelectedIndex = (mainMenuState.SelectedIndex + keys.Step + itemCount) % itemCount;
                    entityManager.SetComponentData(mainMenuEntity, mainMenuState);
                }

                if (keys.Confirm)
                {
                    ActivateMainMenuItem(mainMenuState.SelectedIndex);
                }
            }

            mainMenuQuery.Dispose();
        }

        public void UpdateOverlays(UIState state)
        {
            // Main menu
            if (state.ShowMainMenu)
            {
                ShowMainMenu(state);
            }
            else if (mainMenuOverlay != null && !mainMenuOverlay.ClassListContains("hidden"))
            {
                mainMenuOverlay.AddToClassList("hidden");
            }

            // Credits
            if (state.ShowCredits)
            {
                if (creditsOverlay != null)
                    creditsOverlay.RemoveFromClassList("hidden");
            }
            else if (creditsOverlay != null && !creditsOverlay.ClassListContains("hidden"))
            {
                creditsOverlay.AddToClassList("hidden");
            }

            // Mode select
            if (state.ShowModeSelect)
            {
                if (modeSelectOverlay != null)
                    modeSelectOverlay.RemoveFromClassList("hidden");
                modeGrid?.EnableInClassList("selected", selectedModeButton == OnModes);
                ShowSelected(modeButtonElements, selectedModeButton);
            }
            else if (modeSelectOverlay != null && !modeSelectOverlay.ClassListContains("hidden"))
            {
                modeSelectOverlay.AddToClassList("hidden");
            }

            // Leaderboard
            var gameStateQuery = entityManager.CreateEntityQuery(typeof(Components.GameState));
            bool showLeaderboard = false;
            if (!gameStateQuery.IsEmpty)
            {
                var gameState = gameStateQuery.GetSingleton<Components.GameState>();
                showLeaderboard = gameState.CurrentMenu == MenuState.Leaderboard;
            }
            gameStateQuery.Dispose();

            if (showLeaderboard)
            {
                if (leaderboardOverlay != null && leaderboardOverlay.ClassListContains("hidden"))
                {
                    // Read once per visit: runs are only saved while driving
                    leaderboard.Open();
                    leaderboardOverlay.RemoveFromClassList("hidden");
                }
            }
            else if (leaderboardOverlay != null && !leaderboardOverlay.ClassListContains("hidden"))
            {
                leaderboardOverlay.AddToClassList("hidden");
            }

            // Pause menu
            if (state.ShowPauseMenu)
            {
                ShowPauseMenu();
            }
            else if (pauseOverlay != null && !pauseOverlay.ClassListContains("hidden"))
            {
                pauseOverlay.AddToClassList("hidden");
            }

            // Crash/game over
            if (state.ShowCrashOverlay || state.ShowScoreSummary)
            {
                ShowGameOver(state);
            }
            else if (gameOverOverlay != null && !gameOverOverlay.ClassListContains("hidden"))
            {
                gameOverOverlay.AddToClassList("hidden");
            }

            // Fade overlay: follows the crash flow's alpha every frame. It starts
            // hidden (display: none), so it has to be shown here or the fade to
            // black never appears and the vehicle reset happens in plain view.
            if (fadeOverlay != null)
            {
                if (state.OverlayAlpha > 0.01f)
                {
                    fadeOverlay.RemoveFromClassList("hidden");
                    fadeOverlay.AddToClassList("active");
                    fadeOverlay.style.opacity = state.OverlayAlpha;
                }
                else if (!fadeOverlay.ClassListContains("hidden"))
                {
                    fadeOverlay.style.opacity = 0f;
                    fadeOverlay.RemoveFromClassList("active");
                    fadeOverlay.AddToClassList("hidden");
                }
            }
        }

        private void HideAllOverlays()
        {
            if (pauseOverlay != null) pauseOverlay.AddToClassList("hidden");
            if (gameOverOverlay != null) gameOverOverlay.AddToClassList("hidden");
            if (mainMenuOverlay != null) mainMenuOverlay.AddToClassList("hidden");
            if (creditsOverlay != null) creditsOverlay.AddToClassList("hidden");
            if (modeSelectOverlay != null) modeSelectOverlay.AddToClassList("hidden");
            if (leaderboardOverlay != null) leaderboardOverlay.AddToClassList("hidden");
        }

        private void ShowMainMenu(UIState state)
        {
            if (mainMenuOverlay != null)
                mainMenuOverlay.RemoveFromClassList("hidden");

            pulseLine?.Run(Time.unscaledTimeAsDouble);

            // PRESS START blinks in the place of the list. Both always keep their room,
            // or the menu would change its size whenever one of them comes or goes
            pressStartText?.EnableInClassList("invisible", !state.ShowPressStart);
            mainMenuItems?.EnableInClassList("invisible", !state.ShowMainMenuItems);

            ShowSelected(menuItemElements, state.MainMenuSelection);
        }

        private static void ShowSelected(List<VisualElement> items, int selected)
        {
            for (int i = 0; i < items.Count; i++)
                items[i].EnableInClassList("selected", i == selected);
        }

        private void ShowPauseMenu()
        {
            if (pauseOverlay != null)
                pauseOverlay.RemoveFromClassList("hidden");
            ShowSelected(pauseItemElements, selectedPauseItem);
        }

        private void ShowGameOver(UIState uiState)
        {
            if (gameOverOverlay != null)
                gameOverOverlay.RemoveFromClassList("hidden");
            ShowSelected(gameOverItemElements, selectedGameOverItem);

            if (!scoreSummaryQuery.IsEmpty)
            {
                var summary = scoreSummaryQuery.GetSingleton<ScoreSummaryDisplay>();

                if (crashTitle != null)
                    crashTitle.text = GetCrashReasonText(summary.EndReason);

                if (highscoreLabel != null)
                    highscoreLabel.style.display = summary.IsNewHighScore ? DisplayStyle.Flex : DisplayStyle.None;

                UpdateScoreSummary(summary, uiState);
            }
            else
            {
                if (crashTitle != null)
                    crashTitle.text = "CRASHED";
                if (highscoreLabel != null)
                    highscoreLabel.style.display = DisplayStyle.None;
            }
        }

        private string GetCrashReasonText(CrashReason reason)
        {
            return reason switch
            {
                CrashReason.TotalDamage => "TOTALED",
                CrashReason.LethalHazard => "BARRIER CRASH",
                CrashReason.CompoundFailure => "SPUN OUT",
                CrashReason.ComponentFailure => "MECHANICAL FAILURE",
                CrashReason.LostControl => "LOST CONTROL",
                CrashReason.VehicleCollision => "TRAFFIC COLLISION",
                _ => "CRASHED"
            };
        }

        private void UpdateScoreSummary(ScoreSummaryDisplay summary, UIState uiState)
        {
            if (summaryDistance != null)
            {
                float km = summary.TotalDistance / 1000f;
                summaryDistance.text = $"{km:F2} km";
            }

            if (summaryNearMisses != null)
                summaryNearMisses.text = summary.ClosePasses.ToString();

            if (summaryPerfectDodges != null)
                summaryPerfectDodges.text = summary.HazardsDodged.ToString();

            if (summaryMaxMultiplier != null)
                summaryMaxMultiplier.text = $"x{uiState.HighestMultiplier:F1}";

            if (summaryMaxSpeed != null)
                summaryMaxSpeed.text = SpeedDisplay.FormatKmh(summary.MaxSpeed);

            if (summaryFinalScore != null)
                summaryFinalScore.text = summary.FinalScore.ToString("N0");
        }

        /// <summary>Cover the screen in black (manual use; the crash flow drives its own fade).</summary>
        public void TriggerFadeIn()
        {
            if (fadeOverlay != null)
            {
                fadeOverlay.RemoveFromClassList("hidden");
                fadeOverlay.AddToClassList("active");
                fadeOverlay.style.opacity = 1f;
            }
        }

        /// <summary>Clear the black cover (manual use; the crash flow drives its own fade).</summary>
        public void TriggerFadeOut()
        {
            if (fadeOverlay != null)
            {
                fadeOverlay.style.opacity = 0f;
                fadeOverlay.RemoveFromClassList("active");
                fadeOverlay.AddToClassList("hidden");
            }
        }

        #region Button Callbacks

        private void OnSettingsClicked()
        {
            var settings = GetSettingsController();
            if (settings == null)
                return;

            var gameStateQuery = entityManager.CreateEntityQuery(typeof(Components.GameState));
            if (!gameStateQuery.IsEmpty)
            {
                var entity = gameStateQuery.GetSingletonEntity();
                var gameState = entityManager.GetComponentData<Components.GameState>(entity);

                if (gameState.CurrentMenu != MenuState.Settings)
                {
                    menuBeforeSettings = gameState.CurrentMenu;
                    gameState.CurrentMenu = MenuState.Settings;
                    gameState.MenuVisible = true;
                    entityManager.SetComponentData(entity, gameState);
                }
            }
            gameStateQuery.Dispose();

            settings.Show();
        }

        private SettingsUIController GetSettingsController()
        {
            if (settingsController == null)
            {
                settingsController = Object.FindAnyObjectByType<SettingsUIController>();
            }
            return settingsController;
        }

        private void RestoreMenuAfterSettings(ref Components.GameState gameState, Entity gameStateEntity)
        {
            var uiStateEntity = uiStateQuery.GetSingletonEntity();
            var uiState = entityManager.GetComponentData<UIState>(uiStateEntity);

            if (menuBeforeSettings == MenuState.MainMenu || menuBeforeSettings == MenuState.None)
            {
                MenuNavigationSystem.GoToMainMenu(ref gameState, ref uiState);
            }
            else
            {
                gameState.CurrentMenu = menuBeforeSettings;
                gameState.MenuVisible = true;
            }

            menuBeforeSettings = MenuState.None;
            entityManager.SetComponentData(gameStateEntity, gameState);
            entityManager.SetComponentData(uiStateEntity, uiState);
        }

        private void OnResumeClicked()
        {
            RequestUnpause();
        }

        private void OnRestartClicked()
        {
            RequestRestart();
        }

        private void OnQuitClicked()
        {
            #if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
            #else
            Application.Quit();
            #endif
        }

        private void OnPlayClicked()
        {
            NavigateToMenu(MenuState.ModeSelect, showModeSelect: true);
        }

        private void OnLeaderboardClicked()
        {
            NavigateToMenu(MenuState.Leaderboard);
        }

        private void OnCreditsClicked()
        {
            NavigateToMenu(MenuState.Credits, showCredits: true);
        }

        private void OnCreditsBackClicked()
        {
            NavigateToMenu(MenuState.MainMenu, showMainMenu: true, clearCredits: true);
        }

        private void OnSettingsBackClicked()
        {
            var settings = GetSettingsController();
            if (settings != null && settings.IsVisible)
            {
                settings.Hide();
            }

            var gameStateQuery = entityManager.CreateEntityQuery(typeof(Components.GameState));
            if (!gameStateQuery.IsEmpty)
            {
                var entity = gameStateQuery.GetSingletonEntity();
                var gameState = entityManager.GetComponentData<Components.GameState>(entity);
                RestoreMenuAfterSettings(ref gameState, entity);
            }
            gameStateQuery.Dispose();
        }

        private void OnMainMenuClicked()
        {
            var gameStateQuery = entityManager.CreateEntityQuery(typeof(Components.GameState));
            if (!gameStateQuery.IsEmpty)
            {
                var entity = gameStateQuery.GetSingletonEntity();
                var gameState = entityManager.GetComponentData<Components.GameState>(entity);
                var uiStateEntity = uiStateQuery.GetSingletonEntity();
                var uiState = entityManager.GetComponentData<UIState>(uiStateEntity);

                // Resets the wreck under the menu and hands it to the autopilot
                MenuNavigationSystem.GoToMainMenu(ref gameState, ref uiState);

                entityManager.SetComponentData(entity, gameState);
                entityManager.SetComponentData(uiStateEntity, uiState);
            }
            gameStateQuery.Dispose();
        }

        private void OnModeStartClicked()
        {
            ApplySelectedMode();

            var gameStateQuery = entityManager.CreateEntityQuery(typeof(Components.GameState));
            if (!gameStateQuery.IsEmpty)
            {
                var entity = gameStateQuery.GetSingletonEntity();
                var gameState = entityManager.GetComponentData<Components.GameState>(entity);
                var uiStateEntity = uiStateQuery.GetSingletonEntity();
                var uiState = entityManager.GetComponentData<UIState>(uiStateEntity);

                // The autopilot keeps flowing; the first control input starts the run
                MenuNavigationSystem.StartGame(ref gameState, ref uiState);

                entityManager.SetComponentData(entity, gameState);
                entityManager.SetComponentData(uiStateEntity, uiState);
            }
            gameStateQuery.Dispose();
        }

        /// <summary>
        /// Writes the mode card selection into GameModeState so the mode rules
        /// (Redline speed cap, Freeflow hazards, ghost) actually apply.
        /// </summary>
        private void ApplySelectedMode()
        {
            var modeQuery = entityManager.CreateEntityQuery(typeof(GameModeState));
            if (!modeQuery.IsEmpty)
            {
                var entity = modeQuery.GetSingletonEntity();
                var modeState = entityManager.GetComponentData<GameModeState>(entity);
                Nightflow.Systems.GameModeSystem.SetGameMode(ref modeState, (GameMode)selectedModeIndex);
                entityManager.SetComponentData(entity, modeState);
            }
            modeQuery.Dispose();

            var sessionQuery = entityManager.CreateEntityQuery(typeof(GameSessionState));
            if (!sessionQuery.IsEmpty)
            {
                var entity = sessionQuery.GetSingletonEntity();
                var session = entityManager.GetComponentData<GameSessionState>(entity);
                session.LastSelectedMode = (GameMode)selectedModeIndex;
                entityManager.SetComponentData(entity, session);
            }
            sessionQuery.Dispose();
        }

        private void OnModeBackClicked()
        {
            NavigateToMenu(MenuState.MainMenu, showMainMenu: true, clearModeSelect: true);
        }

        private void OnLeaderboardBackClicked()
        {
            NavigateToMenu(MenuState.MainMenu, showMainMenu: true);
        }

        private void SelectMode(int modeIndex)
        {
            if (modeIndex != selectedModeIndex)
                Audio.AudioManager.PlayInterface(SoundEffect.MenuSelect, 0.6f);
            selectedModeIndex = modeIndex;
            selectedModeButton = OnModes;   // the keys go on from a card that was clicked

            var modeCards = new[] { "mode-nightflow", "mode-redline", "mode-ghost", "mode-freeflow" };
            for (int i = 0; i < modeCards.Length; i++)
            {
                var card = root.Q<VisualElement>(modeCards[i]);
                if (card != null)
                {
                    if (i == modeIndex)
                        card.AddToClassList("selected");
                    else
                        card.RemoveFromClassList("selected");
                }
            }
        }

        #endregion

        #region Helpers

        private void NavigateToMenu(MenuState targetMenu, bool showMainMenu = false,
            bool showCredits = false, bool showModeSelect = false,
            bool clearCredits = false, bool clearModeSelect = false)
        {
            var gameStateQuery = entityManager.CreateEntityQuery(typeof(Components.GameState));
            if (!gameStateQuery.IsEmpty)
            {
                var entity = gameStateQuery.GetSingletonEntity();
                var gameState = entityManager.GetComponentData<Components.GameState>(entity);
                var uiStateEntity = uiStateQuery.GetSingletonEntity();
                var uiState = entityManager.GetComponentData<UIState>(uiStateEntity);

                gameState.CurrentMenu = targetMenu;
                gameState.MenuVisible = true;

                // Clear previous screen flags
                uiState.ShowMainMenu = showMainMenu;
                if (showCredits) uiState.ShowCredits = true;
                if (showModeSelect) uiState.ShowModeSelect = true;
                if (clearCredits) uiState.ShowCredits = false;
                if (clearModeSelect) uiState.ShowModeSelect = false;

                entityManager.SetComponentData(entity, gameState);
                entityManager.SetComponentData(uiStateEntity, uiState);
            }
            gameStateQuery.Dispose();
        }

        /// <summary>A window that is too narrow for the title gets a smaller one, in the proportions of the style sheet.</summary>
        private void FitTitle(float windowWidth)
        {
            if (windowWidth <= 0f)
                return;     // hidden: it will be as large as it was

            float size = Mathf.Clamp((windowWidth - TitleMargins) / TitleWidth, 1f, TitleSize);
            titleMidnight.style.fontSize = titlePulse.style.fontSize = size;    // the letter spacing goes with it
            titleMidnight.style.marginRight = size;
            titlePulse.style.marginRight = -PulseLine.SpaceAfterWord * size;
        }

        private void RequestUnpause()
        {
            var gameStateQuery = entityManager.CreateEntityQuery(typeof(Components.GameState));
            if (!gameStateQuery.IsEmpty)
            {
                var entity = gameStateQuery.GetSingletonEntity();
                var gameState = entityManager.GetComponentData<Components.GameState>(entity);
                ScreenFlowSystem.ResumeFromPause(ref gameState);
                entityManager.SetComponentData(entity, gameState);
            }
            gameStateQuery.Dispose();
        }

        private void RequestRestart()
        {
            var gameStateQuery = entityManager.CreateEntityQuery(typeof(Components.GameState));
            if (!gameStateQuery.IsEmpty)
            {
                var entity = gameStateQuery.GetSingletonEntity();
                var gameState = entityManager.GetComponentData<Components.GameState>(entity);

                // From the summary: dismiss it; mid-run: end the run, reset the car
                // under a quick fade and let the autopilot drive until the player
                // moves a control (which starts the new run)
                ScreenFlowSystem.RequestRestart(ref gameState);

                entityManager.SetComponentData(entity, gameState);
            }
            gameStateQuery.Dispose();
        }

        #endregion
    }
}
