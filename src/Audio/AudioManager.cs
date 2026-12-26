// ============================================================================
// Nightflow - Audio Manager
// Plays what the audio systems worked out
// ============================================================================

using UnityEngine;
using UnityEngine.Audio;
using Unity.Entities;
using Nightflow.Components;

namespace Nightflow.Audio
{
    /// <summary>
    /// Owns every AudioSource. Once a frame, after the simulation, it reads the
    /// audio state (see Components/Audio) and turns it into volumes, pitches and
    /// one-shots. All decisions about what should be heard are made in the
    /// systems; here is only the mix.
    /// </summary>
    [DefaultExecutionOrder(100)] // After CameraSyncBridge has moved the camera
    public class AudioManager : MonoBehaviour
    {
        [Header("Recordings (optional)")]
        [Tooltip("Clips to use in place of the synthesized sounds. Slots left empty are synthesized.")]
        [SerializeField] private AudioClipCollection clipCollection;

        [Header("Mixer Groups (optional, no effect in browsers)")]
        [SerializeField] private AudioMixerGroup musicGroup;
        [SerializeField] private AudioMixerGroup sfxGroup;
        [SerializeField] private AudioMixerGroup engineGroup;
        [SerializeField] private AudioMixerGroup ambientGroup;
        [SerializeField] private AudioMixerGroup uiGroup;

        [Header("Settings")]
        [Tooltip("Time per frame spent on synthesizing sounds after the start (ms)")]
        [SerializeField] private float synthesisBudget = 5f;
        [SerializeField] private int oneShotVoices = 20;

        // Levels of the mix
        private const float EngineLevel = 0.42f;
        private const float TireRollLevel = 0.2f;
        private const float TireSkidLevel = 0.4f;
        private const float WindLevel = 1.1f;
        private const float ScrapeLevel = 0.4f;
        private const float SirenLevel = 0.65f;
        private const float AmbientLevel = 0.4f;
        private const float MusicLevel = 0.5f;
        private const float WorldEffectLevel = 0.8f;
        private const float InterfaceLevel = 0.45f;

        // The world keeps moving behind the menus, but steps back
        private const float WorldBehindMenu = 0.3f;
        private const float WorldBehindSummary = 0.12f;

        // Music makes room for a crash, then comes back
        private const float HeavyImpactDuck = 0.6f;

        // Fades (1/s)
        private const float LoopFade = 14f;               // hides the steps between frames
        private const float SirenRelease = 1.2f;          // of a vehicle that is gone
        private const float WorldFade = 4f;
        private const float MusicFade = 1.6f;
        private const float MusicCut = 12f;
        private const float DuckRecovery = 1.5f;
        private const float FocusFade = 10f;
        private const float SlowMotionResponse = 8f;

        // How far slow motion pulls the pitch of the world down
        private const float SlowMotionPitch = 0.45f;

        // Distance has no say in the volume of a source: the systems work it out
        private const float NoRolloffDistance = 100000f;

        private const int MaxSirens = 4;
        private const float SirenSilence = 0.002f;

        private sealed class Loop
        {
            public LoopSound Sound;
            public AudioSource Source;
            public float Volume;
        }

        private struct Voice
        {
            public AudioSource Source;
            public float Volume;
            public float Pitch;
            public bool InWorld;
            public Vector3 Offset;                    // from the listener
        }

        private struct Siren
        {
            public AudioSource Source;
            public Entity Vehicle;
            public float Volume;
            public Vector3 Offset;                    // from the listener
        }

        private static AudioManager _instance;

        private SoundBank _bank;
        private Coroutine _synthesis;

        // Loops of the car and the road, then the music
        private Loop[] _engine;
        private Loop _tireRoll, _tireSkid, _wind, _scrape;
        private Loop _openRoad, _distantTraffic, _tunnel;
        private Loop _musicBase, _musicLow, _musicHigh, _musicTerminal, _musicMenu;

        private Siren[] _sirens;
        private Voice[] _voices;
        private int _nextVoice;

        private World _world;
        private EntityQuery _configQuery, _stateQuery, _playerQuery, _ambientQuery, _musicQuery, _sirenQuery, _requestQuery, _listenerQuery;

        private AudioConfig _config;
        private bool _running;
        private Vector3 _listener;
        private bool _focused = true;
        private float _focusGain = 1f;
        private float _worldGain;
        private float _worldPitch = 1f;
        private float _duck = 1f;

        // =====================================================================
        // Lifecycle
        // =====================================================================

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                enabled = false;    // two mixes at once would only be louder
                return;
            }
            _instance = this;

            AudioOutput.Install();
            CreateSources();
            FillBank();
            AudioSettings.OnAudioConfigurationChanged += OnAudioDeviceChanged;
        }

        private void FillBank()
        {
            _bank = new SoundBank(clipCollection);
            _synthesis = StartCoroutine(_bank.Synthesize(Mathf.Max(synthesisBudget, 1f)));
        }

        // Headphones plugged in, another output chosen: Unity starts its audio
        // afresh and loads recordings again, but forgets synthesized clips
        private void OnAudioDeviceChanged(bool deviceWasChanged)
        {
            if (_synthesis != null) StopCoroutine(_synthesis);
            for (int i = 0; i < _sirens.Length; i++)
            {
                _sirens[i].Source.Stop();
                _sirens[i].Vehicle = Entity.Null;
            }
            _bank.Release();
            FillBank();
        }

        private void OnDestroy()
        {
            if (_instance != this) return;
            _instance = null;
            AudioSettings.OnAudioConfigurationChanged -= OnAudioDeviceChanged;
            _bank.Release();
            UnityEngine.AudioListener.volume = 1f;
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            _focused = hasFocus;
        }

        private void LateUpdate()
        {
            // The mix fades in real time: slow motion must not hold it up
            float deltaTime = Mathf.Min(Time.unscaledDeltaTime, 0.1f);

            if (!Connect() || !_configQuery.TryGetSingleton(out AudioConfig config))
            {
                UnityEngine.AudioListener.volume = 0f;
                return;
            }

            _config = config;
            if (_listenerQuery.TryGetSingleton(out Components.AudioListener listener)) _listener = listener.Position;
            _focusGain = Fade(_focusGain, _focused || !config.MuteInBackground ? 1f : 0f, FocusFade, deltaTime);
            UnityEngine.AudioListener.volume = config.MasterVolume * _focusGain;

            _running = AudioOutput.IsRunning;
            _stateQuery.TryGetSingleton(out GameState state);
            _worldGain = Fade(_worldGain, WorldGain(state), WorldFade, deltaTime);
            _worldPitch = Fade(_worldPitch, 1f - SlowMotionPitch * (1f - Mathf.Clamp01(Time.timeScale)),
                SlowMotionResponse, deltaTime);
            _duck = Fade(_duck, 1f, DuckRecovery, deltaTime);

            UpdateCar(config, deltaTime);
            UpdateAmbience(config, deltaTime);
            UpdateSirens(config, deltaTime);
            PlayRequests();
            UpdateVoices();
            UpdateMusic(config, deltaTime);
        }

        /// <summary>
        /// Plays an interface sound for something the game state does not show,
        /// such as a click on a card in a menu.
        /// </summary>
        public static void PlayInterface(SoundEffect sound, float volume = 1f)
        {
            if (_instance != null && _instance.isActiveAndEnabled)
                _instance.Play(new OneShotAudioRequest { Sound = sound, Volume = volume, Pitch = 1f });
        }

        /// <summary>How present the world is behind the current screen (0-1).</summary>
        private static float WorldGain(in GameState state)
        {
            switch (state.CrashPhase)
            {
                case CrashFlowPhase.Impact:
                case CrashFlowPhase.ScreenShake:
                    return 1f;
                case CrashFlowPhase.FadeOut:
                case CrashFlowPhase.Summary:
                case CrashFlowPhase.Reset:
                    return WorldBehindSummary;
            }
            return state.CurrentMenu == MenuState.None ? 1f : WorldBehindMenu;
        }

        private bool Connect()
        {
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated)
            {
                _world = null;
                return false;
            }
            if (world == _world) return true;

            _world = world;
            EntityManager entities = world.EntityManager;
            _configQuery = entities.CreateEntityQuery(ComponentType.ReadOnly<AudioConfig>());
            _stateQuery = entities.CreateEntityQuery(ComponentType.ReadOnly<GameState>());
            _playerQuery = entities.CreateEntityQuery(
                ComponentType.ReadOnly<EngineAudio>(), ComponentType.ReadOnly<TireAudio>(),
                ComponentType.ReadOnly<WindAudio>(), ComponentType.ReadOnly<ScrapeAudio>());
            _ambientQuery = entities.CreateEntityQuery(ComponentType.ReadOnly<AmbientAudio>());
            _musicQuery = entities.CreateEntityQuery(ComponentType.ReadOnly<MusicState>());
            _sirenQuery = entities.CreateEntityQuery(ComponentType.ReadOnly<SirenAudio>());
            _requestQuery = entities.CreateEntityQuery(ComponentType.ReadWrite<OneShotAudioRequest>());
            _listenerQuery = entities.CreateEntityQuery(ComponentType.ReadOnly<Components.AudioListener>());
            return true;
        }

        // =====================================================================
        // Sources
        // =====================================================================

        private void CreateSources()
        {
            _engine = new Loop[4];
            for (int i = 0; i < _engine.Length; i++)
                _engine[i] = CreateLoop((LoopSound)i, engineGroup);

            _tireRoll = CreateLoop(LoopSound.TireRoll, sfxGroup);
            _tireSkid = CreateLoop(LoopSound.TireSkid, sfxGroup);
            _wind = CreateLoop(LoopSound.Wind, ambientGroup);
            _scrape = CreateLoop(LoopSound.Scrape, sfxGroup, inSpace: true);
            _openRoad = CreateLoop(LoopSound.OpenRoad, ambientGroup);
            _distantTraffic = CreateLoop(LoopSound.DistantTraffic, ambientGroup);
            _tunnel = CreateLoop(LoopSound.Tunnel, ambientGroup);

            _musicBase = CreateLoop(LoopSound.MusicBase, musicGroup);
            _musicLow = CreateLoop(LoopSound.MusicLow, musicGroup);
            _musicHigh = CreateLoop(LoopSound.MusicHigh, musicGroup);
            _musicTerminal = CreateLoop(LoopSound.MusicTerminal, musicGroup);
            _musicMenu = CreateLoop(LoopSound.MusicMenu, musicGroup);

            _sirens = new Siren[MaxSirens];
            for (int i = 0; i < _sirens.Length; i++)
                _sirens[i].Source = CreateSource("Siren " + i, sfxGroup, loop: true, inSpace: true);

            _voices = new Voice[Mathf.Max(oneShotVoices, 1)];
            for (int i = 0; i < _voices.Length; i++)
                _voices[i].Source = CreateSource("Voice " + i, sfxGroup, loop: false, inSpace: false);
        }

        private Loop CreateLoop(LoopSound sound, AudioMixerGroup group, bool inSpace = false)
        {
            return new Loop { Sound = sound, Source = CreateSource(sound.ToString(), group, true, inSpace) };
        }

        private AudioSource CreateSource(string label, AudioMixerGroup group, bool loop, bool inSpace)
        {
            var child = new GameObject(label);
            child.transform.SetParent(transform, false);

            var source = child.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = loop;
            source.volume = 0f;
            source.outputAudioMixerGroup = group;
            source.dopplerLevel = 0f;                 // the sirens bring their own
            source.rolloffMode = AudioRolloffMode.Logarithmic;
            source.minDistance = NoRolloffDistance;
            source.maxDistance = NoRolloffDistance * 2f;
            SetSpace(source, inSpace);
            return source;
        }

        private static void SetSpace(AudioSource source, bool inSpace)
        {
            source.spatialBlend = inSpace ? 1f : 0f;
        }

        /// <summary>
        /// Sets a loop, starting it as soon as its clip is there. A loop is never
        /// stopped again: one that is not needed is silent.
        /// </summary>
        private void Set(Loop loop, float volume, float pitch, float rate, float deltaTime)
        {
            if (!loop.Source.isPlaying && !Begin(loop, 0f)) return;

            loop.Volume = Fade(loop.Volume, volume, rate, deltaTime);
            loop.Source.volume = loop.Volume;
            loop.Source.pitch = pitch;
        }

        private bool Begin(Loop loop, float time)
        {
            AudioClip clip = _bank.Loop(loop.Sound);
            if (clip == null || !_running) return false;

            loop.Volume = 0f;
            loop.Source.clip = clip;
            loop.Source.volume = 0f;
            loop.Source.time = time < clip.length ? time : 0f;
            loop.Source.Play();
            return true;
        }

        private static float Fade(float from, float to, float rate, float deltaTime)
        {
            float value = Mathf.Lerp(from, to, 1f - Mathf.Exp(-rate * deltaTime));
            return Mathf.Abs(value - to) < 0.0005f ? to : value;
        }

        // =====================================================================
        // World
        // =====================================================================

        private void UpdateCar(in AudioConfig config, float deltaTime)
        {
            if (!_playerQuery.TryGetSingleton(out EngineAudio engine)) return;
            var tires = _playerQuery.GetSingleton<TireAudio>();
            var wind = _playerQuery.GetSingleton<WindAudio>();
            var scrape = _playerQuery.GetSingleton<ScrapeAudio>();

            float engineGain = config.EngineVolume * EngineLevel * _worldGain;
            SetEngine(0, engine, engine.IdleVolume * engineGain, deltaTime);
            SetEngine(1, engine, engine.LowRPMVolume * engineGain, deltaTime);
            SetEngine(2, engine, engine.MidRPMVolume * engineGain, deltaTime);
            SetEngine(3, engine, engine.HighRPMVolume * engineGain, deltaTime);

            float effects = config.SFXVolume * _worldGain;
            Set(_tireRoll, tires.RollVolume * TireRollLevel * effects, tires.RollPitch * _worldPitch, LoopFade, deltaTime);
            Set(_tireSkid, tires.SkidVolume * TireSkidLevel * effects, tires.SkidPitch * _worldPitch, LoopFade, deltaTime);
            Set(_wind, wind.Volume * WindLevel * config.AmbientVolume * _worldGain, wind.Pitch * _worldPitch, LoopFade, deltaTime);

            _scrape.Source.transform.position = scrape.ContactPoint;
            Set(_scrape, scrape.Volume * ScrapeLevel * effects, scrape.Pitch * _worldPitch, LoopFade, deltaTime);
        }

        private void SetEngine(int layer, in EngineAudio engine, float volume, float deltaTime)
        {
            float pitch = engine.RPM / _bank.EngineRPM(layer) * engine.Tune * _worldPitch;
            Set(_engine[layer], volume, Mathf.Clamp(pitch, 0.2f, 3f), LoopFade, deltaTime);
        }

        private void UpdateAmbience(in AudioConfig config, float deltaTime)
        {
            if (!_ambientQuery.TryGetSingleton(out AmbientAudio ambient)) return;

            float gain = config.AmbientVolume * AmbientLevel * _worldGain;
            Set(_openRoad, ambient.OpenRoadVolume * gain, _worldPitch, LoopFade, deltaTime);
            Set(_distantTraffic, ambient.DistantTrafficVolume * gain, _worldPitch, LoopFade, deltaTime);
            Set(_tunnel, ambient.TunnelVolume * gain, _worldPitch, LoopFade, deltaTime);
            AudioOutput.SetEcho(ambient.Echo);
        }

        private void UpdateSirens(in AudioConfig config, float deltaTime)
        {
            EntityManager entities = _world.EntityManager;

            // Vehicles that are gone, or too far to be heard, free their source
            for (int i = 0; i < _sirens.Length; i++)
            {
                ref Siren siren = ref _sirens[i];
                if (siren.Vehicle == Entity.Null) continue;

                bool exists = entities.Exists(siren.Vehicle) && entities.HasComponent<SirenAudio>(siren.Vehicle);
                SirenAudio audio = exists ? entities.GetComponentData<SirenAudio>(siren.Vehicle) : default;
                siren.Volume = Fade(siren.Volume, audio.Volume * SirenLevel * config.SFXVolume * _worldGain,
                    exists ? LoopFade : SirenRelease, deltaTime);
                siren.Source.volume = siren.Volume;

                // A vehicle is removed while it can still be heard: from then on
                // its siren dies away in the direction it was last in
                if (exists)
                {
                    siren.Source.pitch = audio.DopplerShift * _worldPitch;
                    siren.Offset = (Vector3)audio.Position - _listener;
                }
                siren.Source.transform.position = _listener + siren.Offset;
                if (audio.Volume <= SirenSilence && siren.Volume <= SirenSilence)
                {
                    siren.Source.Stop();
                    siren.Vehicle = Entity.Null;
                }
            }

            if (_sirenQuery.IsEmpty || !_running) return;
            using var vehicles = _sirenQuery.ToEntityArray(Unity.Collections.Allocator.Temp);
            for (int v = 0; v < vehicles.Length; v++)
            {
                SirenAudio audio = entities.GetComponentData<SirenAudio>(vehicles[v]);
                if (audio.Volume > SirenSilence && !HasSiren(vehicles[v])) StartSiren(vehicles[v], audio);
            }
        }

        private bool HasSiren(Entity vehicle)
        {
            for (int i = 0; i < _sirens.Length; i++)
            {
                if (_sirens[i].Vehicle == vehicle) return true;
            }
            return false;
        }

        private void StartSiren(Entity vehicle, in SirenAudio audio)
        {
            AudioClip clip = _bank.Loop(
                audio.Type == SirenType.Ambulance ? LoopSound.AmbulanceSiren :
                audio.Type == SirenType.Fire ? LoopSound.FireSiren : LoopSound.PoliceSiren);
            if (clip == null) return;

            for (int i = 0; i < _sirens.Length; i++)
            {
                ref Siren siren = ref _sirens[i];
                if (siren.Vehicle != Entity.Null) continue;

                siren.Vehicle = vehicle;
                siren.Volume = 0f;
                siren.Offset = (Vector3)audio.Position - _listener;
                siren.Source.clip = clip;
                siren.Source.volume = 0f;
                siren.Source.pitch = audio.DopplerShift;
                siren.Source.transform.position = audio.Position;
                siren.Source.time = Random.value * clip.length * 0.9f;   // two never wail in step
                siren.Source.Play();
                return;
            }
        }

        // =====================================================================
        // One-shots
        // =====================================================================

        private void PlayRequests()
        {
            if (!_requestQuery.TryGetSingletonBuffer(out DynamicBuffer<OneShotAudioRequest> requests)) return;

            for (int i = 0; i < requests.Length; i++) Play(requests[i]);
            requests.Clear();
        }

        private void Play(in OneShotAudioRequest request)
        {
            AudioClip clip = _bank.Take(request.Sound);
            if (clip == null || !_running) return;

            if (request.Sound == SoundEffect.HeavyImpact) _duck = Mathf.Min(_duck, 1f - HeavyImpactDuck * request.Volume);

            // A free voice, or the one that has played the longest
            int index = _nextVoice;
            for (int i = 0; i < _voices.Length; i++)
            {
                int candidate = (_nextVoice + i) % _voices.Length;
                if (_voices[candidate].Source.isPlaying) continue;
                index = candidate;
                break;
            }
            _nextVoice = (index + 1) % _voices.Length;

            ref Voice voice = ref _voices[index];
            voice.InWorld = request.Sound < SoundEffect.ScoreTick;
            voice.Volume = request.Volume * (voice.InWorld ? WorldEffectLevel : InterfaceLevel);
            voice.Pitch = request.Pitch;
            voice.Offset = request.Is3D ? (Vector3)request.Position - _listener : Vector3.zero;
            voice.Source.outputAudioMixerGroup = voice.InWorld ? sfxGroup : uiGroup;
            voice.Source.clip = clip;
            SetSpace(voice.Source, request.Is3D);
            UpdateVoice(voice);
            voice.Source.Play();
        }

        // Volume settings, menus and slow motion also reach the sounds that are
        // already playing. A sound keeps its side: at speed, the listener would
        // leave it behind before it is over
        private void UpdateVoices()
        {
            for (int i = 0; i < _voices.Length; i++)
            {
                if (_voices[i].Volume <= 0f) continue;
                if (_voices[i].Source.isPlaying) UpdateVoice(_voices[i]);
                else _voices[i].Volume = 0f;
            }
        }

        private void UpdateVoice(in Voice voice)
        {
            voice.Source.volume = voice.Volume * (voice.InWorld ? _config.SFXVolume * _worldGain : _config.UIVolume);
            voice.Source.pitch = Mathf.Clamp(voice.Pitch * (voice.InWorld ? _worldPitch : 1f), 0.25f, 3f);
            voice.Source.transform.position = _listener + voice.Offset;
        }

        // =====================================================================
        // Music
        // =====================================================================

        private void UpdateMusic(in AudioConfig config, float deltaTime)
        {
            if (!_musicQuery.TryGetSingleton(out MusicState music)) return;

            // The three road layers are one piece: they start in the same frame,
            // where the menu music is, so that one fades into the other in time
            if (!_musicBase.Source.isPlaying && _running && _bank.Loop(LoopSound.MusicBase) != null &&
                _bank.Loop(LoopSound.MusicLow) != null && _bank.Loop(LoopSound.MusicHigh) != null)
            {
                float time = MusicTime();
                Begin(_musicBase, time);
                Begin(_musicLow, time);
                Begin(_musicHigh, time);
            }

            // Until they are ready the menu music stays
            float menu = music.MenuVolume;
            if (music.CurrentTrack == MusicTrack.MainGameplay && !_musicBase.Source.isPlaying) menu = 1f;

            float gain = config.MusicVolume * MusicLevel * _duck;
            float rate = music.CurrentTrack == MusicTrack.None ? MusicCut : MusicFade;
            if (!_musicMenu.Source.isPlaying) Begin(_musicMenu, MusicTime());
            if (!_musicTerminal.Source.isPlaying) Begin(_musicTerminal, MusicTime());
            Set(_musicMenu, menu * gain, 1f, rate, deltaTime);
            Set(_musicTerminal, music.TerminalVolume * gain, 1f, rate, deltaTime);
            if (!_musicBase.Source.isPlaying) return;
            Set(_musicBase, music.BaseLayerVolume * gain, 1f, rate, deltaTime);
            Set(_musicLow, music.LowIntensityVolume * gain, 1f, rate, deltaTime);
            Set(_musicHigh, music.HighIntensityVolume * gain, 1f, rate, deltaTime);
        }

        // Where in the song the music is. Every part starts there, so that any of
        // them can fade into any other in time
        private float MusicTime()
        {
            return _musicMenu.Source.isPlaying ? _musicMenu.Source.time
                : _musicBase.Source.isPlaying ? _musicBase.Source.time : 0f;
        }
    }
}
