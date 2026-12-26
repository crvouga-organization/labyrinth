using System;
using System.Collections.Generic;
using System.Linq;
using Labyrinth.Audio;
using Labyrinth.Contracts;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        static void CheckLaunchSound()
        {
            var harbor = new Harbor(new Point(376, -206), Harbor.WorkingBays, davits: true);
            int duration = 2 * harbor.Crossing;
            var buffer = new SoundContact[LaunchSound.Capacity];
            var heard = new List<SoundContact>();
            var source = new LaunchSound();
            for (int tick = 0; tick <= duration; tick++)
            {
                int phase = tick % duration;
                int count = source.Observe(harbor, (ulong)tick, phase, buffer);
                Require(source.Observe(harbor, (ulong)tick, phase, buffer) == 0, "Repeated launch observation");
                for (int j = 0; j < count; j++)
                {
                    SoundContact hit = buffer[j];
                    heard.Add(hit);
                    if (hit.Kind != Cue.Oar) continue;
                    var now = harbor.Passage(phase);
                    var last = harbor.Passage(tick - 1);
                    int side = (hit.Id & 1) == 0 ? -1 : 1;
                    var wet = hit.Tone == 0 ? now : last;
                    var dry = hit.Tone == 0 ? last : now;
                    var blade = Tender.Oar(wet, side);
                    Require(blade.Wet > Scull.Immersion && Tender.Oar(dry, side).Wet <= Scull.Immersion &&
                            hit.At.Distance(wet.World(blade.WaterContact)) < .001f && hit.Y == Harbor.Sea,
                            "Blade sound detached from its splash");
                }
            }
            int oars = heard.Count(c => c.Kind == Cue.Oar);
            int sheaves = heard.Count(c => c.Kind == Cue.Sheave);
            Require(oars == 8 * Tender.Strokes && sheaves > 0 && heard.Count(c => c.Kind == Cue.Thrust) == 2 &&
                    heard.Count(c => c.Kind == Cue.Wheel) == 2 && heard.Count(c => c.Kind == Cue.Latch) == 6 &&
                    heard.Select(c => c.Id).Distinct().Count() == heard.Count, "Lost or repeated tackle or water contacts");
            foreach (int stride in new[] { 2, 3, 7, 8 })
            {
                var skipped = new LaunchSound();
                int next = 0;
                for (int t = 0; ; t = Math.Min(t + stride, duration))
                {
                    int n = skipped.Observe(harbor, (ulong)t, t % duration, buffer);
                    for (int j = 0; j < n; ++j)
                        Require(buffer[j].Equals(heard[next++]), "Display cadence changed the launch mix");
                    if (t == duration) break;
                }
                Require(next == heard.Count, "Missed a launch contact between pictures");
            }
            var still = new LaunchSound();
            for (int t = 0; t < duration; ++t)
                Require(still.Observe(harbor, (ulong)t, Tender.UnderWay, buffer) == 0,
                        "An idle boat made a rowing sound");
            Require(still.Observe(harbor, 1, 0, buffer) == 0 &&
                    still.Observe(harbor, 700, 699, buffer) == 0 &&
                    still.Observe(new Harbor(default), 701, 20, buffer) == 0, "Relayed stale or unrigged contacts");
            long bytes = GC.GetAllocatedBytesForCurrentThread();
            for (int t = 0; t < duration; ++t) still.Observe(harbor, (ulong)t, t, buffer);
            Require(GC.GetAllocatedBytesForCurrentThread() == bytes, "Launch audio allocated while moving");
            Console.WriteLine($"Launch · {oars} blade entries and exits, {sheaves} block beats, identical at 1–8 tick cadence.");
        }
    }
}
