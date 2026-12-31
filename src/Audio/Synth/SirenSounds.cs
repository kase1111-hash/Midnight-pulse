// ============================================================================
// Nightflow - Siren Sounds
// Police wail, ambulance yelp and fire engine
// ============================================================================

using System;

namespace Nightflow.Audio.Synth
{
    /// <summary>
    /// Electronic sirens as loops of whole sweeps. The sweep is part of the
    /// sound, so playback pitch is free for the Doppler shift.
    /// </summary>
    public static class SirenSounds
    {
        private const int Rate = 44100;

        // Loudness of the horn's overtones, fundamental first
        private static readonly float[] Overtones = { 1f, 0.5f, 0.62f, 0.3f, 0.34f, 0.16f, 0.18f };

        /// <summary>Slow wail: climbs quickly, falls back slowly.</summary>
        public static SynthClip Police() => new SynthClip("Siren_Police", Rate, 1,
            Dsp.Level(Sweep(4.4f, 1, 610f, 1500f, 0.4f), 0.2f));

        /// <summary>Fast yelp.</summary>
        public static SynthClip Ambulance() => new SynthClip("Siren_Ambulance", Rate, 1,
            Dsp.Level(Sweep(3.6f, 11, 640f, 1420f, 0.55f), 0.2f));

        /// <summary>
        /// Fire engine: a low mechanical siren winding up and down, with blasts
        /// of the two-note air horn over it.
        /// </summary>
        public static SynthClip Fire()
        {
            const float Seconds = 6f;
            float[] samples = Sweep(Seconds, 1, 390f, 880f, 0.45f);
            int length = samples.Length;
            for (int i = 0; i < length; i++) samples[i] *= 0.55f;

            var growl = new Noise(401);
            var throat = new Filter(900f, 0.6f, Rate);
            float[] starts = { 0.35f, 1.15f }, lengths = { 0.6f, 1.5f };
            float[] notes = { 233.1f, 293.7f, 349.2f };
            for (int blast = 0; blast < starts.Length; blast++)
            {
                int first = (int)(starts[blast] * Rate), count = (int)(lengths[blast] * Rate);
                var phase = new float[notes.Length];
                for (int i = 0; i < count; i++)
                {
                    float t = i / (float)Rate;
                    float swell = Math.Min(1f, t / 0.035f) * Math.Min(1f, (count - i) / (0.07f * Rate));
                    float bend = 1f - 0.05f * MathF.Exp(-t / 0.05f);
                    float sum = 0f;
                    for (int n = 0; n < notes.Length; n++)
                    {
                        float step = notes[n] * bend / Rate;
                        phase[n] += step;
                        phase[n] -= (int)phase[n];
                        sum += Dsp.Saw(phase[n], step);
                    }
                    throat.Process(Dsp.Drive(sum * 1.4f + 0.12f * growl.White()));
                    samples[first + i] += (throat.Band * 1.5f + throat.Low * 0.4f) * swell * 0.9f;
                }
            }
            return new SynthClip("Siren_Fire", Rate, 1, Dsp.Level(samples, 0.2f));
        }

        /// <summary>
        /// A horn sweeping between two notes and back, a whole number of times.
        /// </summary>
        /// <param name="rise">Share of each sweep spent climbing.</param>
        private static float[] Sweep(float seconds, int sweeps, float low, float high, float rise)
        {
            // The pitch is drawn at every knot and straight in between
            const int Knot = 32;               // see PitchAt
            var pitch = new float[(int)(seconds * Rate) / Knot + 1];
            int knots = pitch.Length - 1, length = knots * Knot;
            double turns = 0;
            for (int k = 0; k < knots; k++)
            {
                pitch[k] = SweepPitch(k * (float)sweeps / knots, low, high, rise) / Rate;
                turns += pitch[k] * Knot;
            }

            // Stretch it a hair so the loop holds whole vibrations
            float tune = (float)(Math.Round(turns) / turns);
            for (int k = 0; k < knots; k++) pitch[k] *= tune;
            pitch[knots] = pitch[0];

            var horn = new WaveTable(x =>
            {
                float sum = 0f;
                for (int h = 0; h < Overtones.Length; h++) sum += Overtones[h] * MathF.Sin(x * (h + 1) + 0.7f * h);
                return Dsp.Drive(sum * 0.9f);
            });

            // The run-up settles the filter as if the loop had always played
            const int RunUp = Rate / 20;
            var samples = new float[length];
            var mouth = new Filter(1500f, 0.55f, Rate);
            double phase = 0;
            for (int i = -1; i >= -RunUp; i--) phase -= PitchAt(pitch, i + length);
            phase -= Math.Floor(phase);
            for (int i = -RunUp; i < length; i++)
            {
                mouth.Process(horn.At((float)phase));
                if (i >= 0) samples[i] = mouth.Band + 0.15f * mouth.Low;
                phase += PitchAt(pitch, i < 0 ? i + length : i);
                if (phase >= 1.0) phase -= 1.0;
            }
            return samples;
        }

        private static float PitchAt(float[] knots, int sample)
        {
            int k = sample >> 5;
            return knots[k] + (knots[k + 1] - knots[k]) * ((sample & 31) * (1f / 32f));
        }

        private static float SweepPitch(float place, float low, float high, float rise)
        {
            place -= (int)place;
            float climb = place < rise ? place / rise : 1f - (place - rise) / (1f - rise);
            climb = 0.5f - 0.5f * MathF.Cos(climb * MathF.PI);
            return low * MathF.Pow(high / low, climb);
        }
    }
}
