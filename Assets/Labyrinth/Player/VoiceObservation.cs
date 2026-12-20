using System;
using System.Collections.Generic;
using Labyrinth.Audio;
using Labyrinth.Contracts;

namespace Labyrinth.Player
{
    // One value per resident. A greeting starts on the same confirmed event
    // heard by the mixer. No camera test, greeting pose or proximity triggers it.
    internal struct VoiceObservation
    {
        uint run;
        PlayContact last;

        public float Observe(PlaySnapshot view, in ActorPose resident, double seconds,
                             IReadOnlyList<PlayContact> contacts)
        {
            if (run != view.Run) { run = view.Run; last = default; }
            for (int i = 0; i < contacts.Count; ++i)
            {
                var c = contacts[i];
                if (c.Kind != ContactKind.Voice || c.Source != resident.Id ||
                    c.Sequence <= last.Sequence || c.Tick > view.Tick) continue;
                // Crew seats and resident IDs overlap. Compare the two real
                // source positions. Village calls use ground height and direct
                // answers use mouth height. Crew calls originate at 1.50 m.
                if ((uint)c.Source < (uint)view.Crew.Count)
                {
                    var sailor = view.Crew[c.Source];
                    if (sailor.Online)
                    {
                        float dy = c.Y - resident.Body.Bottom;
                        float voice = MathF.Min(MathF.Abs(dy), MathF.Abs(dy - 1.4f));
                        float crew = c.Y - sailor.Y - 1.5f;
                        if ((c.At - sailor.Position).Squared + crew * crew <=
                            (c.At - resident.Body.At).Squared + voice * voice) continue;
                    }
                }
                last = c;
            }
            if (last.Kind != ContactKind.Voice || last.Source != resident.Id) return 0;
            float elapsed = (float)(seconds - last.Tick / (double)Rules.Hz);
            return last.Loudness * CallShape.At(elapsed);
        }
    }
}
