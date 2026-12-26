using System;
using System.Collections.Generic;
using System.Globalization;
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
        // Each worker visits a disjoint slice of the same ordered regression list.
        // A seed is a whole two-island crossing, including all transfer checks.
        static ulong[] JourneySeeds(string shard)
        {
            ulong[] all = Enumerable.Range(0, 34).Select(i => (ulong)i)
                .Concat(new[] { ulong.MaxValue, 6087570601000838329UL, 8147427626743219372UL }).ToArray();
            if (shard == null) return all;
            string[] fields = shard.Split('/');
            if (fields.Length != 2 ||
                !int.TryParse(fields[0], NumberStyles.None, CultureInfo.InvariantCulture, out int part) ||
                !int.TryParse(fields[1], NumberStyles.None, CultureInfo.InvariantCulture, out int count) ||
                part < 1 || count < part || count > all.Length)
                throw new ArgumentException($"Use --shard PART/COUNT with 1 <= PART <= COUNT <= {all.Length}");
            int start = all.Length * (part - 1) / count;
            int end = all.Length * part / count;
            return all[start..end];
        }

        static void CheckJourneyShards()
        {
            ulong[] expected = JourneySeeds(null);
            for (int count = 1; count <= expected.Length; count++)
            {
                var parts = Enumerable.Range(1, count).Select(i => JourneySeeds($"{i}/{count}")).ToArray();
                Require(parts.All(batch => batch.Length > 0) && parts.SelectMany(batch => batch).SequenceEqual(expected),
                    "empty or incomplete journey sweep");
            }
            foreach (string invalid in new[] { "", "0/1", "1", "1/0", "-1/2", "2/1", "1/2/3", "1/38" })
                Reject(() => JourneySeeds(invalid), "journey shard " + invalid);
        }

        static void JourneyChecks(string[] args)
        {
            ulong? selected = null;
            string shard = null;
            int? crew = null;
            bool light = false, watch = false, shops = false, inn = false, ship = false, sweep = false, actions = false, replay = false, overnight = false, room = false;
            for (int i = 1; i < args.Length; i++)
            {
                if (args[i] == "--seed" && !selected.HasValue && i + 1 < args.Length)
                    selected = Rules.ParseSeed(args[++i]);
                else if (args[i] == "--crew" && !crew.HasValue && i + 1 < args.Length)
                    crew = args[++i] switch
                    {
                        "2" => 2, "4" => 4,
                        _ => throw new ArgumentException("Use --crew 2 or --crew 4")
                    };
                else if (args[i] == "--light") light = true;
                else if (args[i] == "--watch") watch = true;
                else if (args[i] == "--ship") ship = true;
                else if (args[i] == "--inn") inn = true;
                else if (args[i] == "--shops") shops = true;
                else if (args[i] == "--sweep") sweep = true;
                else if (args[i] == "--shard" && shard == null && i + 1 < args.Length) shard = args[++i];
                else if (args[i] == "--actions") actions = true;
                else if (args[i] == "--replay") replay = true;
                else if (args[i] == "--room" && !room) room = true;
                else if (args[i] == "--overnight") overnight = true;
                else throw new ArgumentException("Use journey [--seed ID] [--crew 2|4] [--actions] [--replay] [--room] [--overnight] or journey [--seed ID] --ship|--light|--watch|--inn|--shops or journey --sweep [--shard PART/COUNT]");
            }
            int visits = (light ? 1 : 0) + (watch ? 1 : 0) + (ship ? 1 : 0) + (inn ? 1 : 0) + (shops ? 1 : 0);
            Require(visits == 0 || visits == 1 && !sweep && !crew.HasValue && !actions && !replay && !overnight && !room,
                "Use --ship, --light, --watch, --inn or --shops with an optional --seed");
            Require(shard == null || sweep, "Shards require --sweep");
            Require(!sweep || !selected.HasValue && !crew.HasValue && !actions && !replay && !overnight && !room,
                "Choose a recorded journey or the sweep");
            Require(!room || crew == 4 && actions && replay, "Use --room with --crew 4 --actions --replay");
            Require(crew != 4 || actions, "Use --crew 4 with --actions to record a four-seat review");
            ulong[] seeds = sweep ? JourneySeeds(shard) : new[] { selected ?? 7UL };
            if (shard != null)
                Console.WriteLine($"Journey shard {shard} covers {seeds.Length} starting islands, from {seeds[0]} to {seeds[^1]}");
            var failures = new List<ulong>();
            var options = new JsonSerializerOptions { IncludeFields = true };
            foreach (ulong seed in seeds)
            {
                try
                {
                    var chart = Surveyor.Create(seed, null, CancellationToken.None);
                    if (watch)
                    {
                        Console.WriteLine(JourneyDriver.VisitWatch(chart, life => new SurveyContacts()));
                        return;
                    }
                    if (light)
                    {
                        Console.WriteLine(JourneyDriver.VisitLight(chart, life => new SurveyContacts()));
                        return;
                    }
                    if (shops)
                    {
                        JourneyDriver.VisitShops(chart);
                        return;
                    }
                    if (inn)
                    {
                        JourneyDriver.VisitInn(chart);
                        return;
                    }
                    if (ship || !sweep && !crew.HasValue)
                    {
                        CheckBrow(chart.First.Port.Harbor);
                        Console.WriteLine(JourneyDriver.VisitShip(chart, life => new SurveyContacts()));
                    }
                    if (ship) return;
                    if (crew == 4)
                    {
                        FourSeatJourney.Run(chart, overnight, replay, room);
                        continue;
                    }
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
                        if (actions) JourneyReplay.ExportReview(chart, recording.PathToActions, legs[0], replay);
                    }
                    foreach (var leg in legs)
                    {
                        string load = leg.Cooperative ? "crew and barrel" : "ballast and grazer";
                        Console.WriteLine($"island {leg.Seed} {leg.Supplier}, {load}, " +
                            $"district {leg.Floor} m², walked {leg.WalkedMetres:F1} m, country {leg.CountryMetres:F1} m, " +
                            $"loaded lock {leg.LongMetres:F1} m in {leg.LongTicks} ticks, " +
                            $"shortcut {leg.ShortMetres:F1} m in {leg.ShortTicks}, reverse {leg.ReverseTicks}, " +
                            $"saved {(leg.LongTicks - leg.ShortTicks) * Rules.Seconds:F2} s, " +
                            $"bank {leg.BankTick}, end {leg.EndTick}, {leg.Reloads} reloads, waited {leg.ResidentWaitTicks} ticks for residents, " +
                            $"{leg.AnimalDetours} walks round animals");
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
