using System;

namespace Labyrinth.Audio
{
    // One game-thread producer. Web Audio consumes immutable stereo buffers
    // against its own clock and resamples from the contact library's rate.
    internal sealed class BrowserMix
    {
        internal const int Rate = ContactTimbres.Rate;
        const int Block = Rate / 50; // 20 ms
        internal const int MaxFrames = 2 * Rate;
        // Ordinary playback needs at most a quarter second. Allocate the
        // larger reserve only if the display actually falls behind.
        float[] stereo = new float[2 * 12 * Block];
        readonly ulong seed;
        readonly ContactTimbres timbres;
        readonly int[] onsets = new int[SoundMix.MaxArrivals];
        AudioPatch patch;
        long cursor;
        double target, previous, jitter, lateWindow, reserve, hold;
        double intermittent, expires, uneven, blocked;
        int count, dropped, retained, replace, inserted;
        bool contacts, isolated;

        internal BrowserMix(ulong seed, ContactTimbres timbres)
        {
            this.seed = seed;
            this.timbres = timbres;
        }

        internal int Dropped => dropped + (patch?.Dropped ?? 0);
        // Before the first new arrival, even the propagation delay is
        // identical to what is already playing on the browser's clock.
        internal int Unchanged(int overlap) => inserted == 0 ? overlap : onsets[0];

        internal void Pause()
        {
            dropped = Dropped;
            patch = null;
            count = retained = replace = inserted = 0;
            contacts = isolated = false;
            cursor = 0;
            target = previous = jitter = lateWindow = reserve = hold = 0;
            intermittent = expires = uneven = blocked = 0;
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
            // A busy display can miss several callbacks before any single
            // interval crosses 50 ms. Track variation when consecutive frames
            // consume more than one block. Bound each observation so a single
            // cadence change cannot trigger the reserve. Stable displays keep
            // one-frame lookahead and long stalls still use the larger budget.
            jitter = Math.Min(previous, elapsed) > .020
                ? .85 * jitter + .15 * Math.Min(.003, Math.Abs(elapsed - previous))
                : 0;
            double forecast = elapsed > .05 ? 3 * elapsed : elapsed;
            if (jitter > .0005) forecast = Math.Max(forecast, Math.Min(.2, 5 * elapsed));
            // GPU stalls can recur after dozens of smooth callbacks. Hold
            // a replaceable bed for a little under a second after a stall
            // or two late frames close together. An isolated change to a
            // steady 30 Hz display still uses the regular short queue.
            lateWindow -= elapsed;
            bool slipped = previous > 0 && elapsed - previous > .004;
            bool late = slipped && elapsed > .025;
            // After a large block the next one may be twenty seconds
            // away. Remember it, but only fill the longer reserve when
            // the display is struggling again. Leave smooth frames alone.
            blocked = elapsed > .12 ? 24 : blocked - elapsed;
            if ((hold -= elapsed) <= 0) reserve = 0;
            if (elapsed > .05 || jitter > .0005 || late && lateWindow > 0)
            {
                hold = .8;
                reserve = Math.Max(reserve, blocked > 0 ? .32 : .16);
            }
            if (late) lateWindow = .2;
            // A fast display can stop for a single callback several seconds
            // apart. Recognise it by the two good intervals on either side.
            // A change to a steady lower refresh rate doesn't qualify.
            if ((expires -= elapsed) <= 0) intermittent = 0;
            uneven -= elapsed;
            if (isolated && elapsed < .023)
            {
                // The 128-sample clock can report just 24 ms before a
                // missed display callback. Don't extend a much longer
                // forecast every time a small slip repeats.
                uneven = 6;
                if (previous > .025)
                {
                    intermittent = Math.Max(intermittent, Math.Clamp(1.5 * previous, .068, .16));
                    expires = 12;
                }
            }
            isolated = slipped && elapsed > .022 && previous < .023;
            if (uneven > 0) forecast = Math.Max(forecast, .086);
            forecast = Math.Max(forecast, Math.Max(reserve, intermittent));
            previous = elapsed;
            double decay = elapsed > .12 ? .985 : 1 - Math.Min(.05, 2 * elapsed);
            target = Math.Min((MaxFrames - Block) / (double)Rate,
                Math.Max(.045, Math.Max(target * decay, forecast + .02)));
            contacts = false;
            Refresh(lead);
        }

        // The display can stall between the scene update and submission.
        // Keep the forecast, but place this batch against what is still queued.
        internal void Refresh(double lead)
        {
            if (patch == null) return;
            if (lead < 0) { Pause(); return; }
            count = Math.Max(0, (int)Math.Ceiling((target - lead) * Rate / Block)) * Block;
            // A contact can enter the replaceable tail early when the
            // display is only slightly uneven. Keep the larger safety
            // margin while the longer callbacks are still arriving.
            double safe = .060;
            if (reserve == 0 && previous < .023)
            {
                if (uneven > 0 && intermittent < .11) safe = .032;
                else if (intermittent > 0) safe = .040;
            }
            replace = Math.Min(retained, Math.Max(0, (int)Math.Floor((lead - safe) * Rate / Block)) * Block);
        }

        internal bool Emit(in SoundContact contact)
        {
            if (patch == null || !patch.Emit(contact, cursor)) return false;
            contacts |= contact.Energy > 0;
            return true;
        }

        internal float[] Render(out int frames, out int overlap)
        {
            frames = overlap = 0;
            if (count == 0 && !(contacts && replace > 0)) return null;
            inserted = 0;
            int keep = Math.Min(replace, MaxFrames - count);
            if (2 * (keep + count) > stereo.Length) Array.Resize(ref stereo, 2 * MaxFrames);
            if (keep > 0)
            {
                Array.Copy(stereo, 2 * (retained - keep), stereo, 0, 2 * keep);
                if (contacts) inserted = patch.InsertContacts(stereo.AsSpan(0, 2 * keep), cursor - keep, onsets);
            }
            if (count > 0) patch.Read(stereo.AsSpan(2 * keep, 2 * count), 2, cursor);
            cursor += count;
            retained = frames = keep + count;
            overlap = keep;
            count = 0;
            contacts = false;
            return stereo;
        }

        internal void Submitted(int result)
        {
            if (result <= 0) { Pause(); return; }
            // If even the final mix/copy ran late, count only attacks whose
            // onset actually fell in the prefix that Web Audio discarded.
            int skipped = result - 1;
            for (int i = 0; i < inserted && onsets[i] < skipped; ++i) ++dropped;
            inserted = 0;
        }
    }
}
