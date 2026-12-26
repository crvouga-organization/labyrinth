using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Labyrinth.Checks.Run;
using Labyrinth.Contracts;
using Labyrinth.Life;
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

        // Compare a clear place beside each fire, the same place a storey
        // higher, and any part of the nominal reach across intact stone.
        static void CheckHearths(IIsland island, RunPlan plan)
        {
            var run = new RunState(plan);
            run.Crew[0].Health = 2;
            for (int i = 0; i < plan.Spots.Count; i++)
            {
                var fire = plan.Spots[i];
                if (fire.Kind != SpotKind.Hearth || fire.Ring == Ring.None || !run.Burning(i)) continue;
                bool open = false;
                for (int j = 0; j < 24; j++)
                {
                    Point way = Point.Forward(j * MathF.PI / 12);
                    Point near = fire.At + way * 1.7f;
                    float y = island.Sample(near).Y;
                    if (!open && !plan.Built.Inside(near, y, y + 1.7f, Simulation.Mechanics.SailorRadius, run, 0) &&
                        plan.ByHearth(fire, near, y, run))
                    {
                        Require(plan.ReachesEmbers(fire, near, y + 1, RunRules.FireReach + 1, run) &&
                                !plan.ReachesEmbers(fire, near, y + 10, RunRules.FireReach + 1, run),
                            $"The ember ray missed its sheltered seat at {near} on {island.Seed}");
                        Require(run.Mending(0, near, false, y) && !run.Mending(0, near, true, y) &&
                            !plan.ByHearth(fire, near, y + 6, run),
                            $"Failed the standing or floor check by the fire at {fire.At} on {island.Seed}");
                        open = true;
                    }
                    Point far = fire.At + way * (RunRules.FireReach - .1f);
                    float ground = island.Sample(far).Y;
                    // Adjacent courts can each have a fire against this
                    // partition. Trace the heat from the bowl under test.
                    if (!plan.ByHearth(fire, far, ground, run)) continue;
                    Require(run.Mending(0, far, false, ground), $"Missed an open hearth on {island.Seed}");
                    foreach (var wall in island.FittedWalls())
                    {
                        if (!wall.Contains(fire.At, RunRules.FireReach) || wall.Top <= MathF.Max(fire.Y, ground) + 1) continue;
                        for (int k = 1; k < 16; k++)
                            Require(!wall.Contains(fire.At + (far - fire.At) * (k / 16f)),
                                $"Heat crossed {wall.Center} from {fire.At} to {far} on {island.Seed}");
                    }
                }
                Require(open, $"No clear place to rest by the fire at {fire.At} on {island.Seed}");
            }
        }

        // Whatever the plan calls a court, somebody has to be able to walk to,
        // with their arms full, before and after the walls come down.
        static int CheckWays(IIsland island)
        {
            int courts = 0;
            Point landing = island.Port.Harbor.Landing;
            Ground indoors = null;
            Point Destination(Spot s)
            {
                if (!s.InShop) return s.At;
                // The country grid deliberately seals roofs. Join the
                // public route to the surveyed doorway, and prove the
                // remaining walk all the way to the customer position.
                Require(ServiceBay.TryGet(island, s.Link, out var bay) && s.At.Equals(bay.Host),
                        $"Lost counter at {s.At} on {island.Seed}");
                var town = (ISettlement)island;
                var residence = town.Homes[s.Link];
                var home = new Home(residence, town);
                indoors ??= new Ground(town, !town.Port.Abandoned);
                var walk = new[] { bay.Approach, bay.Turn, bay.Aisle, bay.Caller };
                for (int i = 1; i < walk.Length; i++)
                {
                    Point a = walk[i - 1], b = walk[i];
                    Require(indoors.Clear(a, b, .315f, residence.Plot, home) &&
                            indoors.Clear(b, a, .315f, residence.Plot, home),
                            $"Blocked shop aisle {a} to {b} on {island.Seed}");
                }
                float eye = bay.Floor + 1.56f;
                Require(indoors.Visible(bay.Caller, eye, bay.Host, eye) && bay.Caller.Distance(s.At) <= s.Solid + 1.75f,
                        $"No visible host at {s.At} on {island.Seed}");
                return bay.Approach;
            }
            foreach (uint visit in new uint[] { 0, 2 })
            {
                var plan = RunPlan.For(island, visit);
                CheckHearths(island, plan);
                CheckAlleys(island, plan);
                var places = plan.Maze.Bays.Where(b => b.Depth >= 0).Select(b => b.At).Concat(plan.Spots.Select(Destination)).ToList();
                courts = places.Count - plan.Spots.Count;
                foreach (var house in plan.Alleys)
                    if (house.Use != AlleyUse.Broken) places.Add(house.Approach);
                Require(plan.Maze.Heart >= 0 && plan.Maze.Bays[plan.Maze.Heart].Depth >= 0, $"seed {island.Seed} has no way to the heart");
                var maze = plan.Maze;
                int oldWay = plan.Route(maze.Heart, maze.Entry, shortcut: false).Length;
                int early = plan.Route(maze.Heart, maze.Entry).Length;
                int late = plan.Route(maze.Heart, maze.Entry, fallen: true).Length;
                Require(early > 0 && late > 0 && oldWay > early &&
                        oldWay - late >= Math.Min(Maze.MinimumSaving, oldWay - early),
                    $"seed {island.Seed} visit {visit} lost its shortcut, {oldWay - early} crossings saved before waking, {oldWay - late} after");
                foreach (bool fallen in new[] { false, true })
                foreach (float pad in new[] { .42f, .55f })
                {
                    var walk = Labyrinth.Tests.Journey.Passages.Country(island, plan, pad, fallen);
                    var cut = walk.Beyond(landing, places);
                    foreach (var spot in plan.Spots)
                        if (spot.Kind == SpotKind.Wreck && cut.Contains(spot.At) && walk.AcrossShoal(plan, fallen, spot))
                            cut.Remove(spot.At);
                    if (pad == .55f)
                        foreach (bool reverse in new[] { false, true })
                        {
                            float direct = walk.ReturnLength(true, reverse), full = walk.ReturnLength(false, reverse);
                            Require(direct < full && float.IsFinite(full),
                                $"seed {island.Seed} visit {visit}, fallen {fallen}, reverse {reverse}: return {direct:F2} vs {full:F2} m");
                        }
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

        // Every boss against everybody, with the same fair kit and nothing before it.
        static void Duels(ulong first, int count, string charts, Habits[] players, int mates, bool able, string boss, bool log)
        {
            var found = new System.Collections.Concurrent.ConcurrentBag<(FoeKind Boss, HuntReport Report)>();
            Parallel.For(0, count, new ParallelOptions { MaxDegreeOfParallelism = 6 }, n =>
            {
                ulong seed = unchecked(first + (ulong)n);
                string saved = charts == null ? null : Path.Combine(charts, seed + ".chart");
                var chart = saved != null && File.Exists(saved) ? Surveyor.Read(File.ReadAllBytes(saved), seed) : Surveyor.Create(seed, null, CancellationToken.None);
                foreach (bool second in new[] { false, true })
                {
                    var kind = RunPlan.For(second ? chart.Second : chart.First, 0).Boss;
                    if (boss != null && !kind.ToString().Equals(boss, StringComparison.OrdinalIgnoreCase)) continue;
                    foreach (var player in players)
                    {
                        using var bot = new HuntBot(chart, second, player, mates, able: able) { Duelling = true };
                        found.Add((kind, bot.Play()));
                    }
                }
            });
            int stuck = 0;
            foreach (var group in found.OrderBy(r => r.Boss).ThenBy(r => Array.FindIndex(players, p => p.Name == r.Report.Habit)).ThenBy(r => r.Report.Seed).GroupBy(r => (r.Boss, r.Report.Habit)))
            {
                var fights = group.Select(r => r.Report).ToList();
                stuck += fights.Count(r => r.Stuck);
                Console.WriteLine($"{group.Key.Boss,-10} {group.Key.Habit,-8} beaten {fights.Count(r => r.End == "beaten"),2} of {fights.Count,2}, " +
                    $"{fights.Average(r => r.Stage.GetValueOrDefault("Warden")) * Rules.Seconds,4:F0} s, {fights.Average(r => r.Toll.GetValueOrDefault("Warden")),4:F1} health lost, {fights.Average(r => r.Falls):F1} falls; " +
                    string.Join(", ", fights.SelectMany(r => r.Harm).GroupBy(h => h.Key).OrderByDescending(h => h.Sum(x => x.Value)).Select(h => $"{h.Key} {h.Sum(x => x.Value)}")));
                foreach (var r in fights)
                {
                    if (r.Stuck) Console.WriteLine($"  STUCK seed {r.Seed}: {r.End}");
                    if (log) foreach (string line in r.Log) Console.WriteLine($"  {r.Seed} {line}");
                }
            }
            Require(stuck == 0, "a fight never ended");
        }

        // Plays whole runs with legal input. A stuck run is a defect. A lost
        // run is information.
        static void HuntChecks(string[] args)
        {
            ulong first = 7;
            int count = 1;
            string habit = null, charts = null, keep = null, boss = null;
            bool log = false, ways = false, rooms = false, duel = false;
            bool falls = false, able = true;
            int mates = 0, tries = 1, jobs = 4;
            int[] crews = null;
            ulong[] seeds = null;
            for (int i = 1; i < args.Length; i++)
                switch (args[i])
                {
                    case "--seed": first = Rules.ParseSeed(args[++i]); break;
                    case "--count": count = int.Parse(args[++i]); break;
                    case "--player": habit = args[++i]; break;
                    case "--charts": charts = args[++i]; break;
                    case "--seeds": seeds = args[++i].Split(',').Select(Rules.ParseSeed).ToArray(); break;
                    case "--crew": crews = args[++i].Split(',').Select(int.Parse).ToArray(); mates = crews[0] - 1; break;
                    case "--tries": tries = int.Parse(args[++i]); break;
                    case "--jobs": jobs = int.Parse(args[++i]); break;
                    case "--falls": falls = true; break;
                    case "--trailing": able = false; break;
                    case "--keep": keep = args[++i]; break;
                    case "--log": log = true; break;
                    case "--ways": ways = true; break;
                    case "--duel": duel = true; break;
                    case "--boss": duel = true; boss = args[++i]; break;
                    case "--room": rooms = true; break;
                    case "--trace": log = HuntBot.trace = true; break;
                    default: throw new ArgumentException("Use hunt [--seed ID] [--count N] [--seeds A,B] [--player NAME] [--crew N,M] [--tries N] [--jobs N] [--falls] [--trailing] [--charts DIRECTORY] [--keep DIRECTORY] [--log] [--trace] [--ways] [--room] [--duel] [--boss KIND]");
                }
            var players = habit == null ? Players : Players.Where(p => p.Name == habit).ToArray();
            Require(players.Length > 0 && count > 0, "no such player");
            // Only the fight at the heart, for tuning it.
            if (duel) players = players.Where(p => p.Name != "rushing").Select(p => new Habits(p.Name, p.Nerve, false, false)).ToArray();
            if (duel) { Duels(first, count, charts, players, mates, able, boss, log); return; }
            int stuck = 0, won = 0, played = 0;
            var all = new List<HuntReport>();
            seeds ??= Enumerable.Range(0, count).Select(n => unchecked(first + (ulong)n)).ToArray();
            crews ??= new[] { 1 };
            Require(crews.All(c => c is > 0 and <= Rules.Crew) && tries > 0 && jobs > 0, "no such crew");
            // Everybody who plays an island: each habit in each crew, on so many days.
            var casts = (from crew in crews from player in players from attempt in Enumerable.Range(0, tries) select (player, mates: crew - 1, attempt)).ToArray();
            foreach (ulong seed in seeds)
            {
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
                var results = new HuntReport[casts.Length];
                Parallel.For(0, casts.Length, new ParallelOptions { MaxDegreeOfParallelism = jobs }, i =>
                {
                    var (player, company, attempt) = casts[i];
                    using var bot = new HuntBot(chart, false, player, company, attempt, able);
                    if (keep != null) bot.Keep = Path.Combine(keep, $"{seed}-{player.Name}" + (casts.Length > players.Length ? $"-{company + 1}-{attempt}" : ""));
                    using var room = rooms ? new RoomMirror(chart, company) : null;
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
                    Console.WriteLine($"{(r.Stuck ? "STUCK" : r.Won ? "WON  " : "lost ")} seed {r.Seed} {r.Habit}{(casts.Length > players.Length ? $" crew {r.Crew} try {r.Attempt}" : "")}: {r.End} in {r.Where}, " +
                        $"{r.Minutes:F1} min, day {r.Day}, {r.Kills} kills, {r.Blows} blows, {r.Dodges} dodges, {r.Hurts} hurts, {r.Healed} heals, {r.Drops} drops, {r.Falls} falls, {r.Rescues} rescues, " +
                        (r.Clock < Rules.Dusk ? $"{(Rules.Dusk - r.Clock) * Rules.Seconds / 60:F1} min to dusk" : "after dusk"));
                    Console.WriteLine("      minutes " + string.Join(", ", r.Stage.Select(s => $"{s.Key} {s.Value * Rules.Seconds / 60:F1}")) +
                        "; harm " + string.Join(", ", r.Harm.OrderByDescending(h => h.Value).Select(h => $"{h.Key} {h.Value}")) +
                        "; lost " + string.Join(", ", r.Toll.Select(h => $"{h.Key} {h.Value}")) + (r.Arrival == "" ? "" : $"; met {r.Boss} with " + r.Arrival));
                    if (falls)
                    {
                        foreach (var f in r.Down) Console.WriteLine("      fell " + f);
                        Console.WriteLine("      left " + r.Left);
                        Console.WriteLine("      on their feet " + string.Join(", ", r.Standing.Select((t, k) => (t, k)).Where(x => x.t > 0).Select(x => $"{x.k} for {x.t * Rules.Seconds / 60:F1} min")) +
                            "; leader lost " + string.Join(", ", r.Led.OrderByDescending(h => h.Value).Select(h => $"{h.Key} {h.Value}")) +
                            "; mates lost " + string.Join(", ", r.Mates.OrderByDescending(h => h.Value).Select(h => $"{h.Key} {h.Value}")));
                    }
                    Console.WriteLine("      areas " + string.Join(", ", r.Areas.Select(a => $"{a.Key} {a.Value.Ticks * Rules.Seconds / 60:F1} min in {a.Value.Seen.Count} courts, {a.Value.Still * 100 / a.Value.Ticks}% still, {a.Value.Blows} blows, {a.Value.Lost} lost, {a.Value.Finds} finds, {a.Value.Talks} talks, {a.Value.Climbs} climbs")));
                }
            }
            if (crews.Length > 1 || tries > 1)
                foreach (var group in all.GroupBy(r => (r.Crew, r.Habit)))
                    Console.WriteLine($"crew of {group.Key.Crew}, {group.Key.Habit}: won {group.Count(r => r.Won)} of {group.Count()} (" +
                        string.Join(", ", group.GroupBy(r => r.Seed).Select(s => $"seed {s.Key} {s.Count(r => r.Won)} of {s.Count()}")) +
                        $"), {group.Average(r => r.Minutes):F1} min, {group.Average(r => r.Down.Count):F1} went down, {group.Average(r => r.Down.Count(f => f.Up >= 0)):F1} got up, {group.Average(r => r.Down.Count(f => f.Dead >= 0)):F1} died; ended in " +
                        string.Join(", ", group.Where(r => !r.Won).GroupBy(r => r.Where).OrderByDescending(g => g.Count()).Select(g => $"{g.Key} {g.Count()}")));
            foreach (var group in all.GroupBy(r => r.Habit))
            {
                Console.WriteLine($"{group.Key}: won {group.Count(r => r.Won)} of {group.Count()}, {group.Average(r => r.Minutes):F1} min on average");
                foreach (string stage in group.SelectMany(r => r.Stage.Keys).Distinct())
                {
                    var seen = group.Where(r => r.Stage.ContainsKey(stage)).ToList();
                    Console.WriteLine($"    {stage,-9} reached {seen.Count,2}, ended {seen.Count(r => !r.Won && r.Where == stage),2}, {seen.Average(r => r.Stage[stage]) * Rules.Seconds / 60:F1} min, {seen.Average(r => r.Toll.GetValueOrDefault(stage)):F1} health lost");
                }
            }
            foreach (var group in all.Where(r => r.Boss.Length > 0).GroupBy(r => r.Boss).OrderBy(g => g.Key))
                Console.WriteLine($"{group.Key}: met {group.Count()}, beaten {group.Count(r => r.Stage.ContainsKey("Chest"))}, " +
                    string.Join(", ", group.GroupBy(r => r.Habit).Select(h => $"{h.Key} {h.Count(r => r.Stage.ContainsKey("Chest"))} of {h.Count()}")) +
                    $", {group.Average(r => r.Stage.GetValueOrDefault("Warden")) * Rules.Seconds:F0} s and {group.Average(r => r.Toll.GetValueOrDefault("Warden")):F1} health on average");
            if (played == 0) return; // only the ways were asked for
            Console.WriteLine($"the Hunter: stalked {all.Sum(r => r.Stalked)} times, ran in {all.Sum(r => r.Chased)} times and was driven off {all.Sum(r => r.Driven)} times in {played} runs, never went further than {all.Max(r => r.Leap):F2} m in a tick" +
                (all.Min(r => r.Silent) < int.MaxValue ? $", and could be heard {all.Min(r => r.Silent) * Rules.Seconds:F1} s before it struck at the least" : ""));
            Require(all.Max(r => r.Leap) < .6f, "the Hunter appeared out of nothing");
            Console.WriteLine($"Played {played} runs, won {won}, lost {played - won - stuck}, stuck {stuck}");
            Require(stuck == 0, "a run could not be finished");
        }
    }
}
