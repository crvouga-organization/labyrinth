using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Labyrinth.Checks.Run;
using Labyrinth.Contracts;
using Labyrinth.Life;
using Labyrinth.Player;
using Labyrinth.Session;
using Labyrinth.Simulation;
using Labyrinth.World;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // The rules of a run that do not depend on how well it is played, and
        // one complete run watched the way a guest sees it.
        static void RunChecks(string[] args)
        {
            // The same ID can have a different port in a later survey.
            // A save refers to the chart that its authority actually issued.
            if (args.Length == 3 && args[1] == "archive")
            {
                byte[] bytes = File.ReadAllBytes(args[2]);
                var mounted = Surveyor.Read(bytes);
                Require(mounted.Encode().SequenceEqual(bytes), "Restoring a port changed its chart");
                foreach (var island in new[] { mounted.First, mounted.Second })
                {
                    CheckFirstEdition(island);
                    CheckRunDraw(island, RunPlan.For(island));
                    CheckRunDraw(island, RunPlan.For(island, 2));
                }
                return;
            }
            if (args.Length == 2 && args[1] == "themes")
            {
                CheckThemeMap();
                return;
            }
            // The growth of the maze alone: check run growth.
            if (args.Length == 2 && args[1] == "growth")
            {
                foreach (ulong seed in new ulong[] { 0, 7, 32, ulong.MaxValue })
                {
                    var chart = Surveyor.Create(seed, null, CancellationToken.None);
                    foreach (var island in new[] { chart.First, chart.Second })
                    {
                        CheckLeaves(island, RunPlan.For(island));
                        // The same island on the voyage that finds it overgrown.
                        var site = new RunClimate(island);
                        if (site.Weight(Theme.Overgrown, island.Climate) > 0)
                            CheckLeaves(island, ThemeVisit(island, site, Theme.Overgrown));
                    }
                }
                return;
            }
            // What stands before the doors of some islands: check run doors 7 12.
            if (args.Length > 2 && args[1] == "doors")
            {
                foreach (string seed in args.Skip(2)) CheckDoors(Surveyor.Create(ulong.Parse(seed), null, CancellationToken.None).First);
                return;
            }
            static Chart Survey(string input) => input.EndsWith(".chart", StringComparison.Ordinal)
                ? Surveyor.Read(File.ReadAllBytes(input))
                : Surveyor.Create(ulong.Parse(input), null, CancellationToken.None);
            if (args.Length > 2 && args[1] == "departure")
            {
                CheckDepartures(args.Skip(2).Select(Survey));
                return;
            }
            if (args.Length > 2 && args[1] == "stores")
            {
                foreach (string seed in args.Skip(2)) CheckStores(Survey(seed));
                return;
            }
            if (args.Length > 2 && args[1] == "blinds")
            {
                foreach (string id in args.Skip(2)) Tests.Journey.JourneyDriver.WatchBlinds(Survey(id));
                return;
            }
            if (args.Length > 2 && args[1] == "fishing")
            {
                foreach (string id in args.Skip(2)) CheckFishing(Survey(id));
                return;
            }
            if (args.Length > 2 && args[1] == "carts")
            {
                foreach (string seed in args.Skip(2)) CheckPeddlers(Survey(seed));
                return;
            }
            if (args.Length > 2 && args[1] == "hut")
            {
                foreach (string seed in args.Skip(2))
                {
                    var pair = Survey(seed);
                    CheckHut(pair.First, RunPlan.For(pair.First));
                    CheckHutLife(pair);
                    Tests.Journey.JourneyDriver.VisitHut(pair);
                }
                return;
            }
            if (args.Length > 2 && args[1] == "salvage")
            {
                foreach (string seed in args.Skip(2))
                {
                    var pair = Survey(seed);
                    CheckSalvage(pair.First, RunPlan.For(pair.First));
                    Tests.Journey.JourneyDriver.VisitSalvage(pair);
                }
                return;
            }
            Require(args.Length == 1, "Use check run, check run themes, check run growth, check run doors SEED, check run hut SEED, check run carts SEED, check run fishing SEED, check run blinds SEED, check run salvage SEED or check run archive CHART");
            CheckStory();
            CheckJournal();
            CheckErrands();
            int galleries = 0;
            var wrapped = Surveyor.Create(ulong.MaxValue, null, CancellationToken.None);
            foreach (ulong seed in new ulong[] { 0, 7, 32 })
            {
                var chart = Surveyor.Create(seed, null, CancellationToken.None);
                CheckClimate(chart);
                CheckDoors(chart.First); CheckDoors(chart.Second);
                galleries += CheckPlans(chart);
            }
            galleries += CheckPlans(wrapped);
            CheckStranding();
            Require(galleries > 0, "No surviving vaults to check across the run surveys");
            var ordinary = Surveyor.Create(7, null, CancellationToken.None);
            CheckHutLife(ordinary);
            CheckPeddlers(ordinary);
            CheckFishing(ordinary);
            CheckStoreRoutes(ordinary);
            CheckBlows(ordinary);
            CheckEndings(Surveyor.Create(7, null, CancellationToken.None));
            CheckLifts(Surveyor.Create(12, null, CancellationToken.None));
        }

        // Whoever lets go of the treasure can take it up again. One place that
        // refuses costs somebody the whole voyage. Every place: check maze --only loads.
        static void CheckLifts(Chart chart)
        {
            using var bot = new HuntBot(chart, false, Players[0]);
            var tried = bot.TryLifts(60).ToList();
            foreach (var (what, _, note) in tried.Where(t => !t.Good)) Console.WriteLine($"{what}: {note}");
            Require(tried.Count > 60 && tried.All(t => t.Good), "the treasure cannot be taken up again where it was let go");
            Console.WriteLine($"the treasure let go of and taken up again in {tried.Count(t => t.What == "treasure lifted")} places");
        }

        // Fair means that a blow lands on whoever ignores it, and that whoever
        // answers the tell gets away.
        static void CheckBlows(Chart chart)
        {
            using var trials = new HuntTrials(chart);
            var den = trials.GuardStores();
            Require(den.Safe && den.Bitten && den.Repeated && den.Home <= Foes.Card(FoeKind.Rat).Radius,
                $"Rat colony, unhurt on retreat {den.Safe}, bitten if still {den.Bitten}, " +
                $"returned to {den.Home:F3} m, repeated after reload {den.Repeated}");
            foreach (var kind in new[] { FoeKind.Briar, FoeKind.Moth, FoeKind.Rat, FoeKind.Sentinel, FoeKind.Acolyte, FoeKind.Hound, FoeKind.Rival })
            {
                var r = trials.Try(kind);
                Require(r.Still >= 3, $"{kind} cannot hit somebody who stands still");
                Require(r.First >= Rules.Hz, $"{kind} strikes before anybody could see it coming");
                Require(r.Late <= 2 && r.Early >= 8, $"a roll avoids {kind} only {r.Late} to {r.Early} ticks before it lands");
                Console.WriteLine($"{Foes.Card(kind).Name}: first blow after {r.First * Rules.Seconds:F1} s, {r.Still} in twenty seconds, a roll {r.Late} to {r.Early} ticks before it lands avoids it, trading blows with a spear costs {r.Trade}");
            }
            CheckHabits(trials);
            CheckBosses(trials);
            CheckHunter(trials);
            CheckLegends(RunPlan.For(chart.First));
        }

        // No page may trap a reader or show a gap in the text.
        static void CheckStory()
        {
            for (var talk = Talk.None + 1; talk < Talk.SmithTemper; talk++)
            {
                var page = RunStory.Read(talk);
                Require(page.Line.Length > 0 && page.Choices.Length > 0, $"nothing to say on {talk}");
                var marks = page.Choices.SelectMany(c => new[] { c.Need, c.Bar }).Where(m => m != Mark.None).Distinct().ToArray();
                for (int set = 0; set < 1 << marks.Length; set++)
                {
                    bool Known(Mark m) => (set & 1 << Array.IndexOf(marks, m)) != 0;
                    var open = page.Choices.Where(c => (c.Need == Mark.None || Known(c.Need)) && (c.Bar == Mark.None || !Known(c.Bar))).ToArray();
                    Require(open.Length <= 4, $"{talk} hides an answer");
                    // Walking off always ends a talk. A page with nothing on it would still be a mistake.
                    Require(open.Length > 0, $"{talk} has no answer");
                }
            }
            for (int ware = 1; ware < (int)Ware.Count; ware++)
                Require(Wares.Card((Ware)ware).Name.Length > 0 && Wares.Card((Ware)ware).Blurb.Length > 0, "nameless goods");
            for (int cause = 0; cause < (int)FoeKind.Count; cause++)
                Require(HuntWords.Cause((byte)cause).Length > 0, "nameless death");
        }

        static void CheckJournal()
        {
            foreach (string bad in new[] { null, "", "v2 1 2 3", "v1 1 1 0 0 0 0 0 0", "v1 -1 0 0 0 0 0", "v1 1 1 0 0 1 90\nnonsense",
                                           "v1 99999999999999999999999 0 0 0 0 0", new string('9', Journal.Limit + 1) })
                Require(Journal.Parse(bad).Played == 0 && Journal.Parse(bad).Runs.Count == 0, "damaged journal was believed");
            string text = "v1 3 1 2 5 1 27000\n18446744073709551615 11 1 0 3 1 27000\n7 12 0 8 2 0 9000\n";
            var journal = Journal.Parse(text);
            Require(journal.Played == 3 && journal.Won == 1 && journal.Knows(FoeKind.Warden) && !journal.Knows(FoeKind.Rat) && journal.Runs.Count == 2 && !journal.Dirty &&
                    journal.Runs[0].Seed == ulong.MaxValue && journal.Write() == text, "journal round trip");
            // Stones and foes sit beside what was already written there.
            var later = Journal.Parse($"v1 3 1 2 {5UL | 0x1FFFFFFUL << 16} {(2UL << (int)FoeKind.Count) - 1} 27000\n");
            Require(Enumerable.Range(0, Lore.Count).All(later.Read) && later.Knows(FoeKind.Rat) && later.Pages().All(p => p.Length is > 0 and < 220) &&
                    later.Pages().Count(p => p.EndsWith("5 of 5 stones")) == Lore.Threads, "journal of old stones");
            Require(journal.Pages().Count() == 5 && Journal.Line(journal.Runs[1]).Contains("Warden"), "journal pages");
        }

        // A damaged district can have no sound pair of walls. A surviving
        // arch must reach both banks and lose its span when one goes away.
        static void CheckGallery(IIsland island, RunPlan plan)
        {
            var arches = plan.Vaults;
            Console.WriteLine($"seed {island.Seed}: {arches.Count} supported arches in {arches.Select(r => r.Bay).Distinct().Count()} courts");
            if (arches.Count == 0) return;
            var tank = ((ILayeredIsland)island).Atlas.Ancients.Sites.Single(s => s.Kind == Feature.Cistern);
            Point water = island.Frame.ToWorld(tank.At);
            var maze = plan.Maze;
            int[] home = plan.Route(maze.Heart, maze.Entry);
            string supplies = Print(plan);
            Require(arches.GroupBy(a => a.Bay).All(g => g.Count() <= 2), $"seed {island.Seed} overbuilt a gallery");
            foreach (var arch in arches)
            {
                Point bay = maze.Bays[arch.Bay].At;
                Require(bay.Distance(water) <= Stonework.Bay * 1.5f && (arch.At - bay).Dot(arch.Across) == 0 &&
                    arch.Left.Center.Equals(bay - arch.Across * (Stonework.Bay / 2)) &&
                    arch.Right.Center.Equals(bay + arch.Across * (Stonework.Bay / 2)) &&
                    arch.Spring <= MathF.Min(arch.Left.Top, arch.Right.Top) - Stonework.Thickness / 2 &&
                    arch.Spring - arch.Floor >= 4.90f && arch.Crown - arch.Floor < 13,
                    $"seed {island.Seed} arch at {arch.At} lost a bearing or headroom");
                foreach (int side in new[] { -1, 1 })
                    for (int k = -1; k <= 1; k++)
                    {
                        Point seat = arch.Bearing(side) + arch.Across.Right * (k * VaultRib.Width / 2);
                        Require((side < 0 ? arch.Left : arch.Right).Contains(seat), $"seed {island.Seed} lost support at {seat}");
                    }
            }
            var walls = island.FittedWalls();
            var first = arches[0];
            var broken = VaultRib.Fit(island, plan, walls.Where(b => !b.Center.Equals(first.Left.Center)).ToArray());
            Require(!broken.Any(other => other.At.Equals(first.At) && other.Across.Equals(first.Across)) &&
                !broken.Any(other => other.Left.Center.Equals(first.Left.Center) || other.Right.Center.Equals(first.Left.Center)) &&
                Print(plan) == supplies && home.SequenceEqual(plan.Route(maze.Heart, maze.Entry)),
                $"seed {island.Seed} removing an abutment left a span, moved supplies or changed the way home");
            Require(VaultRib.Fit(island, plan, Array.Empty<Block>()).Count == 0, "A gallery survived all its walls");
        }

        // Leaves are for looking at. They have to stay cheap, and out of the way.
        static void CheckLeaves(IIsland island, RunPlan plan)
        {
            var maze = new Labyrinth.Rendering.MazeDrawing(plan, island).Finish();
            var beds = maze.Beds;
            foreach (var rib in plan.Vaults)
            {
                // Bare courts can be absent from the masonry and added later
                // for growth. Match the block that actually owns this span.
                var key = Labyrinth.Rendering.Fittings.Bed.Key(plan.Maze.Bays[rib.Bay].At);
                var bed = beds.Single(b => Labyrinth.Rendering.Fittings.Bed.Key(b.At) == key);
                Require(bed.Core.Vertices.Any(v =>
                {
                    var p = v.Position + bed.Origin;
                    return MathF.Abs(p.Y - rib.Crown) < .02f && new Point(p.X, p.Z).Distance(rib.At) < 1;
                }), $"seed {island.Seed} lost the keystone at {rib.At}");
            }
            CheckStone(island, plan, beds);
            CheckPaving(plan, maze);
            CheckLadders(island, plan, maze.Live);
            int solid = beds.Sum(b => b.Solid.Faces.Count / 3), leaves = beds.Sum(b => b.Cards.Faces.Count / 3), close = beds.Sum(b => b.Close.Faces.Count / 3);
            Require(beds.Count(b => !b.Cards.Empty) > 4 && leaves > 20000 && solid + leaves < 420000 && close < 900000,
                $"seed {island.Seed} has {beds.Count} beds, {solid} triangles of hedge and wood, {leaves} of leaves and {close} close by");
            Console.WriteLine($"seed {island.Seed}: {plan.Theme} growth in {beds.Count} beds, {solid} triangles of hedge and wood, {leaves} of leaves, {close} close by");
            CheckSight(island, plan, beds, maze.Sight);
        }

        // What lies behind walls is not drawn. Lines from many places to its
        // corners, past the walls as they were built, tell whether that is so.
        static void CheckSight(IIsland island, RunPlan plan, List<Labyrinth.Rendering.Fittings.Bed> beds, Labyrinth.Rendering.MantleSight sight)
        {
            var bays = plan.Maze.Bays;
            var middle = new Point(bays.Average(b => b.At.X), bays.Average(b => b.At.Z));
            float reach = bays.Max(b => b.At.Distance(middle));
            var eyes = new List<(System.Numerics.Vector3 At, bool Out)>();
            for (int i = 0; i < bays.Count; i += 9) eyes.Add((new System.Numerics.Vector3(bays[i].At.X + 1.3f, bays[i].Y + 1.65f, bays[i].At.Z - .9f), false));
            for (int k = 0; k < 24; k++)
            {
                float turn = k * MathF.PI / 12, far = reach + (k % 3 == 0 ? 12 : k % 3 == 1 ? 40 : 90);
                Point p = middle + new Point(MathF.Sin(turn), MathF.Cos(turn)) * far;
                if (!plan.Maze.Contains(p)) eyes.Add((new System.Numerics.Vector3(p.X, MathF.Max(0, island.Sample(p).Y) + 1.65f, p.Z), true));
            }
            // The same corners for every eye, one in forty.
            var corners = beds.Select(b => b.Solid.Corners.Concat(b.Cards.Corners).Where((_, i) => i % 40 == 0).Select(c => b.Origin + c.Position).ToArray()).ToArray();
            var stones = beds.Select(b => b.Core.Vertices.Concat(b.Fine.Vertices).Where((_, i) => i % 200 == 0).Select(c => b.Origin + c.Position).ToArray()).ToArray();
            bool Past(System.Numerics.Vector3 a, System.Numerics.Vector3 b)
            {
                foreach (var wall in island.Walls)
                {
                    float from = 0, to = 1;
                    bool Slab(float s, float t, float mid, float half)
                    {
                        float d = t - s, lo = mid - half - s, hi = mid + half - s;
                        if (MathF.Abs(d) < 1e-6f) return lo < 0 && hi > 0;
                        float u = lo / d, v = hi / d;
                        from = MathF.Max(from, MathF.Min(u, v)); to = MathF.Min(to, MathF.Max(u, v));
                        return from < to;
                    }
                    if (!Slab(a.X, b.X, wall.Center.X, wall.Half.X) || !Slab(a.Z, b.Z, wall.Center.Z, wall.Half.Z)) continue;
                    if (a.Y + (b.Y - a.Y) * from < wall.Top && a.Y + (b.Y - a.Y) * to < wall.Top) return false;
                }
                return true;
            }
            long asked = 0, wrong = 0, sought = 0, missed = 0, built = beds.Sum(b => (long)(b.Core.Indices.Count + b.Fine.Indices.Count) / 3), whole = beds.Sum(b => (long)(b.Solid.Faces.Count + b.Cards.Faces.Count) / 3);
            var drawn = new[] { new List<long>(), new List<long>() };
            var stood = new[] { new List<long>(), new List<long>() };
            var most = new long[2];
            foreach (var (eye, outside) in eyes)
            {
                long sum = 0, stone = 0, shown = 0;
                for (int b = 0; b < beds.Count; b++)
                {
                    if (sight.Stands(b, eye)) { shown++; stone += (beds[b].Core.Indices.Count + beds[b].Fine.Indices.Count) / 3; }
                    else foreach (var corner in stones[b]) { sought++; if (Past(eye, corner)) missed++; }
                    var part = sight.At(b, eye, Labyrinth.Rendering.MantleSight.Part.Near);
                    sum += part == Labyrinth.Rendering.MantleSight.Part.Near ? (beds[b].Solid.Faces.Count + beds[b].Cards.Faces.Count) / 3 : part == Labyrinth.Rendering.MantleSight.Part.Far ? beds[b].Distant.Faces.Count / 3 : 0;
                    if (part != Labyrinth.Rendering.MantleSight.Part.Nothing) continue;
                    foreach (var corner in corners[b]) { asked++; if (Past(eye, corner)) wrong++; }
                }
                drawn[outside ? 1 : 0].Add(sum);
                stood[outside ? 1 : 0].Add(stone);
                most[outside ? 1 : 0] = Math.Max(most[outside ? 1 : 0], shown);
            }
            stood[0].Sort(); stood[1].Sort();
            Console.WriteLine($"  of {built} triangles of the courts {stood[0].Average():F0} are drawn from a court, at most {stood[0][^1]}, and {stood[1].Average():F0} from outside, at most {stood[1][^1]}; at most {most[0]} and {most[1]} of {beds.Count} blocks, {Enumerable.Range(0, beds.Count).Count(sight.Throws)} rise over their walls; {missed} of {sought} corners left out could be seen");
            Require(missed <= sought / 500, $"seed {island.Seed} leaves out stone that can be seen, {missed} of {sought} corners");
            drawn[0].Sort(); drawn[1].Sort();
            Console.WriteLine($"  of {whole} triangles {drawn[0].Average():F0} are drawn from a court, at most {drawn[0][^1]}, and {drawn[1].Average():F0} from outside, at most {drawn[1][^1]}; {beds.Sum(b => b.Distant.Faces.Count / 3)} far; {wrong} of {asked} corners left out could be seen");
            Require(wrong <= asked / 500, $"seed {island.Seed} leaves out growth that can be seen, {wrong} of {asked} corners");
            Require(drawn[1][^1] < 210000, $"seed {island.Seed} draws {drawn[1][^1]} triangles of growth for somebody outside the maze");
        }

        static int CheckPlans(Chart chart)
        {
            int galleries = 0;
            CheckWays(chart.First);
            CheckWays(chart.Second);
            CheckCastaway(chart, false);
            CheckCastaway(chart, true);
            foreach (var island in new[] { chart.First, chart.Second })
            {
                var plan = RunPlan.For(island);
                CheckLeaves(island, plan);
                CheckGallery(island, plan);
                if (plan.Vaults.Count > 0) galleries++;
                using (var game = new Expedition(island, island == chart.First ? chart.Second : chart.First, new Journey.SurveyContacts(yielding: true), new VillageLife(), hunt: true))
                    for (int seat = 0; seat < 4; seat++)
                    {
                        game.Join(seat);
                        float port = (island.Port.Landing - game[seat].Position).Yaw;
                        Require(MathF.Abs(game[seat].Yaw - port) < .66f, $"seed {island.Seed} wakes seat {seat} facing away from port");
                    }
            }
            foreach (var island in new[] { chart.First, chart.Second })
            {
                var plans = new[] { RunPlan.For(island, 0), RunPlan.For(island, 0), RunPlan.For(island, 2) };
                Require(Print(plans[0]) == Print(plans[1]), "one visit made two plans");
                CheckFirstEdition(island);
                Require(Print(plans[0]) != Print(plans[2]), "a second visit to an island was the same run");
                foreach (var plan in plans.Skip(1))
                {
                    CheckRunDraw(island, plan);
                    CheckSalvage(island, plan);
                    CheckHut(island, plan);
                    int Amount(Func<Ring, bool> where, params Ware[] wares) => plan.Spots.Where(s => where(s.Ring))
                        .Sum(s => Enumerable.Range(0, 3).Select(s.Lot).Where(l => wares.Contains(l.Ware)).Sum(l => l.Count));
                    int healing = Amount(r => r != Ring.None, Ware.Bandage, Ware.Tonic, Ware.Bread), oil = Amount(r => r != Ring.None, Ware.Flask);
                    int fires = plan.Spots.Count(s => s.Kind == SpotKind.Hearth);
                    Require(healing >= 3 && oil >= 1 && fires >= 2, $"seed {island.Seed} leaves {healing} healing, {oil} oil and {fires} fires in the maze");
                    foreach (Person who in new[] { Person.Smith, Person.Healer, Person.Builder, Person.Keeper, Person.Sedge, Person.Peddler, Person.Quint })
                        Require(plan.Spots.Count(s => s.Kind == SpotKind.Person && s.Arg == (byte)who) == 1, $"seed {island.Seed} lacks {who}");
                    int asleep = plan.Lairs.Count(l => !l.Woken), woken = plan.Lairs.Count(l => l.Woken);
                    var guards = plan.Lairs.Where(l => l.Bay >= 0 && !l.Woken && l.Threat == 1).ToArray();
                    int barred = plan.Way.Count(bay => guards.Any(l => l.Bay == bay));
                    CheckDens(plan, $"seed {island.Seed}");
                    Require(woken >= 6, $"seed {island.Seed} has only {woken} reserve sites");
                    Require(barred >= 3, $"seed {island.Seed} can be walked to the heart past {barred} lairs");
                    foreach (var fire in plan.Spots.Where(s => s.Kind == SpotKind.Hearth && s.Ring != Ring.None))
                        Require(plan.Lairs.All(l => l.At.Distance(fire.At) > 6), $"seed {island.Seed} has a lair at the fire at {fire.At}");
                    if (plan == plans[1]) Console.WriteLine($"seed {island.Seed}: {plan.Way.Count} courts to the heart, {barred} of them held, {asleep} lairs, {plan.Dens.Count} extra residents, {healing} healing and {oil} oil");
                    Require(plan.Bane != RunStory.Weaknesses[plan.Decoy], "the rumour and the truth agree");
                    for (int i = 0; i < plan.Spots.Count; i++)
                        for (int j = 0; j < i; j++)
                            Require(plan.Spots[i].At.Distance(plan.Spots[j].At) > plan.Spots[i].Solid + plan.Spots[j].Solid,
                                $"seed {island.Seed} overlaps {plan.Spots[i].Kind} and {plan.Spots[j].Kind}");
                }
            }
            return galleries;
        }

        static string Print(RunPlan p) => string.Join(";", p.Spots.Select(s => $"{s.Kind} {s.At} {s.Arg} {s.Coins} {s.A.Ware}{s.A.Count} {s.B.Ware}{s.B.Count} {s.C.Ware}{s.C.Count}"));

        static void CheckFirstEdition(IIsland island)
        {
            // A run saved before editions points into exactly this plan.
            var first = RunPlan.For(island, 0, RunPlan.First);
            CheckRunDraw(island, first);
            string kept = Print(first) + string.Join(";", first.Lairs.Select(l => $"{l.Kind} {l.At} {l.Bay} {l.Threat} {l.Woken}")) +
                string.Join(";", first.Spikes.Select(l => $"{l.At} {l.Across} {l.Phase}")) + string.Join(";", first.Falls.Select(f => $"{f.At} {f.From} {f.To}")) +
                $"{first.Theme} {first.Curse} {first.Weakness} {first.Decoy} {first.TrueFirst} {first.Arena}";
            static string Mark(string value) => Convert.ToHexString(System.Security.Cryptography.SHA256
                .HashData(System.Text.Encoding.UTF8.GetBytes(value))).Substring(0, 16);
            string mark = Mark(kept);
            var port = island.Port.Harbor;
            if (port.Davits)
            {
                // The landing can stay put while a different road moves a
                // roadside camp. Identify the survey from the saved road
                // independently of the plan we are checking. An unrecognised
                // road on either pinned island needs its own comparison.
                if (SurveyedPorts.TryGetValue(island.Seed, out var roads))
                {
                    string road = Mark(string.Join(";", island.Road));
                    Require(roads.TryGetValue(road, out string want) && mark == want,
                        $"the first edition of seed {island.Seed}, road {road} changed to {mark}");
                }
            }
            else
            {
                var pins = port.Bays == Harbor.IssuedBays ? FirstEdition : WorkingPorts;
                Require(!pins.TryGetValue(island.Seed, out string want) || mark == want,
                    $"the first edition of seed {island.Seed} changed to {mark}");
            }
            Console.WriteLine($"seed {island.Seed}: first edition {mark}");
        }

        // Loaded shoulders followed by fitted bends and seed dispersal
        // each moved roadside camps while leaving both landings fixed.
        // Earlier surveys still mount their original road and first run.
        static readonly Dictionary<ulong, Dictionary<string, string>> SurveyedPorts = new()
        {
            [ulong.MaxValue] = new()
            {
                ["B9169E5992097753"] = "DC0E88E00B5D03A6",
                ["8372A6CF1582A871"] = "55F5E399F25A41D6",
                ["D3B5E562DBCC0617"] = "D74F45A716F397F8",
                ["B60AD51130CAEC39"] = "BB76ED5C66C58C7E"
            },
            [0] = new()
            {
                ["9103B76E9B87E2F9"] = "D590BF6F60D230A8",
                ["F5A7A11D203FA3A3"] = "D1BD5347452E3FAA",
                ["5FBA6B2017161653"] = "37BE704E55C8F4D1",
                ["428D878A40AB4526"] = "82378EDD06E41584",
                ["1CA7CD9889923DCB"] = "BC82D928AB314378"
            }
        };

        static readonly Dictionary<ulong, string> WorkingPorts = new Dictionary<ulong, string>
        {
            { 18446744073709551615UL, "8EB3C6DC4FD4B83C" }, { 0UL, "11FCA6E2231265A6" }
        };

        static readonly Dictionary<ulong, string> FirstEdition = new Dictionary<ulong, string>
        {
            { 18446744073709551615UL, "84649AA52639B239" }, { 0UL, "B3F66D1ADDC91EB5" }
        };

        static void CheckEndings(Chart chart)
        {
            var charts = RoomCharts.Read(chart.First.Seed, chart.Encode());
            byte[] digest = new RoomChart(chart.First.Seed, chart.Encode()).Digest.ToArray();
            int views = 0, largest = 0;
            var journal = Journal.Parse("");
            PlaySnapshot See(Expedition game, VillageLife life, int seat)
            {
                using var stream = new MemoryStream();
                using var w = new BinaryWriter(stream);
                SnapshotCodec.Write(w, game, life.Village, new ContactHistory(), new ActorSamples());
                byte[] bytes = stream.ToArray();
                var view = SnapshotCodec.Read(new RoomFrame(game.Tick, game[seat].Ack, game.Run, bytes), charts, new PlayOffer[Rules.Crew][]);
                view.Seat = seat;
                using var mine = new MemoryStream();
                using var theirs = new MemoryStream();
                using (var a = new BinaryWriter(mine, System.Text.Encoding.UTF8, true)) game.Hunt.Save(a);
                using (var b = new BinaryWriter(theirs, System.Text.Encoding.UTF8, true)) view.Hunt.Save(b);
                Require(mine.ToArray().AsSpan().SequenceEqual(theirs.ToArray()), "a guest saw a different run");
                // Every line of the screen has to survive every moment of a run.
                var said = new List<string>
                {
                    HuntWords.Use(view), HuntWords.Status(view), HuntWords.Gear(view.Hunt.Crew[seat]), HuntWords.Notes(view),
                    HuntWords.Hour(view.Clock, view.Hunt.Awake), HuntWords.Peril(view.Hunt), HuntWords.Start(view), HuntWords.Stolen(view.HuntPlan), HuntWords.Summary(view)
                };
                for (int i = 0; i < RunRules.Pockets; i++) { said.Add(HuntWords.Slot(view, i)); said.Add(HuntWords.Pocket(view, i)); }
                if (view.Hunt.Crew[seat].Speaker >= 0)
                {
                    said.Add(HuntWords.Speaker(view)); said.Add(HuntWords.Speech(view));
                    for (int i = 0; i < 4; i++) said.Add(HuntWords.Answer(view, i));
                }
                foreach (string line in said) Require(line != null && line.IndexOf('{') < 0, "a gap in the text: " + line);
                journal.Observe(view);
                views++;
                largest = Math.Max(largest, bytes.Length);
                return view;
            }

            // Two solo habits and a pair. Either habit may win or die.
            foreach (var (habit, mates) in new[] { (Players[0], 0), (Players[3], 0), (Players[0], 1) })
            {
                using var bot = new HuntBot(chart, false, habit, mates);
                var kept = new Dictionary<string, byte[]>();
                using var room = new RoomMirror(chart, mates);
                bot.Watch = (game, life) =>
                {
                    room.Follow(bot.Input);
                    if (game.Tick % 211 == 0) See(game, life, (int)(game.Tick / 211) % (mates + 1));
                    string at = game.Hunt.Crew[0].Speaker >= 0 ? "talking" : game.Hunt.Awake && game.HeldBy(0) ? "carrying" :
                                Enumerable.Range(0, game.Hunt.FoeCount).Any(i => game.Hunt.Foes[i].State == FoeState.Strike) ? "fighting" : null;
                    if (at != null && !kept.ContainsKey(at)) kept.Add(at, game.Checkpoint());
                };
                var report = bot.Play();
                Require(!report.Stuck, $"{report.End} with {mates} mates");
                var game = bot.Game;
                if (mates > 0) bot.Outlive(10 * 60 * Rules.Hz);
                if (!game.Won && !game.Wipe)
                {
                    Require(Enumerable.Range(1, mates).Any(i => game[i].Life == Condition.Awake), "a run ended without an ending");
                    foreach (var moment in kept) CheckRoom(chart, moment.Value, mates + 1, moment.Key);
                    CheckRoom(chart, game.Checkpoint(), mates + 1, "one is left");
                    Console.WriteLine($"{habit.Name} run with {mates} mates: {report.End} after {report.Minutes:F1} min, and it goes on for the one who is left.");
                    continue;
                }
                byte[] ending = game.Checkpoint();
                room.Finish(ending);
                kept.Add("over", ending);
                foreach (var moment in kept) CheckRoom(chart, moment.Value, mates + 1, moment.Key);
                Console.WriteLine($"A new room process continued the run while {string.Join(", ", kept.Keys)}");
                using (var again = Expedition.Restore(ending, chart.First, chart.Second, new Journey.SurveyContacts(yielding: true), new VillageLife(), chartDigest: digest))
                    Require(again.Won == game.Won && again.Wipe == game.Wipe && ending.AsSpan().SequenceEqual(again.Checkpoint()), "an ending changed on return");
                int played = journal.Played;
                var life = new VillageLife();
                using var next = Expedition.Restore(ending, chart.First, chart.Second, new Journey.SurveyContacts(yielding: true), life, chartDigest: digest);
                // The clock stops when a run is lost. A screen that was read on
                // the tick before still has to say that it is over.
                PlaySnapshot last = See(next, life, 0), ended = See(next, life, 0);
                next.Step(new[] { new Command(next[0].Ack + 1, default, 0, 0, Verb.None, 0) });
                Require(next.Won || next.Tick == ended.Tick, "time passed after everybody died");
                Require(!HuntWords.Stale(last, ended), "a still screen was written again");
                last.Won = last.Wipe = false;
                Require(HuntWords.Stale(last, ended), "the end of a run was never shown");
                Require(journal.Played == played + 1 && journal.Runs[0].Won == next.Won, "an ending was not written down once");
                // Start fresh with the journal and banked trophies intact.
                uint run = next.Run;
                next.Step(new[] { new Command(next[0].Ack + 1, default, 0, 0, Verb.New, 0) });
                Require(next.Run == run + 1 && !next.Won && !next.Wipe && next.Hunt.Day == 1 && next.Hunt.Marks == 0 && !next.Hunt.Awake &&
                        next.Hunt.Coins == RunRules.StartCoins && next.HuntPlan.Seed != game.HuntPlan.Seed && next[0].Active, "a new run was not new");
                foreach (var v in next.Hunt.Crew)
                    Require(v.Health == RunRules.Health && v.Most == RunRules.Health && v.Weapon == Ware.Knife && v.Armour == Ware.None &&
                            v.Count.All(c => c == 0) && v.Edge == 0, "power carried over");
                See(next, life, 0);
                Tests.Journey.JourneyDriver.HuntDeparture(chart, digest, game, next);
                Console.WriteLine($"{habit.Name} run with {mates} mates: {report.End}, {report.Minutes:F1} min, {report.Reloads} reloads, {report.Falls} falls, {report.Rescues} rescues. A new run began on the next tick.");
            }
            Console.WriteLine($"{views} views matched the authority, largest {largest} bytes of {RoomLimits.Snapshot}");
        }

        // The host stops a room nobody is in. Whoever returns has to find the
        // same run through the same door, whatever was going on in it.
        // A room plays the same run beside the bot. Each of its frames has to
        // open in a browser: one that does not ends the voyage.
        sealed class RoomMirror : IDisposable
        {
            readonly RoomCharts charts;
            readonly VoyageGame room;
            readonly PlayOffer[][] offers = new PlayOffer[Rules.Crew][];
            readonly HashSet<ContactKind> heard = new HashSet<ContactKind>();
            int frames;

            internal RoomMirror(Chart chart, int mates)
            {
                charts = RoomCharts.Read(chart.First.Seed, chart.Encode());
                room = new VoyageGame(charts, new RoomChart(chart.First.Seed, chart.Encode()).Digest.ToArray(), null,
                    _ => new Journey.SurveyContacts(yielding: true), shared: true, hunt: true);
                for (int i = 0; i <= mates; i++) room.Join(i);
            }

            internal void Follow(ReadOnlySpan<Command> input)
            {
                room.Step(input);
                var view = SnapshotCodec.Read(new RoomFrame(room.Tick, room.Player(0).Ack, room.Run, room.Snapshot()), charts, offers);
                foreach (var contact in view.Contacts) heard.Add(contact.Kind);
                frames++;
            }

            internal void Finish(byte[] ending)
            {
                Require(ending.AsSpan().SequenceEqual(room.Checkpoint()), "a room played the same run differently");
                Console.WriteLine($"A browser could open all {frames} frames, which carried {heard.Count} kinds of sound");
            }

            public void Dispose() => room.Dispose();
        }

        static void CheckRoom(Chart chart, byte[] payload, int crew, string moment)
        {
            ulong seed = chart.First.Seed;
            var world = new RoomChart(seed, chart.Encode());
            var save = new RoomSave { History = Guid.NewGuid(), Seeded = true, Seed = seed, Digest = world.Digest.ToArray() };
            for (int i = 0; i < crew; i++) save.Accounts[i].Ticket = Guid.NewGuid();
            var store = new KeptRoom { Chart = world.Bytes.ToArray(), Saved = save.Encode(payload) };
            var build = new PlayBuild(1, new string('a', 40), Rules.Protocol, new string('b', 64), (int)Rules.Generator, Rules.Schema);
            var runtime = new SessionRuntime(build, "", new string('d', 64), _ => new Journey.SurveyContacts(yielding: true), true);
            using var host = PlayAuthority.OpenAsync(runtime, store, seed, null, CancellationToken.None).GetAwaiter().GetResult();
            var back = RoomSave.Decode(store.Saved);
            Require(back.Generation > save.Generation, $"a room did not take over a run while {moment}");
            ulong tick = host.Tick;
            for (int i = 0; i < crew; i++)
            {
                var guest = host.Room.Reserve(save.Accounts[i].Ticket, false);
                Require(guest.Seat == i, "somebody came back as somebody else");
                var reply = guest.Request(default, confirm: true);
                host.Room.Advance();
                Require(reply.IsCompletedSuccessfully, $"nobody could come back to a run while {moment}");
            }
            // Loading takes a while. Nothing may happen to anybody meanwhile.
            byte[] Health()
            {
                var run = Expedition.Restore(RoomSave.Decode(store.Saved).Payload, chart.First, chart.Second,
                    new Journey.SurveyContacts(yielding: true), new VillageLife(), chartDigest: save.Digest);
                using (run) return run.Hunt.Crew.Select(v => v.Health).ToArray();
            }
            byte[] before = Health();
            for (int i = 0; i < 20 * Rules.Hz; i++) host.Room.Advance();
            Require(moment == "over" || host.Tick > tick, $"a run stood still after a return while {moment}");
            Require(before.AsSpan().SequenceEqual(Health()), $"somebody was hurt before they could move, back while {moment}");
        }

        sealed class KeptRoom : IRoomStore
        {
            internal byte[] Chart, Saved;
            public byte[] ReadChart() => Chart;
            public void PublishChart(byte[] bytes) => throw new InvalidOperationException("Replaced the room's chart");
            public byte[] ReadCheckpoint() => Saved;
            public void WriteCheckpoint(byte[] bytes) => Saved = bytes;
        }

    }
}
