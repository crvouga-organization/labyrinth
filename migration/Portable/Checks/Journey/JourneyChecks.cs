using System;
using System.Collections.Generic;
using System.Linq;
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
            bool sweep = false;
            for (int i = 1; i < args.Length; i++)
            {
                if (args[i] == "--seed" && !selected.HasValue && i + 1 < args.Length)
                    selected = Rules.ParseSeed(args[++i]);
                else if (args[i] == "--sweep") sweep = true;
                else throw new ArgumentException("Use journey [--seed <unsigned decimal> | --sweep]");
            }
            Require(!sweep || !selected.HasValue, "Choose a single seed or the sweep");
            ulong[] seeds = sweep ? Enumerable.Range(0, 34).Select(i => (ulong)i)
                .Concat(new[] { ulong.MaxValue, 6087570601000838329UL, 8147427626743219372UL }).ToArray()
                : new[] { selected ?? 7UL };
            var failures = new List<ulong>();
            foreach (ulong seed in seeds)
            {
                try
                {
                    var chart = Surveyor.Create(seed, null, CancellationToken.None);
                    var legs = JourneyDriver.Run(chart, life => new SurveyContacts());
                    foreach (var leg in legs)
                    {
                        string load = leg.Cooperative ? "crew and barrel" : "ballast and grazer";
                        Console.WriteLine($"island {leg.Seed} {leg.Supplier}, {load}, " +
                            $"district {leg.Floor} m², walked {leg.WalkedMetres:F1} m, country {leg.CountryMetres:F1} m, " +
                            $"loaded lock {leg.LongMetres:F1} m in {leg.LongTicks} ticks, " +
                            $"shortcut {leg.ShortMetres:F1} m in {leg.ShortTicks}, reverse {leg.ReverseTicks}, " +
                            $"saved {(leg.LongTicks - leg.ShortTicks) * Rules.Seconds:F2} s, " +
                            $"bank {leg.BankTick}, end {leg.EndTick}, {leg.Reloads} reloads");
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
