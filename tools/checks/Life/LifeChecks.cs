using System;
using System.Text.Json;
using Labyrinth.Contracts;
using Labyrinth.Life;
using Labyrinth.Simulation;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        static void ReciprocalSteps()
        {
            // Both residents see the same pre-step positions. At the scale
            // of a town the coordinates can round inward on both sides.
            const float space = 0.59f;
            foreach (float offset in new[] { 0, 294.75f, -294.75f, 755.25f, -755.25f })
            {
                Point a = new Point(offset, 0), b = new Point(offset + 0.5906f, 0);
                var forward = new Point(0.04f, 0);
                var towardA = new[] { new Neighbour(a, space, true) };
                var towardB = new[] { new Neighbour(b, space, true) };
                var nextA = a + Neighbour.Room(towardB, a, forward);
                var nextB = b + Neighbour.Room(towardA, b, forward * -1);
                float distance = nextA.Distance(nextB);
                Require(distance >= space && distance < a.Distance(b),
                        $"reciprocal spacing at {offset:R} m was {distance:R} m");
                Require(Neighbour.Room(towardB, a, forward * -1).Equals(forward * -1),
                        "spacing prevented separation");
            }
        }

        static void LifeChecks(string[] args)
        {
            ReciprocalSteps();
            if (args.Length > 2 && args[1] == "--quay") { QuayDays(args[2..]); return; }
            if (args.Length > 2 && args[1] == "--benches") { BenchDays(args[2..]); return; }
            if (args.Length > 2 && args[1] == "--tavern") { TavernDays(args[2..]); return; }
            if (args.Length == 2 && args[1] == "--occupations") { OccupationChecks(); return; }
            if (args.Length > 2 && args[1] == "--families") { FamilyDays(args[2..]); return; }
            if (args.Length > 1 && (args[1] == "--index" || args[1] == "--survey"))
            {
                SettlementDays(args[1..]);
                return;
            }
            using var document = ReadFixture("life-v1.json");
            var reference = document.RootElement;
            Require(reference.GetProperty("hz").GetInt32() == Rules.Hz &&
                    reference.GetProperty("schema").GetInt32() == 1, "field reference version");
            var site = new FieldIsland(reference);
            if (Array.IndexOf(args, "--sweep") >= 0) { LifeSweep(reference); return; }
            if (Array.IndexOf(args, "--profile") >= 0) { LifeProfile(site); return; }
            CheckPasture(site, new Village(site), true);
            CheckMartinGrounds(site);
            WalkRoundTrees(site);
            var deserted = new FieldIsland(reference, Supplier.TradingBoat, true);
            CheckPasture(deserted, new Village(deserted));
            bool trace = Array.IndexOf(args, "--trace") >= 0;
            var ordinary = LifeDay(reference, site, false, trace);
            var blocked = LifeDay(reference, site, true, trace);
            Require(ordinary.fork.AsSpan().SequenceEqual(blocked.fork), "field runs did not branch from the same state");
            Require(blocked.fed > ordinary.fed && blocked.cut > ordinary.cut && blocked.mill > ordinary.mill,
                    "occupying the track should delay the rack, cut and mill");
            Require(ordinary.gap < 0.30f && blocked.gap > 0.59f, "the obstacle must intercept the actual walk");
            MarketCall(site);
            RackCall(site);
            LifeTrade(reference);
            OccupiedRack(site, ordinary.fork);
            LifeSight(site);
            LifeLoad(site);
            FlockCause(reference);
            LifeCauses(reference, site, ordinary.fork);
        }

        // As the expedition does for every run that has woods.
        static Village Planted(IIsland map, Village v)
        {
            v.Plant(Woods.For(map));
            return v;
        }

        // No step may touch a bole, wherever the day happens to lead: the days
        // of two hosts part by the last bit of a sine.
        static void WalkRoundTrees(IIsland map)
        {
            const float shoulder = .265f;
            var woods = Woods.For(map);
            var ground = new Ground(map, true);
            ground.Plant(woods);
            foreach (var tree in woods.Trunks)
                for (int i = 0; i < 4; i++)
                {
                    Point way = Point.Forward(i * MathF.PI / 2), beside = tree.At + way.Right * (tree.Radius + shoulder - .01f);
                    Require(!ground.Clear(beside - way * .1f, beside + way * .1f, shoulder),
                            $"{map.Seed}: a walker may step into the tree {tree.Radius:F2} m wide at {tree.At}, surveyed {tree.Surveyed}");
                }
        }

        static Sailor LifeWitness(IIsland map, Point at, float yaw = 0) =>
            new Sailor { Occupied = true, Online = true, Position = at, Yaw = yaw, Y = map.Sample(at).Y, Purse = 5 };

        static (byte[] fork, int fed, int cut, int mill, float gap) LifeDay(
            JsonElement fixture, FieldIsland site, bool obstructed, bool trace)
        {
            string name = obstructed ? "blocked" : "ordinary";
            var expected = fixture.GetProperty(name);
            var v = Planted(site, new Village(site));
            Village replay = null;
            byte[] forkBytes = null;
            Farm farm = site.Farm;
            Require(v.Residents.Length == expected.GetProperty("residents_in_bed_ticks").GetArrayLength() &&
                    v.Sheep.Length == expected.GetProperty("sheep_rest_ticks").GetArrayLength() &&
                    v.Farmer == fixture.GetProperty("farmer").GetInt32() && v.Birds.Length == 7, "field census");
            var audit = new LifeAudit(site, v);
            var q = FieldIsland.Read(fixture.GetProperty("obstacle_m"));
            var crew = new[] { LifeWitness(site, site.Port.Harbor.Seat(0)) };
            int fork = fixture.GetProperty("fork_tick").GetInt32();
            int fed = 0, cut = 0, load = 0, mill = 0, home = 0;
            int[] sleep = new int[v.Residents.Length];
            int[] rest = new int[v.Sheep.Length];
            float nearest = float.PositiveInfinity;
            float minSeparation = float.PositiveInfinity;
            int incident = 0, deliveries = 0, songs = 0, replayTick = 0, blockedTicks = 0;
            for (int tick = 1; tick <= 3 * Rules.Day; tick++)
            {
                if (obstructed && tick == fork + 1) crew[0] = LifeWitness(site, q);
                var prev = v.Residents[v.Farmer];
                v.Step((ulong)tick, Crew.NextClock(v.Clock, (ulong)tick, site.Climate.DaylightHours), crew);
                if (tick == fork)
                {
                    forkBytes = v.Save();
                    v = Planted(site, Reload(site, v));
                }
                if (replay != null)
                {
                    replay.Step((ulong)tick, v.Clock, crew);
                    SameLifeEvents(v, replay);
                    if (tick == replayTick || tick % 900 == 0 || v.Clock == 0)
                        Require(v.Save().AsSpan().SequenceEqual(replay.Save()), "divergent checkpoint replay");
                }
                audit.Measure(v);
                var person = v.Residents[v.Farmer];
                if (trace && (person.Errand != prev.Errand || person.Job != prev.Job || tick % 900 == 0))
                    Console.WriteLine($"  {tick,5} {person.Position} {person.Job} {person.Errand} {person.LoadKg} kg  goal {person.Destination}");
                if (person.Load == Goods.Hay && load == 0)
                {
                    load = tick;
                    Require(person.LoadKg == 1 && person.Position.Distance(farm.Pasture) < 0.40f, "cut away from pasture");
                    replay = Planted(site, Reload(site, v));
                    replayTick = tick + expected.GetProperty("replay_verified_tick").GetInt32()
                                    - expected.GetProperty("load_tick").GetInt32();
                }
                if (v.FodderGrams > 0 && fed == 0)
                {
                    fed = tick;
                    Require(person.LoadKg == 0 && person.Job == Job.Tend && person.Position.Distance(farm.Shelter) < 1.07f,
                            "hay must change hands at the rack");
                }
                if (v.Crop < Rules.Day && cut == 0)
                {
                    cut = tick;
                    Require(person.Position.Distance(farm.Crop) < 0.50f && person.Job == Job.Tend, "remote harvest");
                }
                if (tick == cut + 100 && cut > 0) v = Planted(site, Reload(site, v));
                if (v.Clock >= Rules.Dusk && person.InBed && home == 0) home = tick;
                if (tick >= fork && load == 0) nearest = MathF.Min(nearest, q.Distance(person.Position));
                foreach (var e in v.Events)
                {
                    if (e.Cue == LifeCue.Deliver)
                    {
                        deliveries++;
                        if (e.Id == v.Farmer && e.Goods == Goods.Grain && mill == 0) mill = tick;
                    }
                    if (e.Cue == LifeCue.Blocked || e.Cue == LifeCue.Miss)
                    {
                        incident++;
                        if (trace && incident < 45) Console.WriteLine($"  {e.Tick} {e.Source} {e.Id} {e.Cue} {e.Position}");
                    }
                    if (e.Cue == LifeCue.Sing) songs++;
                }
                foreach (var r in v.Residents)
                {
                    if (r.Job == Job.Rest && r.Errand != Errand.Bed && r.Errand != Errand.Leave) blockedTicks++;
                    if (v.Clock >= Rules.Dusk && r.InBed && sleep[r.Id] == 0) sleep[r.Id] = tick;
                    foreach (var other in v.Residents)
                        if (other.Id < r.Id) minSeparation = MathF.Min(minSeparation, r.Position.Distance(other.Position));
                }
                foreach (var s in v.Sheep)
                    if (s.Pose == SheepPose.Rest && rest[s.Id] == 0) rest[s.Id] = tick;
                if (v.Clock == 0) break;
            }
            Console.WriteLine($"{name} day {v.Tick} load {load} fed {fed} cut {cut} mill {mill} bed {home} " +
                $"walk {v.Residents[v.Farmer].Metres:F2} m gap {nearest:F3} m separation {minSeparation:F3} m " +
                $"deliveries {deliveries}, meals {v.Meals}, incidents {incident}, songs {songs}, loose {v.LooseKernels}");
            Console.WriteLine($"  beds [{string.Join(", ", sleep)}] sheep [{string.Join(", ", rest)}]");
            foreach (var r in v.Residents)
                if (trace || sleep[r.Id] == 0) Console.WriteLine($"  {r.Id} {r.Occupation} {r.Position} {r.Errand} {r.Job} to {r.Destination} " +
                    $"walk {r.Metres:F1} meals {r.Meals} deliveries {r.Deliveries} delayed {r.DelayedTicks} misses {r.Misses}");
            foreach (var s in v.Sheep) Console.WriteLine($"  ewe {s.Id} {s.Pose} {s.Position} to {s.Destination} " +
                $"walk {s.Metres:F1} rack {s.FedGrams} grass {s.GrazedGrams} drinks {s.Drinks}");
            Require(v.Clock == 0 && v.Tick == expected.GetProperty("next_dawn_tick").GetUInt64(), "seasonal dawn");
            Require(forkBytes != null && replayTick > load && replayTick < fed && fed < cut && cut < mill && mill < home,
                    "a field handoff, checkpoint or loaded return was missed");
            Require(home == expected.GetProperty("home_tick").GetInt32(), "farmer not home at dusk");
            for (int i = 0; i < sleep.Length; i++)
                Require(sleep[i] == expected.GetProperty("residents_in_bed_ticks")[i].GetInt32(), "late resident " + i);
            for (int i = 0; i < rest.Length; i++)
                Require(rest[i] > 0 && Math.Abs(rest[i] - expected.GetProperty("sheep_rest_ticks")[i].GetInt32()) < 45 * Rules.Hz,
                        "missing first rest for sheep " + i);
            // Contact time on synthetic streets is approximate. Grade exact
            // event order, bed and dawn ticks, a 10 s arrival window and 12%
            // whole-day walking tolerance. Never replace the measured farm.
            Require(Math.Abs(load - expected.GetProperty("load_tick").GetInt32()) <= 10 * Rules.Hz &&
                    Math.Abs(fed - expected.GetProperty("fed_tick").GetInt32()) <= 10 * Rules.Hz &&
                    Math.Abs(cut - expected.GetProperty("harvest_tick").GetInt32()) <= 10 * Rules.Hz,
                    "field arrival outside the synthetic terrain tolerance");
            Require(MathF.Abs(v.Residents[v.Farmer].Metres / expected.GetProperty("walk_m").GetSingle() - 1) < 0.12f,
                    "day walk outside synthetic district tolerance");
            Require(MathF.Abs(nearest - expected.GetProperty("passing_m").GetSingle()) < 0.20f, "clearance mismatch");
            Require(minSeparation >= 0.59f, $"residents approached to {minSeparation:R} m, below 0.59 m");
            Require(v.Meals > 0 && deliveries > 0 && songs > 0, "unoccupied village");
            Require(site.Farm.Equals(farm) && site.Farm.Near.Equals(FieldIsland.Read(fixture.GetProperty("rows_m")[0])) &&
                    site.Farm.Shelter.Equals(FieldIsland.Read(fixture.GetProperty("shelter_m"))) &&
                    site.Farm.Pasture.Equals(FieldIsland.Read(fixture.GetProperty("pasture_m"))) &&
                    site.Farm.Drink.Equals(FieldIsland.Read(fixture.GetProperty("drink_m"))), "farm moved under obstruction");
            audit.Finish(v);
            Console.WriteLine($"  replay from {load} through dawn, checkpoint {forkBytes.Length} bytes, " +
                              $"rest ticks outside home {blockedTicks}");
            return (forkBytes, fed, cut, mill, nearest);
        }
    }
}
