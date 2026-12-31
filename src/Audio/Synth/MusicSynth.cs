// ============================================================================
// Nightflow - Music Synth
// The synthwave score, as layers that loop together
// ============================================================================

using System;
using System.Collections.Generic;

namespace Nightflow.Audio.Synth
{
    /// <summary>The parts of the score.</summary>
    public enum MusicPart : byte
    {
        /// <summary>Drums, bass and a quiet pad: always there on the road.</summary>
        Base = 0,
        /// <summary>Wide pad and a slow melody for cruising.</summary>
        LowIntensity = 1,
        /// <summary>Racing arpeggio, galloping bass and brass for speed.</summary>
        HighIntensity = 2,
        /// <summary>After the crash.</summary>
        Terminal = 3,
        /// <summary>Under the menus.</summary>
        Menu = 4
    }

    /// <summary>
    /// Renders the score: sixteen bars in A minor at 120 BPM. Every part follows
    /// the same chords and has the same length, so any of them can fade in or out
    /// at any time and still fit. Everything that rings past the last bar (notes,
    /// echo, hall) comes back in at the first, so the loop has no seam.
    ///
    /// A part is a list of small jobs, which lets the game spread the work over
    /// many frames. One instance can render the parts one after another.
    /// </summary>
    public sealed class MusicSynth
    {
        public const int Rate = 32000;
        public const int BeatsPerMinute = 120;
        public const int Bars = 16;

        private const int Beat = Rate * 60 / BeatsPerMinute;
        private const int Step = Beat / 4;                 // a sixteenth
        private const int StepsPerBar = 16;
        private const int Length = Bars * StepsPerBar * Step;
        private const int ChordBars = 2;
        private const int ChordLength = ChordBars * StepsPerBar * Step;
        private const int Chunk = 1 << 13;

        // Am9, Fmaj7, C, Gadd9, Am7, Fadd9, Dm7, E (MIDI notes, low to high)
        private static readonly int[][] Chords =
        {
            new[] { 57, 60, 64, 71 }, new[] { 53, 57, 60, 64 }, new[] { 55, 60, 64, 67 }, new[] { 55, 59, 62, 69 },
            new[] { 57, 60, 64, 67 }, new[] { 53, 57, 60, 67 }, new[] { 57, 60, 62, 65 }, new[] { 56, 59, 64, 71 }
        };

        private static readonly int[] Roots = { 33, 29, 36, 31, 33, 29, 38, 28 };

        // The melody: bar, sixteenth, length in sixteenths, note
        private static readonly int[,] Melody =
        {
            { 0, 0, 6, 76 }, { 0, 6, 2, 74 }, { 0, 8, 8, 72 }, { 1, 0, 12, 69 },
            { 2, 0, 6, 72 }, { 2, 6, 2, 74 }, { 2, 8, 8, 76 }, { 3, 0, 4, 72 }, { 3, 4, 10, 69 },
            { 4, 0, 6, 79 }, { 4, 6, 2, 76 }, { 4, 8, 8, 74 }, { 5, 0, 4, 72 }, { 5, 4, 4, 74 }, { 5, 8, 8, 76 },
            { 6, 0, 12, 74 }, { 6, 12, 4, 71 }, { 7, 4, 10, 67 },
            { 8, 0, 6, 76 }, { 8, 6, 2, 79 }, { 8, 8, 8, 81 }, { 9, 0, 4, 79 }, { 9, 4, 10, 76 },
            { 10, 0, 6, 77 }, { 10, 6, 2, 76 }, { 10, 8, 8, 72 }, { 11, 0, 12, 69 },
            { 12, 0, 8, 77 }, { 12, 8, 4, 76 }, { 12, 12, 4, 74 }, { 13, 0, 4, 69 }, { 13, 4, 10, 74 },
            { 14, 0, 8, 76 }, { 14, 8, 8, 71 }, { 15, 0, 14, 68 }
        };

        private static readonly int[] ArpeggioShape = { 0, 2, 4, 3, 1, 3, 5, 4, 0, 2, 4, 6, 5, 4, 3, 2 };
        private static readonly int[] BassShape = { 0, 0, 0, 12, 0, 0, 12, 0 };

        private readonly float[] _left = new float[Length];
        private readonly float[] _right = new float[Length];
        private readonly float[] _echo = new float[Length];
        private readonly float[] _hall = new float[Length];
        private readonly float[] _padLeft = new float[Length];
        private readonly float[] _padRight = new float[Length];
        private readonly float[] _mix = new float[Length * 2];
        private readonly Dictionary<int, float[]> _plucks = new Dictionary<int, float[]>();

        /// <summary>
        /// The part the finished jobs rendered. It is valid until the next one
        /// is started: they share their memory.
        /// </summary>
        public SynthClip Result { get; private set; }

        /// <summary>Renders a part in one go.</summary>
        public SynthClip Render(MusicPart part)
        {
            foreach (Action job in Plan(part)) job();
            return Result;
        }

        /// <summary>
        /// The jobs that render a part, to be run in order. The last one sets
        /// <see cref="Result"/>.
        /// </summary>
        public List<Action> Plan(MusicPart part)
        {
            var jobs = new List<Action>();
            Clear(jobs);
            switch (part)
            {
                case MusicPart.Base:
                    Pad(jobs, 0.20f, 420f, 750f, 0.5f, 0.25f, 0);
                    Bass(jobs, 0.62f);
                    Drums(jobs);
                    Finish(jobs, "Music_Base", 0.17f, 1.3f);
                    break;

                case MusicPart.LowIntensity:
                    Pad(jobs, 0.42f, 650f, 1900f, 0.35f, 0.5f, 12);
                    PlayMelody(jobs, 0.30f);
                    Finish(jobs, "Music_Low", 0.12f, 2.6f);
                    break;

                case MusicPart.HighIntensity:
                    Arpeggio(jobs, 0.30f, 1, 12, 0.75f);
                    GallopingBass(jobs);
                    Brass(jobs);
                    jobs.Add(OpenHats);
                    Finish(jobs, "Music_High", 0.14f, 1.6f);
                    break;

                case MusicPart.Terminal:
                    Pad(jobs, 0.55f, 240f, 520f, 0f, 0.8f, 0);
                    PlayBells(jobs, 0.24f);
                    Drone(jobs, 0.35f);
                    Finish(jobs, "Music_Terminal", 0.12f, 4f);
                    break;

                case MusicPart.Menu:
                    Pad(jobs, 0.45f, 380f, 1100f, 0f, 0.6f, 0);
                    Arpeggio(jobs, 0.22f, 2, 0, 0.35f);
                    Drone(jobs, 0.3f);
                    Finish(jobs, "Music_Menu", 0.12f, 3f);
                    break;

                default:
                    throw new ArgumentOutOfRangeException(nameof(part));
            }
            return jobs;
        }

        private void Clear(List<Action> jobs)
        {
            jobs.Add(() =>
            {
                foreach (float[] bus in new[] { _left, _right, _echo, _hall, _padLeft, _padRight })
                    Array.Clear(bus, 0, Length);
                _plucks.Clear();
                Result = null;
            });
        }

        // =====================================================================
        // Pad
        // =====================================================================

        /// <summary>
        /// Two detuned saws per side for each chord note, through a filter that
        /// opens and closes twice per loop.
        /// </summary>
        private void Pad(List<Action> jobs, float level, float closed, float open, float pump, float hall, int extraOctave)
        {
            for (int c = 0; c < Chords.Length; c++)
            {
                for (int n = 0; n < Chords[c].Length; n++)
                {
                    int chord = c, voice = n;
                    jobs.Add(() => PadNote(chord, Chords[chord][voice], voice, 1f));
                    if (extraOctave != 0 && voice == Chords[c].Length - 1)
                        jobs.Add(() => PadNote(chord, Chords[chord][voice] + extraOctave, voice + 4, 0.35f));
                }
            }

            var toneLeft = new Filter(closed, 0.9f, Rate);
            var toneRight = new Filter(closed, 0.9f, Rate);
            var rumbleLeft = new Filter(110f, 0.7f, Rate);
            var rumbleRight = new Filter(110f, 0.7f, Rate);
            Around(jobs, Rate / 4, (i, write) =>
            {
                if ((i & 63) == 0)
                {
                    float sweep = 0.5f - 0.5f * MathF.Cos(i * (2f * Dsp.Tau / Length));
                    float cutoff = closed * MathF.Pow(open / closed, sweep);
                    toneLeft.Set(cutoff, 0.9f, Rate);
                    toneRight.Set(cutoff * 1.06f, 0.9f, Rate);
                }
                toneLeft.Process(_padLeft[i]);
                toneRight.Process(_padRight[i]);
                rumbleLeft.Process(toneLeft.Low);
                rumbleRight.Process(toneRight.Low);
                if (!write) return;

                float gain = level * Pump(i, pump);
                float left = rumbleLeft.High * gain, right = rumbleRight.High * gain;
                _left[i] += left;
                _right[i] += right;
                _hall[i] += (left + right) * 0.5f * hall;
            });
        }

        private void PadNote(int chord, int note, int voice, float level)
        {
            const float Attack = 0.35f, Release = 0.7f;
            float frequency = Dsp.Note(note);
            var drift = new Noise((uint)(500 + chord * 16 + voice));
            float a = drift.Unit(), b = drift.Unit(), c = drift.Unit(), d = drift.Unit();
            float stepA = frequency * 1.0045f / Rate, stepB = frequency * 0.9975f / Rate;
            float stepC = frequency * 0.9955f / Rate, stepD = frequency * 1.0025f / Rate;
            int first = chord * ChordLength, count = ChordLength + (int)(Release * Rate);
            float gain = 0.16f * level;
            for (int i = 0; i < count; i++)
            {
                float envelope = gain;
                if (i < Attack * Rate) envelope *= Dsp.Smooth(0f, Attack * Rate, i);
                if (i >= ChordLength) envelope *= 1f - Dsp.Smooth(ChordLength, count, i);
                int at = first + i;
                if (at >= Length) at -= Length;
                _padLeft[at] += (Dsp.Saw(a, stepA) + Dsp.Saw(b, stepB)) * envelope;
                _padRight[at] += (Dsp.Saw(c, stepC) + Dsp.Saw(d, stepD)) * envelope;
                a += stepA; if (a >= 1f) a -= 1f;
                b += stepB; if (b >= 1f) b -= 1f;
                c += stepC; if (c >= 1f) c -= 1f;
                d += stepD; if (d >= 1f) d -= 1f;
            }
        }

        /// <summary>The breathing of the mix around each kick drum.</summary>
        private static float Pump(int sample, float depth)
        {
            if (depth <= 0f) return 1f;
            int place = sample % Beat;
            const int Dip = Rate / 200;
            float duck = place > Beat - Dip
                ? (place - (Beat - Dip)) / (float)Dip
                : 1f - Dsp.Smooth(0f, Beat * 0.62f, place);
            return 1f - depth * duck;
        }

        // =====================================================================
        // Bass
        // =====================================================================

        private void Bass(List<Action> jobs, float level)
        {
            for (int c = 0; c < Chords.Length; c++)
            {
                int chord = c;
                jobs.Add(() =>
                {
                    for (int eighth = 0; eighth < ChordBars * 8; eighth++)
                    {
                        int note = Roots[chord] + BassShape[eighth % BassShape.Length];
                        BassNote(chord * ChordLength + eighth * 2 * Step, note, 1.75f * Step,
                            level * ((eighth & 1) == 0 ? 0.92f : 1f), 1f);
                    }
                });
            }
        }

        /// <summary>The off-sixteenths between the eighths of the bass line.</summary>
        private void GallopingBass(List<Action> jobs)
        {
            for (int c = 0; c < Chords.Length; c++)
            {
                int chord = c;
                jobs.Add(() =>
                {
                    for (int step = 1; step < ChordBars * StepsPerBar; step += 2)
                        BassNote(chord * ChordLength + step * Step, Roots[chord] + 12, 0.8f * Step, 0.34f, 1.7f);
                });
            }
        }

        private void BassNote(int first, int note, float length, float level, float bright)
        {
            float frequency = Dsp.Note(note);
            float step = frequency / Rate;
            float saw = 0f, saw2 = 0.35f, sub = 0f;
            var tone = new Filter(300f, 1.5f, Rate);
            const float Release = 0.03f * Rate;
            int count = (int)(length + Release);
            for (int i = 0; i < count; i++)
            {
                float t = i / (float)Rate;
                if ((i & 15) == 0) tone.Set(110f + (260f + 900f * MathF.Exp(-t / 0.07f)) * bright, 1.5f, Rate);
                tone.Process(Dsp.Saw(saw, step) * 0.6f + Dsp.Saw(saw2, step * 1.006f) * 0.4f);
                float envelope = Math.Min(1f, i / 90f) * (0.55f + 0.45f * MathF.Exp(-t / 0.14f));
                if (i > length) envelope *= 1f - (i - length) / Release;
                float value = (Dsp.Drive(tone.Low * 1.5f) * 0.6f + MathF.Sin(sub * Dsp.Tau) * 0.5f) * envelope * level;
                int at = (first + i) % Length;
                value *= Pump(at, 0.35f);
                _left[at] += value;
                _right[at] += value;
                saw += step; if (saw >= 1f) saw -= 1f;
                saw2 += step * 1.006f; if (saw2 >= 1f) saw2 -= 1f;
                sub += step; if (sub >= 1f) sub -= 1f;
            }
        }

        /// <summary>A long, soft root under each chord.</summary>
        private void Drone(List<Action> jobs, float level)
        {
            var tone = new WaveTable(x => (MathF.Sin(x) + 0.35f * MathF.Sin(2f * x) + 0.12f * MathF.Sin(3f * x)) * level);
            for (int c = 0; c < Roots.Length; c++)
            {
                int chord = c;
                jobs.Add(() =>
                {
                    float step = Dsp.Note(Roots[chord] < 31 ? Roots[chord] + 12 : Roots[chord]) / Rate;
                    float phase = 0f;
                    int count = ChordLength + Rate / 2;
                    for (int i = 0; i < count; i++)
                    {
                        float envelope = Dsp.Smooth(0f, 0.5f * Rate, i) * (1f - Dsp.Smooth(ChordLength, count, i));
                        float value = tone.At(phase) * envelope;
                        int at = chord * ChordLength + i;
                        if (at >= Length) at -= Length;
                        _left[at] += value;
                        _right[at] += value;
                        phase += step; if (phase >= 1f) phase -= 1f;
                    }
                });
            }
        }

        // =====================================================================
        // Drums
        // =====================================================================

        private void Drums(List<Action> jobs)
        {
            jobs.Add(() =>
            {
                float[] kick = KickDrum();
                for (int beat = 0; beat < Bars * 4; beat++) Hit(kick, beat * Beat, 0.95f, 0f, 0f);
            });
            jobs.Add(() =>
            {
                float[] snare = SnareDrum();
                for (int beat = 1; beat < Bars * 4; beat += 2) Hit(snare, beat * Beat, 0.55f, 0f, 0.16f);
            });
            jobs.Add(() =>
            {
                float[] hat = Hat(0.028f, 601);
                for (int step = 2; step < Bars * StepsPerBar; step += 4) Hit(hat, step * Step, 0.30f, 0.25f, 0.02f);
                for (int step = 0; step < Bars * StepsPerBar; step += 2)
                    Hit(hat, step * Step, (step & 3) == 0 ? 0.10f : 0.05f, -0.2f, 0f);
            });
            jobs.Add(() =>
            {
                // Toms run down into bars 9 and 1
                for (int half = 1; half <= 2; half++)
                {
                    int end = half * Bars / 2 * StepsPerBar;
                    for (int i = 0; i < 6; i++)
                    {
                        float[] tom = Tom(205f - 21f * i);
                        Hit(tom, (end - 6 + i) * Step, 0.42f, -0.5f + 0.2f * i, 0.12f);
                    }
                }
            });
        }

        private void OpenHats()
        {
            float[] open = Hat(0.11f, 602);
            for (int beat = 0; beat < Bars * 4; beat++) Hit(open, beat * Beat + Beat / 2, 0.20f, 0.3f, 0.03f);
            float[] tick = Hat(0.02f, 603);
            for (int step = 0; step < Bars * StepsPerBar; step++) Hit(tick, step * Step, 0.10f, -0.35f, 0f);
        }

        private void Hit(float[] drum, int first, float level, float pan, float hall)
        {
            float left = level * MathF.Sqrt(0.5f * (1f - pan)) * 1.414f;
            float right = level * MathF.Sqrt(0.5f * (1f + pan)) * 1.414f;
            for (int i = 0; i < drum.Length; i++)
            {
                int at = (first + i) % Length;
                _left[at] += drum[i] * left;
                _right[at] += drum[i] * right;
                _hall[at] += drum[i] * hall;
            }
        }

        private static float[] KickDrum()
        {
            var samples = new float[(int)(0.36f * Rate)];
            float phase = 0f;
            for (int i = 0; i < samples.Length; i++)
            {
                float t = i / (float)Rate;
                phase += (47f + 60f * MathF.Exp(-t / 0.03f) + 170f * MathF.Exp(-t / 0.006f)) / Rate;
                samples[i] = Dsp.Drive(1.5f * MathF.Sin(phase * Dsp.Tau) * MathF.Exp(-t / 0.13f)) *
                             Math.Min(1f, i / 12f);
            }
            Dsp.FadeEnds(samples, 0, Rate / 20);
            return samples;
        }

        /// <summary>The snare of the decade: a big room, cut off short.</summary>
        private static float[] SnareDrum()
        {
            var samples = new float[(int)(0.34f * Rate)];
            var noise = new Noise(611);
            var crack = new Filter(2600f, 0.6f, Rate);
            var room = new Filter(1300f, 0.5f, Rate);
            float phase = 0f;
            for (int i = 0; i < samples.Length; i++)
            {
                float t = i / (float)Rate;
                float x = noise.White();
                crack.Process(x);
                room.Process(noise.White());
                phase += (178f + 90f * MathF.Exp(-t / 0.012f)) / Rate;
                float gate = 1f - Dsp.Smooth(0.19f, 0.25f, t);
                samples[i] = Dsp.Drive(1.3f * (MathF.Sin(phase * Dsp.Tau) * 0.75f * MathF.Exp(-t / 0.055f) +
                    crack.Band * 1.1f * MathF.Exp(-t / 0.05f) +
                    room.Band * 0.62f * gate * Dsp.Smooth(0f, 0.02f, t))) * Math.Min(1f, i / 10f);
            }
            Dsp.FadeEnds(samples, 0, Rate / 40);
            return samples;
        }

        private static float[] Hat(float decay, uint seed)
        {
            var samples = new float[(int)(decay * 6f * Rate)];
            var noise = new Noise(seed);
            var bright = new Filter(8200f, 0.8f, Rate);
            for (int i = 0; i < samples.Length; i++)
            {
                bright.Process(noise.White());
                samples[i] = (bright.High * 0.7f + bright.Band * 0.5f) * MathF.Exp(-i / (decay * Rate)) *
                             Math.Min(1f, i / 8f);
            }
            Dsp.FadeEnds(samples, 0, samples.Length / 6);
            return samples;
        }

        private static float[] Tom(float frequency)
        {
            var samples = new float[(int)(0.4f * Rate)];
            float phase = 0f;
            for (int i = 0; i < samples.Length; i++)
            {
                float t = i / (float)Rate;
                phase += frequency * (0.72f + 0.6f * MathF.Exp(-t / 0.05f)) / Rate;
                samples[i] = MathF.Sin(phase * Dsp.Tau) * MathF.Exp(-t / 0.12f) * Math.Min(1f, i / 16f);
            }
            Dsp.FadeEnds(samples, 0, Rate / 20);
            return samples;
        }

        // =====================================================================
        // Melody instruments
        // =====================================================================

        /// <summary>A round lead with late vibrato.</summary>
        private void PlayMelody(List<Action> jobs, float level)
        {
            for (int m = 0; m < Melody.GetLength(0); m++)
            {
                int note = m;
                jobs.Add(() => LeadNote((Melody[note, 0] * StepsPerBar + Melody[note, 1]) * Step,
                    Melody[note, 2] * Step, Melody[note, 3], level));
            }
        }

        private void LeadNote(int first, int length, int note, float level)
        {
            int count = length + Rate / 4;
            float frequency = Dsp.Note(note), step = frequency / Rate;
            float phase = 0f, twin = 0.4f;
            var tone = new Filter(1500f, 0.8f, Rate);
            for (int i = 0; i < count; i++)
            {
                float t = i / (float)Rate;
                if ((i & 31) == 0)
                {
                    float vibrato = 0.004f * Dsp.Smooth(0.25f, 0.8f, t) * MathF.Sin(t * 5.2f * Dsp.Tau);
                    step = frequency * (1f + vibrato) / Rate;
                    tone.Set(900f + 1500f * MathF.Exp(-t / 0.35f), 0.8f, Rate);
                }

                // Square from two saws half a cycle apart, plus a detuned saw
                float opposite = phase + 0.5f;
                if (opposite >= 1f) opposite -= 1f;
                tone.Process((Dsp.Saw(phase, step) - Dsp.Saw(opposite, step)) * 0.45f + Dsp.Saw(twin, step * 1.005f) * 0.4f);
                float envelope = Dsp.Smooth(0f, 0.03f, t) * (0.7f + 0.3f * MathF.Exp(-t / 0.4f));
                if (i > length) envelope *= 1f - Dsp.Smooth(length, count, i);
                float value = tone.Low * envelope * level;
                int at = (first + i) % Length;
                _left[at] += value * 0.9f;
                _right[at] += value;
                _echo[at] += value * 0.5f;
                _hall[at] += value * 0.45f;
                phase += step; if (phase >= 1f) phase -= 1f;
                twin += step * 1.005f; if (twin >= 1f) twin -= 1f;
            }
        }

        /// <summary>The melody again, slower to speak and an octave down, on glassy bells.</summary>
        private void PlayBells(List<Action> jobs, float level)
        {
            for (int m = 0; m < Melody.GetLength(0); m++)
            {
                if (Melody[m, 1] % 8 != 0) continue;   // only its main notes
                int note = m;
                jobs.Add(() => BellNote((Melody[note, 0] * StepsPerBar + Melody[note, 1]) * Step, Melody[note, 3], level));
            }
        }

        private void BellNote(int first, int note, float level)
        {
            float step = Dsp.Note(note) / Rate, phase = 0f;
            int count = (int)(2.6f * Rate);
            for (int i = 0; i < count; i++)
            {
                float t = i / (float)Rate;
                float x = phase * Dsp.Tau;
                float shimmer = 1.4f * MathF.Exp(-t / 0.35f) * MathF.Sin(x * 3f);
                float value = MathF.Sin(x + shimmer) * MathF.Exp(-t / 0.75f) * Math.Min(1f, t / 0.006f) * level;
                int at = (first + i) % Length;
                _left[at] += value * 0.45f;
                _right[at] += value * 0.4f;
                _echo[at] += value * 0.4f;
                _hall[at] += value * 0.9f;
                phase += step; if (phase >= 1f) phase -= 1f;
            }
        }

        /// <summary>Chord notes in a running figure.</summary>
        /// <param name="every">Steps from one note to the next.</param>
        private void Arpeggio(List<Action> jobs, float level, int every, int transpose, float bright)
        {
            for (int b = 0; b < Bars; b++)
            {
                int bar = b;
                jobs.Add(() =>
                {
                    int[] chord = Chords[bar / ChordBars];
                    for (int step = 0; step < StepsPerBar; step += every)
                    {
                        int place = bar * StepsPerBar + step;
                        int shape = ArpeggioShape[place / every % ArpeggioShape.Length];
                        int note = chord[shape % chord.Length] + 12 * (shape / chord.Length) + transpose;
                        float accent = level * ((place & 3) == 0 ? 1f : 0.78f);
                        float pan = 0.35f * MathF.Sin(place * (Dsp.Tau / 32f));
                        float[] pluck = PluckOf(note, bright);
                        int first = place * Step;
                        for (int i = 0; i < pluck.Length; i++)
                        {
                            int at = (first + i) % Length;
                            float value = pluck[i] * accent;
                            _left[at] += value * (1f - pan);
                            _right[at] += value * (1f + pan);
                            _echo[at] += value * 0.42f;
                            _hall[at] += value * 0.25f;
                        }
                    }
                });
            }
        }

        private float[] PluckOf(int note, float bright)
        {
            if (_plucks.TryGetValue(note, out float[] samples))
                return samples;

            samples = new float[(int)(0.42f * Rate)];
            float frequency = Dsp.Note(note);
            float stepA = frequency * 1.004f / Rate, stepB = frequency * 0.996f / Rate, a = 0f, b = 0.45f;
            var tone = new Filter(1000f, 1.3f, Rate);
            for (int i = 0; i < samples.Length; i++)
            {
                float t = i / (float)Rate;
                if ((i & 15) == 0) tone.Set(frequency * 1.5f + 5200f * bright * MathF.Exp(-t / 0.055f), 1.3f, Rate);
                tone.Process((Dsp.Saw(a, stepA) + Dsp.Saw(b, stepB)) * 0.5f);
                samples[i] = tone.Low * Math.Min(1f, i / 40f) * MathF.Exp(-t / 0.11f);
                a += stepA; if (a >= 1f) a -= 1f;
                b += stepB; if (b >= 1f) b -= 1f;
            }
            Dsp.FadeEnds(samples, 0, Rate / 50);
            _plucks[note] = samples;
            return samples;
        }

        /// <summary>Wide brass chords: one held at each change, two short ones to push on.</summary>
        private void Brass(List<Action> jobs)
        {
            for (int c = 0; c < Chords.Length; c++)
            {
                int chord = c;
                jobs.Add(() =>
                {
                    int first = chord * ChordLength;
                    for (int n = 1; n < Chords[chord].Length; n++)
                    {
                        BrassNote(first, Chords[chord][n], 6 * Step, 0.10f, n);
                        BrassNote(first + 22 * Step, Chords[chord][n], (int)(1.6f * Step), 0.085f, n);
                        BrassNote(first + 28 * Step, Chords[chord][n], (int)(1.6f * Step), 0.085f, n);
                    }
                });
            }
        }

        private void BrassNote(int first, int note, int length, float level, int voice)
        {
            float frequency = Dsp.Note(note);
            float a = 0.13f * voice, b = 0.5f, c = 0.8f;
            float stepA = frequency / Rate, stepB = frequency * 1.007f / Rate, stepC = frequency * 0.993f / Rate;
            var toneLeft = new Filter(600f, 1.1f, Rate);
            var toneRight = new Filter(600f, 1.1f, Rate);
            int count = length + Rate / 6;
            for (int i = 0; i < count; i++)
            {
                float t = i / (float)Rate;
                if ((i & 31) == 0)
                {
                    float cutoff = 500f + 3200f * Dsp.Smooth(0f, 0.05f, t) * MathF.Exp(-t / 0.3f);
                    toneLeft.Set(cutoff, 1.1f, Rate);
                    toneRight.Set(cutoff, 1.1f, Rate);
                }
                float middle = Dsp.Saw(a, stepA);
                toneLeft.Process(middle + Dsp.Saw(b, stepB));
                toneRight.Process(middle + Dsp.Saw(c, stepC));
                float envelope = Math.Min(1f, t / 0.012f) * level;
                if (i > length) envelope *= 1f - Dsp.Smooth(length, count, i);
                int at = (first + i) % Length;
                float left = toneLeft.Low * envelope, right = toneRight.Low * envelope;
                _left[at] += left;
                _right[at] += right;
                _hall[at] += (left + right) * 0.3f;
                a += stepA; if (a >= 1f) a -= 1f;
                b += stepB; if (b >= 1f) b -= 1f;
                c += stepC; if (c >= 1f) c -= 1f;
            }
        }

        // =====================================================================
        // Space
        // =====================================================================

        private delegate void SampleStep(int sample, bool write);

        /// <summary>
        /// Adds jobs that walk once around the loop, after a run-up through its
        /// end that settles filters and tails as if the loop had always played.
        /// </summary>
        private static void Around(List<Action> jobs, int runUp, SampleStep step)
        {
            for (int start = -runUp; start < Length; start += Chunk)
            {
                int from = start, to = Math.Min(start + Chunk, Length);
                jobs.Add(() =>
                {
                    for (int i = from; i < to; i++)
                        step(i < 0 ? i + Length : i, i >= 0);
                });
            }
        }

        private void Finish(List<Action> jobs, string name, float loudness, float hallSeconds)
        {
            Echo(jobs);
            Hall(jobs, hallSeconds);

            double energy = 0;
            Around(jobs, 0, (i, write) => energy += _left[i] * _left[i] + _right[i] * _right[i]);
            float gain = 0f;
            jobs.Add(() => gain = loudness / (float)Math.Sqrt(energy / (2 * Length) + 1e-12));
            Around(jobs, 0, (i, write) =>
            {
                _mix[2 * i] = Dsp.Limit(_left[i] * gain, 0.95f);
                _mix[2 * i + 1] = Dsp.Limit(_right[i] * gain, 0.95f);
            });
            jobs.Add(() => Result = new SynthClip(name, Rate, 2, _mix));
        }

        /// <summary>Echo on the dotted eighth, bouncing from side to side.</summary>
        private void Echo(List<Action> jobs)
        {
            const int Delay = 3 * Step;
            const float Feedback = 0.42f;
            var near = new float[Delay];
            var far = new float[Delay];
            float softNear = 0f, softFar = 0f;
            int at = 0;
            Around(jobs, Delay * 8, (i, write) =>
            {
                float left = near[at], right = far[at];
                softNear += 0.35f * (left - softNear);
                softFar += 0.35f * (right - softFar);
                near[at] = _echo[i] + softFar * Feedback;
                far[at] = softNear * Feedback * 1.6f;
                if (++at == Delay) at = 0;
                if (!write) return;
                _left[i] += left * 0.75f;
                _right[i] += right * 0.75f;
                _hall[i] += (left + right) * 0.12f;
            });
        }

        /// <summary>A hall: eight delay lines feeding each other, losing their top end as they ring.</summary>
        private void Hall(List<Action> jobs, float seconds)
        {
            int[] lengths = { 1031, 1327, 1523, 1871, 2053, 2311, 2677, 2969 };
            const int PreDelay = Rate / 50;
            var lines = new float[lengths.Length][];
            var gains = new float[lengths.Length];
            for (int n = 0; n < lengths.Length; n++)
            {
                lines[n] = new float[lengths[n]];
                gains[n] = MathF.Pow(10f, -3f * lengths[n] / (seconds * Rate));
            }
            var at = new int[lengths.Length];
            var soft = new float[lengths.Length];
            var rumble = new Filter(180f, 0.7f, Rate);

            Around(jobs, (int)(Math.Min(seconds, 4f) * Rate), (i, write) =>
            {
                int source = i - PreDelay;
                if (source < 0) source += Length;
                rumble.Process(_hall[source]);
                float input = rumble.High;

                float sum = 0f;
                for (int n = 0; n < lines.Length; n++)
                {
                    soft[n] += 0.55f * (lines[n][at[n]] - soft[n]);
                    sum += soft[n];
                }
                float left = 0f, right = 0f;
                for (int n = 0; n < lines.Length; n++)
                {
                    float value = soft[n];
                    if ((n & 1) == 0) left += (n & 2) == 0 ? value : -value;
                    else right += (n & 2) == 0 ? value : -value;
                    lines[n][at[n]] = input + (value - sum * 0.25f) * gains[n];
                    if (++at[n] == lengths[n]) at[n] = 0;
                }
                if (!write) return;
                _left[i] += left * 0.32f;
                _right[i] += right * 0.32f;
            });
        }
    }
}
