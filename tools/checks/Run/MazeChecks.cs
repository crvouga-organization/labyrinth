using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Labyrinth.Checks.Run;
using Labyrinth.Contracts;
using Labyrinth.Simulation;
using Labyrinth.World;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // Every loft climbed, every ladder let down, every court that turns
        // walked round, with legal input and the real contact solver, on as
        // many islands as asked for.
        static void MazeChecks(string[] args)
        {
            ulong first = 7;
            int count = 1, threads = 4;
            string charts = null;
            bool log = false, ways = false;
            for (int i = 1; i < args.Length; i++)
                switch (args[i])
                {
                    case "--seed": first = Rules.ParseSeed(args[++i]); break;
                    case "--count": count = int.Parse(args[++i]); break;
                    case "--charts": charts = args[++i]; break;
                    case "--threads": threads = int.Parse(args[++i]); break;
                    case "--log": log = true; break;
                    case "--ways": ways = true; break;
                    default: throw new ArgumentException("Use maze [--seed ID] [--count N] [--charts DIRECTORY] [--threads N] [--log] [--ways]");
                }
            var totals = new SortedDictionary<string, (int Good, int All)>();
            var faults = new List<string>();
            Parallel.For(0, count, new ParallelOptions { MaxDegreeOfParallelism = threads }, n =>
            {
                ulong seed = unchecked(first + (ulong)n);
                string saved = charts == null ? null : Path.Combine(charts, seed + ".chart");
                Chart chart = saved != null && File.Exists(saved) ? Surveyor.Read(File.ReadAllBytes(saved), seed) : Surveyor.Create(seed, null, CancellationToken.None);
                if (ways)
                {
                    // Only whether every court and spot can be walked to.
                    foreach (var island in new IIsland[] { chart.First, chart.Second })
                        try { CheckWays(island); lock (totals) totals["ways"] = (totals.GetValueOrDefault("ways").Good + 1, totals.GetValueOrDefault("ways").All + 1); }
                        catch (InvalidDataException e) { lock (totals) { totals["ways"] = (totals.GetValueOrDefault("ways").Good, totals.GetValueOrDefault("ways").All + 1); faults.Add(e.Message); } }
                    return;
                }
                foreach (bool second in new[] { false, true })
                {
                    using var bot = new HuntBot(chart, second, Players[0]);
                    foreach (var (what, good, note) in bot.TryMaze())
                        lock (totals)
                        {
                            var t = totals.TryGetValue(what, out var had) ? had : default;
                            totals[what] = (t.Good + (good ? 1 : 0), t.All + 1);
                            if (!good) faults.Add($"seed {(second ? chart.Second : chart.First).Seed} {what}: {note}");
                        }
                    if (log) lock (totals) foreach (string line in bot.Lines) Console.WriteLine(line);
                }
            });
            foreach (var fault in faults.OrderBy(f => f, StringComparer.Ordinal).Take(40)) Console.WriteLine(fault);
            foreach (var (what, t) in totals) Console.WriteLine($"{what,-16} {t.Good} of {t.All}");
            Require(faults.Count == 0, $"{faults.Count} things in the maze do not work");
        }
    }
}

namespace Labyrinth.Checks.Run
{
    internal sealed partial class HuntBot
    {
        internal IEnumerable<string> Lines => report.Log;

        internal IEnumerable<(string What, bool Good, string Note)> TryMaze()
        {
            var bays = plan.Maze.Bays;
            string Last() => report.Log.Count == 0 ? "" : report.Log[^1];
            (bool, string) Attempt(Point at, Func<bool> what)
            {
                game.Place(0, at, site.Sample(at).Y);
                Tick();
                try { return (what(), Last()); }
                catch (System.IO.InvalidDataException e) { return (false, "contact, " + e.Message + " after " + Last()); }
                catch (Blocked e) { return (false, "blocked, " + e.Message + " after " + Last()); }
                catch (RunOver e) { return (false, "over, " + e.Message + " after " + Last()); }
            }
            foreach (var loft in plan.Lofts)
            {
                var (good, note) = Attempt(bays[loft.Bay].At, () => Ascend(loft));
                yield return ($"loft {loft.Gap}", good, $"{loft.Area}: {note}");
                if (game.Wipe || Self.Life != Condition.Awake) yield break;
            }
            for (int i = 0; i < plan.Spots.Count; i++)
            {
                var s = plan.Spots[i];
                if (s.Kind != SpotKind.Ladder || s.Arg != 1 || plan.Spots[s.Link].Arg != 0) continue;
                int up = i;
                var (good, note) = Attempt(s.At, () => Descend(up));
                yield return ("ladder", good, note);
                // And back from the other side, where it now stands.
                (good, note) = Attempt(plan.Spots[s.Link].At, () => Descend(s.Link));
                yield return ("ladder back", good, note);
            }
            if (plan.Turning >= 0)
            {
                var (good, note) = Attempt(bays[plan.Maze.Find(plan.TurningAt)].At + (bays[plan.Maze.Find(plan.TurningAt)].At - plan.TurningAt).Unit * 4.4f, Circle);
                yield return ("turning court", good, note);
            }
        }
    }
}
