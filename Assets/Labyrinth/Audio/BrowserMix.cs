using System;

namespace Labyrinth.Audio
{
    // One game-thread producer. Web Audio consumes immutable stereo buffers
    // against its own clock and resamples from the contact library's rate.
    internal sealed class BrowserMix
    {
        internal const int Rate = ContactTimbres.Rate;
        const int Block = Rate / 50; // 20 ms
        internal const int MaxFrames = 12 * Block;
        readonly float[][] blocks = new float[MaxFrames / Block][];
        readonly ulong seed;
        readonly ContactTimbres timbres;
        AudioPatch patch;
        long cursor;
        double target;
        int count, dropped;

        internal BrowserMix(ulong seed, ContactTimbres timbres)
        {
            this.seed = seed;
            this.timbres = timbres;
        }

        internal int Dropped => dropped + (patch?.Dropped ?? 0);

        internal void Pause()
        {
            dropped = Dropped;
            patch = null;
            count = 0;
            cursor = 0;
            target = 0;
        }

        internal void Begin(in AcousticScene scene, double lead, double elapsed)
        {
            // A hidden page may resume without a single intervening game
            // frame. Invalidate its voices, future arrivals and queued hits.
            if (lead < 0)
            {
                Pause();
                if (lead != -2) return;
                lead = 0;
            }
            patch ??= new AudioPatch(Rate, seed, timbres);
            patch.Publish(scene);
            // Follow a slow display with one interval of lookahead. Decay
            // towards a short interactive buffer as frame times improve.
            target = Math.Min(.22, Math.Max(.045, Math.Max(target * .94, elapsed + .02)));
            count = Math.Max(0, Math.Min(blocks.Length, (int)Math.Ceiling((target - lead) * Rate / Block)));
        }

        internal bool Emit(in SoundContact contact) => patch != null && patch.Emit(contact, cursor);

        internal float[] Render()
        {
            if (count == 0) return null;
            var samples = blocks[count - 1] ??= new float[count * Block * 2];
            count = 0;
            patch.Read(samples, 2, cursor);
            cursor += samples.Length / 2;
            return samples;
        }
    }
}
