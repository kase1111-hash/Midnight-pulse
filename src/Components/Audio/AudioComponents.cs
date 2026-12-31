// ============================================================================
// Nightflow - Unity DOTS Components: Audio System
// Engine, collision, siren, ambient, music and interface sound state
// ============================================================================

using Unity.Entities;
using Unity.Mathematics;

namespace Nightflow.Components
{
    // The systems in Systems/Audio work out what should be heard and write it
    // here. AudioManager reads it once a frame and moves the audio sources.

    // ========================================================================
    // VEHICLE AUDIO
    // ========================================================================

    /// <summary>
    /// Engine sound: crank speed and pedal load decide which of the four
    /// recordings are heard, how high and how loud. See EngineSound.
    /// </summary>
    public struct EngineAudio : IComponentData
    {
        public bool IsActive;
        public float RPM;                   // Crank speed heard now
        public float TargetRPM;             // ...and the one the gear asks for
        public int Gear;                    // 1 and up (0 = not chosen yet)
        public float ShiftTimer;            // Seconds since the last gear change
        public float Load;                  // How hard the engine works (0-1)
        public float Speed;                 // Road speed last frame, for the acceleration (m/s)

        // Volume of each recording
        public float IdleVolume;
        public float LowRPMVolume;
        public float MidRPMVolume;
        public float HighRPMVolume;

        public float Tune;                  // Pitch of the whole engine: a damaged one runs flat
        public float Power;                 // 1 while it runs, fades to 0 when a crash kills it
    }

    /// <summary>
    /// Tire audio state for rolling and skid sounds.
    /// </summary>
    public struct TireAudio : IComponentData
    {
        public bool IsActive;
        public float SlipRatio;             // How far the tires are past their grip (0-1)
        public float RollVolume;            // Tire rolling volume
        public float RollPitch;
        public float SkidVolume;            // Skid/squeal volume
        public float SkidPitch;
    }

    /// <summary>
    /// Wind audio that scales with speed squared.
    /// </summary>
    public struct WindAudio : IComponentData
    {
        public bool IsActive;
        public float Volume;                // Current wind volume
        public float Pitch;                 // Current wind pitch
    }

    /// <summary>
    /// Continuous scraping sound: metal kept against metal.
    /// </summary>
    public struct ScrapeAudio : IComponentData
    {
        public float3 ContactPoint;
        public float Intensity;             // 0-1 scrape intensity
        public float Volume;
        public float Pitch;
    }

    /// <summary>
    /// On every traffic car: whether it was heard going past the player.
    /// </summary>
    public struct PassingSound : IComponentData
    {
        public bool Heard;
    }

    // ========================================================================
    // EMERGENCY VEHICLE AUDIO
    // ========================================================================

    /// <summary>
    /// Siren audio state with doppler effect support.
    /// </summary>
    public struct SirenAudio : IComponentData
    {
        public bool IsActive;
        public SirenType Type;
        public float3 Position;
        public float Distance;              // Distance to the listener (m)
        public float RelativeVelocity;      // Speed toward the listener (m/s)
        public float DopplerShift;          // Playback pitch
        public float Volume;
    }

    /// <summary>
    /// Siren type for different emergency vehicles.
    /// </summary>
    public enum SirenType : byte
    {
        None = 0,
        Police = 1,             // Wail siren
        Ambulance = 2,          // Yelp siren
        Fire = 3                // Low siren and air horn
    }

    // ========================================================================
    // ENVIRONMENT
    // ========================================================================

    /// <summary>
    /// Volumes of the background layers for the road the player is on.
    /// </summary>
    public struct AmbientAudio : IComponentData
    {
        public float OpenRoadVolume;        // Night air
        public float DistantTrafficVolume;  // Highway hum
        public float TunnelVolume;          // Resonance of the tube
        public float Echo;                  // 0 = open sky, 1 = deep in a tunnel
    }

    // ========================================================================
    // MUSIC
    // ========================================================================

    /// <summary>
    /// Dynamic music state with intensity layers.
    /// </summary>
    public struct MusicState : IComponentData
    {
        public MusicTrack CurrentTrack;
        public float Intensity;             // 0-1 intensity level
        public float TargetIntensity;

        // Layer volumes (AudioManager fades toward them)
        public float BaseLayerVolume;
        public float LowIntensityVolume;
        public float HighIntensityVolume;
        public float TerminalVolume;
        public float MenuVolume;
    }

    /// <summary>
    /// Music tracks.
    /// </summary>
    public enum MusicTrack : byte
    {
        None = 0,
        MainGameplay = 1,       // Primary driving music
        Terminal = 2,           // End credits ambience
        Menu = 3                // Pause/menu music
    }

    /// <summary>
    /// Something happened that lifts the music for a while.
    /// </summary>
    public struct MusicIntensityEvent : IBufferElementData
    {
        public float IntensityDelta;        // Change in intensity
        public float Duration;              // How long to maintain
    }

    // ========================================================================
    // ONE-SHOT SOUNDS
    // ========================================================================

    /// <summary>
    /// Sounds that play once.
    /// </summary>
    public enum SoundEffect : byte
    {
        None = 0,

        // In the world
        LightImpact = 1,        // Cones, small debris, a brush against a door
        MediumImpact = 2,       // Traffic sideswipe
        HeavyImpact = 3,        // Barrier, crashed car
        GlassShatter = 4,       // Severe crash
        PassBy = 5,             // A car going past
        LaneChange = 6,         // Subtle swoosh

        // Interface
        ScoreTick = 20,         // Score milestone
        MultiplierUp = 21,      // Multiplier increase
        MultiplierLost = 22,    // Multiplier drop
        DamageWarning = 23,     // Damage beep
        NearMiss = 24,          // Close pass
        MenuSelect = 25,        // Button click
        MenuBack = 26,          // Back/cancel
        Pause = 27,             // Pause sound
        Unpause = 28,           // Resume sound
        HighScore = 29,         // New high score
        GameOver = 30           // Crash/game over
    }

    /// <summary>
    /// Request to play a sound once. All of them wait in one buffer on the audio
    /// entity, which AudioManager empties every frame.
    /// </summary>
    public struct OneShotAudioRequest : IBufferElementData
    {
        public SoundEffect Sound;
        public float Volume;
        public float Pitch;
        public float3 Position;             // Heard from there...
        public bool Is3D;                   // ...if this is set
    }

    // ========================================================================
    // AUDIO SYSTEM CONFIG
    // ========================================================================

    /// <summary>
    /// Global audio configuration singleton. The volumes and MuteInBackground
    /// are the player's settings (see SaveManager).
    /// </summary>
    public struct AudioConfig : IComponentData
    {
        // Volumes
        public float MasterVolume;
        public float MusicVolume;
        public float SFXVolume;
        public float EngineVolume;
        public float AmbientVolume;
        public float UIVolume;
        public bool MuteInBackground;

        // Sirens: exaggerated Doppler, and the distance at which they fade out
        public float DopplerScale;
        public float SpeedOfSound;
        public float MaxDistance;

        // Engine audio settings
        public float EngineRPMSmoothing;

        // Music settings
        public float MusicIntensitySmoothing;
    }

    /// <summary>
    /// Audio listener: the camera, moving with the player's car.
    /// </summary>
    public struct AudioListener : IComponentData
    {
        public float3 Position;
        public float3 Velocity;
    }
}
