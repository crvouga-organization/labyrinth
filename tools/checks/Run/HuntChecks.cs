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

        // Plays whole runs with legal input. A stuck run is a defect. A lost
        // run is information.
        static void HuntChecks(string[] args)
        {
            ulong first = 7;
            int count = 1;
            string habit = null, charts = null;
            bool log = false;
            for (int i = 1; i < args.Length; i++)
                switch (args[i])
                {
                    case "--seed": first = Rules.ParseSeed(args[++i]); break;
                    case "--count": count = int.Parse(args[++i]); break;
                    case "--player": habit = args[++i]; break;
                    case "--charts": charts = args[++i]; break;
                    case "--log": log = true; break;
                    default: throw new ArgumentException("Use hunt [--seed ID] [--count N] [--player NAME] [--charts DIRECTORY] [--log]");
                }
            var players = habit == null ? Players : Players.Where(p => p.Name == habit).ToArray();
            Require(players.Length > 0 && count > 0, "no such player");
            int stuck = 0, won = 0, played = 0;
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
                var results = new HuntReport[players.Length];
                Parallel.For(0, players.Length, new ParallelOptions { MaxDegreeOfParallelism = 4 }, i =>
                {
                    using var bot = new HuntBot(chart, false, players[i]);
                    results[i] = bot.Play();
                });
                foreach (var r in results)
                {
                    played++;
                    if (r.Won) won++;
                    if (r.Stuck) stuck++;
                    if (log) foreach (string line in r.Log) Console.WriteLine("  " + line);
                    Console.WriteLine($"{(r.Stuck ? "STUCK" : r.Won ? "WON  " : "lost ")} seed {r.Seed} {r.Habit}: {r.End} in {r.Where}, " +
                        $"{r.Minutes:F1} min, day {r.Day}, {r.Kills} kills, {r.Blows} blows, {r.Dodges} dodges, {r.Hurts} hurts, {r.Healed} heals, {r.Drops} drops");
                    Console.WriteLine("      minutes " + string.Join(", ", r.Stage.Select(s => $"{s.Key} {s.Value * Rules.Seconds / 60:F1}")) +
                        "; harm " + string.Join(", ", r.Harm.OrderByDescending(h => h.Value).Select(h => $"{h.Key} {h.Value}")));
                }
            }
            Console.WriteLine($"Played {played} runs, won {won}, lost {played - won - stuck}, stuck {stuck}");
            Require(stuck == 0, "a run could not be finished");
        }
    }
}
