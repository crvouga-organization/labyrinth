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
            Require(!browser.Emit(bell) && browser.Render() == null, "sound before browser activation");
            long frame = 0;
            double lead = 0, peak = 0;
            int idle = 0;
            for (int i = 0; i < 130; ++i)
            {
                double elapsed = i == 75 ? 7 : i >= 60 && i < 85 ? 0.2 : 1d / 60;
                lead = Math.Max(0, lead - elapsed);
                browser.Begin(scene, lead, elapsed);
                desktop.Publish(scene);
                if (i % 13 == 0)
                {
                    var contact = i % 26 == 0 ? bell : thrust;
                    Require(browser.Emit(contact) && desktop.Emit(contact, frame), "missed browser contact");
                }
                float[] stereo = browser.Render();
                Require(browser.Render() == null, "duplicate browser block");
                if (stereo == null) { ++idle; continue; }
                var expected = new float[stereo.Length];
                desktop.Read(expected, 2, frame);
                Require(stereo.AsSpan().SequenceEqual(expected) && stereo.Length <= 2 * BrowserMix.MaxFrames &&
                    Power(stereo) > 0 && Power(stereo, 1) > 0, "browser mix differs from live DSP");
                frame += stereo.Length / 2;
                lead += stereo.Length / (2.0 * MixRate);
                peak = Math.Max(lead, peak);
                Require(lead <= .240001 && (i < 60 || i >= 85 || lead >= .2),
                    "unbounded lookahead or insufficient slow-frame audio");
            }
            Require(idle > 0 && browser.Dropped == 0, "browser catch-up or dropped events");

            // The focus change can occur entirely between display frames.
            // Neither future attacks nor already ringing voices may survive.
            browser.Begin(scene, .24, .016);
            Require(browser.Emit(bell) && browser.Render() == null, "queued contact ignored audio clock");
            browser.Begin(default, -2, .016);
            var quiet = browser.Render();
            Require(Power(quiet) == 0 && Power(quiet, 1) == 0, "browser replayed a hidden contact");
            browser.Begin(default, 0, .016);
            Require(browser.Emit(bell), "unmute omitted first contact");
            float[] resumed = browser.Render();
            Require(ReferenceEquals(resumed, quiet) && Power(resumed, 1) > Power(resumed),
                "browser stereo panning or reusable storage");
            Console.WriteLine($"Browser audio matched {frame} DSP frames, peak mixed lead {peak * 1000:F1} ms.");
        }
    }
}
