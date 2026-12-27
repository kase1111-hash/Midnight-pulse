// ============================================================================
// Nightflow - UI System
// Execution Order: 5 (Presentation Group)
// ============================================================================

using Unity.Entities;
using Unity.Burst;
using Unity.Mathematics;
using Nightflow.Components;
using Nightflow.Config;
using Nightflow.Tags;

namespace Nightflow.Systems
{
    /// <summary>
    /// Prepares UI data for HUD display.
    /// Writes to UIState singleton for MonoBehaviour bridge.
    ///
    /// From spec:
    /// - Speed, Multiplier, Score, Damage zone indicators
    /// - Transparent overlay (visible during autopilot)
    /// - Minimal HUD, no full-screen interruptions
    /// </summary>
    [BurstCompile]
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    [UpdateAfter(typeof(AudioSystem))]
    public partial struct UISystem : ISystem
    {
        // Display parameters
        private const float ScoreDisplaySmoothing = 8f;
        private const float WarningFlashRate = 4f;        // Hz

        // Traction warning hysteresis: on near the limit, off once comfortably below
        private const float TractionWarningOff = 0.75f;

        // Previous frame values for flash detection
        private float _prevDamage;
        private float _prevMultiplier;
        private bool _tractionWarning;

        public void OnCreate(ref SystemState state)
        {
            _prevDamage = 0f;
            _prevMultiplier = 1f;
            _tractionWarning = false;
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            float deltaTime = SystemAPI.Time.DeltaTime;
            float time = (float)SystemAPI.Time.ElapsedTime;

            // Get UIState singleton
            foreach (var uiState in SystemAPI.Query<RefRW<UIState>>())
            {
                // =============================================================
                // Player HUD Data
                // =============================================================

                // ScoringSystem stops with the run and under the autopilot, and
                // leaves its last speed tier and risk standing: BOOST and HIGH
                // RISK must not stay lit through the crash, the menus and idling
                bool scoring = false;
                foreach (var (session, autopilot) in
                    SystemAPI.Query<RefRO<ScoreSession>, RefRO<Autopilot>>().WithAll<PlayerVehicleTag>())
                {
                    scoring = session.ValueRO.Active && !autopilot.ValueRO.Enabled;
                    break;
                }

                foreach (var (velocity, scoreSession, riskState, damage, speedTier, detection, summary) in
                    SystemAPI.Query<RefRO<Velocity>, RefRO<ScoreSession>, RefRO<RiskState>,
                                   RefRO<DamageState>, RefRO<SpeedTier>, RefRO<EmergencyDetection>,
                                   RefRO<ScoreSummary>>()
                        .WithAll<PlayerVehicleTag>())
                {
                    // =============================================================
                    // Speedometer
                    // =============================================================

                    float speedMs = velocity.ValueRO.Forward;
                    uiState.ValueRW.SpeedKmh = speedMs * 3.6f;
                    uiState.ValueRW.SpeedMph = speedMs * 2.237f;
                    uiState.ValueRW.SpeedTier = scoring ? speedTier.ValueRO.Tier : 0;

                    // =============================================================
                    // Score Display
                    // =============================================================

                    float currentScore = scoreSession.ValueRO.Score;
                    float currentMultiplier = scoreSession.ValueRO.Multiplier *
                        (1f + scoreSession.ValueRO.RiskMultiplier);

                    // Smooth score display for animation
                    uiState.ValueRW.DisplayScore = math.lerp(
                        uiState.ValueRO.DisplayScore,
                        currentScore,
                        ScoreDisplaySmoothing * deltaTime
                    );

                    uiState.ValueRW.Score = currentScore;
                    uiState.ValueRW.Multiplier = currentMultiplier;
                    uiState.ValueRW.HighestMultiplier = scoreSession.ValueRO.HighestMultiplier;

                    // Flash multiplier when increasing
                    uiState.ValueRW.MultiplierFlash = currentMultiplier > _prevMultiplier + 0.1f;
                    _prevMultiplier = currentMultiplier;

                    // =============================================================
                    // Risk Meter
                    // =============================================================

                    uiState.ValueRW.RiskValue = riskState.ValueRO.Value;
                    uiState.ValueRW.RiskCap = riskState.ValueRO.Cap;
                    uiState.ValueRW.RiskPercent = riskState.ValueRO.Cap > 0
                        ? riskState.ValueRO.Value / riskState.ValueRO.Cap
                        : 0f;

                    // =============================================================
                    // Damage Indicator
                    // =============================================================

                    float totalDamage = damage.ValueRO.Total;
                    uiState.ValueRW.DamageTotal = math.saturate(totalDamage / 100f);
                    uiState.ValueRW.DamageFront = damage.ValueRO.Front;
                    uiState.ValueRW.DamageRear = damage.ValueRO.Rear;
                    uiState.ValueRW.DamageLeft = damage.ValueRO.Left;
                    uiState.ValueRW.DamageRight = damage.ValueRO.Right;

                    // Flash when taking new damage
                    uiState.ValueRW.DamageFlash = totalDamage > _prevDamage + 1f;
                    _prevDamage = totalDamage;

                    uiState.ValueRW.CriticalDamage = totalDamage > 80f;

                    // =============================================================
                    // Warning Indicators
                    // =============================================================

                    bool emergencyWarning = detection.ValueRO.WarningActive;
                    uiState.ValueRW.EmergencyDistance = detection.ValueRO.NearestDistance;
                    uiState.ValueRW.EmergencyETA = detection.ValueRO.TimeToArrival;

                    // Warning flash state
                    uiState.ValueRW.WarningFlash = math.frac(time * WarningFlashRate) < 0.5f;

                    // Traction: warn as the tyres near their grip limit, so the
                    // loss of control the momentum is building toward is readable
                    // (not once the car is lost: the crash sequence says that)
                    float tractionUsage = 0f;
                    foreach (var traction in SystemAPI.Query<RefRO<TractionState>>()
                                 .WithAll<PlayerVehicleTag>()
                                 .WithNone<CrashedTag>())
                    {
                        tractionUsage = traction.ValueRO.Usage;
                        break;
                    }

                    if (tractionUsage > VehicleDynamics.TractionWarningUsage)
                        _tractionWarning = true;
                    else if (tractionUsage < TractionWarningOff)
                        _tractionWarning = false;

                    uiState.ValueRW.TractionUsage = tractionUsage;
                    uiState.ValueRW.TractionWarning = _tractionWarning;

                    // Priority: Emergency > Traction / Critical Damage > High Risk
                    int priority = 0;
                    if (emergencyWarning) priority = 3;
                    else if (_tractionWarning || uiState.ValueRO.CriticalDamage) priority = 2;
                    else if (scoring && uiState.ValueRO.RiskPercent > 0.8f) priority = 1;
                    uiState.ValueRW.WarningPriority = priority;

                    // =============================================================
                    // Progress
                    // =============================================================

                    uiState.ValueRW.DistanceKm = scoreSession.ValueRO.Distance / 1000f;
                    uiState.ValueRW.TimeSurvived = summary.ValueRO.TimeSurvived;

                    break;
                }

                // =============================================================
                // Lane Indicator
                // =============================================================

                // From where the car is, not LaneFollower.CurrentLane: that is
                // the lane the car leaves until a lane change is over
                foreach (var laneFollower in SystemAPI.Query<RefRO<LaneFollower>>().WithAll<PlayerVehicleTag>())
                {
                    float lane = laneFollower.ValueRO.LateralOffset / GameConstants.LaneWidth +
                        GameConstants.DefaultNumLanes * 0.5f;
                    uiState.ValueRW.CurrentLane = math.clamp((int)math.floor(lane), 0, GameConstants.DefaultNumLanes - 1);
                    break;
                }

                // =============================================================
                // Off-Screen Signals
                // =============================================================

                int signalCount = 0;
                float4 signals0 = float4.zero;
                float4 signals1 = float4.zero;
                float4 signals2 = float4.zero;
                float4 signals3 = float4.zero;

                foreach (var signal in SystemAPI.Query<RefRO<OffscreenSignal>>())
                {
                    if (!signal.ValueRO.Active)
                        continue;

                    // Pack: xy=screenPos, z=urgency, w=type
                    float4 packed = new float4(
                        signal.ValueRO.ScreenPosition.x,
                        signal.ValueRO.ScreenPosition.y,
                        signal.ValueRO.Urgency,
                        (float)signal.ValueRO.Type
                    );

                    switch (signalCount)
                    {
                        case 0: signals0 = packed; break;
                        case 1: signals1 = packed; break;
                        case 2: signals2 = packed; break;
                        case 3: signals3 = packed; break;
                    }

                    signalCount++;
                    if (signalCount >= 4) break;
                }

                uiState.ValueRW.SignalCount = signalCount;
                uiState.ValueRW.Signal0 = signals0;
                uiState.ValueRW.Signal1 = signals1;
                uiState.ValueRW.Signal2 = signals2;
                uiState.ValueRW.Signal3 = signals3;

                // =============================================================
                // Crash/Menu State (from GameState)
                // =============================================================

                foreach (var gameState in SystemAPI.Query<RefRO<GameState>>())
                {
                    bool summary = gameState.ValueRO.CrashPhase == CrashFlowPhase.Summary;
                    uiState.ValueRW.TakeoverAllowed = gameState.ValueRO.CurrentMenu == MenuState.None &&
                                                      gameState.ValueRO.CrashPhase == CrashFlowPhase.None;
                    uiState.ValueRW.TakeoverNeedsRelease = uiState.ValueRO.TakeoverAllowed &&
                                                           !gameState.ValueRO.TakeoverArmed;

                    // Only the pause menu shows the pause overlay (the main menu is
                    // not "paused": the world keeps moving underneath it)
                    uiState.ValueRW.ShowPauseMenu = gameState.ValueRO.CurrentMenu == MenuState.Pause;

                    // The game-over panel appears once the fade to black completes
                    uiState.ValueRW.ShowCrashOverlay = summary;
                    uiState.ValueRW.ShowScoreSummary = summary;
                    uiState.ValueRW.OverlayAlpha =
                        gameState.ValueRO.CrashPhase != CrashFlowPhase.None
                            ? gameState.ValueRO.FadeAlpha
                            : 0f;

                    // Update ScoreSummaryDisplay singleton when entering summary phase
                    if (summary)
                    {
                        UpdateScoreSummaryDisplay(ref state);
                    }
                    break;
                }

                // =============================================================
                // Pilot Indicator
                // =============================================================

                foreach (var autopilot in SystemAPI.Query<RefRO<Autopilot>>().WithAll<PlayerVehicleTag>())
                {
                    uiState.ValueRW.AutopilotActive = autopilot.ValueRO.Enabled;
                    break;
                }

                break;
            }
        }

        /// <summary>
        /// Copies player's ScoreSummary to the ScoreSummaryDisplay singleton.
        /// </summary>
        private void UpdateScoreSummaryDisplay(ref SystemState state)
        {
            // Get player score summary
            ScoreSummary playerSummary = default;
            float playerMaxSpeed = 0f;
            bool foundPlayer = false;

            foreach (var (summary, velocity, session) in
                SystemAPI.Query<RefRO<ScoreSummary>, RefRO<Velocity>, RefRO<ScoreSession>>()
                    .WithAll<PlayerVehicleTag>())
            {
                playerSummary = summary.ValueRO;
                playerMaxSpeed = summary.ValueRO.HighestSpeed * 3.6f; // Convert to km/h
                foundPlayer = true;
                break;
            }

            if (!foundPlayer) return;

            // Update the display singleton
            foreach (var display in SystemAPI.Query<RefRW<ScoreSummaryDisplay>>())
            {
                display.ValueRW.FinalScore = playerSummary.FinalScore;
                display.ValueRW.TotalDistance = playerSummary.TotalDistance;
                display.ValueRW.MaxSpeed = playerMaxSpeed;
                display.ValueRW.TimeSurvived = playerSummary.TimeSurvived;
                display.ValueRW.ClosePasses = playerSummary.ClosePasses;
                display.ValueRW.HazardsDodged = playerSummary.HazardsDodged;
                display.ValueRW.DriftRecoveries = playerSummary.DriftRecoveries;
                display.ValueRW.EndReason = playerSummary.EndReason;
                // IsNewHighScore and LeaderboardRank are updated by SaveManager
                break;
            }
        }
    }
}
