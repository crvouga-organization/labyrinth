using System;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using Labyrinth.Contracts;
using Labyrinth.World;
using static Labyrinth.Checks.Program;

namespace Labyrinth.Checks
{
    internal static partial class WorldSuite
    {
        // Run after a journey replay. Match the receipt before observing
        // either leg. The trace supplies the entire eye pose after movement.
        static void RecordedViews(Chart chart, byte[] bytes)
        {
            using var file = File.OpenRead($".local/review/journey-{chart.First.Seed}-v1.json");
            using var trace = JsonDocument.Parse(file);
            var root = trace.RootElement;
            byte[] expected = Convert.FromHexString(root.GetProperty("chartSha256").GetString());
            Require(root.GetProperty("schema").GetInt32() == 1 && root.GetProperty("complete").GetBoolean() &&
                    root.GetProperty("contacts").GetString() == "portable" &&
                    root.GetProperty("hz").GetInt32() == Rules.Hz &&
                    root.GetProperty("eyeHeight").GetSingle() == 1.60f &&
                    root.GetProperty("generator").GetUInt32() == Rules.Generator &&
                    Rules.ParseSeed(root.GetProperty("seed").GetString()) == chart.First.Seed &&
                    Rules.ParseSeed(root.GetProperty("successor").GetString()) == chart.Second.Seed &&
                    SHA256.HashData(bytes).AsSpan().SequenceEqual(expected),
                    "Journey belongs to a different survey or is incomplete");
            var frames = root.GetProperty("frames");
            CheckWalk(chart.First, frames, 0);
            CheckWalk(chart.Second, frames, 1);
        }

        static void CheckWalk(IIsland land, JsonElement frames, int leg)
        {
            var observer = new Approach(land, Woods.For(land));
            int confirmed = 0, continuous = 0, longest = 0, last = -1, at = 0;
            Approach.View best = default;
            float yaw = 0, pitch = 0;
            foreach (var frame in frames.EnumerateArray())
            {
                if (frame.GetProperty("run").GetInt32() != leg ||
                    !frame.GetProperty("stage").ValueEquals("Country") ||
                    !frame.GetProperty("op").ValueEquals("step") || frame.GetProperty("found").GetBoolean())
                    continue;
                Require(Rules.ParseSeed(frame.GetProperty("seed").GetString()) == land.Seed, "Wrong recorded landfall");
                int tick = frame.GetProperty("tick").GetInt32();
                var eye = frame.GetProperty("eye");
                float Read(string key) => eye.GetProperty(key).GetSingle();
                Point p = new Point(Read("x"), Read("z"));
                float heading = Read("yaw"), tilt = Read("pitch");
                var view = observer.Observe(p, Point.Forward(heading), Read("y"), tilt, out _);
                if (!view.Open) continue;
                confirmed++;
                continuous = tick == last + 1 ? continuous + 1 : 1;
                longest = Math.Max(longest, continuous);
                last = tick;
                if (!view.WiderThan(best)) continue;
                best = view;
                at = tick;
                yaw = heading;
                pitch = tilt;
            }
            Require(best.Open, $"No three-course view on the recorded approach to {land.Seed}");
            string angles = FormattableString.Invariant($"yaw={yaw:R} pitch={pitch:R}");
            Console.WriteLine($"  {land.Seed} recorded views={confirmed} ticks, continuous={longest} ticks " +
                $"at {Rules.Hz} Hz, best tick={at} eye={best.Position} {angles} " +
                $"rays={best.Rays} adjacent={best.Run}");
        }
    }
}
