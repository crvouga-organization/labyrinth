using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using Labyrinth.Checks.Journey;
using Labyrinth.Contracts;
using Labyrinth.Tests.Journey;
using Labyrinth.World;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        static void JourneyChecks(string[] args)
        {
            ulong? selected = null;
            bool sweep = false, actions = false, replay = false, overnight = false;
            for (int i = 1; i < args.Length; i++)
            {
                if (args[i] == "--seed" && !selected.HasValue && i + 1 < args.Length)
                    selected = Rules.ParseSeed(args[++i]);
                else if (args[i] == "--sweep") sweep = true;
                else if (args[i] == "--actions") actions = true;
                else if (args[i] == "--replay") replay = true;
                else if (args[i] == "--overnight") overnight = true;
                else throw new ArgumentException("Use journey [--seed <unsigned decimal> [--actions] [--replay] [--overnight] | --sweep]");
            }
            Require(!sweep || !selected.HasValue && !actions && !replay && !overnight,
                "Choose a recorded journey or the sweep");
            ulong[] seeds = sweep ? Enumerable.Range(0, 34).Select(i => (ulong)i)
                .Concat(new[] { ulong.MaxValue, 6087570601000838329UL, 8147427626743219372UL }).ToArray()
                : new[] { selected ?? 7UL };
            var failures = new List<ulong>();
            var options = new JsonSerializerOptions { IncludeFields = true };
            foreach (ulong seed in seeds)
            {
                try
                {
                    var chart = Surveyor.Create(seed, null, CancellationToken.None);
                    var recording = sweep ? null : new JourneyRecording(".local/review", chart, false,
                        actions, obj => JsonSerializer.Serialize(obj, options));
                    JourneyReport[] legs;
                    using (recording)
                    {
                        legs = JourneyDriver.Run(chart, life => new SurveyContacts(),
                            recording == null ? null : recording.Observe, overnight);
                        recording?.Complete(legs);
                    }
                    if (recording != null)
                    {
                        Console.WriteLine($"Player eye trace {recording.PathToTrace}");
                        if (actions) Console.WriteLine($"Player commands {recording.PathToActions}");
                        if (replay) JourneyReplay.Check(chart, recording.PathToTrace, recording.PathToActions, ReadCommand);
                    }
                    foreach (var leg in legs)
                    {
                        string load = leg.Cooperative ? "crew and barrel" : "ballast and grazer";
                        Console.WriteLine($"island {leg.Seed} {leg.Supplier}, {load}, " +
                            $"district {leg.Floor} m², walked {leg.WalkedMetres:F1} m, country {leg.CountryMetres:F1} m, " +
                            $"loaded lock {leg.LongMetres:F1} m in {leg.LongTicks} ticks, " +
                            $"shortcut {leg.ShortMetres:F1} m in {leg.ShortTicks}, reverse {leg.ReverseTicks}, " +
                            $"saved {(leg.LongTicks - leg.ShortTicks) * Rules.Seconds:F2} s, " +
                            $"bank {leg.BankTick}, end {leg.EndTick}, {leg.Reloads} reloads");
                        if (overnight)
                            Console.WriteLine($"Island {leg.Seed} stayed outside overnight and crossed both ways " +
                                $"with the load after dawn, {leg.NextDayTicks} ticks including the night.");
                    }
                }
                catch (Exception e) when (sweep && !(e is OutOfMemoryException))
                {
                    failures.Add(seed);
                    Console.Error.WriteLine($"FAILED journey {seed} {e}");
                }
            }
            Require(failures.Count == 0, "Failed journeys " + string.Join(", ", failures));
            Console.WriteLine($"Passed {seeds.Length} two-island journeys with portable survey contacts. " +
                "Unity Physics requires the separate Edit Mode test.");
        }
    }
}
