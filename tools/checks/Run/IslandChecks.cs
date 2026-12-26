using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Labyrinth.Checks.Run;
using Labyrinth.Contracts;
using Labyrinth.Player;
using Labyrinth.World;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // The talk panel at 640 pixels wide: letters to a line, and lines
        // before it covers the people who are talking.
        const int Across = 56, Tall = 13;

        static int Rows(string text, int across = Across)
        {
            int rows = 0;
            foreach (string line in text.Split('\n'))
            {
                int used = 0;
                rows++;
                foreach (string word in line.Split(' '))
                {
                    if (used > 0 && used + 1 + word.Length > across) { rows++; used = 0; }
                    used += (used > 0 ? 1 : 0) + word.Length;
                }
            }
            return rows;
        }

        // Tables that no island is needed for.
        static void CheckErrands()
        {
            for (var e = (Quest)0; e < Quest.Count; e++)
            {
                var c = Quests.Card(e);
                Require(c.Name.Length > 0 && c.Ask.Length > 0 && c.Offer.Length > 0 && c.Done.Length > 0 && c.Note.Length > 0 && c.Give != Ware.None,
                    $"{e} is not finished");
                Require(c.Kind == QuestKind.Riddle || c.Kind == QuestKind.Clear || c.Act.Length > 0, $"{e} has no action");
                Require(c.Kind != QuestKind.Riddle || c.Answers.Length == 3, $"{e} needs three answers");
            }
            for (int i = 0; i < Lore.Count; i++)
                Require(Rows(Lore.Read(i)) <= 4, "a stone with too much on it: " + Lore.Read(i));
            for (int i = 0; i < (int)Theme.Count; i++) Require(Themes.Card((Theme)i).Rule.Length > 0, "a theme without a rule");
            for (int i = 0; i < (int)Curse.Count; i++) Require(RunStory.Curses[i].Text.Length > 0, "a curse without a warning");
        }

        // What one island offers, whoever plays it.
        // What stands on one island, as the game will build it: whole shapes,
        // inside the footprint they were given, at a price a browser can pay.
        static int CheckPieces(RunPlan plan, IIsland island)
        {
            foreach (var spot in plan.Spots)
                if (spot.Ring == Ring.None && spot.Kind is SpotKind.Board or SpotKind.Barrel or SpotKind.Chest)
                    Require(!PlantSupport.OnTimber(island.Port.Harbor, spot.At, spot.Solid),
                        $"seed {plan.Seed} {spot.Kind} in the working pier at {spot.At}");
            var meshes = new Dictionary<string, int>();
            foreach (var piece in Labyrinth.Rendering.IslandPieces.For(plan, island))
            {
                Require(float.IsFinite(piece.Y + piece.Yaw + piece.Wide + piece.Tall) && piece.Wide > 0, $"seed {plan.Seed}: {piece.Key} is placed badly");
                if (meshes.ContainsKey(piece.Key)) continue;
                var shape = piece.Shape();
                meshes.Add(piece.Key, shape.Indices.Count / 3);
                Require(shape.Indices.Count > 0 && shape.Vertices.Count < 65536 &&
                        shape.Vertices.All(v => float.IsFinite(v.Position.X + v.Position.Y + v.Position.Z + v.Normal.X + v.Normal.Y + v.Normal.Z)),
                    $"seed {plan.Seed}: {piece.Key} is not a whole shape");
            }
            int all = meshes.Values.Sum();
            Require(all < 60000, $"seed {plan.Seed}: the island's own things take {all} triangles, most in " +
                string.Join(", ", meshes.OrderByDescending(m => m.Value).Take(6).Select(m => $"{m.Key} {m.Value}")));
            return all;
        }

        static void CheckDens(RunPlan plan, string at)
        {
            int n = 2 + plan.Lairs.Count(l => !l.Woken);
            if (plan.Edition < 3)
            {
                Require(n <= RunState.MostFoes - 8, $"{at} starts with {n} foes");
                return;
            }
            // Even a full company fits. The quay watch is one of those
            // five people, already here, before any help has been earned.
            int company = Mates.Party - plan.Dens.Count(d => d.Bay == RunPlan.QuayWatch);
            n += plan.Dens.Count + (plan.Supply == null ? 0 : 1);
            Require(n + company <= RunState.MostFoes, $"{at} has {n} inhabitants and needs {company} free places");
            var beds = new HashSet<Point>();
            foreach (var den in plan.Dens)
            {
                Require(beds.Add(den.At), $"{at} assigned the same bed twice at {den.At}");
                if (den.Bay >= 0)
                    Require(plan.Maze.Find(den.At) == den.Bay && !plan.Way.Contains(den.Bay),
                        $"{at} filled a passage with a second den at {den.At}");
                if (den.Kind == FoeKind.Tethered)
                    Require(plan.Dens.Count(d => d.Kind == den.Kind && d.Bay == den.Bay) == 2,
                        $"{at} separated a tethered pair at {den.At}");
                if (den.Bay == RunPlan.WatchHome)
                    Require(!plan.WatchPost(den.At, 0, out _) && plan.WatchPost(den.At, Rules.Night, out var post) &&
                        den.At.Distance(post) is >= 4.99f and <= 8.01f, $"{at} has no night walk from {den.At}");
            }
        }

        static void CheckIsland(RunPlan plan)
        {
            string at = $"seed {plan.Seed} ({plan.Card.Name})";
            Require(plan.Jobs.Count >= 3, $"{at} has {plan.Jobs.Count} errands");
            Require(plan.Spots.Count(s => s.Kind == SpotKind.Place) >= 5, $"{at} has {plan.Spots.Count(s => s.Kind == SpotKind.Place)} places");
            Require(plan.Ambushes.Count >= 2, $"{at} has {plan.Ambushes.Count} ambushes");
            Require(plan.Spots.Count(s => s.Kind == SpotKind.Person && s.Arg >= (byte)Person.Issa && s.Arg <= (byte)Person.Wren) == 3, $"{at} has nobody for hire");
            Require(plan.Pools.Count >= Math.Min(3, (int)plan.Card.Pools), $"{at} has {plan.Pools.Count} pools");
            foreach (var spot in plan.Spots)
                if (spot.Ring == Ring.None && spot.Kind is SpotKind.Place or SpotKind.Person)
                    foreach (int i in plan.Woods.Around(spot.At, spot.Solid + 2.3f))
                        Require(plan.Woods[i].Surveyed || plan.Woods[i].At.Distance(spot.At) > spot.Solid + 2.3f, $"{at} has a tree in the way at {spot.At}");
            Require(!plan.Card.Toll || plan.Tolled, $"{at} has no gate to keep");
            int away = plan.Spots.Count(s => s.Ring == Ring.None && s.Kind != SpotKind.Person);
            CheckDens(plan, at);
            foreach (var job in plan.Jobs)
                Require(job.Card.Kind != QuestKind.Clear || job.Foes > 0 && job.FirstFoe + job.Foes <= plan.Lairs.Count(l => !l.Woken) + 2, $"{at}: nothing to clear for {job.Quest}");

            Require(Enumerable.Range(0, 3).Any(i => plan.Read(Talk.Heard0 + (byte)i).Line.Contains("swears")) &&
                    Enumerable.Range(0, 3).All(i => !plan.Read(Talk.Heard0 + (byte)i).Line.Contains("slab") || plan.Puzzles.Any(p => p.Told >= 0)), $"{at}: the tavern has the wrong talk");

            // The card on arrival, the one at dawn and the board, on every day a run could see.
            Require(Rows(HuntWords.Start(plan), 50) <= 15, $"{at}: the arrival card is {Rows(HuntWords.Start(plan), 50)} lines tall");
            var run = new RunState(plan);
            for (run.Day = 1; run.Day <= 7; run.Day++)
                foreach (string text in new[] { HuntWords.Board(plan, run), HuntWords.DawnCard(plan, run) })
                    Require(Rows(text, 50) <= 12 && text.IndexOf('{') < 0, $"{at}: {Rows(text, 50)} lines on day {run.Day}: {text}");

            // Two signs for the liar. No more than one for anybody honest.
            for (var who = MateKind.Issa; who <= MateKind.Wren; who++)
            {
                int signs = System.Numerics.BitOperations.PopCount((uint)plan.Signs(who));
                Require(who == plan.FalseMate ? signs == 2 : signs < 2, $"{at}: {who} shows {signs} signs");
            }
            for (var talk = Talk.None + 1; talk < Talk.Count; talk++)
            {
                Page page;
                try { page = plan.Read(talk); } catch (NullReferenceException) { page = default; }
                if (page.Line == null)
                {
                    bool spare = talk >= Talk.Ask0 && talk <= Talk.Fail4;
                    Require(spare, $"{at}: nothing to say on {talk}");
                    continue;
                }
                CheckPage(plan, talk, page, at);
            }
        }

        static bool Consistent(HashSet<Mark> known)
        {
            for (int i = 0; i < 5; i++)
                if (known.Contains(Mark.Ready0 + (byte)i) && !known.Contains(Mark.Asked0 + (byte)i) ||
                    known.Contains(Mark.Paid0 + (byte)i) && !known.Contains(Mark.Ready0 + (byte)i)) return false;
            return true;
        }

        static void CheckPage(RunPlan plan, Talk talk, Page page, string at)
        {
            string line = RunStory.Fill(page.Line, plan);
            Require(line.IndexOf('{') < 0, $"{at}: a gap on {talk}");
            var marks = page.Choices.SelectMany(c => new[] { c.Need, c.Bar }).Where(m => m != Mark.None).Distinct().ToArray();
            for (int set = 0; set < 1 << marks.Length; set++)
            {
                var known = new HashSet<Mark>(marks.Where((m, i) => (set & 1 << i) != 0));
                // A mark this page never asks about is taken as it must be.
                for (int i = 0; i < 5; i++)
                {
                    if (known.Contains(Mark.Paid0 + (byte)i) && !marks.Contains(Mark.Ready0 + (byte)i)) known.Add(Mark.Ready0 + (byte)i);
                    if (known.Contains(Mark.Ready0 + (byte)i) && !marks.Contains(Mark.Asked0 + (byte)i)) known.Add(Mark.Asked0 + (byte)i);
                }
                if (!Consistent(known)) continue;
                var open = page.Choices.Where(c => (c.Need == Mark.None || known.Contains(c.Need)) && (c.Bar == Mark.None || !known.Contains(c.Bar))).ToArray();
                Require(open.Length is > 0 and <= 4, $"{at}: {talk} shows {open.Length} answers");
                int rows = 1 + Rows(line) + open.Sum(c => Rows("1   " + c.Text + (c.Cost > 0 ? "   /   " + (c.Cost * 2) + " coins" : "") +
                    (c.Give != Ware.None && c.Cost > 0 ? "   /   " + Wares.Card(c.Give).Blurb : "") + (c.Take != Ware.None ? "   /   gives " + Wares.Card(c.Take).Name : "")));
                Require(rows <= Tall, $"{at}: {talk} is {rows} lines tall: {line}");
            }
        }

        // Surveys what many seeds offer, and sends somebody on every errand.
        static void IslandChecks(string[] args)
        {
            ulong first = 0;
            int count = 12;
            string charts = null, only = null;
            bool play = false, log = false, lookout = false, gear = false;
            for (int i = 1; i < args.Length; i++)
                switch (args[i])
                {
                    case "--seed": first = Rules.ParseSeed(args[++i]); break;
                    case "--count": count = int.Parse(args[++i]); break;
                    case "--charts": charts = args[++i]; break;
                    case "--only": only = args[++i]; break;
                    case "--play": play = true; break;
                    case "--lookout": lookout = true; break;
                    case "--gear": gear = lookout = true; break;
                    case "--log": log = true; break;
                    default: throw new ArgumentException("Use island [--seed ID] [--count N] [--charts DIRECTORY] [--play] [--lookout] [--gear] [--only ERRAND] [--log]");
                }
            CheckErrands();
            var themes = new int[(int)Theme.Count];
            var asked = new SortedDictionary<Quest, (int Seen, int Done)>();
            var failed = new List<string>();
            double slowest = 0;
            for (int n = 0; n < count; n++)
            {
                ulong seed = unchecked(first + (ulong)n);
                string saved = charts == null ? null : Path.Combine(charts, seed + ".chart");
                var chart = saved != null && File.Exists(saved) ? Surveyor.Read(File.ReadAllBytes(saved), seed) : Surveyor.Create(seed, null, CancellationToken.None);
                foreach (var island in play || lookout ? new[] { chart.First } : new[] { chart.First, chart.Second })
                {
                    Maze.For(island);
                    var clock = System.Diagnostics.Stopwatch.StartNew();
                    var plan = RunPlan.For(island);
                    double ms = clock.Elapsed.TotalMilliseconds;
                    if (n > 0) slowest = Math.Max(slowest, ms);
                    CheckIsland(plan);
                    CheckLookout(plan, island);
                    CheckGearFloors(island, plan);
                    if (lookout && plan.Lookout != null)
                    {
                        using var bot = new HuntBot(chart, false, Players[0]);
                        bot.VisitLookout();
                        if (gear) bot.CarryChart();
                    }
                    int triangles = CheckPieces(plan, island);
                    themes[(int)plan.Theme]++;
                    foreach (var job in plan.Jobs) asked[job.Quest] = (asked.GetValueOrDefault(job.Quest).Seen + 1, asked.GetValueOrDefault(job.Quest).Done);
                    if (!play || log)
                        Console.WriteLine($"seed {seed}: {plan.Card.Name}, {RunStory.Curses[(int)plan.Curse].Name}, {plan.Spots.Count} spots, {plan.Lairs.Count(l => !l.Woken)} lairs, " +
                            $"{plan.Pools.Count} pools, {plan.Ambushes.Count} ambushes, errands {string.Join(", ", plan.Jobs.Select(j => j.Quest))}, " +
                            $"places {string.Join(", ", plan.Spots.Where(s => s.Kind == SpotKind.Place).Select(s => (PlaceKind)s.Arg))}, liar {plan.FalseMate}, {triangles} triangles, {ms:F0} ms");
                }
                if (!play) continue;
                var jobs = RunPlan.For(chart.First).Jobs;
                var ran = new string[jobs.Count];
                Parallel.For(0, jobs.Count, new ParallelOptions { MaxDegreeOfParallelism = 4 }, i =>
                {
                    if (only != null && jobs[i].Quest.ToString() != only) return;
                    using var bot = new HuntBot(chart, false, Players[0]);
                    ran[i] = bot.Oblige(i, log);
                });
                for (int i = 0; i < jobs.Count; i++)
                {
                    var was = asked[jobs[i].Quest];
                    if (only != null && jobs[i].Quest.ToString() != only) continue;
                    if (ran[i].StartsWith("done")) asked[jobs[i].Quest] = (was.Seen, was.Done + 1);
                    else failed.Add($"seed {seed} {jobs[i].Quest}: {ran[i]}");
                    Console.WriteLine($"seed {seed} {jobs[i].Quest}: {ran[i]}");
                }
            }
            Console.WriteLine("Themes: " + string.Join(", ", themes.Select((n, i) => $"{(Theme)i} {n}")));
            Console.WriteLine("Errands: " + string.Join(", ", asked.Select(a => play ? $"{a.Key} {a.Value.Done}/{a.Value.Seen}" : $"{a.Key} {a.Value.Seen}")));
            Console.WriteLine($"Slowest plan {slowest:F0} ms");
            foreach (string f in failed) Console.WriteLine("  " + f);
            Require(!play || failed.Count(f => f.Contains("STUCK")) == 0, "an errand could not be finished");
        }
    }
}
