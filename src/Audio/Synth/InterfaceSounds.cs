// ============================================================================
// Nightflow - Interface Sounds
// Menu, score and warning sounds, in the key of the music
// ============================================================================

using System;

namespace Nightflow.Audio.Synth
{
    /// <summary>
    /// Short synth notes for menus and the HUD. The music is in A minor, and so
    /// is everything here: a chime never clashes with the song. The clips are in
    /// stereo, which keeps them out of the tunnel echo (see AudioOutput).
    /// </summary>
    public static class InterfaceSounds
    {
        private const int Rate = 44100;

        // MIDI notes
        private const int A3 = 57, C4 = 60, E4 = 64, A4 = 69, B4 = 71, C5 = 72, E5 = 76, G5 = 79,
            A5 = 81, C6 = 84, E6 = 88, A6 = 93;

        public static SynthClip ScoreTick()
        {
            float[] samples = Take(0.12f);
            Pluck(samples, 0f, E6, 0.025f, 0.8f, 0.15f);
            Pluck(samples, 0.03f, A6, 0.025f, 0.5f, 0.1f);
            return Finish("UI_Score_Tick", samples, 0.5f);
        }

        public static SynthClip MultiplierUp()
        {
            float[] samples = Take(0.75f);
            Pluck(samples, 0f, A4, 0.1f, 0.8f, 0.5f);
            Pluck(samples, 0.07f, C5, 0.1f, 0.85f, 0.5f);
            Pluck(samples, 0.14f, E5, 0.16f, 0.95f, 0.5f);
            Pluck(samples, 0.14f, A5, 0.16f, 0.6f, 0.4f);
            Echo(samples, 0.1f, 0.35f);
            return Finish("UI_Multiplier_Up", samples, 0.7f);
        }

        public static SynthClip MultiplierLost()
        {
            float[] samples = Take(0.7f);
            Pluck(samples, 0f, E5, 0.1f, 0.8f, 0.4f);
            Pluck(samples, 0.09f, C5, 0.12f, 0.8f, 0.35f);
            Pluck(samples, 0.18f, A4 - 12, 0.2f, 1f, 0.5f);
            return Finish("UI_Multiplier_Lost", samples, 0.7f);
        }

        /// <summary>Two flat beeps, like a dashboard with bad news.</summary>
        public static SynthClip DamageWarning()
        {
            float[] samples = Take(0.42f);
            for (int beep = 0; beep < 2; beep++)
            {
                int first = (int)(beep * 0.17f * Rate), count = (int)(0.11f * Rate);
                float phase = 0f, step = Dsp.Note(A5) / Rate;
                for (int i = 0; i < count; i++)
                {
                    float edge = Math.Min(1f, Math.Min(i, count - i) / 180f);
                    float x = phase * Dsp.Tau;
                    samples[first + i] += edge * (MathF.Sin(x) + 0.32f * MathF.Sin(3f * x) + 0.16f * MathF.Sin(5f * x));
                    phase += step;
                    phase -= (int)phase;
                }
            }
            return Finish("UI_Damage_Warning", samples, 0.6f);
        }

        /// <summary>A car missed by a hair: air zipping by, and a spark of a chime.</summary>
        public static SynthClip NearMiss()
        {
            float[] samples = Take(0.6f);
            var air = new Noise(71);
            var zip = new Filter(1200f, 1.6f, Rate);
            int swish = (int)(0.26f * Rate);
            for (int i = 0; i < swish; i++)
            {
                float t = i / (float)swish;
                if ((i & 31) == 0) zip.Set(900f * MathF.Pow(6f, t), 1.6f, Rate);
                zip.Process(air.White());
                float swell = MathF.Sin(MathF.PI * MathF.Pow(t, 1.6f));
                samples[i] = zip.Band * swell * swell * 0.55f;
            }
            Pluck(samples, 0.10f, E6, 0.07f, 0.55f, 0.25f);
            Pluck(samples, 0.15f, B4 + 24, 0.09f, 0.5f, 0.2f);
            Echo(samples, 0.12f, 0.3f);
            return Finish("UI_Near_Miss", samples, 0.6f);
        }

        public static SynthClip MenuSelect()
        {
            float[] samples = Take(0.22f);
            Pluck(samples, 0f, A5, 0.03f, 0.9f, 0.3f);
            Pluck(samples, 0.035f, E6, 0.05f, 0.7f, 0.2f);
            return Finish("UI_Menu_Select", samples, 0.6f);
        }

        public static SynthClip MenuBack()
        {
            float[] samples = Take(0.24f);
            Pluck(samples, 0f, E5, 0.035f, 0.9f, 0.3f);
            Pluck(samples, 0.045f, A4, 0.06f, 0.9f, 0.3f);
            return Finish("UI_Menu_Back", samples, 0.6f);
        }

        /// <summary>The tape slowing down.</summary>
        public static SynthClip Pause() => Slide("UI_Pause", E5, A3, 0.38f);

        /// <summary>The tape running up again.</summary>
        public static SynthClip Unpause() => Slide("UI_Unpause", A3, E5, 0.3f);

        public static SynthClip HighScore()
        {
            float[] samples = Take(2.6f);
            int[] run = { A4, C5, E5, A5, C6, E6 };
            for (int i = 0; i < run.Length; i++)
                Pluck(samples, i * 0.09f, run[i], 0.22f, 0.7f, 0.6f);
            foreach (int note in new[] { A3, E4, A4, C5, E5, B4, G5 })
                Pluck(samples, run.Length * 0.09f, note, 0.7f, 0.4f, 0.7f);
            Echo(samples, 0.1875f, 0.4f);
            return Finish("UI_High_Score", samples, 0.75f);
        }

        /// <summary>A low chord sinking away.</summary>
        public static SynthClip GameOver()
        {
            float[] samples = Take(3.2f);
            int[] notes = { A3 - 24, A3 - 12, C4 - 12, E4 - 12, A3 };
            var tone = new Filter(1200f, 0.8f, Rate);
            var phases = new float[notes.Length * 2];
            var steps = new float[phases.Length];
            float envelope = 1f, fall = MathF.Exp(-1f / (1.1f * Rate));
            for (int i = 0; i < samples.Length; i++)
            {
                float t = i / (float)Rate;
                if ((i & 31) == 0)
                {
                    float bend = MathF.Pow(2f, -0.35f * t / 12f * Dsp.Smooth(0.4f, 3f, t) * 4f);
                    for (int n = 0; n < steps.Length; n++)
                        steps[n] = Dsp.Note(notes[n / 2]) * bend * ((n & 1) == 0 ? 1.004f : 0.996f) / Rate;
                    tone.Set(150f + 1500f * MathF.Exp(-t / 0.7f), 0.8f, Rate);
                }
                float sum = 0f;
                for (int n = 0; n < phases.Length; n++)
                {
                    phases[n] += steps[n];
                    phases[n] -= (int)phases[n];
                    sum += Dsp.Saw(phases[n], steps[n]);
                }
                tone.Process(sum * 0.2f);
                samples[i] = tone.Low * Math.Min(1f, t / 0.02f) * envelope;
                envelope *= fall;
            }
            Echo(samples, 0.25f, 0.35f);
            return Finish("UI_Game_Over", samples, 0.8f);
        }

        // =====================================================================
        // Instruments
        // =====================================================================

        private static float[] Take(float seconds) => new float[(int)(seconds * Rate)];

        /// <summary>A soft synth pluck: a detuned pair of saws whose brightness dies first.</summary>
        private static void Pluck(float[] samples, float start, int note, float decay, float level, float bright)
        {
            int first = (int)(start * Rate);
            float frequency = Dsp.Note(note);
            float stepA = frequency * 1.003f / Rate, stepB = frequency * 0.997f / Rate;
            float a = 0f, b = 0.3f;
            float turnX = MathF.Cos(Dsp.Tau * frequency / Rate), turnY = MathF.Sin(Dsp.Tau * frequency / Rate);
            float x = 1f, y = 0f;                              // the sine, as a turning pointer
            float envelope = level, fall = MathF.Exp(-1f / (decay * Rate));
            var tone = new Filter(frequency * 2f, 0.9f, Rate);
            int count = Math.Min((int)(decay * 8f * Rate), samples.Length - first);
            for (int i = 0; i < count; i++)
            {
                float t = i / (float)Rate;
                if ((i & 31) == 0) tone.Set(frequency * (1f + 9f * bright * MathF.Exp(-t / (decay * 0.6f))), 0.9f, Rate);
                tone.Process((Dsp.Saw(a, stepA) + Dsp.Saw(b, stepB)) * 0.5f);
                float value = tone.Low * bright + y * (1f - 0.5f * bright);
                samples[first + i] += value * Math.Min(1f, t / 0.003f) * envelope;
                envelope *= fall;
                a += stepA; a -= (int)a;
                b += stepB; b -= (int)b;
                float next = x * turnX - y * turnY;
                y = x * turnY + y * turnX;
                x = next;
            }
        }

        private static SynthClip Slide(string name, int from, int to, float seconds)
        {
            float[] samples = Take(seconds);
            float phase = 0f;
            var tone = new Filter(1800f, 0.8f, Rate);
            for (int i = 0; i < samples.Length; i++)
            {
                float t = i / (float)samples.Length;
                float step = Dsp.Note(Dsp.Lerp(from, to, t * t * (3f - 2f * t))) / Rate;
                phase += step;
                phase -= (int)phase;
                tone.Process(Dsp.Saw(phase, step) * 0.6f + 0.4f * MathF.Sin(phase * Dsp.Tau));
                samples[i] = tone.Low * MathF.Pow(MathF.Sin(MathF.PI * Math.Min(1f, 0.04f + t * 0.96f)), 0.6f);
            }
            return Finish(name, samples, 0.55f);
        }

        private static void Echo(float[] samples, float seconds, float level)
        {
            int delay = (int)(seconds * Rate);
            for (int i = delay; i < samples.Length; i++) samples[i] += samples[i - delay] * level;
        }

        private static SynthClip Finish(string name, float[] samples, float peak)
        {
            Dsp.FadeEnds(samples, 32, Math.Min(Rate / 20, samples.Length / 4));
            Dsp.Peak(samples, peak);
            var stereo = new float[samples.Length * 2];
            for (int i = 0; i < samples.Length; i++) stereo[2 * i] = stereo[2 * i + 1] = samples[i];
            return new SynthClip(name, Rate, 2, stereo);
        }
    }
}
