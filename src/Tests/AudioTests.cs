// ============================================================================
// Nightflow - Unit Tests: Audio
// Engine sound, impacts, sirens, music mix, interface sounds and the synth
// ============================================================================

using System;
using System.Collections.Generic;
using NUnit.Framework;
using Unity.Mathematics;
using Nightflow.Audio.Synth;
using Nightflow.Components;
using Nightflow.Systems.Audio;

namespace Nightflow.Tests
{
    [TestFixture]
    public class AudioTests
    {
        private const float Dt = 1f / 60f;

        #region Engine

        private static EngineAudio Drive(EngineAudio engine, float speed, float throttle, float seconds,
            Action<EngineAudio> each = null, float dt = Dt, bool running = true)
        {
            for (float t = 0f; t < seconds; t += dt)
            {
                EngineSound.Step(ref engine, speed, throttle, 0f, running, 8f, dt);
                each?.Invoke(engine);
            }
            return engine;
        }

        [Test]
        public void Engine_SteadySpeed_NeverHuntsBetweenGears()
        {
            for (float speed = 0f; speed <= 130f; speed += 1.7f)
            {
                for (float throttle = 0f; throttle <= 1f; throttle += 0.25f)
                {
                    var engine = Drive(default, speed, throttle, 6f);
                    int gear = engine.Gear, changes = 0;
                    Drive(engine, speed, throttle, 6f, e =>
                    {
                        if (e.Gear != gear) changes++;
                        gear = e.Gear;
                    });
                    Assert.AreEqual(0, changes, $"{speed} m/s, throttle {throttle}");
                }
            }
        }

        [Test]
        public void Engine_FullThrottleRun_ShiftsUpThroughEveryGearOnce()
        {
            var engine = new EngineAudio { RPM = EngineSound.IdleRPM };
            var gears = new List<int>();
            float speed = 0f;
            for (float t = 0f; t < 60f; t += Dt)
            {
                speed += 5f * math.exp(-speed / 60f) * Dt;
                EngineSound.Step(ref engine, speed, 1f, 0f, true, 8f, Dt);
                if (gears.Count == 0 || gears[gears.Count - 1] != engine.Gear) gears.Add(engine.Gear);
                Assert.That(engine.RPM, Is.InRange(EngineSound.IdleRPM - 1f, EngineSound.MaxRPM));
            }
            CollectionAssert.AreEqual(new[] { 1, 2, 3, 4, 5, 6 }, gears);
        }

        [Test]
        public void Engine_ChangingGear_LandsBetweenTheShiftPoints()
        {
            for (float load = 0f; load <= 1f; load += 0.1f)
            {
                for (float speed = 1f; speed < 130f; speed += 0.5f)
                {
                    for (int gear = 1; gear <= EngineSound.TopGear; gear++)
                    {
                        int next = EngineSound.NextGear(gear, speed, load);
                        if (next == gear) continue;
                        Assert.AreNotEqual(gear, EngineSound.NextGear(next, speed, load),
                            $"gear {gear} and {next} trade places at {speed} m/s, load {load}");
                    }
                }
            }
        }

        [Test]
        public void Engine_TopGear_KeepsClimbingAtAnySpeed()
        {
            float last = 0f;
            for (float speed = 60f; speed < 400f; speed += 5f)
            {
                float rpm = EngineSound.GearRPM(EngineSound.TopGear, speed);
                Assert.Greater(rpm, last);
                Assert.Less(rpm, EngineSound.MaxRPM);
                last = rpm;
            }
        }

        [Test]
        public void Engine_Recordings_BlendAtConstantPower()
        {
            for (float rpm = 500f; rpm < 8000f; rpm += 25f)
            {
                float4 volumes = EngineSound.LayerVolumes(rpm);
                Assert.AreEqual(1f, math.csum(volumes * volumes), 1e-4f, $"{rpm} rpm");
            }
            for (int i = 0; i < 4; i++)
                Assert.AreEqual(1f, EngineSound.LayerVolumes(EngineSound.RecordedRPM[i])[i], 1e-3f);
        }

        [Test]
        public void Engine_RevsAtStandstillAndIdlesWithoutThrottle()
        {
            var idle = Drive(new EngineAudio { RPM = 950f }, 0f, 0f, 3f);
            var revved = Drive(idle, 0f, 1f, 3f);
            Assert.AreEqual(EngineSound.IdleRPM, idle.RPM, 5f);
            Assert.Greater(revved.RPM, 2000f);
            Assert.Greater(revved.Load, idle.Load);
        }

        [Test]
        public void Engine_DiesInACrashAndComesBack()
        {
            var running = Drive(new EngineAudio { RPM = 950f }, 50f, 1f, 5f);
            var dead = Drive(running, 0f, 1f, 3f, running: false);
            Assert.Less(math.cmax(new float4(dead.IdleVolume, dead.LowRPMVolume, dead.MidRPMVolume, dead.HighRPMVolume)), 0.01f);
            Assert.Greater(Drive(dead, 0f, 0f, 3f).IdleVolume, 0.4f);
        }

        [Test]
        public void Engine_Damage_RunsFlat()
        {
            var healthy = new EngineAudio();
            var broken = new EngineAudio();
            EngineSound.Step(ref healthy, 40f, 1f, 0f, true, 8f, Dt);
            EngineSound.Step(ref broken, 40f, 1f, 5f, true, 8f, Dt);
            Assert.AreEqual(1f, healthy.Tune, 1e-6f);
            Assert.AreEqual(1f - EngineSound.MaxDetune, broken.Tune, 1e-6f);
        }

        [Test]
        public void Engine_SoundsTheSameAtAnyFrameRate()
        {
            var rolling = Drive(new EngineAudio { RPM = 950f }, 45f, 0f, 3f);
            var slow = Drive(rolling, 45f, 1f, 0.5f, dt: 1f / 30f);
            var fast = Drive(rolling, 45f, 1f, 0.5f, dt: 1f / 240f);
            Assert.AreEqual(slow.Gear, fast.Gear);
            Assert.AreEqual(slow.RPM, fast.RPM, 60f);
            Assert.AreEqual(slow.Load, fast.Load, 0.02f);

            // A frame that takes no time changes nothing and divides by nothing
            var frozen = fast;
            EngineSound.Step(ref frozen, 45f, 1f, 0f, true, 8f, 0f);
            Assert.AreEqual(fast.RPM, frozen.RPM, 1e-3f);
            Assert.IsFalse(float.IsNaN(frozen.Load));
        }

        [Test]
        public void Tires_SquealNearTheLimitAndInASlide()
        {
            Assert.AreEqual(0f, EngineAudioSystem.Squeal(0.5f, false, 0.3f), 1e-6f);
            Assert.Greater(EngineAudioSystem.Squeal(0.95f, false, 0f), 0.3f);
            Assert.AreEqual(1f, EngineAudioSystem.Squeal(2f, false, 0f), 1e-6f);
            Assert.Greater(EngineAudioSystem.Squeal(0f, true, -0.5f), 0.7f);
        }

        #endregion

        #region Impacts and passing cars

        [Test]
        public void Impact_WithACar_GrowsWithTheClosingSpeed()
        {
            Assert.AreEqual(SoundEffect.LightImpact, ImpactSound.OfVehicle(2f, false));
            Assert.AreEqual(SoundEffect.MediumImpact, ImpactSound.OfVehicle(8f, false));
            Assert.AreEqual(SoundEffect.HeavyImpact, ImpactSound.OfVehicle(20f, false));
            Assert.AreEqual(SoundEffect.HeavyImpact, ImpactSound.OfVehicle(2f, true));
        }

        [Test]
        public void Impact_WithACone_IsNeverAWall()
        {
            Assert.AreEqual(SoundEffect.LightImpact, ImpactSound.OfHazard(HazardType.Cone));
            Assert.AreEqual(SoundEffect.LightImpact, ImpactSound.OfHazard(HazardType.LooseTire));
            Assert.AreEqual(SoundEffect.MediumImpact, ImpactSound.OfHazard(HazardType.Debris));
            Assert.AreEqual(SoundEffect.HeavyImpact, ImpactSound.OfHazard(HazardType.Barrier));
            Assert.AreEqual(SoundEffect.HeavyImpact, ImpactSound.OfHazard(HazardType.CrashedCar));
            Assert.IsFalse(ImpactSound.BreaksGlass(SoundEffect.LightImpact, 80f, false));
            Assert.IsTrue(ImpactSound.BreaksGlass(SoundEffect.HeavyImpact, 40f, false));
            Assert.IsTrue(ImpactSound.BreaksGlass(SoundEffect.HeavyImpact, 0f, true));
        }

        [Test]
        public void Impact_Volume_StaysAudibleAndWithinRange()
        {
            foreach (var impact in new[] { SoundEffect.LightImpact, SoundEffect.MediumImpact, SoundEffect.HeavyImpact })
            {
                for (float speed = 0f; speed < 150f; speed += 10f)
                {
                    Assert.That(ImpactSound.Volume(impact, speed, true, false), Is.InRange(0.5f, 1f));
                    Assert.That(ImpactSound.Volume(impact, speed, false, false), Is.InRange(0.5f, 1f));
                }
                Assert.AreEqual(1f, ImpactSound.Volume(impact, 0f, false, true), 1e-6f);
            }
        }

        [TestCase(30f, 60f)]
        [TestCase(12f, 60f)]
        [TestCase(70f, 20f)]
        [TestCase(-15f, 60f)]
        [TestCase(45f, 144f)]
        public void PassBy_StartsJustBeforeTheCarIsAlongside(float closing, float framesPerSecond)
        {
            float dt = 1f / framesPerSecond;
            float ahead = closing * 2.007f;
            while (!CollisionAudioSystem.IsPassing(ahead, closing))
            {
                ahead -= closing * dt;
                Assert.Greater(ahead / closing, 0f, "missed");
            }
            Assert.AreEqual(CollisionAudioSystem.PassByLead, ahead / closing, dt + 1e-3f);
        }

        [Test]
        public void PassBy_TrafficKeepingPaceOrLeftBehind_IsSilent()
        {
            Assert.IsFalse(CollisionAudioSystem.IsPassing(0.3f, 1f));
            Assert.IsFalse(CollisionAudioSystem.IsPassing(0f, 0f));
            Assert.IsFalse(CollisionAudioSystem.IsPassing(-5f, 30f));
            Assert.IsFalse(CollisionAudioSystem.IsPassing(5f, -30f));
            Assert.Greater(CollisionAudioSystem.PassByVolume(3f, 40f), CollisionAudioSystem.PassByVolume(6f, 40f));
            Assert.Greater(CollisionAudioSystem.PassByVolume(3f, 40f), CollisionAudioSystem.PassByVolume(3f, 10f));
        }

        #endregion

        #region Sirens and surroundings

        [Test]
        public void Siren_RisesComingCloserAndFallsMovingAway()
        {
            Assert.AreEqual(1f, SirenAudioSystem.DopplerPitch(0f, 343f, 2f), 1e-6f);
            Assert.Greater(SirenAudioSystem.DopplerPitch(20f, 343f, 2f), 1.1f);
            Assert.Less(SirenAudioSystem.DopplerPitch(-20f, 343f, 2f), 0.9f);
            Assert.That(SirenAudioSystem.DopplerPitch(5000f, 343f, 2f), Is.InRange(1f, 1.5f));
            Assert.That(SirenAudioSystem.DopplerPitch(-5000f, 343f, 2f), Is.InRange(0.5f, 1f));
        }

        [Test]
        public void Siren_FadesWithDistanceToNothing()
        {
            float last = 1.01f;
            for (float distance = 0f; distance <= 320f; distance += 10f)
            {
                float volume = SirenAudioSystem.Loudness(distance, 300f);
                Assert.LessOrEqual(volume, last);
                last = volume;
            }
            Assert.AreEqual(0f, last, 1e-6f);
            Assert.Greater(SirenAudioSystem.Loudness(150f, 300f), 0.04f, "heard well before it arrives");
        }

        [Test]
        public void Tunnel_EnclosesTheSound()
        {
            Assert.AreEqual(0f, AmbientAudioSystem.Enclosure(0.1f), 1e-5f);
            Assert.AreEqual(1f, AmbientAudioSystem.Enclosure(0.7f), 1e-5f);
            Assert.That(AmbientAudioSystem.Enclosure(0.4f), Is.InRange(0.3f, 0.7f));
            Assert.AreEqual(0f, AmbientAudioSystem.Enclosure(0f), 1e-5f, "before the first frame");
        }

        #endregion

        #region Music

        [Test]
        public void Music_FollowsTheScreen()
        {
            Assert.AreEqual(MusicTrack.MainGameplay, MusicSystem.TrackFor(MenuState.None, CrashFlowPhase.None));
            Assert.AreEqual(MusicTrack.MainGameplay, MusicSystem.TrackFor(MenuState.None, CrashFlowPhase.FadeIn));
            Assert.AreEqual(MusicTrack.Menu, MusicSystem.TrackFor(MenuState.MainMenu, CrashFlowPhase.None));
            Assert.AreEqual(MusicTrack.Menu, MusicSystem.TrackFor(MenuState.Pause, CrashFlowPhase.None));
            Assert.AreEqual(MusicTrack.None, MusicSystem.TrackFor(MenuState.None, CrashFlowPhase.Impact));
            Assert.AreEqual(MusicTrack.Terminal, MusicSystem.TrackFor(MenuState.ScoreSummary, CrashFlowPhase.Summary));
        }

        [Test]
        public void Music_Intensity_GrowsWithSpeedMultiplierAndDamage()
        {
            float cruise = MusicSystem.BaseIntensity(30f, 1f, 0f);
            Assert.Less(cruise, 0.4f);
            Assert.Greater(MusicSystem.BaseIntensity(80f, 1f, 0f), cruise);
            Assert.Greater(MusicSystem.BaseIntensity(30f, 4f, 0f), cruise);
            Assert.Greater(MusicSystem.BaseIntensity(30f, 1f, 0.9f), cruise);
            Assert.Greater(MusicSystem.BaseIntensity(70f, 3f, 0f), 0.7f, "fast and scoring");
            Assert.LessOrEqual(MusicSystem.BaseIntensity(300f, 20f, 1f), 1f);
        }

        [Test]
        public void Music_Mix_PlaysOneTrackAtATime()
        {
            foreach (MusicTrack track in Enum.GetValues(typeof(MusicTrack)))
            {
                var music = new MusicState { Intensity = 0.9f };
                MusicSystem.Mix(ref music, track);
                Assert.AreEqual(track == MusicTrack.MainGameplay ? 1f : 0f, music.BaseLayerVolume);
                Assert.AreEqual(track == MusicTrack.Menu ? 1f : 0f, music.MenuVolume);
                Assert.AreEqual(track == MusicTrack.Terminal ? 1f : 0f, music.TerminalVolume);
                if (track != MusicTrack.MainGameplay)
                    Assert.AreEqual(0f, music.LowIntensityVolume + music.HighIntensityVolume);
            }

            var calm = new MusicState { Intensity = 0.2f };
            MusicSystem.Mix(ref calm, MusicTrack.MainGameplay);
            Assert.AreEqual(0f, calm.HighIntensityVolume);
            Assert.AreEqual(1f, calm.LowIntensityVolume);
        }

        #endregion

        #region Interface

        [Test]
        public void Interface_EveryScreenChangeHasItsSound()
        {
            Assert.AreEqual(SoundEffect.Pause, UIAudioSystem.MenuSound(MenuState.None, MenuState.Pause));
            Assert.AreEqual(SoundEffect.Unpause, UIAudioSystem.MenuSound(MenuState.Pause, MenuState.None));
            Assert.AreEqual(SoundEffect.MenuBack, UIAudioSystem.MenuSound(MenuState.Settings, MenuState.Pause));
            Assert.AreEqual(SoundEffect.MenuBack, UIAudioSystem.MenuSound(MenuState.ModeSelect, MenuState.MainMenu));
            Assert.AreEqual(SoundEffect.MenuSelect, UIAudioSystem.MenuSound(MenuState.MainMenu, MenuState.ModeSelect));
            Assert.AreEqual(SoundEffect.MenuSelect, UIAudioSystem.MenuSound(MenuState.ModeSelect, MenuState.None));
            Assert.AreEqual(SoundEffect.None, UIAudioSystem.MenuSound(MenuState.None, MenuState.ScoreSummary));
            Assert.AreEqual(SoundEffect.None, UIAudioSystem.MenuSound(MenuState.Pause, MenuState.Pause));
        }

        [Test]
        public void Interface_MultiplierChime_ClimbsInKeyWithTheMusic()
        {
            int[] chord = { 9, 0, 4 };                       // A, C, E above C
            int[] key = { 0, 2, 4, 5, 7, 9, 11 };            // A minor: the white keys
            float last = 0f;
            for (int multiplier = 2; multiplier <= 5; multiplier++)
            {
                float pitch = UIAudioSystem.StepPitch(multiplier);
                Assert.Greater(pitch, last);
                last = pitch;
                float semitones = 12f * math.log2(pitch);
                Assert.AreEqual(math.round(semitones), semitones, 0.02f);
                foreach (int note in chord)
                    CollectionAssert.Contains(key, (note + (int)math.round(semitones)) % 12, $"x{multiplier}");
            }
        }

        #endregion

        #region Synth

        private static IEnumerable<TestCaseData> Loops()
        {
            var loops = new (string, Func<SynthClip>)[]
            {
                ("EngineIdle", VehicleSounds.EngineIdle), ("EngineLow", VehicleSounds.EngineLow),
                ("EngineMid", VehicleSounds.EngineMid), ("EngineHigh", VehicleSounds.EngineHigh),
                ("TyreRoll", VehicleSounds.TyreRoll), ("TyreSkid", VehicleSounds.TyreSkid), ("Wind", VehicleSounds.Wind),
                ("Scrape", ImpactSounds.Scrape), ("Police", SirenSounds.Police), ("Ambulance", SirenSounds.Ambulance),
                ("Fire", SirenSounds.Fire), ("OpenRoad", AmbientSounds.OpenRoad),
                ("DistantTraffic", AmbientSounds.DistantTraffic), ("Tunnel", AmbientSounds.Tunnel)
            };
            foreach (var (name, synth) in loops) yield return new TestCaseData(synth).SetName("Synth_Loop_" + name);
        }

        private static IEnumerable<TestCaseData> Effects()
        {
            var effects = new (string, Func<SynthClip>, int)[]
            {
                ("PassBy", VehicleSounds.PassBy, 1), ("LaneChange", VehicleSounds.LaneChange, 1),
                ("Glass", ImpactSounds.Glass, 1),
                ("ScoreTick", InterfaceSounds.ScoreTick, 2), ("MultiplierUp", InterfaceSounds.MultiplierUp, 2),
                ("MultiplierLost", InterfaceSounds.MultiplierLost, 2), ("DamageWarning", InterfaceSounds.DamageWarning, 2),
                ("NearMiss", InterfaceSounds.NearMiss, 2), ("MenuSelect", InterfaceSounds.MenuSelect, 2),
                ("MenuBack", InterfaceSounds.MenuBack, 2), ("Pause", InterfaceSounds.Pause, 2),
                ("Unpause", InterfaceSounds.Unpause, 2), ("HighScore", InterfaceSounds.HighScore, 2),
                ("GameOver", InterfaceSounds.GameOver, 2)
            };
            foreach (var (name, synth, channels) in effects)
                yield return new TestCaseData(synth, channels).SetName("Synth_Effect_" + name);
            for (int i = 0; i < ImpactSounds.Variations; i++)
            {
                int take = i;
                yield return new TestCaseData((Func<SynthClip>)(() => ImpactSounds.Light(take)), 1).SetName("Synth_Effect_Light" + take);
                yield return new TestCaseData((Func<SynthClip>)(() => ImpactSounds.Medium(take)), 1).SetName("Synth_Effect_Medium" + take);
                yield return new TestCaseData((Func<SynthClip>)(() => ImpactSounds.Heavy(take)), 1).SetName("Synth_Effect_Heavy" + take);
            }
        }

        // Returns the loudness (RMS)
        private static float CheckSamples(SynthClip clip)
        {
            double sum = 0;
            float peak = 0f;
            foreach (float x in clip.Samples)
            {
                sum += x * x;                     // not a number stays not a number
                peak = Math.Max(peak, Math.Abs(x));
            }
            float rms = (float)Math.Sqrt(sum / clip.Samples.Length);
            Assert.IsFalse(float.IsNaN(rms) || float.IsInfinity(rms), clip.Name + " has broken samples");
            Assert.LessOrEqual(peak, 1f, clip.Name + " clips");
            Assert.Greater(rms, 0.01f, clip.Name + " is silent");
            Assert.AreEqual(0, clip.Samples.Length % clip.Channels);
            return rms;
        }

        [TestCaseSource(nameof(Loops))]
        public void Synth_Loop(Func<SynthClip> synth)
        {
            SynthClip clip = synth();
            CheckSamples(clip);
            Assert.AreEqual(1, clip.Channels, "sounds of the world are mono: that is how they get the tunnel echo");
            Assert.Greater(clip.Seconds, 1f);

            // The step across the seam is no bigger than the steps within
            float biggest = 0f;
            for (int i = 1; i < clip.Samples.Length; i++)
                biggest = Math.Max(biggest, Math.Abs(clip.Samples[i] - clip.Samples[i - 1]));
            Assert.LessOrEqual(Math.Abs(clip.Samples[0] - clip.Samples[clip.Samples.Length - 1]), biggest);
        }

        [TestCaseSource(nameof(Effects))]
        public void Synth_Effect(Func<SynthClip> synth, int channels)
        {
            SynthClip clip = synth();
            CheckSamples(clip);
            Assert.AreEqual(channels, clip.Channels, "interface sounds are stereo: that keeps them out of the tunnel echo");
            Assert.Less(Math.Abs(clip.Samples[0]), 0.02f, "starts with a click");
            Assert.Less(Math.Abs(clip.Samples[clip.Samples.Length - 1]), 0.02f, "ends with a click");
        }

        [Test]
        public void Synth_Music_AllPartsFitTogether()
        {
            var synth = new MusicSynth();
            int frames = 0;
            foreach (MusicPart part in Enum.GetValues(typeof(MusicPart)))
            {
                SynthClip clip = synth.Render(part);
                Assert.That(CheckSamples(clip), Is.InRange(0.05f, 0.25f), clip.Name);
                Assert.AreEqual(2, clip.Channels);
                if (frames == 0) frames = clip.Frames;
                Assert.AreEqual(frames, clip.Frames, clip.Name + " would drift away from the others");
            }

            // Whole bars, so that it loops in time
            Assert.AreEqual(MusicSynth.Bars * 4 * 60f / MusicSynth.BeatsPerMinute, frames / (float)MusicSynth.Rate, 1e-4f);
        }

        [Test]
        public void Synth_IsTheSameEveryTime()
        {
            CollectionAssert.AreEqual(ImpactSounds.Heavy(1).Samples, ImpactSounds.Heavy(1).Samples);
            CollectionAssert.AreNotEqual(ImpactSounds.Heavy(1).Samples, ImpactSounds.Heavy(2).Samples);
        }

        [Test]
        public void Synth_EngineLoops_MatchTheRecordedSpeeds()
        {
            Assert.AreEqual(VehicleSounds.IdleRpm, EngineSound.RecordedRPM.x);
            Assert.AreEqual(VehicleSounds.LowRpm, EngineSound.RecordedRPM.y);
            Assert.AreEqual(VehicleSounds.MidRpm, EngineSound.RecordedRPM.z);
            Assert.AreEqual(VehicleSounds.HighRpm, EngineSound.RecordedRPM.w);
        }

        #endregion
    }
}
