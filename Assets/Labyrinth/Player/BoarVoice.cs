using System;
using System.Collections.Generic;
using Labyrinth.Art;
using Labyrinth.Audio;
using Labyrinth.Contracts;

namespace Labyrinth.Player
{
    // A short breath as a resting boar raises its head to listen. Only a
    // heard call leaves Hold. A grazing turn or a lone step cannot voice it.
    internal sealed class BoarVoice
    {
        readonly WildBatch bodies;
        readonly Action<SoundContact> emit;
        ulong heard;

        public BoarVoice(WildBatch bodies, Action<SoundContact> emit)
        {
            this.bodies = bodies;
            this.emit = emit;
        }

        public void Observe(ulong prior, IReadOnlyList<WildEncounter> before,
                            ulong tick, int clock, IReadOnlyList<WildEncounter> after)
        {
            // Use adjacent observations, including on a late join. Repeating
            // a picture or catching up across a long gap cannot start a call.
            if (tick <= prior || heard >= tick) return;
            heard = tick;
            if (tick - prior > 8) return;
            const int raised = 28; // 28/31 of the lift, just before the peak
            int j = 0, voiced = -1;
            for (int i = 0; i < after.Count; ++i)
            {
                var e = after[i];
                if (e.Hold == 0 || e.Lift < raised || e.Range == voiced) continue;
                while (j < before.Count && before[j].Key < e.Key) ++j;
                // Require an observed rise. A first snapshot with an already
                // raised head tells us nothing about when it rose.
                if (j == before.Count || before[j].Key != e.Key || before[j].Lift >= raised) continue;
                if (!bodies.WakingBoar(e, clock, (float)(tick / (double)Rules.Hz), out var nose)) continue;
                // Simultaneous responses in one bed have a single lead voice.
                voiced = e.Range;
                emit(SoundContact.Grunt(new Point(nose.X, nose.Z), nose.Y, tick << 32 | (uint)e.Key));
            }
        }
    }
}
