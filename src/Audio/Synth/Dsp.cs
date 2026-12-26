// ============================================================================
// Nightflow - Synth Building Blocks
// Noise, filters, envelopes and loop helpers shared by every generated sound
// ============================================================================

using System;

namespace Nightflow.Audio.Synth
{
    /// <summary>
    /// Repeatable random numbers: the same seed always gives the same sound.
    /// </summary>
    internal struct Noise
    {
        private uint _state;

        public Noise(uint seed)
        {
            _state = seed * 2654435769u + 1u;
            if (_state == 0u) _state = 1u;
        }

        /// <summary>White noise in [-1, 1].</summary>
        public float White()
        {
            _state ^= _state << 13;
            _state ^= _state >> 17;
            _state ^= _state << 5;
            return (int)_state * (1f / 2147483648f);
        }

        /// <summary>Uniform in [0, 1].</summary>
        public float Unit() => White() * 0.5f + 0.5f;

        public float Range(float min, float max) => min + (max - min) * Unit();
    }

    /// <summary>
    /// Pink noise: equal energy per octave, the raw material of wind and road noise.
    /// </summary>
    internal struct PinkNoise
    {
        private Noise _white;
        private float _b0, _b1, _b2;

        public PinkNoise(uint seed)
        {
            _white = new Noise(seed);
            _b0 = _b1 = _b2 = 0f;
        }

        public float Next()
        {
            // Paul Kellet's economy filter
            float white = _white.White();
            _b0 = 0.99765f * _b0 + white * 0.0990460f;
            _b1 = 0.96300f * _b1 + white * 0.2965164f;
            _b2 = 0.57000f * _b2 + white * 1.0526913f;
            return (_b0 + _b1 + _b2 + white * 0.1848f) * 0.25f;
        }
    }

    /// <summary>
    /// State variable filter (trapezoidal), stable while its cutoff is swept.
    /// </summary>
    internal struct Filter
    {
        private float _k, _a1, _a2, _a3;
        private float _s1, _s2;

        public float Low;
        /// <summary>Band pass with unity gain at the centre.</summary>
        public float Band;
        public float High;

        public Filter(float frequency, float q, float sampleRate) : this()
        {
            Set(frequency, q, sampleRate);
        }

        public void Set(float frequency, float q, float sampleRate)
        {
            float g = MathF.Tan(MathF.PI * Math.Min(frequency / sampleRate, 0.49f));
            _k = 1f / q;
            _a1 = 1f / (1f + g * (g + _k));
            _a2 = g * _a1;
            _a3 = g * _a2;
        }

        public void Process(float input)
        {
            float v3 = input - _s2;
            float v1 = _a1 * _s1 + _a2 * v3;
            float v2 = _s2 + _a2 * _s1 + _a3 * v3;
            _s1 = 2f * v1 - _s1;
            _s2 = 2f * v2 - _s2;
            Low = v2;
            Band = _k * v1;
            High = input - _k * v1 - v2;
        }
    }

    /// <summary>
    /// Slow random wander between -1 and 1 that repeats after a whole number of
    /// steps, so what it modulates still loops.
    /// </summary>
    internal readonly struct Wander
    {
        private readonly float[] _points;
        private readonly float _step;

        public Wander(int length, int points, uint seed)
        {
            var noise = new Noise(seed);
            _points = new float[Math.Max(points, 2)];
            for (int i = 0; i < _points.Length; i++) _points[i] = noise.White();
            _step = _points.Length / (float)length;
        }

        public float At(int sample)
        {
            float x = sample * _step;
            int i = (int)x;
            float t = x - i;
            t = t * t * (3f - 2f * t);
            float a = _points[i % _points.Length], b = _points[(i + 1) % _points.Length];
            return a + (b - a) * t;
        }
    }

    /// <summary>
    /// One turn of a periodic tone, drawn once and then read at any speed. For
    /// tones of many sines that sound for seconds.
    /// </summary>
    internal readonly struct WaveTable
    {
        private const int Size = 2048;
        private readonly float[] _samples;

        /// <param name="tone">Value at an angle between 0 and tau.</param>
        public WaveTable(Func<float, float> tone)
        {
            _samples = new float[Size + 1];
            for (int i = 0; i <= Size; i++) _samples[i] = tone(i * (Dsp.Tau / Size));
        }

        /// <param name="phase">Place in the turn, from 0 to below 1.</param>
        public float At(float phase)
        {
            float x = phase * Size;
            int i = (int)x;
            if (i >= Size) return _samples[0];
            float a = _samples[i];
            return a + (_samples[i + 1] - a) * (x - i);
        }
    }

    internal static class Dsp
    {
        public const float Tau = 2f * MathF.PI;

        /// <summary>Frequency of a MIDI note (69 = A4 = 440 Hz).</summary>
        public static float Note(float midi) => 440f * MathF.Pow(2f, (midi - 69f) / 12f);

        public static float Lerp(float a, float b, float t) => a + (b - a) * t;

        public static float Clamp01(float x) => x < 0f ? 0f : x > 1f ? 1f : x;

        /// <summary>Smooth 0 to 1 between two edges.</summary>
        public static float Smooth(float edge0, float edge1, float x)
        {
            float t = Clamp01((x - edge0) / (edge1 - edge0));
            return t * t * (3f - 2f * t);
        }

        /// <summary>Saturation that leaves quiet signals alone.</summary>
        public static float Drive(float x)
        {
            // Close to tanh, at a fraction of its price
            if (x > 3f) return 1f;
            if (x < -3f) return -1f;
            float square = x * x;
            return x * (27f + square) / (27f + 9f * square);
        }

        /// <summary>
        /// Corrects a saw at its jump (polyBLEP), which removes most aliasing.
        /// Phase and step are in cycles.
        /// </summary>
        public static float Saw(float phase, float step)
        {
            float value = 2f * phase - 1f;
            if (phase < step)
            {
                float t = phase / step;
                value -= t + t - t * t - 1f;
            }
            else if (phase > 1f - step)
            {
                float t = (phase - 1f) / step;
                value -= t * t + t + t + 1f;
            }
            return value;
        }

        /// <summary>
        /// Turns a take of noise into a seamless loop: the samples past the loop
        /// end fade into its beginning. The take needs length + fade samples.
        /// </summary>
        public static float[] Loop(float[] take, int length)
        {
            int fade = take.Length - length;
            var loop = new float[length];
            Array.Copy(take, loop, length);
            for (int i = 0; i < fade; i++)
            {
                float angle = (i + 0.5f) / fade * MathF.PI * 0.5f;
                loop[i] = take[i] * MathF.Sin(angle) + take[length + i] * MathF.Cos(angle);
            }
            return loop;
        }

        /// <summary>Fades the ends of a one-shot so it never clicks.</summary>
        public static void FadeEnds(float[] samples, int fadeIn, int fadeOut)
        {
            for (int i = 0; i < fadeIn && i < samples.Length; i++)
                samples[i] *= i / (float)fadeIn;
            for (int i = 0; i < fadeOut && i < samples.Length; i++)
                samples[samples.Length - 1 - i] *= i / (float)fadeOut;
        }

        /// <summary>Removes the average, which would only eat headroom.</summary>
        public static void RemoveOffset(float[] samples)
        {
            double sum = 0;
            for (int i = 0; i < samples.Length; i++) sum += samples[i];
            float mean = (float)(sum / samples.Length);
            for (int i = 0; i < samples.Length; i++) samples[i] -= mean;
        }

        /// <summary>
        /// Scales to a loudness (RMS), then rounds off what still pokes above
        /// the peak limit.
        /// </summary>
        public static float[] Level(float[] samples, float rms, float peak = 0.9f)
        {
            double sum = 0;
            for (int i = 0; i < samples.Length; i++) sum += samples[i] * samples[i];
            float gain = rms / (float)Math.Sqrt(sum / samples.Length + 1e-12);

            for (int i = 0; i < samples.Length; i++) samples[i] = Limit(samples[i] * gain, peak);
            return samples;
        }

        /// <summary>Linear up to a knee, then bent so that nothing passes the peak.</summary>
        public static float Limit(float x, float peak)
        {
            float knee = peak * 0.7f, room = peak - knee;
            float size = Math.Abs(x);
            return size <= knee ? x : Math.Sign(x) * (knee + room * MathF.Tanh((size - knee) / room));
        }

        /// <summary>Scales a one-shot to a peak.</summary>
        public static float[] Peak(float[] samples, float peak)
        {
            float max = 1e-9f;
            for (int i = 0; i < samples.Length; i++) max = Math.Max(max, Math.Abs(samples[i]));
            float gain = peak / max;
            for (int i = 0; i < samples.Length; i++) samples[i] *= gain;
            return samples;
        }
    }
}
