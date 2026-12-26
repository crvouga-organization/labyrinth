using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Labyrinth.Checks.Run;
using Labyrinth.Contracts;
using Labyrinth.Player;
using Labyrinth.Simulation;
using Labyrinth.World;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // Every kind of puzzle, solved from what is written and shown. Before
        // that somebody has meddled with it, and half way through the room is
        // saved and opened again.
        static void PuzzleChecks(string[] args)
        {
            if (args.Length >= 2 && args[1] == "--bars")
            {
                if (args.Length != 3 && !(args.Length == 4 && args[3] == "--log"))
                    throw new ArgumentException("Use puzzles --bars DIRECTORY [--log]");
                CheckBarCharts(args[2], args.Length == 4);
                return;
            }
            ulong first = 0;
            int count = 8;
            string charts = null, only = null;
            bool log = false;
            for (int i = 1; i < args.Length; i++)
                switch (args[i])
                {
                    case "--seed": first = Rules.ParseSeed(args[++i]); break;
                    case "--count": count = int.Parse(args[++i]); break;
                    case "--charts": charts = args[++i]; break;
                    case "--only": only = args[++i]; break;
                    case "--log": log = true; break;
                    default: throw new ArgumentException("Use puzzles [--seed ID] [--count N] [--charts DIRECTORY] [--only KIND] [--log]");
                }
            var set = new int[(int)PuzzleKind.Count];
            var took = new List<int>[(int)PuzzleKind.Count];
            for (int i = 0; i < took.Length; i++) took[i] = new List<int>();
            var gifts = new int[(int)PuzzleGift.Count];
            var slips = new int[(int)PuzzleKind.Count];
            int bytes = 0, refused = 0;
            var gate = new object();
            Parallel.For(0, count, new ParallelOptions { MaxDegreeOfParallelism = 4 }, n =>
            {
                ulong seed = unchecked(first + (ulong)n);
                string saved = charts == null ? null : Path.Combine(charts, seed + ".chart");
                var chart = saved != null && File.Exists(saved) ? Surveyor.Read(File.ReadAllBytes(saved), seed) : Surveyor.Create(seed, null, CancellationToken.None);
                foreach (bool second in new[] { false, true })
                {
                    var island = second ? chart.Second : chart.First;
                    CheckBars(island, log);
                    using var bot = new HuntBot(chart, second, Players[0]);
                    var clock = System.Diagnostics.Stopwatch.StartNew();
                    var results = bot.Rehearse(only, line => { if (log) lock (gate) Console.WriteLine($"  {island.Seed} {clock.ElapsedMilliseconds,6} ms {line}"); });
                    var (tried, no) = CheckTampering(island, bot.Game);
                    lock (gate)
                    {
                        if (!log && results.Any(r => !r.Solved)) foreach (string line in bot.Lines.Where(l => results.Any(r => !r.Solved && l.Contains(r.Kind + ":")))) Console.WriteLine($"  {island.Seed} {line}");
                        foreach (var r in results)
                        {
                            Require(r.Solved, $"seed {island.Seed} leaves {r.Kind} for {r.Gift} unsolved: {r.Why}");
                            set[(int)r.Kind]++;
                            took[(int)r.Kind].Add(r.Ticks);
                            gifts[(int)r.Gift]++;
                            slips[(int)r.Kind] += r.Wrongs;
                        }
                        bytes += tried;
                        refused += no;
                    }
                }
            });
            for (var kind = PuzzleKind.Lamps; kind < PuzzleKind.Count; kind++)
                if (set[(int)kind] > 0) Console.WriteLine($"{kind,-9} solved {set[(int)kind],3} times, {took[(int)kind].Average() * Rules.Seconds,3:F0} s on average, {took[(int)kind].Max() * Rules.Seconds,3:F0} s at worst, {slips[(int)kind]} wrong tries");
            Console.WriteLine($"{set.Sum()} puzzles on {2 * count} islands: " + string.Join(", ", Enumerable.Range(0, gifts.Length).Select(i => $"{gifts[i]} for {(PuzzleGift)i}")));
            Console.WriteLine($"{bytes} damaged bytes tried, {refused} refused, the rest harmless");
            Require(only != null || count < 8 || set.All(n => n > 0), "a kind of puzzle never came up");
        }

        // Both pages of each saved chart, with no new survey or replacement
        // for an unreadable page. Keep independent failures in the same report.
        static void CheckBarCharts(string directory, bool log)
        {
            int pages = 0, failed = 0;
            foreach (string file in Directory.EnumerateFiles(directory, "*.chart").OrderBy(f => f, StringComparer.Ordinal))
            {
                var chart = Surveyor.Read(File.ReadAllBytes(file));
                foreach (var island in new[] { chart.First, chart.Second })
                {
                    pages++;
                    foreach (uint visit in new uint[] { 0, 2 })
                    {
                        try { CheckBars(island, log, visit); }
                        catch (InvalidDataException e)
                        {
                            Console.Error.WriteLine($"{file} island {island.Seed} visit {visit}  {e.Message}");
                            failed++;
                        }
                    }
                }
            }
            Require(pages > 0, $"no saved charts in {directory}");
            Console.WriteLine($"Barred approaches checked on {pages} pages, {2 * pages} visits, {failed} failed");
            Require(failed == 0, "some rings have an incomplete or bypassable lock");
        }

        // One set of bars in each ring, across the only ways on, and all that
        // opens them on this side.
        static void CheckBars(IIsland island, bool log, uint visit = 0)
        {
            var plan = RunPlan.For(island, visit);
            CheckGrilles(island, plan, log);
            // Unmount this plan before checking its layout a second time.
            Require(RunPlan.For(island, visit, RunPlan.First).Puzzles.Count == 0, "the first edition has grown puzzles");
            var again = RunPlan.For(island, visit);
            Require(plan.Puzzles.Select(p => (p.Kind, p.Bay, p.Gift)).SequenceEqual(again.Puzzles.Select(p => (p.Kind, p.Bay, p.Gift))), "one visit set two lots of puzzles");
            Require(plan.Puzzles.Select(p => p.Kind).Distinct().Count() == plan.Puzzles.Count, $"seed {island.Seed} sets the same puzzle twice");
            Point landing = island.Port.Harbor.Landing;
            foreach (var ring in new[] { Ring.Hedge, Ring.Stone })
            {
                var gates = Enumerable.Range(0, plan.Puzzles.Count).Where(i => plan.Puzzles[i].Ring == ring && plan.Puzzles[i].Gift == PuzzleGift.Gate).ToArray();
                Require(gates.Length == 1, $"seed {island.Seed} has {gates.Length} gate puzzles in the {ring} ring");
                int gate = gates[0];
                Require(plan.Puzzles.Count(p => p.Ring == ring) >= 3, $"seed {island.Seed} has too few puzzles in the {ring} ring");
                int up = 0;
                for (int i = 0; i < plan.Bars.Count; i++) if (plan.Bars[i].Puzzle == gate) up |= 1 << i;
                Require(up != 0, $"seed {island.Seed} has nothing for its lock to open");
                int goal = ring == Ring.Hedge ? plan.Maze.Gate : plan.Maze.Heart;
                var needed = Enumerable.Range(0, plan.Spots.Count).Where(i => plan.Spots[i].Link == gate &&
                    plan.Spots[i].Kind is SpotKind.Part or SpotKind.Riddle && plan.Spots[i].Arg < RunPlan.Decor).Select(i => plan.Spots[i].At).ToList();
                needed.Add(plan.Maze.Bays[goal].At);
                var cut = Labyrinth.Tests.Journey.Passages.Country(island, plan, .42f, false, up).Beyond(landing, needed, home: ring == Ring.Stone);
                Require(cut.Count == 1 && cut[0].Distance(plan.Maze.Bays[goal].At) < .1f,
                    $"seed {island.Seed} {ring} {plan.Puzzles[gate].Kind}: {(cut.Count == 0 ? "the bars can be walked round" : "what opens the bars is behind them")}");
            }
            foreach (var p in plan.Puzzles)
            {
                string slab = PuzzleWords.Slab(p), tale = PuzzleWords.Tale(p);
                Require(slab.Length is > 40 and < 330 && tale.Length > 40 && tale.Length < 330 && slab.IndexOf('{') < 0, $"the slab for {p.Kind} has {slab.Length} letters");
            }
        }

        // One byte at a time. Either it is refused, or it is a state somebody
        // could have left behind, which still works.
        static (int Tried, int Refused) CheckTampering(IIsland island, Expedition game)
        {
            var plan = RunPlan.For(island);
            var fresh = new RunState(plan);
            byte[] Kept()
            {
                using var stream = new MemoryStream();
                using (var w = new BinaryWriter(stream, System.Text.Encoding.UTF8, true)) fresh.Save(w);
                return stream.ToArray();
            }
            byte[] kept = Kept();
            // The second byte of the first puzzle says whether its slab was read.
            fresh.Puzzles[0].Read = true;
            byte[] read = Kept();
            fresh.Puzzles[0].Read = false;
            int start = Enumerable.Range(0, kept.Length).First(i => kept[i] != read[i]) - 1;
            int size = plan.Puzzles.Count * 8 + fresh.Puzzles.Sum(p => p.Cells.Length), tried = 0, refused = 0;
            Require(size < 200, $"puzzles take {size} bytes");
            var cues = new List<PuzzleCue>();
            var near = new Walker[2];
            for (int at = start; at < start + size; at++)
                foreach (byte value in new byte[] { 1, 2, 5, 17, 64, 200, 255 })
                {
                    if (kept[at] == value) continue;
                    var bent = (byte[])kept.Clone();
                    bent[at] = value;
                    tried++;
                    RunState state;
                    try
                    {
                        using var r = new BinaryReader(new MemoryStream(bent));
                        state = RunState.Load(r, plan);
                    }
                    catch (InvalidDataException) { refused++; continue; }
                    for (int i = 0; i < state.Puzzles.Length; i++)
                        for (int t = 0; t < 40; t++)
                        {
                            near[0] = new Walker(plan.Puzzles[i].At, t % 9 == 0);
                            near[1] = new Walker(plan.Puzzles[i].Place(t % 7 - 3, t % 5 - 2), false);
                            Puzzles.Step(plan.Puzzles[i], state.Puzzles[i], t, near, cues);
                            Puzzles.Use(plan.Puzzles[i], state.Puzzles[i], t % 11, cues);
                            Require(Puzzles.Sound(plan.Puzzles[i], state.Puzzles[i]), $"{plan.Puzzles[i].Kind} runs into a state it cannot read back");
                        }
                }
            return (tried, refused);
        }
    }
}

namespace Labyrinth.Checks.Run
{
    internal readonly struct Rehearsal
    {
        internal readonly PuzzleKind Kind;
        internal readonly PuzzleGift Gift;
        internal readonly bool Solved;
        internal readonly int Ticks, Wrongs;
        internal readonly string Why;
        internal Rehearsal(Puzzle p, bool solved, int ticks, int wrongs, string why)
        {
            Kind = p.Kind; Gift = p.Gift; Solved = solved; Ticks = ticks; Wrongs = wrongs; Why = why;
        }
    }

    internal sealed partial class HuntBot
    {
        // Set down in one court after another, with the foes asleep for good.
        internal List<Rehearsal> Rehearse(string only, Action<string> told)
        {
            var pulls = new List<Point>();
            Watch = (world, _) =>
            {
                Calm();
                foreach (var e in world.Events)
                    if (e.Kind == VoyageEventKind.Moving) pulls.Add(e.At);
            };
            Carried = true;
            var results = new List<Rehearsal>();
            for (int i = 0; i < 30; i++) Tick();
            for (int i = 0; i < plan.Puzzles.Count; i++)
            {
                var p = plan.Puzzles[i];
                if (only != null && !p.Kind.ToString().Equals(only, StringComparison.OrdinalIgnoreCase)) continue;
                stage = p.Kind.ToString();
                int start = report.Ticks, steps = 0, lines = report.Log.Count;
                string why = "";
                bool solved = false;
                try
                {
                    pulls.Clear();
                    int slab = Slab(i, 0);
                    Carry(slab);
                    Meddle(i);
                    if (Live(i).Solved) Say($"{p.Kind} fell to chance");
                    Pause = _ => { if (++steps == 2) Reload(); };
                    solved = Solve(i);
                    Pause = null;
                    if (solved) why = Paid(i, p);
                    if (solved && p.Gift == PuzzleGift.Gate)
                    {
                        if (pulls.Count(at => at.Equals(plan.Spots[slab].At)) != 1) why = "missing or repeated counterweight sound";
                        foreach (var bar in plan.Bars)
                            if (bar.Puzzle == i && pulls.Count(at => at.Equals(bar.Wall.At)) != 1)
                                why = "missing or repeated grille sound";
                    }
                    solved &= why.Length == 0;
                }
                catch (Exception e) when (e is Blocked or RunOver or InvalidDataException) { why = e.Message; }
                foreach (string line in report.Log.Skip(lines)) told(line);
                results.Add(new Rehearsal(p, solved, Solved.GetValueOrDefault(p.Kind, report.Ticks - start), Slips.GetValueOrDefault(p.Kind), why));
            }
            return results;
        }

        void Calm()
        {
            for (int i = 0; i < Run.FoeCount; i++) Run.Foes[i].State = FoeState.Dead;
        }

        // Somebody with no idea at all pulls at everything within reach.
        void Meddle(int index)
        {
            var p = plan.Puzzles[index];
            for (int n = 0; n < (p.Kind is PuzzleKind.Lamps or PuzzleKind.Mirrors ? 3 : 7) && p.Parts > 0 && !Live(index).Solved; n++)
            {
                int part = (int)(Rules.Unit(site.Seed * 77 + (ulong)index, ++rolls) * p.Parts);
                // One lucky pull would be the end of the rehearsal.
                if (p.Kind is PuzzleKind.Watchers or PuzzleKind.Heads || p.Kind is PuzzleKind.Drum or PuzzleKind.Path && n > 0) break;
                try { Touch(index, Math.Min(part, p.Parts - 1)); } catch (Blocked) { }
                Wait(3);
            }
            if (p.Kind is PuzzleKind.Path or PuzzleKind.Model) for (int n = 0; n < 4; n++) Stride(p.Place(2 - n, n - 1.5f), .3f);
            if (p.Kind == PuzzleKind.Watchers) Stride(p.Place(1, 0), .3f);
        }

        // What it promised is there, and stays there when the room is opened again.
        string Paid(int index, Puzzle p)
        {
            Wait(PuzzleLive.Settling + 2);
            Reload();
            if (!Live(index).Solved) return "forgot that it was solved";
            switch (p.Gift)
            {
                case PuzzleGift.Gate:
                    for (int i = 0; i < plan.Bars.Count; i++) if (plan.Bars[i].Puzzle == index && Run.Barred(i)) return "the bars stayed up";
                    return "";
                case PuzzleGift.Coffer:
                {
                    int spot = Enumerable.Range(0, plan.Spots.Count).First(i => plan.Spots[i].Kind == SpotKind.Prize && plan.Spots[i].Link == index);
                    int had = Run.Coins;
                    Search(spot);
                    return Run.Coins > had ? "" : $"the coffer stayed shut, {Me.Hint}";
                }
                case PuzzleGift.Fire:
                {
                    int spot = Enumerable.Range(0, plan.Spots.Count).First(i => plan.Spots[i].Kind == SpotKind.Brazier && plan.Spots[i].Link == index);
                    return Approach(spot) && Me.Hint == RunHint.Warm ? "" : $"the fire is cold, {Me.Hint}";
                }
                case PuzzleGift.Ladder:
                    if (!Approach(p.Ladder, 0) || Me.Hint != RunHint.Climb) return $"no ladder, {Me.Hint} at {Here} for {plan.Spots[p.Ladder].At}";
                    Tick(verb: Verb.Use);
                    Wait(2 * RunRules.ClimbTicks + 8);
                    return Here.Distance(plan.Spots[p.Ladder + 1].At) < 2 ? "" : "the ladder goes nowhere";
                default: return p.Lamps.Length > 1 ? "" : "no lamps came on";
            }
        }
    }
}
