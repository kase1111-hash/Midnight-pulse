// ============================================================================
// Nightflow - Dynamic Music System
// Intensity-based layered music with synthwave aesthetic
// ============================================================================

using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;
using Nightflow.Components;
using Nightflow.Tags;

namespace Nightflow.Systems.Audio
{
    /// <summary>
    /// Picks the music for what is on screen and, on the road, how much of it
    /// plays.
    ///
    /// Music layers:
    /// - Base: Always playing, foundational beat
    /// - Low intensity: Ambient pads and subtle melodies (cruising)
    /// - High intensity: Driving synths and arpeggios (speed, multiplier, danger)
    ///
    /// The volumes are targets; AudioManager fades toward them.
    /// </summary>
    [BurstCompile]
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    [UpdateAfter(typeof(MusicEventTriggerSystem))]
    public partial struct MusicSystem : ISystem
    {
        // Intensity thresholds
        private const float LowIntensityThreshold = 0.3f;
        private const float HighIntensityThreshold = 0.7f;

        // The low layer never leaves completely
        private const float MinLowIntensityVolume = 0.35f;

        // Used if the audio config leaves it at zero
        private const float DefaultSmoothing = 1f;        // 1/s

        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<MusicState>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            float deltaTime = SystemAPI.Time.DeltaTime;

            float speed = 0f;
            foreach (var velocity in SystemAPI.Query<RefRO<Velocity>>().WithAll<PlayerVehicleTag>())
            {
                speed = velocity.ValueRO.Forward;
                break;
            }

            float intensity = 0f;
            if (SystemAPI.TryGetSingleton(out UIState uiState))
                intensity = BaseIntensity(speed, uiState.Multiplier, uiState.DamageTotal);

            MusicTrack track = MusicTrack.MainGameplay;
            if (SystemAPI.TryGetSingleton(out GameState gameState))
                track = TrackFor(gameState.CurrentMenu, gameState.CrashPhase);

            float smoothing = SystemAPI.TryGetSingleton(out AudioConfig config) && config.MusicIntensitySmoothing > 0f
                ? config.MusicIntensitySmoothing
                : DefaultSmoothing;

            foreach (var (music, eventBuffer) in
                SystemAPI.Query<RefRW<MusicState>, DynamicBuffer<MusicIntensityEvent>>())
            {
                // The strongest thing that happened lately counts
                var events = eventBuffer;
                float boost = 0f;
                for (int i = events.Length - 1; i >= 0; i--)
                {
                    MusicIntensityEvent evt = events[i];
                    boost = math.max(boost, evt.IntensityDelta);
                    evt.Duration -= deltaTime;
                    if (evt.Duration > 0f) events[i] = evt;
                    else events.RemoveAt(i);
                }

                music.ValueRW.TargetIntensity = math.saturate(intensity + boost);
                music.ValueRW.Intensity = math.lerp(music.ValueRO.Intensity, music.ValueRO.TargetIntensity,
                    VehicleDynamics.Damp(smoothing, deltaTime));
                Mix(ref music.ValueRW, track);
            }
        }

        /// <summary>
        /// The music that belongs to a menu and a phase of the crash sequence.
        /// The impact itself has none: it silences the music.
        /// </summary>
        public static MusicTrack TrackFor(MenuState menu, CrashFlowPhase crashPhase)
        {
            switch (crashPhase)
            {
                case CrashFlowPhase.Impact:
                case CrashFlowPhase.ScreenShake:
                    return MusicTrack.None;
                case CrashFlowPhase.FadeOut:
                case CrashFlowPhase.Summary:
                    return MusicTrack.Terminal;
            }

            switch (menu)
            {
                case MenuState.None: return MusicTrack.MainGameplay;
                case MenuState.ScoreSummary: return MusicTrack.Terminal;
                default: return MusicTrack.Menu;
            }
        }

        /// <summary>
        /// How exciting the drive is (0-1).
        /// </summary>
        /// <param name="speed">Road speed (m/s).</param>
        /// <param name="multiplier">Score multiplier (1 and up).</param>
        /// <param name="damage">Damage of the car (0-1).</param>
        public static float BaseIntensity(float speed, float multiplier, float damage)
        {
            // Presentation curve: ~0.5 at 180 km/h, ~0.8 at 320, never quite 1
            float speedShare = VehicleDynamics.SpeedFeel(speed) * 0.85f;
            float multiplierShare = math.saturate((multiplier - 1f) / 4f) * 0.35f;
            float damageShare = math.saturate(damage) * 0.2f;
            return math.saturate(speedShare + multiplierShare + damageShare);
        }

        /// <summary>Sets the volume of every layer for a track and an intensity.</summary>
        public static void Mix(ref MusicState music, MusicTrack track)
        {
            float road = track == MusicTrack.MainGameplay ? 1f : 0f;
            float excitement = math.saturate((music.Intensity - LowIntensityThreshold) /
                                             (HighIntensityThreshold - LowIntensityThreshold));

            music.CurrentTrack = track;
            music.BaseLayerVolume = road;
            music.LowIntensityVolume = road * math.lerp(1f, MinLowIntensityVolume, excitement);
            music.HighIntensityVolume = road * math.smoothstep(0f, 1f, (excitement - 0.4f) / 0.6f);
            music.TerminalVolume = track == MusicTrack.Terminal ? 1f : 0f;
            music.MenuVolume = track == MusicTrack.Menu ? 1f : 0f;
        }
    }

    /// <summary>
    /// Lifts the music when something happens on the road.
    /// </summary>
    [BurstCompile]
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    [UpdateAfter(typeof(CollisionSystem))]
    public partial struct MusicEventTriggerSystem : ISystem
    {
        // The same thing does not lift it again before this (s)
        private const float RepeatDelay = 2f;

        private int _closePasses;
        private float _cooldown;
        private bool _wasWarned;

        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<MusicIntensityEvent>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            var events = SystemAPI.GetSingletonBuffer<MusicIntensityEvent>();
            _cooldown = math.max(0f, _cooldown - SystemAPI.Time.DeltaTime);

            foreach (var (summary, detection) in
                SystemAPI.Query<RefRO<ScoreSummary>, RefRO<EmergencyDetection>>().WithAll<PlayerVehicleTag>())
            {
                int closePasses = summary.ValueRO.ClosePasses;
                if (closePasses > _closePasses && _cooldown <= 0f)
                {
                    events.Add(new MusicIntensityEvent { IntensityDelta = 0.15f, Duration = 3f });
                    _cooldown = RepeatDelay;
                }
                _closePasses = closePasses;

                bool warned = detection.ValueRO.WarningActive;
                if (warned && !_wasWarned)
                    events.Add(new MusicIntensityEvent { IntensityDelta = 0.3f, Duration = 8f });
                _wasWarned = warned;
                break;
            }
        }
    }
}
