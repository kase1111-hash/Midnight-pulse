// ============================================================================
// Nightflow - Vehicle Sounds
// Engine, tyres, wind and passing cars
// ============================================================================

using System;

namespace Nightflow.Audio.Synth
{
    /// <summary>
    /// The sounds of the car itself. The engine is built from its firing
    /// strokes: eight uneven exhaust pulses per cycle, pushed through the ringing
    /// of the exhaust and saturated. Each loop holds whole engine cycles, so it
    /// repeats without a seam and its pitch is exactly its reference speed.
    /// </summary>
    public static class VehicleSounds
    {
        private const int Rate = 44100;
        private const int Cylinders = 8;

        // Crank speed (rpm) each engine loop is recorded at. Playing a loop at
        // rpm / reference puts every layer on the same note
        public const float IdleRpm = 950f;
        public const float LowRpm = 2200f;
        public const float MidRpm = 4200f;
        public const float HighRpm = 6800f;

        // A cross-plane V8 breathes unevenly: that is the burble
        private static readonly float[] CylinderStrength = { 1f, 0.72f, 0.93f, 0.6f, 1.05f, 0.7f, 0.88f, 0.8f };
        private static readonly float[] CylinderTiming = { 0f, 0.05f, -0.04f, 0.07f, 0.01f, -0.06f, 0.04f, -0.02f };

        public static SynthClip EngineIdle() => Engine("Engine_Idle", IdleRpm, 2.4f, 1.0f, 0.10f, 0.10f, 0.13f, 11);
        public static SynthClip EngineLow() => Engine("Engine_Low", LowRpm, 2.0f, 1.5f, 0.10f, 0.07f, 0.15f, 12);
        public static SynthClip EngineMid() => Engine("Engine_Mid", MidRpm, 1.7f, 2.2f, 0.16f, 0.09f, 0.16f, 13);
        public static SynthClip EngineHigh() => Engine("Engine_High", HighRpm, 1.5f, 2.6f, 0.3f, 0.13f, 0.16f, 14);

        private static SynthClip Engine(string name, float rpm, float seconds, float drive,
            float breath, float unevenness, float rms, uint seed)
        {
            int cycles = Math.Max(1, (int)MathF.Round(seconds * rpm / 120f));
            int length = (int)MathF.Round(cycles * 120f / rpm * Rate);
            float firing = length / (float)(cycles * Cylinders);   // samples between two strokes
            var noise = new Noise(seed);

            // Exhaust strokes: a sharp rise, then the cylinder empties
            var strokes = new float[length];
            float decay = firing * 0.24f, rise = decay * 0.14f;
            float keepFalling = MathF.Exp(-1f / decay), keepRising = MathF.Exp(-1f / rise);
            int tail = (int)(decay * 9f);
            float smoothing = Math.Min(0.6f, rpm / 5000f);   // the faster it spins, the more even it runs
            for (int j = 0; j < cycles * Cylinders; j++)
            {
                int cylinder = j % Cylinders;
                float strength = Dsp.Lerp(CylinderStrength[cylinder], 0.85f, 0.55f * smoothing) *
                                 (1f + unevenness * noise.White());
                float start = (j + CylinderTiming[cylinder] * (1f - 0.6f * smoothing) +
                               0.02f * unevenness * noise.White() + 1f) * firing;
                int first = (int)MathF.Ceiling(start);
                float falling = strength * MathF.Exp((start - first) / decay);
                float rising = strength * MathF.Exp((start - first) / rise);
                for (int i = 0; i < tail; i++)
                {
                    strokes[(first + i) % length] += falling - rising;
                    falling *= keepFalling;
                    rising *= keepRising;
                }
            }
            Dsp.RemoveOffset(strokes);

            // The pipe rings at its own length, the body and the air box add colour.
            // A run-up through the end of the loop settles the filters, so that it closes
            var output = new float[length];
            int pipe = (int)(Rate / 92f);
            var line = new float[pipe];
            var chest = new Filter(105f, 1.4f, Rate);
            var body = new Filter(260f, 1.1f, Rate);
            var throat = new Filter(720f, 1.3f, Rate);
            var rasp = new Filter(1900f, 1.0f, Rate);
            var air = new Filter(1300f, 0.7f, Rate);
            var top = new Filter(5200f, 0.6f, Rate);
            var rumble = new Filter(32f, 0.7f, Rate);
            float echo = 0f, breathing = 0f;
            int at = 0;
            var hiss = new Noise(seed + 100);
            var hissTake = new float[length];
            for (int i = 0; i < length; i++) hissTake[i] = hiss.White();

            float sharp = Dsp.Smooth(800f, 6500f, rpm);
            float chestLevel = Dsp.Lerp(1.5f, 0.8f, sharp), throatLevel = Dsp.Lerp(0.6f, 1.1f, sharp);
            float raspLevel = Dsp.Lerp(0.25f, 0.9f, sharp), airLevel = breath * 12f;
            for (int i = -Math.Min(length, Rate / 3); i < length; i++)
            {
                int from = i < 0 ? i + length : i;
                float x = strokes[from];
                echo += 0.35f * (line[at] - echo);
                float ringing = x - 0.42f * echo;
                line[at] = ringing;
                if (++at == pipe) at = 0;

                chest.Process(ringing);
                body.Process(ringing);
                throat.Process(ringing);
                rasp.Process(ringing);

                breathing += 0.02f * (Math.Abs(x) - breathing);
                air.Process(hissTake[from] * breathing);

                float mix = ringing * 0.35f + chest.Band * chestLevel + body.Band * 1.2f +
                            throat.Band * throatLevel + rasp.Band * raspLevel + air.Band * airLevel;
                top.Process(Dsp.Drive(mix * drive));
                rumble.Process(top.Low);
                if (i >= 0) output[i] = rumble.High;
            }

            Dsp.RemoveOffset(output);
            return new SynthClip(name, Rate, 1, Dsp.Level(output, rms));
        }

        /// <summary>Tread on asphalt: a broad low hum with grain on top.</summary>
        public static SynthClip TyreRoll()
        {
            const int Length = Rate * 3, Fade = Rate / 4;
            var take = new float[Length + Fade];
            var pink = new PinkNoise(21);
            var white = new Noise(22);
            var hum = new Filter(210f, 1.2f, Rate);
            var tread = new Filter(820f, 0.8f, Rate);
            var grain = new Filter(3200f, 0.7f, Rate);
            var wander = new Wander(Length, 17, 23);
            for (int i = 0; i < take.Length; i++)
            {
                float x = pink.Next();
                hum.Process(x);
                tread.Process(x);
                grain.Process(white.White());
                take[i] = hum.Band * 1.7f + tread.Band * (0.85f + 0.15f * wander.At(i % Length)) + grain.Band * 0.05f;
            }
            return new SynthClip("Tyre_Roll", Rate, 1, Dsp.Level(Dsp.Loop(take, Length), 0.13f));
        }

        /// <summary>
        /// Rubber past its limit: tyres stick and slip hundreds of times a second,
        /// each at its own shaking note, over the scrub of the sliding tread.
        /// </summary>
        public static SynthClip TyreSkid()
        {
            const int Length = (int)(Rate * 2.4f), Fade = Rate / 5;
            var take = new float[Length + Fade];
            var white = new Noise(31);
            var scrub = new Filter(2500f, 0.9f, Rate);
            var squeal = new WaveTable(Squeal);
            float[] notes = { 876f, 1071f, 1214f };
            var phases = new float[notes.Length];
            var slip = new float[notes.Length];
            var waver = new Wander[notes.Length];
            var grip = new Wander[notes.Length];
            for (int n = 0; n < notes.Length; n++)
            {
                waver[n] = new Wander(Length, 17 + n, 320 + (uint)n);
                grip[n] = new Wander(Length, 69 + 3 * n, 330 + (uint)n);
                phases[n] = 0.3f * n;
            }
            for (int i = 0; i < take.Length; i++)
            {
                int k = i % Length;
                float tone = 0f;
                for (int n = 0; n < notes.Length; n++)
                {
                    // Rubber never holds a clean note: its pitch shakes with every slip
                    slip[n] += 0.0155f * (white.White() - slip[n]);
                    phases[n] += notes[n] * (1f + 0.1f * waver[n].At(k) + 1.57f * slip[n]) / Rate;
                    phases[n] -= MathF.Floor(phases[n]);
                    tone += squeal.At(phases[n]) * Math.Max(0f, 0.68f + 0.53f * grip[n].At(k));
                }
                float noise = white.White();
                scrub.Process(noise);
                take[i] = Dsp.Drive(tone * 0.87f * (1f + 0.4f * noise)) * 0.8f + scrub.Band * 0.35f;
            }
            return new SynthClip("Tyre_Skid", Rate, 1, Dsp.Level(Dsp.Loop(take, Length), 0.16f));
        }

        private static float Squeal(float x)
        {
            return MathF.Sin(x + 1f) + 0.94f * MathF.Sin(2f * x + 2f) + 0.58f * MathF.Sin(3f * x + 3f) +
                   0.35f * MathF.Sin(4f * x + 4f) + 0.23f * MathF.Sin(5f * x + 5f) + 0.15f * MathF.Sin(6f * x + 6f);
        }

        /// <summary>Air tearing past the cabin, with slow gusts.</summary>
        public static SynthClip Wind()
        {
            const int Length = Rate * 5, Fade = Rate / 2;
            var take = new float[Length + Fade];
            var pink = new PinkNoise(41);
            var low = new Filter(260f, 0.7f, Rate);
            var rush = new Filter(700f, 0.7f, Rate);
            var hiss = new Filter(2300f, 0.8f, Rate);
            var gust = new Wander(Length, 13, 42);
            var sweep = new Wander(Length, 19, 43);
            for (int i = 0; i < take.Length; i++)
            {
                int k = i % Length;
                float strength = 1f + 0.35f * gust.At(k);
                if ((i & 63) == 0) rush.Set(700f * (1f + 0.35f * sweep.At(k)), 0.7f, Rate);
                float x = pink.Next();
                low.Process(x);
                rush.Process(x);
                hiss.Process(x);
                take[i] = low.Low * 0.7f + rush.Band * 1.5f * strength + hiss.Band * 0.75f * strength * strength;
            }
            return new SynthClip("Wind", Rate, 1, Dsp.Level(Dsp.Loop(take, Length), 0.13f));
        }

        /// <summary>
        /// A car going by: the air it pushes swells and falls away while its
        /// engine note drops, as it does when something passes at speed.
        /// </summary>
        public static SynthClip PassBy()
        {
            const float Seconds = 0.85f, Closest = 0.3f;
            var samples = new float[(int)(Rate * Seconds)];
            var pink = new PinkNoise(51);
            var body = new Filter(500f, 0.8f, Rate);
            var edge = new Filter(2400f, 0.7f, Rate);
            float phase = 0f;
            for (int i = 0; i < samples.Length; i++)
            {
                float t = i / (float)Rate;
                float gap = t - Closest;
                // Loudness of a source passing at a constant speed
                float near = 1f / (1f + gap * gap / (gap < 0f ? 0.0035f : 0.012f));
                float tone = Dsp.Smooth(-0.09f, 0.12f, gap);
                if ((i & 31) == 0)
                {
                    body.Set(Dsp.Lerp(900f, 380f, tone), 0.8f, Rate);
                    edge.Set(Dsp.Lerp(3400f, 1500f, tone), 0.7f, Rate);
                }
                float x = pink.Next();
                body.Process(x);
                edge.Process(x);
                phase += Dsp.Lerp(196f, 128f, tone) / Rate;
                phase -= (int)phase;
                float motor = Dsp.Drive(1.6f * Dsp.Saw(phase, 196f / Rate)) * 0.10f;
                samples[i] = (body.Band * 1.6f + edge.Band * 0.8f + motor) * near;
            }
            Dsp.FadeEnds(samples, Rate / 50, Rate / 8);
            return new SynthClip("Pass_By", Rate, 1, Dsp.Peak(samples, 0.85f));
        }

        /// <summary>The soft brush of a lane change.</summary>
        public static SynthClip LaneChange()
        {
            var samples = new float[(int)(Rate * 0.34f)];
            var pink = new PinkNoise(61);
            var band = new Filter(700f, 1.1f, Rate);
            for (int i = 0; i < samples.Length; i++)
            {
                float t = i / (float)samples.Length;
                if ((i & 31) == 0) band.Set(Dsp.Lerp(500f, 1500f, MathF.Sin(t * MathF.PI)), 1.1f, Rate);
                band.Process(pink.Next());
                float swell = MathF.Sin(MathF.PI * MathF.Pow(t, 0.7f));
                samples[i] = band.Band * swell * swell;
            }
            Dsp.FadeEnds(samples, 200, 800);
            return new SynthClip("Lane_Change", Rate, 1, Dsp.Peak(samples, 0.6f));
        }
    }
}
