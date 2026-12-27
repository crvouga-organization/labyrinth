using System;
using Labyrinth.Audio;
using Labyrinth.Contracts;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        static void CheckBrowserMix(ContactTimbres timbres)
        {
            const ulong seed = 71;
            var browser = new BrowserMix(seed, timbres);
            var desktop = new AudioPatch(MixRate, seed, timbres);
            var scene = new AcousticScene(default, 1.5f, .1f, new Point(3, 1), .3f, .4f, .8f);
            var bell = new SoundContact(Cue.Bell, new Point(2, 0), 1, id: 19);
            var thrust = new SoundContact(Cue.Thrust, new Point(-2, 0), Outfitter.HunterShoulder, 0.6f, 20);
            browser.Begin(scene, -1, 1);
            Require(!browser.Emit(bell) && browser.Render(out _, out _) == null, "sound before browser activation");
            long frame = 0;
            double lead = 0, peak = 0;
            int idle = 0;
            for (int i = 0; i < 130; ++i)
            {
                double elapsed = i < 30 ? 1d / 120 : i < 60 ? 1d / 30 : i < 105 ? 1d / 60 : .05;
                lead = Math.Max(0, lead - elapsed);
                browser.Begin(scene, lead, elapsed);
                desktop.Publish(scene);
                if (i % 13 == 0)
                {
                    var contact = i % 26 == 0 ? bell : thrust;
                    Require(browser.Emit(contact) && desktop.Emit(contact, frame), "missed browser contact");
                }
                float[] stereo = browser.Render(out int frames, out int replace);
                Require(browser.Render(out _, out _) == null, "duplicate browser block");
                if (stereo == null) { ++idle; continue; }
                var expected = new float[frames * 2];
                desktop.Read(expected, 2, frame);
                Require(replace == 0 && stereo.AsSpan(0, expected.Length).SequenceEqual(expected) &&
                    Power(expected) > 0 && Power(expected, 1) > 0, $"browser mix differs from live DSP at {i}");
                frame += frames;
                lead += frames / (double)MixRate;
                peak = Math.Max(lead, peak);
                Require(lead < .090001 && (i < 105 ? lead < .075 : lead >= .05),
                    "unbounded lookahead or insufficient slow-frame audio");
            }
            Require(idle > 0 && browser.Dropped == 0, "browser catch-up or dropped events");

            // The focus change can occur entirely between display frames.
            // Neither future attacks nor already ringing voices may survive.
            browser.Pause();
            browser.Begin(scene, .060, .016);
            Require(browser.Emit(bell) && browser.Render(out _, out _) == null, "queued contact ignored audio clock");
            browser.Begin(default, -2, .016);
            var quiet = browser.Render(out int quietFrames, out int quietOverlap);
            Require(quietOverlap == 0 && quiet.AsSpan(0, quietFrames * 2).SequenceEqual(new float[quietFrames * 2]),
                "browser replayed a hidden contact");
            browser.Begin(default, 0, .016);
            Require(browser.Emit(bell), "unmute omitted first contact");
            float[] resumed = browser.Render(out int resumeFrames, out _);
            var clip = resumed[..(resumeFrames * 2)];
            Require(ReferenceEquals(resumed, quiet) && Power(clip, 1) > Power(clip),
                "browser stereo panning or reusable storage");
            Console.WriteLine($"Browser audio matched {frame} DSP frames, peak mixed lead {peak * 1000:F1} ms.");
            SlowBrowserAudio(timbres);
            BrowserBursts(timbres);
            MarketCadence(timbres);
            IntermittentDisplay(timbres);
            LateBrowserContacts(timbres);
        }

        static void IntermittentDisplay(ContactTimbres timbres)
        {
            // The crossing can run at 60 Hz for eight seconds between
            // isolated gaps. Measure the audio clock in 128-sample quanta.
            var browser = new BrowserMix(7, timbres);
            int clock = 0, until = 0;
            const int frame = MixRate / 60;
            void Advance(int samples, double attack = 0)
            {
                int prior = clock / 128 * 128;
                clock += samples;
                int now = clock / 128 * 128;
                double lead = Math.Max(0, until - now) / (double)MixRate;
                browser.Begin(default, lead, (now - prior) / (double)MixRate);
                if (attack > 0) Require(browser.Emit(new SoundContact(Cue.Thrust, default, 0)), "lost strike");
                browser.Render(out int count, out int overlap);
                if (attack > 0)
                {
                    double delay = lead - overlap / (double)MixRate;
                    Require(browser.Unchanged(overlap) == 0 && overlap > 0 &&
                            delay >= attack - .0001 && delay <= attack + .0201,
                        $"isolated stalls delayed the strike by {delay * 1000:F1} ms");
                }
                if (count > 0) until = Math.Max(until, now + MixRate / 200) + count - overlap;
                browser.Submitted(1);
            }
            for (int i = 0; i < 60; ++i) Advance(frame);
            Advance(11 * MixRate / 100);
            for (int i = 0; i < 480; ++i) Advance(frame, attack: i == 300 ? .040 : 0);
            Require(until - clock >= 155 * MixRate / 1000, "missed the second isolated gap");
            Advance(15 * MixRate / 100);
            for (int i = 0; i < 14 * 60; ++i) Advance(frame);
            Require(until - clock < .075 * MixRate && browser.Dropped == 0, "intermittent reserve never cleared");

            // A 24 ms callback was the only warning before a 69 ms gap
            // during the four-player market watch. Keep new attacks close.
            const int ms = MixRate / 1000;
            Advance(24 * ms);
            for (int i = 0; i < 3 * 60; ++i) Advance(frame, attack: i == 120 ? .032 : 0);
            Require(until - clock >= 90 * ms && until - clock <= 130 * ms, "brief warning went unused");
            Advance(69 * ms);

            // In the recorded walk, stalls of 202, 314 and 295 ms were
            // separated by 18 and 21 seconds. Recreate the intermittent
            // load before a repeat. Stable frames in between stay short.
            Advance(202 * ms);
            for (int i = 0; i < 18 * 60; ++i) Advance(frame);
            Require(until - clock < 75 * ms, "kept a large reserve on a smooth display");
            void Repeat(int gap)
            {
                for (int i = 0; i < 12; ++i) Advance((i % 2 == 0 ? 24 : 27) * ms);
                for (int i = 0; i < 12; ++i) Advance(21 * ms);
                Advance(frame, attack: .060);
                Require(until - clock >= (gap + 8) * ms, "recording stalled a second time without cover");
                Advance(gap * ms);
            }
            Repeat(314);
            for (int i = 0; i < 20 * 60; ++i) Advance(frame);
            Repeat(295);
            for (int i = 0; i < 25 * 60; ++i) Advance(frame);
            for (int i = 0; i < 12; ++i) Advance((i % 2 == 0 ? 24 : 27) * ms);
            Require(until - clock >= 160 * ms && until - clock <= 205 * ms && browser.Dropped == 0,
                "past stalls left a long reserve behind");
        }

        static void MarketCadence(ContactTimbres timbres)
        {
            // Rounded display intervals preceding the three silent stretches
            // in the four-seat seed 7 market recording. Display times are a
            // proxy for submission times. Compare exact and 128-frame clocks.
            int[][] runs =
            {
                new[] { 34, 38, 37, 38, 37, 38, 38, 38, 37, 38, 36, 38, 38, 37, 37, 35, 38, 38, 175 },
                new[] { 38, 39, 40, 38, 39, 39, 39, 39, 37, 39, 40, 39, 38, 39, 39, 39, 39, 120 },
                new[] { 24, 24, 25, 26, 28, 27, 26, 27, 28, 28, 28, 30, 27, 29, 27, 26, 29, 28, 27, 27, 31, 32, 30, 35, 85 },
                // Chromium on integrated graphics. A series of quick
                // callbacks between stalls must not drain the sound.
                new[] { 62, 20, 13, 21, 21, 27, 16, 11, 10, 43, 13, 10, 15,
                    17, 17, 17, 17, 17, 17, 17, 17, 17, 17, 17, 17, 17, 17,
                    17, 17, 17, 17, 17, 17, 17, 17, 17, 17, 17, 17, 17, 174 },
                new[] { 17, 17, 17, 19, 20, 20, 27, 19, 32, 19, 20, 26, 18, 17, 24, 143 }
            };
            foreach (var run in runs)
            foreach (int quantum in new[] { 1, 128 })
            {
                var browser = new BrowserMix(7, timbres);
                int clock = 0, until = 0, attack = -1;
                var step = SoundContact.Step(default, 0, Footing.Timber, 1, 0, 17);
                var output = new float[2 * BrowserMix.MaxFrames];
                // Render the same scene updates independently, then add one
                // uninterrupted strike across all replacement boundaries.
                var bed = new AudioPatch(MixRate, 7, timbres);
                var expected = new float[output.Length];
                for (int i = 0; i < run.Length; ++i)
                {
                    int before = clock / quantum * quantum;
                    clock += run[i] * (MixRate / 1000);
                    int now = clock / quantum * quantum;
                    int start = Math.Max(now + MixRate / 200, until);
                    Require(i == 0 || start == until,
                        $"market {run[^1]} ms stall, missing {start - until} samples at {i}");
                    browser.Begin(default, Math.Max(0, until - now) / (double)MixRate, (now - before) / (double)MixRate);
                    if (i == run.Length - 4)
                        Require(browser.Emit(step), "market footstep lost");
                    var stereo = browser.Render(out int frames, out int overlap);
                    if (frames == 0) continue;
                    start -= overlap;
                    if (i == run.Length - 4)
                    {
                        attack = start;
                        Require(attack - now >= MixRate / 200 && attack - now <= MixRate * .081,
                            "market footstep delayed by reserve");
                    }
                    stereo.AsSpan(0, 2 * frames).CopyTo(output.AsSpan(2 * start));
                    bed.Publish(default);
                    bed.Read(expected.AsSpan(2 * (start + overlap), 2 * (frames - overlap)), 2, start + overlap);
                    until = start + frames;
                    browser.Submitted(1);
                }
                var reference = new AudioPatch(MixRate, 7, timbres);
                reference.Publish(default);
                Require(attack >= 0 && reference.Emit(step, attack),
                    "missing reference footstep");
                int hits = reference.InsertContacts(expected.AsSpan(2 * attack), attack, new int[1]);
                Require(browser.Dropped == 0 && hits == 1 && expected[2 * attack] != 0 &&
                    output.AsSpan().SequenceEqual(expected), "market footstep cut or repeated");
            }
        }

        static void LateBrowserContacts(ContactTimbres timbres)
        {
            var scene = new AcousticScene(default, 0, 0, new Point(4, 0), harbor: 1);
            foreach (Cue kind in new[] { Cue.Thrust, Cue.Latch, Cue.Call })
            {
                var live = new BrowserMix(7, timbres);
                var control = new BrowserMix(7, timbres);
                foreach (var mixer in new[] { live, control })
                {
                    mixer.Begin(scene, 0, .75);
                    mixer.Render(out _, out _);
                    mixer.Begin(scene, 1.605, .38);
                }
                Require(live.Emit(new SoundContact(kind, new Point(3.43f, 0), 0)), "lost queued attack");
                // A 250 ms stall after the scene update used to remove the
                // entire thrust and duck the score a second after the latch.
                const double remaining = 1.605 - .25;
                live.Refresh(remaining);
                control.Refresh(remaining);
                float[] hear = live.Render(out int frames, out int overlap);
                float[] bed = control.Render(out int otherFrames, out int otherOverlap);
                double wait = remaining - overlap / (double)MixRate;
                int onset = 0;
                while (onset < 2 * frames && hear[onset] == bed[onset]) ++onset;
                // The recorded call has a soft attack after its propagation delay.
                int arrival = MixRate / 100;
                Require(live.Unchanged(overlap) == arrival && control.Unchanged(otherOverlap) == otherOverlap,
                    $"failed to retain the propagation delay for queued {kind}");
                Require(frames == otherFrames && overlap == otherOverlap && wait >= .0599 && wait < .0801 &&
                    onset / 2 >= arrival && onset / 2 <= arrival + (kind == Cue.Call ? 2 : 0),
                    $"late {kind} was truncated before submission at {onset / 2}");
                Require(frames > overlap && hear.AsSpan(2 * overlap, 2 * (frames - overlap))
                    .SequenceEqual(bed.AsSpan(2 * overlap, 2 * (frames - overlap))),
                    $"historical {kind} ducked future music");
                // If the Web Audio copy itself stalls, only report missing
                // attacks when the skipped prefix reaches their first frame.
                int skipped = kind == Cue.Thrust ? 9121 : MixRate / 100;
                live.Submitted(1 + skipped);
                Require(live.Dropped == (kind == Cue.Thrust ? 1 : 0), "incorrect skipped attack count");
            }
        }

        static void BrowserBursts(ContactTimbres timbres)
        {
            var browser = new BrowserMix(7, timbres);
            double lead = 0;
            void Advance(double elapsed)
            {
                lead = Math.Max(0, lead - elapsed);
                browser.Begin(default, lead, elapsed);
                browser.Render(out int frames, out int overlap);
                lead += (frames - overlap) / (double)MixRate;
            }

            // A burst of short callbacks consumes only 30 ms of real sound.
            // It must not make the following display look consistently fast.
            Advance(.16);
            for (int i = 0; i < 30; ++i) Advance(.001);
            Advance(.09);
            Require(lead >= .44, "callback burst drained the reserve");
            Advance(.44);
            Require(lead >= .98, "slow displays failed to grow the reserve");
            Advance(.98);

            // Saturate an already scheduled interval. All the voices must
            // share one ceiling and the same 32 slots as the normal mixer.
            browser.Begin(default, lead - .005, .005);
            for (int i = 0; i < 300; ++i)
                browser.Emit(new SoundContact(Cue.Latch, default, 0, 2));
            var stereo = browser.Render(out int frames, out int overlap);
            Require(frames > 0 && frames == overlap && browser.Dropped == 268,
                "queued contacts bypassed the voice budget");
            float peak = 0;
            for (int i = 0; i < frames * 2; ++i) peak = MathF.Max(peak, MathF.Abs(stereo[i]));
            Require(peak > .7f && peak <= .951f, "queued contact overload lost the shared limiter");
        }

        static void SlowBrowserAudio(ContactTimbres timbres)
        {
            var browser = new BrowserMix(7, timbres);
            var control = new BrowserMix(7, timbres);
            var scene = new AcousticScene(default, 0, 0, new Point(4, 0), harbor: 1);
            double lead = 0, peak = 0;
            // One slow render followed by stalls of different lengths. Only
            // the first listener receives the strike, 3.43 metres to the right.
            foreach (double delta in new[] { .75, .38, .98, .3, 1.6, .42, .51, .2, .2, .2 })
            {
                Require(lead == 0 || lead >= delta, "mixed queue exhausted during a slow render");
                lead = Math.Max(0, lead - delta);
                browser.Begin(scene, lead, delta);
                control.Begin(scene, lead, delta);
                if (delta == .38)
                    Require(browser.Emit(new SoundContact(Cue.Thrust, new Point(3.43f, 0), 0)), "lost thrust");
                float[] stereo = browser.Render(out int frames, out int overlap);
                float[] bed = control.Render(out int otherFrames, out int otherOverlap);
                Require(frames == otherFrames && overlap == otherOverlap && frames <= BrowserMix.MaxFrames,
                    "contact moved music clock or exceeded work budget");
                if (delta == .38)
                {
                    double wait = lead - overlap / (double)MixRate;
                    int onset = 0;
                    while (onset < 2 * frames && stereo[onset] == bed[onset]) ++onset;
                    Require(wait >= .0599 && wait < .0801 && onset / 2 == MixRate / 100,
                        "buffered contact latency or propagation time");
                }
                else Require(stereo.AsSpan(0, frames * 2).SequenceEqual(bed.AsSpan(0, frames * 2)),
                    "contact replayed or advanced the background twice");
                lead += (frames - overlap) / (double)MixRate;
                peak = Math.Max(peak, lead);
            }
            for (int i = 0; i < 150; ++i)
            {
                lead = Math.Max(0, lead - 1d / 60);
                browser.Begin(scene, lead, 1d / 60);
                browser.Render(out int frames, out int overlap);
                lead += (frames - overlap) / (double)MixRate;
            }
            Require(lead < .075 && peak <= 2 && browser.Dropped == 0, "display recovery left a long queue");
            browser.Begin(default, 0, 7);
            browser.Render(out int capped, out int old);
            Require(capped <= BrowserMix.MaxFrames && old == 0, "replayed a prolonged underrun");
            browser.Begin(default, -2, .016);
            float[] quiet = browser.Render(out int fresh, out int retained);
            Require(fresh <= MixRate / 15 && retained == 0 && Power(quiet[..(2 * fresh)]) == 0,
                "resumed a stale reserve");
            Console.WriteLine($"Slow Web display through 1600 ms, peak queue {peak * 1000:F1} ms, recovered in 2.5 s.");
        }
    }
}
