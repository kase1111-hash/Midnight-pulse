// ============================================================================
// Nightflow - UI Audio System
// Menu sounds, score feedback, and gameplay UI audio
// ============================================================================

using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;
using Nightflow.Components;
using Nightflow.Tags;

namespace Nightflow.Systems.Audio
{
    /// <summary>
    /// Watches the screens, the score and the car, and plays a sound when one of
    /// them changes. Watching the state itself means that a menu sounds the same
    /// however it was opened: key, button, gamepad or by the game.
    /// </summary>
    [BurstCompile]
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    [UpdateAfter(typeof(UISystem))]
    public partial struct UIAudioSystem : ISystem
    {
        private const float ScoreStep = 1000f;            // points between two ticks
        private const float ScoreTickMinInterval = 1f;    // s

        // The multiplier is on the move all the time. A gain is heard when it
        // reaches a whole number for the first time in a while, a loss only when
        // it is sudden and big
        private const float MultiplierLoss = 0.8f;
        private const float MultiplierMemory = 12f;       // s
        private const float MultiplierLostMinInterval = 4f;

        // Taking the wheel throws the numbers about for a moment (s)
        private const float SettleTime = 2f;

        private const float NearMissMinInterval = 0.35f;  // s

        // A critical car is announced at once, then only reminded of now and then (s)
        private const float WarningInterval = 6f;

        private const float LaneChangeMinInterval = 0.25f; // s

        private MenuState _menu;
        private CrashFlowPhase _crashPhase;
        private int _menuItem;
        private bool _titleDismissed;
        private int _scoreStep;
        private int _multiplier;
        private int _failures;
        private int _closePasses;
        private int _skills;
        private float _multiplierValue;
        private bool _newHighScore;
        private bool _critical;
        private bool _changingLanes;
        private int _targetLane;
        private bool _started;
        private float _playTime;
        private float _sinceScoreTick;
        private float _sinceNearMiss;
        private float _sinceWarning;
        private float _sinceMultiplier;
        private float _sinceMultiplierLost;
        private float _sinceLaneChange;

        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<OneShotAudioRequest>();
            state.RequireForUpdate<GameState>();
            state.RequireForUpdate<UIState>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            float deltaTime = SystemAPI.Time.DeltaTime;
            _sinceScoreTick += deltaTime;
            _sinceNearMiss += deltaTime;
            _sinceWarning += deltaTime;
            _sinceMultiplierLost += deltaTime;
            _sinceLaneChange += deltaTime;

            var requests = SystemAPI.GetSingletonBuffer<OneShotAudioRequest>();
            GameState gameState = SystemAPI.GetSingleton<GameState>();
            UIState uiState = SystemAPI.GetSingleton<UIState>();

            // =============================================================
            // Screens
            // =============================================================

            int menuItem = 0;
            bool titleDismissed = false;
            if (SystemAPI.TryGetSingleton(out MainMenuState mainMenu))
            {
                menuItem = mainMenu.SelectedIndex;
                titleDismissed = mainMenu.InputReceived;
            }
            bool newHighScore = gameState.CrashPhase == CrashFlowPhase.Summary &&
                                SystemAPI.TryGetSingleton(out ScoreSummaryDisplay summaryDisplay) &&
                                summaryDisplay.IsNewHighScore;

            if (_started)
            {
                if (gameState.CurrentMenu != _menu)
                    Play(ref requests, MenuSound(_menu, gameState.CurrentMenu), 1f, 1f);
                else if (titleDismissed && !_titleDismissed)
                    Play(ref requests, SoundEffect.MenuSelect, 1f, 1f);
                else if (menuItem != _menuItem && gameState.CurrentMenu == MenuState.MainMenu)
                    Play(ref requests, SoundEffect.MenuSelect, 0.4f, 0.8f);

                if (gameState.CrashPhase == CrashFlowPhase.FadeOut && _crashPhase != CrashFlowPhase.FadeOut)
                    Play(ref requests, SoundEffect.GameOver, 1f, 1f);
                if (newHighScore && !_newHighScore)
                    Play(ref requests, SoundEffect.HighScore, 1f, 1f);
            }
            _menu = gameState.CurrentMenu;
            _menuItem = menuItem;
            _titleDismissed = titleDismissed;
            _crashPhase = gameState.CrashPhase;
            _newHighScore = newHighScore;

            // =============================================================
            // The Drive
            // =============================================================

            foreach (var (session, summary, steering, laneFollower, failures, collision) in
                SystemAPI.Query<RefRO<ScoreSession>, RefRO<ScoreSummary>, RefRO<SteeringState>,
                                RefRO<LaneFollower>, RefRO<ComponentFailureState>, RefRO<CollisionEvent>>()
                    .WithAll<PlayerVehicleTag>())
            {
                // Only the player's own driving is commented on; a run that is
                // paused or over keeps its numbers
                bool playing = _started && session.ValueRO.Active && !uiState.AutopilotActive &&
                               gameState.CrashPhase == CrashFlowPhase.None;
                _playTime = playing ? _playTime + deltaTime : 0f;

                int scoreStep = (int)(session.ValueRO.Score / ScoreStep);
                if (playing && scoreStep > _scoreStep && _sinceScoreTick >= ScoreTickMinInterval)
                {
                    Play(ref requests, SoundEffect.ScoreTick, 0.5f, 1f);
                    _sinceScoreTick = 0f;
                }
                _scoreStep = scoreStep;

                // A hit speaks for itself: it is no near miss, and nobody has to
                // be told what it did to the multiplier
                if (collision.ValueRO.Occurred)
                {
                    _sinceNearMiss = 0f;
                    _sinceMultiplierLost = 0f;
                }

                int step = (int)math.floor(uiState.Multiplier);
                _sinceMultiplier = step >= _multiplier ? 0f : _sinceMultiplier + deltaTime;
                bool settled = _playTime > SettleTime;
                if (settled && step > _multiplier)
                {
                    Play(ref requests, SoundEffect.MultiplierUp, 0.7f, StepPitch(step));
                }
                else if (settled && uiState.Multiplier < _multiplierValue - MultiplierLoss &&
                         _sinceMultiplierLost >= MultiplierLostMinInterval)
                {
                    Play(ref requests, SoundEffect.MultiplierLost, 0.6f, 1f);
                    _sinceMultiplierLost = 0f;
                }
                if (step > _multiplier || _sinceMultiplier > MultiplierMemory || !settled) _multiplier = step;
                _multiplierValue = uiState.Multiplier;

                int skills = summary.ValueRO.Threadings + summary.ValueRO.DriftRecoveries;
                bool skilled = skills > _skills;
                if (playing && (skilled || summary.ValueRO.ClosePasses > _closePasses) &&
                    _sinceNearMiss >= NearMissMinInterval)
                {
                    Play(ref requests, SoundEffect.NearMiss, skilled ? 0.9f : 0.7f, skilled ? 1.2f : 1f);
                    _sinceNearMiss = 0f;
                }
                _closePasses = summary.ValueRO.ClosePasses;
                _skills = skills;

                // Damage: new trouble is announced at once
                bool critical = uiState.CriticalDamage;
                int failureCount = failures.ValueRO.FailureCount;
                bool worse = (critical && !_critical) || failureCount > _failures;
                if (playing && (worse || (critical && _sinceWarning >= WarningInterval)))
                {
                    Play(ref requests, SoundEffect.DamageWarning, worse ? 0.9f : 0.45f, 1f);
                    _sinceWarning = 0f;
                }
                _critical = critical;
                _failures = failureCount;

                // Once for each lane: a held key crosses several in one go
                bool changingLanes = steering.ValueRO.ChangingLanes;
                int targetLane = laneFollower.ValueRO.TargetLane;
                if (_started && changingLanes && (!_changingLanes || targetLane != _targetLane) &&
                    _sinceLaneChange >= LaneChangeMinInterval)
                {
                    Play(ref requests, SoundEffect.LaneChange, uiState.AutopilotActive ? 0.35f : 0.6f, 1f);
                    _sinceLaneChange = 0f;
                }
                _changingLanes = changingLanes;
                _targetLane = targetLane;
                break;
            }

            _started = true;
        }

        /// <summary>The sound of going from one screen to another.</summary>
        public static SoundEffect MenuSound(MenuState from, MenuState to)
        {
            if (from == to) return SoundEffect.None;

            switch (to)
            {
                case MenuState.Pause:
                    // Back from the settings, or the pause itself
                    return from == MenuState.None ? SoundEffect.Pause : SoundEffect.MenuBack;
                case MenuState.None:
                    return from == MenuState.Pause ? SoundEffect.Unpause : SoundEffect.MenuSelect;
                case MenuState.MainMenu:
                    return SoundEffect.MenuBack;
                case MenuState.ScoreSummary:
                    return SoundEffect.None;       // has its own sound
                default:
                    return SoundEffect.MenuSelect;
            }
        }

        /// <summary>
        /// Every step of the multiplier chimes higher than the last. The chime is
        /// a chord in A minor; only these moves keep all its notes in that key.
        /// </summary>
        public static float StepPitch(int multiplier)
        {
            switch (multiplier)
            {
                case 0: case 1: case 2: return 1f;
                case 3: return 1.3348f;            // five semitones up: D minor
                case 4: return 1.4983f;            // seven: E minor
                default: return 2f;                // an octave
            }
        }

        private static void Play(ref DynamicBuffer<OneShotAudioRequest> requests, SoundEffect sound,
            float volume, float pitch)
        {
            if (sound == SoundEffect.None) return;
            requests.Add(new OneShotAudioRequest { Sound = sound, Volume = volume, Pitch = pitch });
        }
    }
}
