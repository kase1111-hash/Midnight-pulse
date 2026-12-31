// ============================================================================
// Nightflow - Menu Navigation System
// Runs the title screen; helpers that lead to the main menu and into the game
// ============================================================================

using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;
using Nightflow.Components;

namespace Nightflow.Systems.UI
{
    /// <summary>
    /// Runs the title screen, and keeps the phase of the session up to date.
    ///
    /// Menus are overlays: they never set IsPaused or zero the time scale. The
    /// car keeps driving on autopilot underneath every screen.
    /// </summary>
    [BurstCompile]
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    [UpdateBefore(typeof(ScreenFlowSystem))]
    public partial struct MenuNavigationSystem : ISystem
    {
        // Timing
        private const float TitleAnimationDuration = 2.0f;
        private const float PressStartBlinkRate = 1.5f;
        private const float TransitionFadeDuration = 0.4f;

        // Input cooldown
        private float inputCooldown;
        private const float InputCooldownTime = 0.15f;

        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<GameState>();
            state.RequireForUpdate<UIState>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            float deltaTime = SystemAPI.Time.DeltaTime;

            // Update input cooldown
            if (inputCooldown > 0f)
            {
                inputCooldown = math.max(0f, inputCooldown - deltaTime);
            }

            // Get singletons
            RefRW<GameState> gameState = SystemAPI.GetSingletonRW<GameState>();
            RefRW<UIState> uiState = SystemAPI.GetSingletonRW<UIState>();

            // Get main menu state if available
            bool hasMainMenuState = SystemAPI.TryGetSingletonRW<MainMenuState>(out var mainMenuState);
            bool hasSessionState = SystemAPI.TryGetSingletonRW<GameSessionState>(out var sessionState);

            if (gameState.ValueRO.CurrentMenu == MenuState.MainMenu && hasMainMenuState)
            {
                ProcessMainMenu(ref gameState.ValueRW, ref uiState.ValueRW,
                    ref mainMenuState.ValueRW, deltaTime);
            }

            // Also in the frame that leaves the main menu, or it comes back with another item
            if (hasMainMenuState)
            {
                uiState.ValueRW.MainMenuSelection = mainMenuState.ValueRO.SelectedIndex;
            }

            // Update session state
            if (hasSessionState)
            {
                UpdateSessionState(in gameState.ValueRO, ref sessionState.ValueRW);
            }
        }

        [BurstCompile]
        private void ProcessMainMenu(ref GameState gameState, ref UIState uiState,
            ref MainMenuState mainMenu, float deltaTime)
        {
            // Update display time
            mainMenu.DisplayTime += deltaTime;

            // Title animation
            if (!mainMenu.TitleAnimationComplete && mainMenu.DisplayTime >= TitleAnimationDuration)
            {
                mainMenu.TitleAnimationComplete = true;
            }

            // "Press Start" blink
            mainMenu.BlinkTimer += deltaTime;
            if (mainMenu.BlinkTimer >= (1f / PressStartBlinkRate))
            {
                mainMenu.BlinkTimer = 0f;
                mainMenu.ShowPressStart = !mainMenu.ShowPressStart;
            }

            // Sync to UIState
            uiState.ShowPressStart = !mainMenu.InputReceived && mainMenu.ShowPressStart;
            uiState.ShowMainMenuItems = mainMenu.InputReceived;

            // Menu overlay only: the world keeps moving with the autopilot at the wheel
            gameState.MenuVisible = true;
        }

        [BurstCompile]
        private void UpdateSessionState(in GameState gameState, ref GameSessionState sessionState)
        {
            // Determine current phase from game state
            if (gameState.CurrentMenu == MenuState.MainMenu)
            {
                sessionState.CurrentPhase = GameFlowPhase.TitleScreen;
                sessionState.SessionActive = false;
            }
            else if (gameState.CurrentMenu == MenuState.ModeSelect)
            {
                sessionState.CurrentPhase = GameFlowPhase.ModeSelection;
            }
            else if (gameState.CrashPhase != CrashFlowPhase.None)
            {
                if (gameState.CrashPhase == CrashFlowPhase.Summary)
                {
                    sessionState.CurrentPhase = GameFlowPhase.Summary;
                }
                else
                {
                    sessionState.CurrentPhase = GameFlowPhase.Crashing;
                }
            }
            else if (gameState.CurrentMenu == MenuState.Pause)
            {
                sessionState.CurrentPhase = GameFlowPhase.Paused;
            }
            else if (gameState.CurrentMenu == MenuState.None)
            {
                sessionState.CurrentPhase = GameFlowPhase.Playing;
            }
        }

        // ============================================================================
        // Static navigation helpers
        // ============================================================================

        /// <summary>
        /// Navigate to main menu / title screen.
        /// </summary>
        public static void GoToMainMenu(ref GameState gameState)
        {
            gameState.CurrentMenu = MenuState.MainMenu;
            gameState.MenuVisible = true;
            gameState.IsPaused = false;
            gameState.TimeScale = 1f;

            // Leaving the crash summary (or any point of the crash flow) for the
            // menu still needs the wreck reset and handed to the autopilot; the
            // flow tail (Reset → FadeIn) runs underneath the menu overlay.
            // Leaving a suspended run (pause menu → Main Menu) abandons it the
            // same way: the car is repaired under the fade, the run is closed,
            // and the first input after Start begins a fresh run at a fresh pace.
            if (gameState.CrashPhase != CrashFlowPhase.None || gameState.RunSuspended)
            {
                ScreenFlowSystem.RequestVehicleReset(ref gameState);
                gameState.RunSuspended = false;
            }
        }

        /// <summary>
        /// Start gameplay with selected mode.
        /// </summary>
        public static void StartGame(ref GameState gameState)
        {
            gameState.CurrentMenu = MenuState.None;
            gameState.MenuVisible = false;
            gameState.IsPaused = false;
            gameState.TimeScale = 1f;
            gameState.IdleTimer = 0f;

            // The autopilot keeps driving until the first control input; that
            // input starts the scoring run (GameStateSystem handles the handoff).
            gameState.PlayerControlActive = false;
            gameState.AutopilotQueued = false;
        }
    }

    /// <summary>
    /// Tag component for main menu entity.
    /// </summary>
    public struct MainMenuTag : IComponentData { }
}
