using System;

namespace Labyrinth.Audio
{
    // Resolve names and detach the mono PCM from the loader before starting the bus.
    // Every voice, including those on a replacement device, shares this snapshot.
    public sealed class ContactTimbres
    {
        internal const int Rate = 48000;
        readonly Strike[] feet = new Strike[(int)Footing.Water + 1];
        readonly Strike[] impacts = new Strike[(int)Cue.Thrust + 1];

        public ContactTimbres(Func<string, (int Rate, short[] Mono)> read)
        {
            if (read == null) throw new ArgumentNullException(nameof(read));
            Strike Load(string name)
            {
                var (rate, mono) = read(name);
                if (rate != Rate || mono == null || mono.Length == 0 || mono.Length > 8 * Rate)
                    throw new ArgumentException("Invalid 48 kHz contact " + name);
                return new Strike(mono);
            }

            feet[(int)Footing.Earth] = Load("earth");
            feet[(int)Footing.Timber] = Load("timber");
            feet[(int)Footing.Stone] = Load("stone");
            feet[(int)Footing.Grass] = Load("grass");
            feet[(int)Footing.Water] = Load("water");
            impacts[(int)Cue.Bell] = Load("bell");
            impacts[(int)Cue.Wheel] = Load("wheel");
            impacts[(int)Cue.Mechanism] = Load("mechanism");
            impacts[(int)Cue.Latch] = Load("latch");
            impacts[(int)Cue.Lift] = Load("lift");
            impacts[(int)Cue.Discovery] = Load("discovery");
            impacts[(int)Cue.Bank] = Load("bank");
            impacts[(int)Cue.Thrust] = new Strike(feet[(int)Footing.Timber], impacts[(int)Cue.Lift]);
        }

        internal Strike Select(in SoundContact hit) =>
            hit.Kind == Cue.Foot ? feet[(int)hit.Surface] :
            hit.Kind > Cue.Thrust ? null : impacts[(int)hit.Kind];

        internal sealed class Strike
        {
            readonly float[] samples;
            internal int Length => samples.Length - 1;

            internal Strike(short[] mono)
            {
                // The recording averages two centred ears at zero distance. Undo
                // that gain and one-pole filter once. The envelope is in the PCM.
                float scale = 1 / (short.MaxValue * MathF.Sqrt(0.5f));
                float shade = ContactVoice.AirFilter(Rate, 0, 0, 0);
                float previous = 0;
                samples = new float[mono.Length + 1]; // Interpolate the last frame into silence.
                for (int i = 0; i < mono.Length; ++i)
                {
                    float current = mono[i] * scale;
                    samples[i] = previous + (current - previous) / shade;
                    previous = current;
                }
            }

            // One short voice from the wood transient and the low knock of a
            // load. Fade the shaft before the recorded toe roll at 62 ms.
            internal Strike(Strike wood, Strike load)
            {
                int frames = Math.Min(Rate * 140 / 1000, Math.Min(wood.Length, load.Length));
                samples = new float[frames + 1];
                for (int i = 0; i < frames; ++i)
                {
                    float shaft = MathF.Max(0, 1 - i * 20f / Rate);
                    float body = 1 - i / (float)frames;
                    samples[i] = 0.82f * shaft * wood.samples[i] + body * load.samples[i];
                }
            }

            internal float At(double position)
            {
                int i = (int)position;
                return samples[i] + (float)(position - i) * (samples[i + 1] - samples[i]);
            }
        }
    }
}
