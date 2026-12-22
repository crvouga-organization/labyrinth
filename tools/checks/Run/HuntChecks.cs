using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Labyrinth.Checks.Run;
using Labyrinth.Contracts;
using Labyrinth.World;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        static readonly Habits[] Players =
        {
            new Habits("careful", .92f, true, true),
            new Habits("average", .72f, true, true),
            new Habits("rushing", .72f, false, false),
            new Habits("clumsy", .35f, true, false),
        };

        // Whatever the plan calls a court, somebody has to be able to walk to,
        // with their arms full, before and after the walls come down.
        static int CheckWays(IIsland island)
        {
            int courts = 0;
            Point landing = new Harbor(island.Port.Landing).Landing;
            foreach (uint visit in new uint[] { 0, 2 })
            {
                var plan = RunPlan.For(island, visit);
                var places = plan.Maze.Bays.Where(b => b.Depth >= 0).Select(b => b.At).Concat(plan.Spots.Select(s => s.At)).ToList();
                courts = places.Count - plan.Spots.Count;
                Require(plan.Maze.Heart >= 0 && plan.Maze.Bays[plan.Maze.Heart].Depth >= 0, $"seed {island.Seed} has no way to the heart");
                foreach (bool fallen in new[] { false, true })
                foreach (float pad in new[] { .42f, .55f })
                {
                    var walk = Labyrinth.Tests.Journey.Passages.Country(island, plan, pad, fallen);
                    var cut = walk.Beyond(landing, places);
                    if (cut.Count > 0) Console.WriteLine(walk.Sketch(cut[0], 9));
                    Require(cut.Count == 0, $"seed {island.Seed} visit {visit}, {(fallen ? "awake" : "asleep")}: no walk with {pad} m to {string.Join(" ", cut.Take(4))}");
                }
            }
            return courts;
        }

        // Going overboard costs time and nerve. It must never cost the run.
        static void CheckCastaway(Chart chart, bool second)
        {
            using var bot = new HuntBot(chart, second, Players[0]);
            float took = bot.Castaway();
            ulong seed = (second ? chart.Second : chart.First).Seed;
            Console.WriteLine(took == 0 ? $"seed {seed}: nobody can fall out of the launch" : $"seed {seed}: overboard, and back at the launch after {took:F0} s");
        }

        // Plays whole runs with legal input. A stuck run is a defect. A lost
        // run is information.
        static void HuntChecks(string[] args)
        {
            ulong first = 7;
            int count = 1;
            string habit = null, charts = null, keep = null;
            bool log = false, ways = false, rooms = false;
            int mates = 0;
            for (int i = 1; i < args.Length; i++)
                switch (args[i])
                {
                    case "--seed": first = Rules.ParseSeed(args[++i]); break;
                    case "--count": count = int.Parse(args[++i]); break;
                    case "--player": habit = args[++i]; break;
                    case "--charts": charts = args[++i]; break;
                    case "--crew": mates = int.Parse(args[++i]) - 1; break;
                    case "--keep": keep = args[++i]; break;
                    case "--log": log = true; break;
                    case "--ways": ways = true; break;
                    case "--room": rooms = true; break;
                    case "--trace": log = HuntBot.trace = true; break;
                    default: throw new ArgumentException("Use hunt [--seed ID] [--count N] [--player NAME] [--crew N] [--charts DIRECTORY] [--keep DIRECTORY] [--log] [--trace] [--ways] [--room]");
                }
            var players = habit == null ? Players : Players.Where(p => p.Name == habit).ToArray();
            Require(players.Length > 0 && count > 0, "no such player");
            int stuck = 0, won = 0, played = 0;
            var all = new List<HuntReport>();
            for (int n = 0; n < count; n++)
            {
                ulong seed = unchecked(first + (ulong)n);
                Chart chart;
                string saved = charts == null ? null : Path.Combine(charts, seed + ".chart");
                if (saved != null && File.Exists(saved)) chart = Surveyor.Read(File.ReadAllBytes(saved), seed);
                else
                {
                    chart = Surveyor.Create(seed, null, CancellationToken.None);
                    if (saved != null) { Directory.CreateDirectory(charts); File.WriteAllBytes(saved, chart.Encode()); }
                }
                int courts = CheckWays(chart.First) + CheckWays(chart.Second);
                if (ways) { CheckCastaway(chart, false); CheckCastaway(chart, true); Console.WriteLine($"seed {seed}: {courts} courts can be walked to, asleep and awake, with and without the treasure"); continue; }
                var results = new HuntReport[players.Length];
                Parallel.For(0, players.Length, new ParallelOptions { MaxDegreeOfParallelism = 4 }, i =>
                {
                    using var bot = new HuntBot(chart, false, players[i], mates);
                    if (keep != null) bot.Keep = Path.Combine(keep, $"{seed}-{players[i].Name}");
                    using var room = rooms ? new RoomMirror(chart, mates) : null;
                    if (rooms) bot.Watch = (game, life) => room.Follow(bot.Input);
                    results[i] = bot.Play();
                    if (rooms && !results[i].Stuck) room.Finish(bot.Game.Checkpoint());
                });
                foreach (var r in results)
                {
                    played++;
                    all.Add(r);
                    if (r.Won) won++;
                    if (r.Stuck) stuck++;
                    if (log) foreach (string line in r.Log) Console.WriteLine("  " + line);
                    Console.WriteLine($"{(r.Stuck ? "STUCK" : r.Won ? "WON  " : "lost ")} seed {r.Seed} {r.Habit}: {r.End} in {r.Where}, " +
                        $"{r.Minutes:F1} min, day {r.Day}, {r.Kills} kills, {r.Blows} blows, {r.Dodges} dodges, {r.Hurts} hurts, {r.Healed} heals, {r.Drops} drops" + (mates > 0 ? $", {r.Falls} falls, {r.Rescues} rescues" : ""));
                    Console.WriteLine("      minutes " + string.Join(", ", r.Stage.Select(s => $"{s.Key} {s.Value * Rules.Seconds / 60:F1}")) +
                        "; harm " + string.Join(", ", r.Harm.OrderByDescending(h => h.Value).Select(h => $"{h.Key} {h.Value}")) +
                        "; lost " + string.Join(", ", r.Toll.Select(h => $"{h.Key} {h.Value}")) + (r.Arrival == "" ? "" : "; met the Warden with " + r.Arrival));
                }
            }
            foreach (var group in all.GroupBy(r => r.Habit))
            {
                Console.WriteLine($"{group.Key}: won {group.Count(r => r.Won)} of {group.Count()}, {group.Average(r => r.Minutes):F1} min on average");
                foreach (string stage in group.SelectMany(r => r.Stage.Keys).Distinct())
                {
                    var seen = group.Where(r => r.Stage.ContainsKey(stage)).ToList();
                    Console.WriteLine($"    {stage,-9} reached {seen.Count,2}, ended {seen.Count(r => !r.Won && r.Where == stage),2}, {seen.Average(r => r.Stage[stage]) * Rules.Seconds / 60:F1} min, {seen.Average(r => r.Toll.GetValueOrDefault(stage)):F1} health lost");
                }
            }
            Console.WriteLine($"Played {played} runs, won {won}, lost {played - won - stuck}, stuck {stuck}");
            Require(stuck == 0, "a run could not be finished");
        }
    }
}
