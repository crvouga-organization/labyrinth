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
            LateBrowserContacts(timbres);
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
