// ============================================================================
// Nightflow - Impact Sounds
// Bumps, crashes, scraping metal and breaking glass
// ============================================================================

using System;

namespace Nightflow.Audio.Synth
{
    /// <summary>
    /// Crash sounds, layered as a real one is: the thump of the mass, the panels
    /// ringing, and the crunch of everything that folds and breaks after it.
    /// </summary>
    public static class ImpactSounds
    {
        private const int Rate = 44100;

        /// <summary>How many different takes each kind of impact has.</summary>
        public const int Variations = 3;

        /// <summary>A cone, a loose tyre, a brush against a door.</summary>
        public static SynthClip Light(int take)
        {
            var noise = new Noise(200 + (uint)take);
            var samples = new float[(int)(Rate * 0.5f)];
            Burst(samples, ref noise, 140f, 0.7f, 0.045f, 2.2f);
            Burst(samples, ref noise, noise.Range(420f, 620f), 0.8f, 0.03f, 1.3f);
            Burst(samples, ref noise, 1900f, 0.6f, 0.014f, 0.8f);
            Panels(samples, ref noise, 5, 240f, 1300f, 0.012f, 0.035f, 0.10f);
            Crunch(samples, ref noise, 26, 0.05f, 700f, 4200f, 0.003f, 0.01f, 0.7f);
            return Finish($"Impact_Light_{take + 1}", samples, 1.6f, 0.8f);
        }

        /// <summary>Metal against metal at a moderate speed.</summary>
        public static SynthClip Medium(int take)
        {
            var noise = new Noise(230 + (uint)take);
            var samples = new float[(int)(Rate * 1.1f)];
            Burst(samples, ref noise, 95f, 0.8f, 0.10f, 2.6f);
            Burst(samples, ref noise, noise.Range(320f, 460f), 0.6f, 0.07f, 1.8f);
            Burst(samples, ref noise, 1500f, 0.5f, 0.045f, 1.3f);
            Burst(samples, ref noise, 4000f, 0.5f, 0.02f, 0.5f);
            Panels(samples, ref noise, 11, 210f, 3100f, 0.03f, 0.10f, 0.12f);
            Crunch(samples, ref noise, 110, 0.12f, 350f, 3800f, 0.004f, 0.02f, 1.0f);
            Crunch(samples, ref noise, 22, 0.28f, 1200f, 6000f, 0.002f, 0.01f, 0.35f, 0.05f);
            return Finish($"Impact_Medium_{take + 1}", samples, 2.2f, 0.9f);
        }

        /// <summary>The crash that ends a run.</summary>
        public static SynthClip Heavy(int take)
        {
            var noise = new Noise(260 + (uint)take);
            var samples = new float[(int)(Rate * 2.4f)];
            Burst(samples, ref noise, 62f, 0.8f, 0.24f, 3.2f);
            Burst(samples, ref noise, noise.Range(230f, 330f), 0.6f, 0.14f, 2.0f);
            Burst(samples, ref noise, 1100f, 0.5f, 0.10f, 1.5f);
            Burst(samples, ref noise, 3600f, 0.5f, 0.05f, 0.6f);
            Panels(samples, ref noise, 16, 130f, 3400f, 0.03f, 0.2f, 0.13f);
            Crunch(samples, ref noise, 260, 0.2f, 260f, 3600f, 0.005f, 0.032f, 1.1f);

            // The car folds a second time, then bits come to rest
            float again = noise.Range(0.2f, 0.28f);
            Burst(samples, ref noise, 170f, 0.6f, 0.09f, 1.3f, again);
            Burst(samples, ref noise, 1400f, 0.5f, 0.06f, 0.8f, again);
            Crunch(samples, ref noise, 90, 0.16f, 300f, 3600f, 0.005f, 0.026f, 0.8f, again);
            Crunch(samples, ref noise, 80, 0.6f, 1000f, 6500f, 0.002f, 0.012f, 0.3f, 0.3f);
            return Finish($"Impact_Heavy_{take + 1}", samples, 3f, 0.95f);
        }

        /// <summary>A window going: one crack, then a rain of splinters.</summary>
        public static SynthClip Glass()
        {
            var noise = new Noise(291);
            var samples = new float[(int)(Rate * 1.5f)];

            // The crack
            var bright = new Filter(4800f, 0.6f, Rate);
            for (int i = 0; i < Rate / 8; i++)
            {
                bright.Process(noise.White());
                samples[i] += (bright.Band + 0.5f * bright.High) * MathF.Exp(-i / (0.014f * Rate));
            }

            // Splinters ring high and short, thinning out as they fall
            for (int n = 0; n < 190; n++)
            {
                float start = -MathF.Log(1f - 0.985f * noise.Unit()) * 0.2f;
                float frequency = 2300f * MathF.Pow(4.2f, noise.Unit());
                float decay = noise.Range(0.008f, 0.05f);
                float level = 0.32f * noise.Range(0.25f, 1f) * MathF.Exp(-start * 1.6f);
                Ring(samples, start, frequency, decay, level, noise.Unit() * Dsp.Tau);
                if ((n & 3) == 0)
                    Ring(samples, start, frequency * noise.Range(1.35f, 1.9f), decay * 0.7f, level * 0.6f, 0f);
            }
            return Finish("Glass_Shatter", samples, 1.3f, 0.8f);
        }

        /// <summary>
        /// Metal dragged along metal: a harsh, uneven loop with the panel's own
        /// notes screeching in it.
        /// </summary>
        public static SynthClip Scrape()
        {
            const int Length = Rate * 2, Fade = Rate / 5;
            var take = new float[Length + Fade];
            var noise = new Noise(301);
            var pressure = new Wander(Length, 26, 303);
            float[] notes = { 930f, 1480f, 2210f, 3050f, 4300f, 6100f };
            float[] levels = { 0.55f, 0.8f, 1f, 0.9f, 0.6f, 0.4f };
            var modes = new Filter[notes.Length];
            var glide = new Wander[notes.Length];
            for (int m = 0; m < notes.Length; m++)
            {
                modes[m] = new Filter(notes[m], 14f, Rate);
                glide[m] = new Wander(Length, 14 + 3 * m, 310 + (uint)m);
            }
            var grit = new Filter(2600f, 0.5f, Rate);
            float jerk = 0f, bite = 0f;

            for (int i = 0; i < take.Length; i++)
            {
                int k = i % Length;
                float x = noise.White();
                // The edge catches and lets go a few hundred times a second
                if (noise.Unit() < 420f / Rate) jerk = noise.Range(0.2f, 1f);
                bite += 0.03f * (jerk - bite);
                float drag = x * (0.45f + 0.9f * bite) * (0.8f + 0.2f * pressure.At(k));
                grit.Process(drag);
                float sum = grit.Band * 0.4f;
                for (int m = 0; m < modes.Length; m++)
                {
                    if ((i & 63) == 0) modes[m].Set(notes[m] * (1f + 0.06f * glide[m].At(k)), 14f, Rate);
                    modes[m].Process(drag);
                    sum += modes[m].Band * levels[m] * 3f;
                }
                take[i] = Dsp.Drive(sum * 1.3f);
            }
            return new SynthClip("Metal_Scrape", Rate, 1, Dsp.Level(Dsp.Loop(take, Length), 0.16f));
        }

        // =====================================================================
        // Layers
        // =====================================================================

        /// <summary>The blow itself: noise around one pitch that dies away.</summary>
        private static void Burst(float[] samples, ref Noise noise, float frequency, float q, float decay,
            float level, float start = 0f)
        {
            var colour = new Filter(frequency, q, Rate);
            int first = (int)(start * Rate);
            float fall = MathF.Exp(-1f / (decay * Rate)), envelope = level * MathF.Sqrt(3000f / (frequency + 300f)) * 0.6f;
            int count = Math.Min((int)(decay * 8f * Rate), samples.Length - first);
            for (int i = 0; i < count; i++)
            {
                colour.Process(noise.White());
                samples[first + i] += colour.Band * envelope * Math.Min(1f, i / 30f);
                envelope *= fall;
            }
        }

        /// <summary>Sheet metal ringing at unrelated notes.</summary>
        private static void Panels(float[] samples, ref Noise noise, int count, float low, float high,
            float shortest, float longest, float level, float start = 0f)
        {
            for (int n = 0; n < count; n++)
            {
                float place = (n + noise.Unit()) / count;
                float frequency = low * MathF.Pow(high / low, place);
                float decay = Dsp.Lerp(longest, shortest, place) * noise.Range(0.7f, 1.3f);
                Ring(samples, start + noise.Range(0f, 0.012f), frequency, decay,
                    level * noise.Range(0.5f, 1f) * Dsp.Lerp(1f, 0.5f, place), noise.Unit() * Dsp.Tau);
            }
        }

        private static void Ring(float[] samples, float start, float frequency, float decay, float level, float phase)
        {
            int first = (int)(start * Rate);
            int count = Math.Min((int)(decay * 7f * Rate), samples.Length - first);
            float step = Dsp.Tau * frequency / Rate;
            float fall = MathF.Exp(-1f / (decay * Rate));

            // A pointer that turns by one step per sample and shrinks as it goes
            float turnX = fall * MathF.Cos(step), turnY = fall * MathF.Sin(step);
            float x = level * MathF.Cos(phase), y = level * MathF.Sin(phase);
            for (int i = 0; i < count; i++)
            {
                samples[first + i] += i < 24 ? y * (i / 24f) : y;
                float next = x * turnX - y * turnY;
                y = x * turnY + y * turnX;
                x = next;
            }
        }

        /// <summary>
        /// Folding and breaking: many short bursts of coloured noise, crowded at
        /// the start and thinning out over the given spread.
        /// </summary>
        private static void Crunch(float[] samples, ref Noise noise, int grains, float spread,
            float low, float high, float shortest, float longest, float level, float start = 0f)
        {
            for (int n = 0; n < grains; n++)
            {
                float time = -MathF.Log(1f - 0.98f * noise.Unit()) * spread;
                float strength = level * noise.Range(0.3f, 1f) * MathF.Exp(-time / (spread * 2.5f));
                var colour = new Filter(low * MathF.Pow(high / low, noise.Unit()), noise.Range(0.7f, 2.5f), Rate);
                float decay = noise.Range(shortest, longest);
                int first = (int)((start + time) * Rate);
                int count = Math.Min((int)(decay * 6f * Rate), samples.Length - first);
                float fall = MathF.Exp(-1f / (decay * Rate));
                float envelope = strength;
                for (int i = 0; i < count; i++)
                {
                    colour.Process(noise.White());
                    samples[first + i] += colour.Band * envelope * Math.Min(1f, i / 12f);
                    envelope *= fall;
                }
            }
        }

        private static SynthClip Finish(string name, float[] samples, float drive, float peak)
        {
            Dsp.Peak(samples, drive);
            for (int i = 0; i < samples.Length; i++) samples[i] = Dsp.Drive(samples[i]);
            Dsp.FadeEnds(samples, 8, Rate / 10);
            return new SynthClip(name, Rate, 1, Dsp.Peak(samples, peak));
        }
    }
}
