// ============================================================================
// Nightflow - Ambient Sounds
// The road at night, far traffic and tunnels
// ============================================================================

using System;

namespace Nightflow.Audio.Synth
{
    /// <summary>Background loops: quiet, broad and without anything to count.</summary>
    public static class AmbientSounds
    {
        private const int Rate = 32000;

        /// <summary>Open night air.</summary>
        public static SynthClip OpenRoad()
        {
            const int Length = Rate * 8, Fade = Rate;
            var take = new float[Length + Fade];
            var pink = new PinkNoise(71);
            var low = new Filter(170f, 0.6f, Rate);
            var air = new Filter(1100f, 0.5f, Rate);
            var breeze = new Wander(Length, 7, 72);
            for (int i = 0; i < take.Length; i++)
            {
                float x = pink.Next();
                low.Process(x);
                air.Process(x);
                take[i] = low.Low * 1.2f + air.Band * (0.35f + 0.15f * breeze.At(i % Length));
            }
            return new SynthClip("Ambient_Open_Road", Rate, 1, Dsp.Level(Dsp.Loop(take, Length), 0.1f));
        }

        /// <summary>The motorway hum of a city beyond the barrier.</summary>
        public static SynthClip DistantTraffic()
        {
            const int Length = Rate * 9, Fade = Rate;
            var take = new float[Length + Fade];
            var pink = new PinkNoise(81);
            var hum = new Filter(240f, 0.8f, Rate);
            var wash = new Filter(620f, 0.7f, Rate);
            var cars = new Wander(Length, 11, 82);
            for (int i = 0; i < take.Length; i++)
            {
                float swell = 0.7f + 0.3f * cars.At(i % Length);
                float x = pink.Next();
                hum.Process(x);
                wash.Process(x);
                take[i] = hum.Band * 1.4f + wash.Band * 0.7f * swell * swell;
            }
            return new SynthClip("Ambient_Distant_Traffic", Rate, 1, Dsp.Level(Dsp.Loop(take, Length), 0.1f));
        }

        /// <summary>A tube of concrete humming with everything that is in it.</summary>
        public static SynthClip Tunnel()
        {
            const int Length = Rate * 6, Fade = Rate;
            var take = new float[Length + Fade];
            var pink = new PinkNoise(91);
            float[] notes = { 58f, 87f, 121f, 178f, 262f, 410f };
            float[] levels = { 1.2f, 1.3f, 1f, 0.8f, 0.5f, 0.35f };
            var modes = new Filter[notes.Length];
            for (int m = 0; m < notes.Length; m++) modes[m] = new Filter(notes[m], 7f, Rate);
            var wash = new Filter(900f, 0.5f, Rate);
            var swell = new Wander(Length, 9, 92);
            for (int i = 0; i < take.Length; i++)
            {
                float x = pink.Next();
                float sum = 0f;
                for (int m = 0; m < modes.Length; m++)
                {
                    modes[m].Process(x);
                    sum += modes[m].Band * levels[m];
                }
                wash.Process(x);
                take[i] = sum * 1.6f + wash.Band * (0.4f + 0.12f * swell.At(i % Length));
            }
            return new SynthClip("Ambient_Tunnel", Rate, 1, Dsp.Level(Dsp.Loop(take, Length), 0.13f));
        }
    }
}
