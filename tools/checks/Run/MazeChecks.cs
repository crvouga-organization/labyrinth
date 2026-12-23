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
        // How long somebody would take who has never seen a map of it. They
        // look into every way they pass, turn back at blind ends, stop to
        // read, talk, search and fight, and forget nothing. An estimate, and
        // the numbers it stands on are these.
        const float Stroll = 2.6f, Hurry = 3.1f;            // metres a second, looking about, and on the way out
        const float Look = 7, Fight = 22, Search = 7, Chat = 35, Riddle = 170, Boss = 110, Lock = 75, Easy = 110, Hard = 190; // seconds
        const float Ashore = 11 * 60;                       // the town, its errands, and the road to the gate

        static string Explore(IIsland island)
        {
            var plan = RunPlan.For(island, 0);
            var bays = plan.Maze.Bays;
            const int walks = 40;
            var times = new List<float>();
            float courts = 0, metres = 0, back = 0;
            for (int walk = 0; walk < walks; walk++)
            {
                ulong roll = Rules.Stream(island.Seed, 0x506163 + (ulong)walk);
                int here = plan.Maze.Entry, turn = 0;
                float time = Ashore, far = 0;
                var seen = new HashSet<int>();
                void Enter(int bay)
                {
                    here = bay;
                    if (!seen.Add(bay)) return;
                    time += Look;
                    if (plan.Lairs.Any(l => l.Bay == bay && !l.Woken && l.Threat == 1)) time += Fight;
                    // Nobody leaves a puzzle alone that they have walked in on.
                    foreach (var p in plan.Puzzles) if (p.Bay == bay) time += p.Hard ? Hard : Easy;
                    foreach (var s in plan.Spots)
                    {
                        if (plan.Maze.Find(s.At) != bay) continue;
                        time += s.Kind switch
                        {
                            SpotKind.Person => Chat, SpotKind.Tablet or SpotKind.Mural => Search, SpotKind.RuneCoffer or SpotKind.BellCoffer or SpotKind.TurnCoffer => Riddle,
                            _ when s.Holds => Search, _ => 0
                        };
                    }
                }
                Enter(here);
                foreach (Ring ring in new[] { Ring.Hedge, Ring.Stone })
                {
                    // On until the way into the next ring turns up. Nobody
                    // passes a door they have found to finish a corridor.
                    int goal = Enumerable.Range(0, bays.Count).First(i => bays[i].Ring == ring + 1 && Enumerable.Range(0, 4).Any(d => plan.Maze.Beside(i, d) is var n && n >= 0 && bays[n].Ring == ring && (bays[i].Links & 1 << d) != 0));
                    while (true)
                    {
                        // The nearest court not yet looked into, in the same ring.
                        var gap = new Dictionary<int, int> { [here] = 0 };
                        var queue = new Queue<int>(new[] { here });
                        var near = new List<int>();
                        int best = int.MaxValue;
                        while (queue.Count > 0)
                        {
                            int i = queue.Dequeue();
                            if (gap[i] >= best) break;
                            for (int d = 0; d < 4; d++)
                            {
                                if ((bays[i].Links & 1 << d) == 0) continue;
                                int n = plan.Maze.Beside(i, d);
                                if (n < 0 || gap.ContainsKey(n) || bays[n].Ring != ring && n != goal || bays[n].Depth < 0) continue;
                                gap[n] = gap[i] + 1;
                                if (!seen.Contains(n)) { near.Add(n); best = gap[n]; } else queue.Enqueue(n);
                            }
                        }
                        near.RemoveAll(n => gap[n] > best);
                        if (near.Count == 0) break;
                        int to = near.Contains(goal) ? goal : near[(int)(Rules.Unit(roll, (ulong)turn++) * near.Count) % near.Count];
                        far += gap[to] * Maze.Pitch; time += gap[to] * Maze.Pitch / Stroll;
                        Enter(to);
                        if (to == goal) break;
                    }
                    time += Lock;
                }
                time += Boss;
                int home = plan.Route(plan.Maze.Heart, plan.Maze.Entry, fallen: true).Length;
                float out1 = home * Maze.Pitch * 1.25f / Hurry + RunRules.Waves * Fight * .7f + 6 * Fight * .5f + 240;
                time += out1; back += out1;
                times.Add(time / 60); courts += seen.Count; metres += far;
            }
            times.Sort();
            return $"seed {island.Seed}: a person {times[walks / 10]:F0} to {times[walks * 9 / 10]:F0} min, middle {times[walks / 2]:F0}, {courts / walks:F0} of {bays.Count} courts seen, {metres / walks:F0} m on the way in, {back / walks / 60:F0} min out";
        }

        // Every trial has a sailor of its own on an island of its own, with
        // nothing on them and nothing done. One who had robbed a loft before
        // went through the floors in the mail they had found there.
        static readonly (string Name, int Mates, Func<HuntBot, IEnumerable<(string What, bool Good, string Note)>> Try)[] Trials =
        {
            ("stairs", 0, b => b.TryStairs()), ("foes", 0, b => b.TryFoes()), ("hunter", 0, b => b.TryHunter()),
            ("tombs", 0, b => b.TryGraves()), ("tombs", 1, b => b.TryGravesTogether()),
            ("floors", 0, b => b.TryFloors(false)), ("floors", 1, b => b.TryFloors(true)),
            ("deeds", 0, b => b.TryMaze()), ("loads", 0, b => b.TryLoads()), ("stakes", 1, b => b.TryStakes()),
            ("herds", 0, b => b.TryHerds())
        };

        // Everything near one point that could stop somebody, for when a
        // log says that something did.
        static void Around(IIsland island, Point at)
        {
            var plan = RunPlan.For(island, 0);
            int bay = plan.Maze.Find(at);
            Console.WriteLine($"{at} court {bay} at {(bay < 0 ? default : plan.Maze.Bays[bay].At)} in {plan.AreaAt(at)}, ground {island.Sample(at).Y:F2}, depth {island.Sample(at).Depth:F2}");
            foreach (var b in plan.Built.All.Where(b => b.Gap(at) < 2.5f)) Console.WriteLine($"  built {b.Kind} {b.At} half {b.Half} from {b.Bottom:F2} to {b.Top:F2} rise {b.Rise} gap {b.Gap(at):F2}");
            foreach (var h in plan.Hazards.Where(h => h.At.Distance(at) < 4)) Console.WriteLine($"  hazard {h.Kind} {h.At} reach {h.Reach:F2}");
            foreach (var s in plan.Spots.Where(s => s.At.Distance(at) < 3)) Console.WriteLine($"  spot {s.Kind} {s.Arg} {s.At} y {s.Y:F2} solid {s.Solid:F2}");
            foreach (var w in island.Walls.Where(w => MathF.Abs(w.Center.X - at.X) < w.Half.X + 2 && MathF.Abs(w.Center.Z - at.Z) < w.Half.Z + 2)) Console.WriteLine($"  wall {w.Center} half {w.Half} top {w.Top:F2}");
            foreach (var r in Stones.For(island, plan).All.Where(r => r.At.Distance(at) < r.Radius + 3)) Console.WriteLine($"  stone {r.At} radius {r.Radius:F2} gap {r.At.Distance(at) - r.Radius:F2}");
            foreach (var r in IslandRelief.For(island).Rocks.Where(r => r.Center.Distance(at) < r.Radius * 1.25f + 3)) Console.WriteLine($"  rock {r.Center} radius {r.Radius:F2} gap {r.Center.Distance(at) - r.Radius:F2}");
            foreach (var r in IslandRelief.For(island).Timber.Where(r => r.Center.Distance(at) < 6)) Console.WriteLine($"  log {r.Center} bounds {r.Bounds}");
            for (int z = 3; z >= -3; z--) Console.WriteLine("  ground " + string.Join(" ", Enumerable.Range(-3, 7).Select(x => (island.Sample(at + new Point(x, z) * .5f).Y).ToString("F2"))));
            foreach (var m in IslandRelief.For(island).Masonry.Where(m => m.Center.Distance(at) < 5)) Console.WriteLine($"  slab {m.Center} bounds {m.Bounds}");
            if (bay < 0) return;
            // The whole court from above, north up, in half metres.
            Console.WriteLine($"  open {string.Join(" ", Enumerable.Range(0, 4).Where(d => plan.Maze.Open(bay, d)).Select(d => "+X +Z -X -Z".Split(' ')[d]))}");
            for (int z = 12; z >= -12; z--)
                Console.WriteLine("  " + string.Concat(Enumerable.Range(-12, 25).Select(x =>
                {
                    Point p = plan.Maze.Bays[bay].At + new Point(x, z) * .5f;
                    float y = island.Sample(p).Y;
                    return p.Distance(at) < .3f ? '@' : island.Walls.Any(w => w.Contains(p, .32f)) ? '#' : Stones.For(island, plan).Blocked(p, y, .32f) ? 'o' :
                        plan.Built.All.Any(b => b.Gap(p) < .32f && b.Bottom < y + 1.2f && b.TopAt(p - b.At) > y + .4f) ? 'x' : '.';
                })));
        }

        // Where to stand to see the floors and the tombs, for tools/studio/shoot.sh.
        static IEnumerable<string> Views(IIsland island)
        {
            var plan = RunPlan.For(island, 0);
            string From(string name, Point eye, float up, Point to, float over) => $"{name} {eye.X:F1},{eye.Z:F1} {up:F2} {to.X:F1},{to.Z:F1} {over:F2} .36";
            int n = 0;
            foreach (var loft in plan.Lofts)
            {
                if (loft.Area != AreaKind.Ruins || loft.Gap != GapKind.Boards) continue;
                Point c = plan.Maze.Bays[loft.Bay].At, mid = (loft.Near + loft.Far) * .5f, d = mid - c;
                Point back = MathF.Abs(d.X) > MathF.Abs(d.Z) ? new Point(MathF.Sign(d.X), 0) : new Point(0, MathF.Sign(d.Z));
                yield return From($"floor{++n}", c - back * 3.4f + back.Right * .8f, 1.62f, mid, 1.7f);
                yield return From($"above{n}", loft.Near - (loft.Far - loft.Near).Unit * .5f, loft.Deck - island.Sample(loft.Near).Y + 1.62f, loft.Far, loft.Deck - island.Sample(loft.Far).Y - .2f);
            }
            n = 0;
            foreach (var h in plan.Hazards)
                if (h.Kind == HazardKind.Axe && n < 12) yield return From($"axe{++n}{(h.Hang < Hazard.Gantry ? "low" : "")}", h.At + (plan.Maze.Bays[h.Bay].At - h.At).Unit * 5.4f + h.Along * .9f, 1.62f, h.At, 1.7f);
            // From where somebody stands who has just heard the gate fall shut.
            var works = island.Works;
            yield return From("lever", works.Sluice.Along(5.5f), 1.62f, works.Latch, .6f);
            yield return From("levernear", works.Latch + works.Sluice.Outward * 2.2f, 1.62f, works.Latch, .3f);
            n = 0;
            foreach (var grave in plan.Graves)
            {
                var s = plan.Spots[grave.Spot];
                yield return From($"{grave.Sign.ToString().ToLowerInvariant()}{++n}", s.At + s.Facing * (s.Solid + 1.5f) + s.Facing.Right * .7f, 1.62f, s.At, .85f);
            }
        }

        static void MazeChecks(string[] args)
        {
            ulong first = 7;
            int count = 1, threads = 4;
            string charts = null, only = null;
            bool log = false, ways = false, pace = false, tally = false, views = false, ladders = false, walls = false, flags = false;
            Point? look = null, stand = null, toward = null;
            for (int i = 1; i < args.Length; i++)
                switch (args[i])
                {
                    case "--seed": first = Rules.ParseSeed(args[++i]); break;
                    case "--count": count = int.Parse(args[++i]); break;
                    case "--charts": charts = args[++i]; break;
                    case "--threads": threads = int.Parse(args[++i]); break;
                    case "--log": log = true; break;
                    case "--ways": ways = true; break;
                    case "--pace": pace = true; break;
                    case "--tally": tally = true; break;
                    case "--views": views = true; break;
                    case "--ladders": ladders = true; break;
                    case "--walls": walls = true; break;
                    case "--flags": flags = true; break;
                    case "--only": only = args[++i]; break;
                    case "--at": var xz = args[++i].Split(','); look = new Point(float.Parse(xz[0]), float.Parse(xz[1])); break;
                    case "--stand": var on = args[++i].Split(','); stand = new Point(float.Parse(on[0]), float.Parse(on[1])); if (on.Length > 3) toward = new Point(float.Parse(on[2]), float.Parse(on[3])); break;
                    default: throw new ArgumentException("Use maze [--seed ID] [--count N] [--charts DIRECTORY] [--threads N] [--log] [--ways] [--pace] [--tally] [--views] [--ladders] [--walls] [--flags] [--only stairs|foes|hunter|tombs|floors|deeds|loads|stakes|herds] [--at X,Z] [--stand X,Z[,X,Z]]");
                }
            var totals = new SortedDictionary<string, (int Good, int All)>();
            var faults = new List<string>();
            var given = new SortedDictionary<AreaKind, Tally>();
            Parallel.For(0, count, new ParallelOptions { MaxDegreeOfParallelism = threads }, n =>
            {
                ulong seed = unchecked(first + (ulong)n);
                string saved = charts == null ? null : Path.Combine(charts, seed + ".chart");
                Chart chart = saved != null && File.Exists(saved) ? Surveyor.Read(File.ReadAllBytes(saved), seed) : Surveyor.Create(seed, null, CancellationToken.None);
                if (pace)
                {
                    foreach (var island in new IIsland[] { chart.First, chart.Second }) { var line = Explore(island); lock (totals) Console.WriteLine(line); }
                    return;
                }
                if (tally) { foreach (var island in new IIsland[] { chart.First, chart.Second }) { RunPlan.For(island, 0); lock (given) Count(island, given, log); } return; }
                if (views) { lock (totals) foreach (string line in Views(chart.First)) Console.WriteLine(line); return; }
                if (look is Point spot)
                {
                    using var one = new HuntBot(chart, false, Players[0]);
                    lock (totals) { Around(chart.First, spot); if (only == "hunter") foreach (string line in one.Follow(spot)) Console.WriteLine(line); if (only == "foes") foreach (string line in one.Trail(spot)) Console.WriteLine(line);
                        if (only == "herds") { foreach (var (what, good, note) in one.TryHerds(spot)) if (!good) Console.WriteLine($"{what}: {note}"); foreach (string line in one.Lines) Console.WriteLine(line); } }
                    return;
                }
                if (stand is Point here)
                {
                    using var one = new HuntBot(chart, false, Players[0]);
                    lock (totals) Console.WriteLine($"{here}: {one.Leave(here, toward)}");
                    return;
                }
                if (ladders)
                {
                    // Only the ladders and the ropes, over many islands.
                    foreach (var island in new IIsland[] { chart.First, chart.Second })
                    {
                        var plan = RunPlan.For(island);
                        lock (totals)
                        {
                            var (good, all) = totals.GetValueOrDefault("ladders");
                            try { CheckLadders(island, plan, new Labyrinth.Rendering.MazePieces(plan, island)); good++; }
                            catch (InvalidDataException e) { faults.Add(e.Message); }
                            totals["ladders"] = (good, all + 1);
                        }
                    }
                    return;
                }
                if (flags)
                {
                    // Only the paved floors, over many islands.
                    foreach (var island in new IIsland[] { chart.First, chart.Second })
                    {
                        string line = null, fault = null;
                        try { line = CheckFlags(island, RunPlan.For(island)); } catch (InvalidDataException e) { fault = e.Message; }
                        lock (totals)
                        {
                            if (line != null) Console.WriteLine(line); else faults.Add(fault);
                            var (good, all) = totals.GetValueOrDefault("flags");
                            totals["flags"] = (good + (line != null ? 1 : 0), all + 1);
                        }
                    }
                    return;
                }
                if (walls)
                {
                    // Only what is left out behind walls. The courts as well for a single seed.
                    foreach (var island in new IIsland[] { chart.First, chart.Second })
                    {
                        var plan = RunPlan.For(island);
                        var maze = count == 1 ? new Labyrinth.Rendering.MazeDrawing(plan, island).Finish() : null;
                        var sight = maze?.Walls ?? new Labyrinth.Rendering.WallSight(plan, island);
                        string line = null, fault = null;
                        try { line = CheckWalls(island, plan, sight, maze?.Beds, maze?.Sight); } catch (InvalidDataException e) { fault = e.Message; }
                        lock (totals)
                        {
                            if (line != null) Console.WriteLine(line); else faults.Add(fault);
                            var (good, all) = totals.GetValueOrDefault("walls");
                            totals["walls"] = (good + (line != null ? 1 : 0), all + 1);
                        }
                    }
                    return;
                }
                if (ways)
                {
                    // Only whether every court and spot can be walked to.
                    foreach (var island in new IIsland[] { chart.First, chart.Second })
                        try { CheckWays(island); lock (totals) totals["ways"] = (totals.GetValueOrDefault("ways").Good + 1, totals.GetValueOrDefault("ways").All + 1); }
                        catch (InvalidDataException e) { lock (totals) { totals["ways"] = (totals.GetValueOrDefault("ways").Good, totals.GetValueOrDefault("ways").All + 1); faults.Add(e.Message); } }
                    return;
                }
                var jobs = Trials.Where(t => only == null || t.Name == only).SelectMany(t => new[] { (t, false), (t, true) }).ToList();
                Require(jobs.Count > 0, $"there is no trial called {only}");
                Parallel.ForEach(jobs, new ParallelOptions { MaxDegreeOfParallelism = count == 1 ? threads : 1 }, job =>
                {
                    var (trial, second) = job;
                    using var bot = new HuntBot(chart, second, Players[0], trial.Mates);
                    foreach (var (what, good, note) in trial.Try(bot))
                        lock (totals)
                        {
                            var t = totals.TryGetValue(what, out var had) ? had : default;
                            totals[what] = (t.Good + (good ? 1 : 0), t.All + 1);
                            if (!good) faults.Add($"seed {(second ? chart.Second : chart.First).Seed} {what}: {note}");
                        }
                    if (log) lock (totals) foreach (string line in bot.Lines) Console.WriteLine(line);
                });
            });
            if (tally) Console.Write(Show(given));
            foreach (var fault in faults.OrderBy(f => f, StringComparer.Ordinal).Take(log ? 400 : 40)) Console.WriteLine(fault);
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

        // Whether a ladder still lies along the top of some wall.
        bool Drawn() => plan.Spots.Any(s => s.Kind == SpotKind.Ladder && s.Arg == 1 && plan.Spots[s.Link].Arg == 0);
        // The honest one gives the rule of the place, word for word.
        bool Told(Person who, bool honest) => RunStory.Fill(plan.Read(Me.Page).Line, plan).Contains(MazeAreas.Card(plan.Home(who)).Rule) == honest;

        // Whether somebody left standing here can walk to the middle of the court.
        internal string Leave(Point at, Point? toward = null)
        {
            float y = MathF.Max(site.Sample(at).Y, plan.Built.Footing(at, float.MaxValue, Run, 0, out int on));
            game.Place(0, at, y);
            for (int i = 0; i < 5; i++) Tick();
            string stood = $"stood at {Here} y {Self.Y:F2} on {(on < 0 ? "the ground" : plan.Built.All[on].Kind.ToString())}";
            if (toward is Point straight)
            {
                for (int i = 0; i < 60 && Here.Distance(straight) > .3f; i++) { if (i % 6 == 0) stood += $"\n  {Here} y {Self.Y:F2}"; Tick((straight - Here).Unit, straight - Here); }
                return stood + $", came to {Here} y {Self.Y:F2}, {game.Trace(0, (straight - Here).Unit * 4)}{Beside()}";
            }
            try { Go(plan.Maze.Bays[plan.Maze.Find(at)].At, .6f); return stood + $", walked to {Here}"; }
            catch (System.IO.InvalidDataException e) { return stood + $", {e.Message} at {Here} y {Self.Y:F2}"; }
            catch (Blocked e) { return stood + $", blocked at {Here} y {Self.Y:F2}: {e.Message}"; }
        }

        internal IEnumerable<(string What, bool Good, string Note)> TryStairs()
        {
            // Whoever stops on a stair, wherever they can get to on it, can go
            // on up or back down by walking straight at it. They come to the
            // place on foot, from below or from above, as anybody would.
            watch = () => game.Mend(0);
            foreach (var b in plan.Built.All.Where(b => b.Kind == BuiltKind.Stairs).ToList())
            {
                Point up = b.Rise.Unit, side = up.Right;
                float half = b.Rise.X != 0 ? b.Half.X : b.Half.Z, wide = b.Rise.X != 0 ? b.Half.Z : b.Half.X;
                float head = b.Top + b.Rise.Length;
                // The wall behind keeps a body off the last of it. Where the
                // stair serves a bank they step across from that, as they do in play.
                Point foot = Foot(b), top = b.At + up * (half - .8f), high = top;
                foreach (var c in plan.Built.All)
                    if (c.Kind == BuiltKind.Plinth && c.Bay == b.Bay && c.Gap(b.At) < wide + .1f && MathF.Abs(c.Top - head) < .3f) high = c.At;
                // The solver of the checks refuses a whole step at a corner of
                // the old wall where the real one slides along it. Whoever is
                // not getting anywhere pushes a little to the side, as people do.
                void Stride(Point to, int ticks)
                {
                    Point last = Here;
                    int idle = 0;
                    for (int i = 0; i < ticks && Here.Distance(to) > .08f; i++)
                    {
                        float lean = idle < 6 ? 0 : (idle / 6 & 1) == 0 ? .7f : -.7f;
                        Tick(Point.Forward((to - Here).Yaw + lean) * MathF.Min(1, Here.Distance(to) * 4), to - Here);
                        idle = Here.Distance(last) < .02f ? idle + 1 : Math.Max(0, idle - 2);
                        last = Here;
                    }
                }
                for (int n = 0; n < 24; n++)
                {
                    // Four steps of it by the middle and both edges, from below and above. Half go on, half go back.
                    float along = new[] { -.7f, 0, .55f, .95f }[n & 3], across = (n / 4 % 3 - 1) * 1.2f;
                    bool above = n >= 12, down = (n + n / 4 + n / 12 & 1) == 0;
                    Point start = above ? high : foot, aim = b.At + up * (along * half) + side * (across * wide), to;
                    // A surge sweeps people off their feet, which is its business
                    // and not the stair's. Wait until there is time between two.
                    while (plan.AreaOf(b.Bay) == AreaKind.Flood && Run.Ticks % RunRules.SurgePeriod is var beat && (beat < RunRules.SurgeLength || beat > RunRules.SurgePeriod - RunRules.SurgeRoar - 200)) Tick();
                    game.Place(0, start, MathF.Max(site.Sample(start).Y, plan.Built.Footing(start, float.MaxValue, Run, Run.Ticks, out _)));
                    for (int i = 0; i < 4; i++) Tick();
                    Stride(aim, 70);
                    for (int i = 0; i < 6; i++) Tick();
                    Point rest = Here;
                    float from = Self.Y;
                    // Over the side is over the side. That is a way down too.
                    down |= from < head - 2 * b.Rise.Length - .1f || MathF.Abs((rest - b.At).Dot(side)) > wide || MathF.Abs((rest - b.At).Dot(up)) > half;
                    to = down ? foot : top;
                    Stride(to, 110);
                    bool there = Here.Distance(to) < .5f || !down && Self.Y > head - .5f;
                    yield return ("stair", there, $"{(down ? "down" : "up")} from {rest} y {from:F2}, come from {(above ? "above" : "below")}, got to {Here} y {Self.Y:F2} instead of {to} in {plan.AreaOf(b.Bay)}");
                }
            }
            watch = null;
        }

        // Whatever leaps, rolls or is thrown somewhere can walk off again. A
        // foe that is wedged can be neither fought nor fled from fairly.
        internal IEnumerable<(string What, bool Good, string Note)> TryFoes()
        {
            var bays = plan.Maze.Bays;
            for (int i = 0; i < bays.Count; i++)
            {
                if (bays[i].Depth < 0 || game.Lit(i)) continue;
                int next = Enumerable.Range(0, 4).Where(d => game.Lets(i, d)).Select(d => plan.Maze.Beside(i, d)).FirstOrDefault(n => n >= 0 && bays[n].Depth >= 0, -1);
                // Where every way is shut there is still the middle to go to.
                Point goal = bays[next < 0 ? i : next].At;
                var walk = game.Walk(i);
                foreach (var kind in i == plan.Maze.Heart ? Enum.GetValues<FoeKind>().Where(Foes.Boss) : new[] { FoeKind.Sentinel, FoeKind.Hound, FoeKind.Crawler }) // the Hunter walks by the solver, not by this
                    for (int n = 0; n < 121; n++)
                    {
                        Point at = bays[i].At + new Point(n % 11 - 5, n / 11 - 5);
                        if (!walk.Contains((n % 11 * 4 - 20, n / 11 * 4 - 20)) || !game.Room(at)) continue;
                        Point end = game.Prowl(kind, at, goal, 8 * Rules.Hz);
                        bool away = end.Distance(at) > 1 || end.Distance(goal) < 1.6f || kind == FoeKind.Hound && game.Thin(end, goal);
                        yield return (i == plan.Maze.Heart ? "boss let go" : "foe let go", away, away ? "" : $"{kind} at {at} in {plan.AreaOf(i)} got to {end}: {game.Held(kind, end, goal)}");
                        if (end.Distance(goal) > 1.6f) yield return ("  held up", true, $"{kind}");
                    }
            }
        }

        // The same of the Hunter, who has a body and walks by the solver. It
        // starts behind furniture and in nooks, a few hundred of them spread
        // over the whole island, with an errand in the next court.
        internal IEnumerable<(string What, bool Good, string Note)> TryHunter()
        {
            var bays = plan.Maze.Bays;
            var starts = new List<(Point At, int Next)>();
            game.Place(0, Here, Self.Y);
            watch = () => game.Nurse(0);
            for (int i = 0; i < bays.Count; i++)
            {
                if (bays[i].Depth < 0 || i == plan.Maze.Heart || game.Lit(i)) continue;
                int next = Enumerable.Range(0, 4).Where(d => game.Lets(i, d)).Select(d => plan.Maze.Beside(i, d)).FirstOrDefault(n => n >= 0 && bays[n].Depth >= 0 && n != plan.Maze.Heart, -1);
                if (next < 0) continue;
                var walk = game.Walk(i);
                for (int n = 0; n < 121; n++)
                {
                    // Every 90 centimetres, right up to the walls.
                    var (x, z) = ((n % 11 - 5) * 3.75f, (n / 11 - 5) * 3.75f);
                    Point at = bays[i].At + new Point(MathF.Round(x), MathF.Round(z)) * .25f;
                    if (walk.Contains(((int)MathF.Round(x), (int)MathF.Round(z))) && game.Fits(at) && game.Behind(at, bays[next].At)) starts.Add((at, next));
                }
            }
            const int most = 300;
            for (int n = 0; n < Math.Min(most, starts.Count); n++)
            {
                var (at, next) = starts[(int)((long)n * starts.Count / Math.Min(most, starts.Count))];
                game.Loose(at, next);
                // The flood and the books hold it still, as they do everybody.
                var path = new List<string>();
                for (int t = 0, all = 0; t < 8 * Rules.Hz && all < 30 * Rules.Hz && game.Prowler.Distance(at) < 4; all++)
                {
                    if (all % 20 == 0) path.Add($"\n  {all,4} {game.Prowler} {game.Mood}");
                    Tick();
                    if (!game.Dazed) t++;
                }
                Point end = game.Prowler;
                bool away = end.Distance(at) > 1;
                yield return ("Hunter let go", away, away ? "" : $"at {at} in {plan.AreaAt(at)} got to {end}{string.Concat(path)}");
            }
            watch = null;
            game.Place(0, Here, Self.Y);
        }

        // The first eight seconds of other foes from one place.
        internal IEnumerable<string> Trail(Point at)
        {
            int bay = plan.Maze.Find(at);
            int next = Enumerable.Range(0, 4).Where(d => game.Lets(bay, d)).Select(d => plan.Maze.Beside(bay, d)).FirstOrDefault(n => n >= 0 && plan.Maze.Bays[n].Depth >= 0, -1);
            Point goal = plan.Maze.Bays[next < 0 ? bay : next].At;
            foreach (var kind in new[] { FoeKind.Sentinel, FoeKind.Hound, FoeKind.Crawler })
                for (int t = 0; t <= 8 * Rules.Hz; t += 12)
                {
                    Point end = game.Prowl(kind, at, goal, t);
                    yield return $"{kind} {t,4} {end}: {game.Held(kind, end, goal)}";
                }
        }

        // Its first four seconds from one place, a line every fifth of a second.
        internal IEnumerable<string> Follow(Point at)
        {
            int bay = plan.Maze.Find(at);
            game.Place(0, Here, Self.Y);
            game.Loose(at, Enumerable.Range(0, 4).Where(d => game.Lets(bay, d)).Select(d => plan.Maze.Beside(bay, d)).First(n => n >= 0 && plan.Maze.Bays[n].Depth >= 0 && n != plan.Maze.Heart));
            for (int t = 0; t < 4 * Rules.Hz; t++)
            {
                if (t % 6 == 0) yield return $"{t,4} {game.Prowler} {game.Mood}";
                Tick();
            }
        }

        internal IEnumerable<(string What, bool Good, string Note)> TryMaze()
        {
            var bays = plan.Maze.Bays;
            string Last() => report.Log.Count == 0 ? "" : report.Log[^1];
            (bool, string) Attempt(Point at, Func<bool> what)
            {
                game.Place(0, at, site.Sample(at).Y);
                watch = () => game.Mend(0);
                Tick();
                try { return (what(), Last()); }
                catch (System.IO.InvalidDataException e) { return (false, "contact, " + e.Message + " after " + Last()); }
                catch (Blocked e) { return (false, "blocked, " + e.Message + " after " + Last()); }
                catch (RunOver e) { return (false, "over, " + e.Message + " after " + Last()); }
                finally { watch = null; }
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
            // Everybody who lives here, and what comes of dealing with them.
            for (int i = 0; i < plan.Spots.Count; i++)
            {
                var s = plan.Spots[i];
                if (s.Kind != SpotKind.Person || s.Arg < (byte)Person.Una || s.Arg > (byte)Person.Esker) continue;
                var who = (Person)s.Arg;
                var (good, note) = Attempt(s.At + s.Facing * (s.Solid + 1.2f), () => Meet(who));
                yield return ("person", good, $"{who}: {note}");
                if (!good) continue;
                Run.Coins = 40;
                Array.Clear(Me.Pocket, 0, Me.Pocket.Length); Array.Clear(Me.Count, 0, Me.Count.Length);
                Me.Stow(Ware.Bread, 1);
                bool done = who switch
                {
                    Person.Halvard => Reply(c => c.Take == Ware.Bread) && (!Drawn() || Run.Spots.Where((x, k) => plan.Spots[k].Kind == SpotKind.Ladder && plan.Spots[k].Arg == 1 && plan.Spots[plan.Spots[k].Link].Arg == 0 && (x & RunState.Opened) != 0).Any()),
                    Person.Dask => Reply(c => c.Deed == Deed.Duel) && Enumerable.Range(0, Run.FoeCount).Count(k => Run.Foes[k].Alive && Run.Foes[k].Kind == FoeKind.Rival) == 2 && !Run.Present(i),
                    Person.Maren => Turnto(Talk.MarenThread) && Reply(c => c.Deed == Deed.Vow) && Run.Knows(Mark.Threaded) && Me.Most == RunRules.Health - 2,
                    Person.Esker => Reply(c => c.Set == Mark.WorksHeld) && Run.Still(HazardKind.Axe) && Run.Still(HazardKind.Hand),
                    Person.Ibb => Turnto(Talk.IbbWake), Person.Una => Turnto(Talk.UnaLive),
                    Person.Merrit => Turnto(Talk.MerritRule) && Told(who, plan.MerritHonest), _ => Turnto(Talk.MerrowRule) && Told(who, !plan.MerritHonest)
                };
                yield return ("deal", done, $"{who} on page {Me.Page}, offered {Me.Hint}");
            }
            // Stand where the hand sweeps and be struck, stand outside the ring and not.
            // Whoever walks through without looking is struck now and then, and
            // whoever waits for the moment always gets one, laden and awake too.
            foreach (var h in plan.Hazards.Where(h => h.Kind == HazardKind.Axe))
                foreach (bool awake in new[] { false, true })
                {
                    int period = Hazard.Period(h.Kind, awake), struck = 0;
                    for (int start = 0; start < period; start++)
                    {
                        bool hit = false;
                        for (int t = 0; t < 2 * Rules.Hz && !hit; t++)
                            hit = h.Strikes(h.At + h.Along.Right * (3.1f * t * Rules.Seconds - 1.5f), h.Y, Mechanics.SailorRadius, start + t, awake);
                        if (hit) struck++;
                    }
                    float share = struck / (float)period;
                    var arch = plan.Built.All.Where(b => b.Bay == h.Bay && b.Top > h.Y + .4f && b.Bottom < h.Y + 2.4f && b.Gap(h.At + h.Along * (h.Throw + Hazard.AxeHalf)) <= 0).ToList();
                    yield return ("axe", share > .2f && share < .8f && arch.Count == 0, $"{h.At} hangs {h.Hang:F1}, swings {h.Throw:F1}, strikes {share:P0} of those who don't look{(arch.Count > 0 ? ", and cuts into a " + arch[0].Kind : "")}");
                }
            foreach (var h in plan.Hazards.Where(h => h.Kind == HazardKind.Hand).ToList())
            {
                Run.Learn(Mark.None);
                bool Struck(float far)
                {
                    watch = () => game.Calm(); // not the game of this moment, for a reload makes another
                    game.Place(0, h.At + new Point(far, 0), site.Sample(h.At + new Point(far, 0)).Y);
                    if (Run.Still(h.Kind)) return far < Hazard.HandLength;
                    for (int t = 0; t < Hazard.Period(h.Kind, false) + 5; t++) { Tick(); if (Me.Health < Me.Most) return true; }
                    return false;
                }
                yield return ("clock hand", Struck(2.6f) && !Struck(4.6f), $"{h.At}");
            }
            watch = null;
        }

        Action watch; // for a trial that waits for something to go wrong

        // What there is to stand on here, no more than a step above this height.
        float Under(Point at, float y) => MathF.Max(site.Sample(at).Y, plan.Built.Footing(at, y + .7f, Run, Run.Ticks, out _));

        // Whoever carries the treasure may let go of it anywhere they can carry
        // it to, and take it up again: on a stair, against a bank, over a tomb or
        // in the corner of a wall. It is carried there and dropped, never laid
        // there by hand, for a hand can lay it where nobody could.
        internal IEnumerable<(string What, bool Good, string Note)> TryLifts(int most = 260)
        {
            // About lifting it, not about living through the night beside it.
            watch = () => game.Mend(0);
            var goals = new List<(Point From, Point To, string What)>();
            foreach (var b in plan.Built.All)
            {
                if (b.Kind is BuiltKind.Riser or BuiltKind.Door or BuiltKind.Trap or BuiltKind.Raft) continue;
                string what = $"{b.Kind} {b.At} in {b.Area}";
                if (b.Kind == BuiltKind.Stairs)
                    foreach (float along in new[] { -.6f, 0, .6f }) goals.Add((Foot(b), b.At + b.Rise.Unit * (along * MathF.Abs(b.Half.Dot(b.Rise.Unit))), what));
                else
                    foreach (Point way in Maze.Ways) goals.Add((b.At + way * (MathF.Abs(b.Half.Dot(way)) + 1.4f), b.At, what));
            }
            for (int i = 0; i < plan.Maze.Bays.Count; i++)
                foreach (Point way in Maze.Ways) goals.Add((plan.Maze.Bays[i].At + way * 3, plan.Maze.Bays[i].At + way * 5.5f + way.Right * 5.5f, $"corner of {plan.Maze.Bays[i].At} in {plan.AreaOf(i)}"));
            for (int n = 0; n < Math.Min(most, goals.Count); n++)
            {
                var (from, to, what) = goals[(int)((long)n * goals.Count / Math.Min(most, goals.Count))];
                if (plan.Maze.Find(from) < 0 || site.Sample(from).Depth > .3f || !game.Room(from)) continue;
                // Nobody carries it, or anything else, through stakes.
                Point step = (to - from) * .1f;
                if (plan.Stakes.Any(s => Enumerable.Range(0, 11).Any(k => MathF.Abs(from.X + step.X * k - s.At.X) < s.Half.X + .6f && MathF.Abs(from.Z + step.Z * k - s.At.Z) < s.Half.Z + .6f))) continue;
                // Somewhere round them there is room for the load to begin with.
                bool begun = false;
                for (int k = 0; k < 8 && !begun; k++)
                {
                    if (!game.Stands(0, from, site.Sample(from).Y, from + Point.Forward(k * MathF.PI / 4))) break;
                    game.Give(0);
                    begun = game.Room(game[BodyId.Tideglass].Position);
                }
                if (!begun) { game.Give(-1); continue; }
                slips = 0;
                report.Ticks = 0; // a bot has patience for one voyage, and this is a hundred small ones
                for (int t = 0; t < 20; t++) Tick(look: to - Here);
                Point last = Here;
                for (int t = 0, idle = 0; t < 60 && idle < 8 && Loaded && Here.Distance(to) > .25f; t++)
                {
                    Tick((to - Here).Unit, to - Here);
                    idle = Here.Distance(last) < .02f ? idle + 1 : 0;
                    last = Here;
                }
                bool slipped = !Loaded;
                if (Loaded) Tick(verb: Verb.Drop);
                for (int t = 0; t < 45; t++) Tick();
                Body item = game[BodyId.Tideglass];
                var (stood, height) = (Here, Self.Y);
                for (int t = 0; t < 12; t++) Tick(look: item.Position - Here);
                item = game[BodyId.Tideglass];
                // Round a corner nobody reaches it. What can be reached is offered.
                bool once = game.Hint(0).Action == UseAction.Lift || !game.Within(0);
                string first = $"offers {game.Hint(0).Action}, {game.Slip(0)}";
                int sides = 0;
                string why = "nobody can stand beside it";
                for (int k = 0; k < 24; k++)
                {
                    Point stand = item.Position + Point.Forward(k * MathF.PI / 12) * .85f;
                    if (!game.Stands(0, stand, Under(stand, item.Y), item.Position)) continue;
                    if (game.Hint(0).Action == UseAction.Lift) sides++;
                    else why = $"offers {game.Hint(0).Action} to {Self.Life}, {game.Slip(0)}";
                }
                game.Place(0, stood, height);
                int began = Run.Ticks, tries = 0;
                string note = "";
                // Somebody who knows the maze stands still while the pages fly
                // and climbs a stair before the flood. That takes its time.
                try { for (; !Loaded && Run.Ticks - began < 90 * Rules.Hz; tries++) Regrip(); }
                catch (Exception e) when (e is System.IO.InvalidDataException or Blocked or RunOver) { note = e.Message; }
                string where = $"{what}: from {from} to {to}, {(slipped ? "slipped" : "let go")} at {stood} y {height:F2} and lies at {item.Position} y {item.Y:F2} on {item.Support}, {sides} sides offer it";
                yield return ("offered at once", once, $"{where}, {first}");
                yield return ("treasure offered", sides > 0, $"{where}, {why}");
                yield return ("treasure lifted", Loaded, $"{where}, {tries} tries, {(Run.Ticks - began) / Rules.Hz} s, now {Here} y {Self.Y:F2}: {note}");
            }
            watch = null;
            game.Give(-1);
        }

        // Nobody walks in the Library while the books are up, and from the water
        // in the Flood everybody flees to a bank. Right after they have gone down
        // there is time to reach a ladder. The treasure keeps the maze awake.
        void Quieten(AreaKind area)
        {
            if (area is not (AreaKind.Library or AreaKind.Flood)) return;
            int period = area == AreaKind.Library ? RunRules.FlyAwake : RunRules.SurgePeriodAwake;
            int down = area == AreaKind.Library ? RunRules.FlyAwake * 2 / 5 : RunRules.SurgeLength;
            for (int t = 0; t < period && (Run.Ticks % period < down || Run.Ticks % period > down + 8); t++) { game.Mend(0); Tick(); }
        }

        // Over every ladder, both ways, with both arms round the treasure.
        // Last of all, for it wakes the maze.
        internal IEnumerable<(string What, bool Good, string Note)> TryLoads()
        {
            foreach (var one in TryLifts()) yield return one;
            for (int i = 0; i < plan.Spots.Count; i++)
            {
                var s = plan.Spots[i];
                if (s.Kind != SpotKind.Ladder || s.Arg > 1 || plan.Spots[s.Link].Arg > 1) continue;
                Run.Spots[i] |= RunState.Opened;
                Run.Spots[s.Link] |= RunState.Opened;
                Point start = s.At + (s.At - plan.Spots[s.Link].At).Unit * 1.8f;
                game.Place(0, start, site.Sample(start).Y);
                Quieten(plan.AreaAt(s.At));
                game.Place(0, start, site.Sample(start).Y);
                Tick();
                Turnface(s.At);
                game.Give(0);
                string lost = null;
                watch = () => { game.Mend(0); if (lost == null && !Loaded) lost = $"it slipped at {Here} y {Self.Y:F2}, climbing {Me.Climb}, {game.Slip(0)}"; };
                bool good = false;
                string note = "";
                try { Tick(); good = Descend(i) && Loaded; note = report.Log.Count == 0 ? "" : report.Log[^1]; }
                catch (Exception e) when (e is System.IO.InvalidDataException or Blocked or RunOver) { note = e.Message; }
                watch = null;
                yield return ("ladder loaded", good, $"{s.At} y {s.Y:F2} from {start} in {plan.AreaAt(s.At)}: {lost ?? "still held"}, at {Here}, offered {Me.Hint}, {note}");
                game.Give(-1);
            }
        }
    }
}
