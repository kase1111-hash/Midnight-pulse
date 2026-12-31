// ============================================================================
// Nightflow - Synthesized Clip
// Sample data the synth hands to the audio engine
// ============================================================================

namespace Nightflow.Audio.Synth
{
    /// <summary>
    /// A finished sound: plain samples, no engine objects, so it can be rendered
    /// and measured in tests. Channels are interleaved, as AudioClip.SetData
    /// expects them.
    /// </summary>
    public sealed class SynthClip
    {
        public readonly string Name;
        public readonly int SampleRate;
        public readonly int Channels;
        public readonly float[] Samples;

        public SynthClip(string name, int sampleRate, int channels, float[] samples)
        {
            Name = name;
            SampleRate = sampleRate;
            Channels = channels;
            Samples = samples;
        }

        /// <summary>Length in samples per channel.</summary>
        public int Frames => Samples.Length / Channels;

        /// <summary>Length in seconds.</summary>
        public float Seconds => (float)Frames / SampleRate;
    }
}
