// ============================================================================
// Nightflow - Sound Bank
// Every sound of the game: recordings where there are any, the synth elsewhere
// ============================================================================

using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Nightflow.Audio.Synth;
using Nightflow.Components;
using Nightflow.Systems.Audio;

namespace Nightflow.Audio
{
    /// <summary>Sounds that play for as long as something lasts.</summary>
    public enum LoopSound : byte
    {
        EngineIdle = 0,
        EngineLow = 1,
        EngineMid = 2,
        EngineHigh = 3,
        TireRoll = 4,
        TireSkid = 5,
        Wind = 6,
        Scrape = 7,
        PoliceSiren = 8,
        AmbulanceSiren = 9,
        FireSiren = 10,
        OpenRoad = 11,
        DistantTraffic = 12,
        Tunnel = 13,
        MusicBase = 14,
        MusicLow = 15,
        MusicHigh = 16,
        MusicTerminal = 17,
        MusicMenu = 18
    }

    /// <summary>
    /// Holds the audio clips. A clip assigned in the AudioClipCollection is used
    /// as it is; everything else is synthesized when the game starts, a few
    /// milliseconds per frame, in the order in which it is likely to be needed.
    /// Until a sound is ready it is simply not heard.
    /// </summary>
    public sealed class SoundBank
    {
        private static readonly int LoopCount = Enum.GetValues(typeof(LoopSound)).Length;

        private readonly AudioClip[] _loops = new AudioClip[LoopCount];
        private readonly Dictionary<SoundEffect, AudioClip[]> _effects = new Dictionary<SoundEffect, AudioClip[]>();
        private readonly Dictionary<SoundEffect, int> _lastTake = new Dictionary<SoundEffect, int>();
        private readonly List<AudioClip> _synthesized = new List<AudioClip>();
        private readonly float[] _engineRPM = new float[4];

        /// <summary>True once every sound is there.</summary>
        public bool Complete { get; private set; }

        /// <param name="recordings">Clips to use instead of the synth; may be null.</param>
        public SoundBank(AudioClipCollection recordings)
        {
            for (int i = 0; i < _engineRPM.Length; i++) _engineRPM[i] = EngineSound.RecordedRPM[i];
            if (recordings != null) Use(recordings);
        }

        /// <summary>The clip of a loop, or null while it is not ready.</summary>
        public AudioClip Loop(LoopSound sound) => _loops[(int)sound];

        /// <summary>
        /// A take of a sound, or null while it is not ready. Never the same take
        /// twice in a row where there is a choice.
        /// </summary>
        public AudioClip Take(SoundEffect sound)
        {
            if (!_effects.TryGetValue(sound, out AudioClip[] takes)) return null;

            _lastTake.TryGetValue(sound, out int last);
            int take = takes.Length > 1 ? (last + UnityEngine.Random.Range(1, takes.Length)) % takes.Length : 0;
            _lastTake[sound] = take;
            return takes[take];
        }

        /// <summary>Crank speed at which an engine loop was recorded (0 = idle ... 3 = high).</summary>
        public float EngineRPM(int layer) => _engineRPM[layer];

        /// <summary>Frees the synthesized clips.</summary>
        public void Release()
        {
            foreach (AudioClip clip in _synthesized)
            {
                if (clip != null) UnityEngine.Object.Destroy(clip);
            }
            _synthesized.Clear();
            Array.Clear(_loops, 0, LoopCount);
            _effects.Clear();
        }

        // =====================================================================
        // Recordings
        // =====================================================================

        private void Use(AudioClipCollection c)
        {
            AudioClip[] loops =
            {
                c.engineIdle, c.engineLowRPM, c.engineMidRPM, c.engineHighRPM, c.tireRoll, c.tireSkid, c.windLoop,
                c.metalScrape, c.policeSiren, c.ambulanceSiren, c.fireHorn, c.openRoadAmbience, c.distantTraffic,
                c.tunnelDrone, c.musicBase, c.musicLowIntensity, c.musicHighIntensity, c.musicTerminal, c.musicMenu
            };
            Array.Copy(loops, _loops, LoopCount);

            for (int i = 0; i < _engineRPM.Length; i++)
            {
                if (_loops[i] != null && c.engineRecordedRPM[i] > 0f) _engineRPM[i] = c.engineRecordedRPM[i];
            }

            Use(SoundEffect.LightImpact, c.lightImpacts);
            Use(SoundEffect.MediumImpact, c.mediumImpacts);
            Use(SoundEffect.HeavyImpact, c.heavyImpacts);
            Use(SoundEffect.GlassShatter, c.glassShatter);
            Use(SoundEffect.PassBy, c.passBy);
            Use(SoundEffect.LaneChange, c.laneChange);
            Use(SoundEffect.ScoreTick, c.scoreTick);
            Use(SoundEffect.MultiplierUp, c.multiplierUp);
            Use(SoundEffect.MultiplierLost, c.multiplierLost);
            Use(SoundEffect.DamageWarning, c.damageWarning);
            Use(SoundEffect.NearMiss, c.nearMiss);
            Use(SoundEffect.MenuSelect, c.menuSelect);
            Use(SoundEffect.MenuBack, c.menuBack);
            Use(SoundEffect.Pause, c.pauseSound);
            Use(SoundEffect.Unpause, c.unpauseSound);
            Use(SoundEffect.HighScore, c.highScore);
            Use(SoundEffect.GameOver, c.gameOver);
        }

        private void Use(SoundEffect sound, params AudioClip[] takes)
        {
            if (takes == null) return;
            AudioClip[] assigned = Array.FindAll(takes, clip => clip != null);
            if (assigned.Length > 0) _effects[sound] = assigned;
        }

        // =====================================================================
        // Synth
        // =====================================================================

        /// <summary>
        /// Synthesizes what has no recording. Run it as a coroutine: it hands the
        /// frame back after the given time.
        /// </summary>
        public IEnumerator Synthesize(float millisecondsPerFrame)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            foreach (Action job in Jobs())
            {
                job();
                if (clock.Elapsed.TotalMilliseconds >= millisecondsPerFrame)
                {
                    yield return null;
                    clock.Restart();
                }
            }
            Complete = true;
        }

        private IEnumerable<Action> Jobs()
        {
            // The menu opens the game, then the car is heard under it
            foreach (Action job in Effect(SoundEffect.MenuSelect, InterfaceSounds.MenuSelect)) yield return job;
            foreach (Action job in Effect(SoundEffect.MenuBack, InterfaceSounds.MenuBack)) yield return job;

            var music = new MusicSynth();
            foreach (Action job in Music(music, LoopSound.MusicMenu, MusicPart.Menu)) yield return job;

            foreach (Action job in Loop(LoopSound.EngineIdle, VehicleSounds.EngineIdle)) yield return job;
            foreach (Action job in Loop(LoopSound.EngineLow, VehicleSounds.EngineLow)) yield return job;
            foreach (Action job in Loop(LoopSound.EngineMid, VehicleSounds.EngineMid)) yield return job;
            foreach (Action job in Loop(LoopSound.EngineHigh, VehicleSounds.EngineHigh)) yield return job;
            foreach (Action job in Loop(LoopSound.Wind, VehicleSounds.Wind)) yield return job;
            foreach (Action job in Loop(LoopSound.TireRoll, VehicleSounds.TyreRoll)) yield return job;
            foreach (Action job in Loop(LoopSound.TireSkid, VehicleSounds.TyreSkid)) yield return job;
            foreach (Action job in Effect(SoundEffect.LaneChange, VehicleSounds.LaneChange)) yield return job;
            foreach (Action job in Effect(SoundEffect.PassBy, VehicleSounds.PassBy)) yield return job;

            foreach (Action job in Effect(SoundEffect.LightImpact, ImpactSounds.Light, ImpactSounds.Variations)) yield return job;
            foreach (Action job in Effect(SoundEffect.MediumImpact, ImpactSounds.Medium, ImpactSounds.Variations)) yield return job;
            foreach (Action job in Effect(SoundEffect.HeavyImpact, ImpactSounds.Heavy, ImpactSounds.Variations)) yield return job;
            foreach (Action job in Effect(SoundEffect.GlassShatter, ImpactSounds.Glass)) yield return job;
            foreach (Action job in Loop(LoopSound.Scrape, ImpactSounds.Scrape)) yield return job;

            foreach (Action job in Effect(SoundEffect.ScoreTick, InterfaceSounds.ScoreTick)) yield return job;
            foreach (Action job in Effect(SoundEffect.MultiplierUp, InterfaceSounds.MultiplierUp)) yield return job;
            foreach (Action job in Effect(SoundEffect.MultiplierLost, InterfaceSounds.MultiplierLost)) yield return job;
            foreach (Action job in Effect(SoundEffect.DamageWarning, InterfaceSounds.DamageWarning)) yield return job;
            foreach (Action job in Effect(SoundEffect.NearMiss, InterfaceSounds.NearMiss)) yield return job;
            foreach (Action job in Effect(SoundEffect.Pause, InterfaceSounds.Pause)) yield return job;
            foreach (Action job in Effect(SoundEffect.Unpause, InterfaceSounds.Unpause)) yield return job;
            foreach (Action job in Effect(SoundEffect.GameOver, InterfaceSounds.GameOver)) yield return job;
            foreach (Action job in Effect(SoundEffect.HighScore, InterfaceSounds.HighScore)) yield return job;

            foreach (Action job in Loop(LoopSound.PoliceSiren, SirenSounds.Police)) yield return job;
            foreach (Action job in Loop(LoopSound.AmbulanceSiren, SirenSounds.Ambulance)) yield return job;
            foreach (Action job in Loop(LoopSound.FireSiren, SirenSounds.Fire)) yield return job;
            foreach (Action job in Loop(LoopSound.OpenRoad, AmbientSounds.OpenRoad)) yield return job;
            foreach (Action job in Loop(LoopSound.DistantTraffic, AmbientSounds.DistantTraffic)) yield return job;
            foreach (Action job in Loop(LoopSound.Tunnel, AmbientSounds.Tunnel)) yield return job;

            // The long ones come in small steps and disturb nobody who already drives
            foreach (Action job in Music(music, LoopSound.MusicBase, MusicPart.Base)) yield return job;
            foreach (Action job in Music(music, LoopSound.MusicLow, MusicPart.LowIntensity)) yield return job;
            foreach (Action job in Music(music, LoopSound.MusicHigh, MusicPart.HighIntensity)) yield return job;
            foreach (Action job in Music(music, LoopSound.MusicTerminal, MusicPart.Terminal)) yield return job;
        }

        private IEnumerable<Action> Loop(LoopSound sound, Func<SynthClip> synth)
        {
            if (Loop(sound) != null) yield break;
            yield return () => _loops[(int)sound] = ToClip(synth());
        }

        private IEnumerable<Action> Effect(SoundEffect sound, Func<SynthClip> synth)
        {
            return Effect(sound, _ => synth(), 1);
        }

        private IEnumerable<Action> Effect(SoundEffect sound, Func<int, SynthClip> synth, int count)
        {
            if (_effects.ContainsKey(sound)) yield break;

            var takes = new AudioClip[count];
            for (int i = 0; i < count; i++)
            {
                int take = i;
                yield return () => takes[take] = ToClip(synth(take));
            }
            _effects[sound] = takes;
        }

        private IEnumerable<Action> Music(MusicSynth synth, LoopSound sound, MusicPart part)
        {
            if (Loop(sound) != null) yield break;

            foreach (Action job in synth.Plan(part)) yield return job;
            yield return () => _loops[(int)sound] = ToClip(synth.Result);
        }

        private AudioClip ToClip(SynthClip sound)
        {
            AudioClip clip = AudioClip.Create(sound.Name, sound.Frames, sound.Channels, sound.SampleRate, false);
            clip.SetData(sound.Samples, 0);
            _synthesized.Add(clip);
            return clip;
        }
    }
}
