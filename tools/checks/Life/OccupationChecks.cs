using System;
using System.Collections.Generic;
using System.Linq;
using Labyrinth.Contracts;
using Labyrinth.Life;
using Labyrinth.World;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // Vary one observation on an already mounted survey. The field,
        // roster, buildings, grades and wheel remain the very same objects.
        sealed class WorkSurvey : ISettlement, ILayeredIsland, IIslandLevels, IIslandRelief
        {
            readonly ISettlement source;
            public ulong Seed => source.Seed;
            public Geography Frame => source.Frame;
            public Port Port => source.Port;
            public Works Works => source.Works;
            public Farm Farm => source.Farm;
            public Climate Climate => source.Climate;
            public IReadOnlyList<Plot> Plots => source.Plots;
            public IReadOnlyList<Block> Walls => source.Walls;
            public IReadOnlyList<Stem> Trees => source.Trees;
            public IReadOnlyList<Point> Road => source.Road;
            public Surface Sample(Point p) => source.Sample(p);
            public float Elevation(Point p, out float water) => ((IIslandLevels)source).Elevation(p, out water);
            public IslandRelief Relief => IslandRelief.For(source);
            public MillDrive Drive => source.Drive;
            public IReadOnlyList<Residence> Homes => source.Homes;
            public IReadOnlyList<Point> ToCounter => source.ToCounter;
            public int Attendant => source.Attendant;
            public Point FarmTrailhead => source.FarmTrailhead;
            public IReadOnlyList<Point> Grazing => source.Grazing;
            public IslandAtlas Atlas { get; }

            public WorkSurvey(ISettlement map, int id, Func<TownCell, TownCell> supply = null,
                              bool dry = false, bool predators = false)
            {
                source = map;
                var a = ((ILayeredIsland)map).Atlas;
                var land = a.Land;
                var wildlife = a.Wildlife;
                var town = a.Town;
                var resident = town.Sites.Where(s => s.Kind == Feature.Resident).ElementAt(id);
                int cell = town.Sites[resident.Parent - 1].Source;
                if (supply != null)
                {
                    var cells = town.Cells.ToArray();
                    cells[cell] = supply(cells[cell]);
                    town = new LayerMap<TownCell>(cells, town.Sites.ToArray());
                }
                else if (dry)
                {
                    var cells = land.Cells.ToArray();
                    cells[cell].WaterCm = cells[cell].BedCm;
                    land = new LayerMap<LandCell>(cells, land.Sites.ToArray());
                }
                else if (predators)
                {
                    var cells = wildlife.Map.Cells.ToArray();
                    cells[cell].Predators = byte.MaxValue;
                    wildlife = new AnimalMap(new LayerMap<AnimalCell>(cells, wildlife.Map.Sites.ToArray()),
                                             wildlife.Homes.ToArray());
                }
                Atlas = new IslandAtlas(land, a.Plants, a.Animals, a.Ancients, a.Ruins, a.Regrowth, wildlife, town);
            }
        }

        static bool Tending(in Resident r, Point at) => r.Job == Job.Tend && r.LoadKg == 0 &&
            r.Destination.Equals(at) && r.Position.Distance(at) <= 0.82f;

        static void CloseWatch(ISettlement dry, Village underway, int id, Point post)
        {
            var fork = underway.Save();
            var closed = Village.Restore(dry, fork);
            Point landing = dry.Port.Landing;
            var start = underway.Residents[id];
            var harbor = new Harbor(landing);
            var ground = new Ground(dry, underway.Farmer >= 0);
            Require(closed.Save().AsSpan().SequenceEqual(fork) && harbor.OnPier(start.Position),
                    "changed sailor before the watch closed");
            var crew = Array.Empty<Sailor>();
            Village replay = null;
            int returned = 0;
            Point last = start.Position;
            for (int n = 1; n <= 45 * Rules.Hz; n++)
            {
                LifeTick(dry, closed, crew);
                if (replay != null)
                {
                    LifeTick(dry, replay, crew);
                    SameLifeEvents(closed, replay);
                }
                var r = closed.Residents[id];
                // The landing is a full-width edge. A worker bound for
                // the inn can cross to dry ground off the centreline.
                bool ashore = r.Position.Z > landing.Z;
                Require(!Tending(r, post) && r.LoadKg == 0 && r.Position.Distance(last) < 1.76f / Rules.Hz &&
                        ground.Clear(last, r.Position, 0.265f) && ground.Dry(r.Position, 0.265f) &&
                        MathF.Abs(r.Y - ground.Height(r.Position)) < 0.001f &&
                        (ashore ? MathF.Abs(r.Position.X - landing.X) <= Harbor.PierHalfWidth :
                         harbor.OnPier(r.Position)), "closed watch left the planks or landed a catch");
                if (n == Rules.Hz) replay = Reload(dry, closed);
                if (ashore) { returned = n; break; }
                last = r.Position;
            }
            var sailor = closed.Residents[id];
            Require(returned > 0 && replay != null && sailor.Misses == start.Misses + 1 &&
                    closed.Save().AsSpan().SequenceEqual(replay.Save()), "abandoned watch lost a delay or return");
            Console.WriteLine($"  Sailor {id} turned back {start.Position.Distance(landing):F2}m out, " +
                              $"ashore +{returned} with one miss and replay");
        }

        static void WorkCause(ISettlement town, ISettlement change, int id, byte[] approach, string cause)
        {
            var a = Village.Restore(town, approach);
            var b = Village.Restore(change, approach);
            var crew = Array.Empty<Sailor>();
            var original = a.Residents[id];
            Point site = town.Homes[id].Workplace;
            Require(ReferenceEquals(town.Homes, change.Homes) && town.Drive.Equals(change.Drive) &&
                    a.Stock == b.Stock && a.Crop == b.Crop && original.Identity.Equals(b.Residents[id].Identity) &&
                    original.CapacityKg == b.Residents[id].CapacityKg && original.Role == b.Residents[id].Role &&
                    b.Save().AsSpan().SequenceEqual(approach), "work perturbation changed a second input");
            int arrival = 0, first = 0, other = 0;
            int landed = 0, changed = 0;
            bool pier = false, diverted = false, turned = false;
            for (int n = 1; n < 90 * Rules.Hz; n++)
            {
                LifeTick(town, a, crew);
                LifeTick(change, b, crew);
                var x = a.Residents[id];
                var y = b.Residents[id];
                if (arrival == 0)
                {
                    Require(x.Position.Equals(y.Position) && x.Metres == y.Metres &&
                            Tending(x, site) == Tending(y, site), "remote supply changed the walk to work");
                    if (Tending(x, site)) arrival = n;
                }
                if (arrival == 0) continue;
                if (first == 0 && !x.Destination.Equals(site))
                {
                    first = n;
                    if (x.Load == Goods.Fish) landed = x.LoadKg;
                }
                if (other == 0 && !y.Destination.Equals(site))
                {
                    other = n;
                    if (y.Load == Goods.Fish) changed = y.LoadKg;
                }
                if (original.Role == MarketRole.Sailor)
                {
                    Point head = site - new Point(0, Harbor.PierLength - 0.90f);
                    if (!turned && x.Destination.Equals(head) && x.Position.Distance(site) > 5)
                    {
                        CloseWatch(change, a, id, head);
                        turned = true;
                    }
                    pier |= Tending(x, head);
                    diverted |= Tending(y, head);
                    Require(x.Load != Goods.Fish && y.Load != Goods.Fish, "lookout landed a catch");
                    if (!pier) continue;
                }
                if (first != 0 && other != 0) break;
            }
            Console.WriteLine($"  {original.Role} {cause}, approach {arrival}, station {first - arrival}/{other - arrival} ticks, " +
                              $"fish {landed}/{changed} kg, pier {pier}/{diverted}");
            Require(first > arrival && other > arrival && arrival > 0 &&
                    a.WheelPhase == b.WheelPhase && a.WheelRadiansPerSecond == b.WheelRadiansPerSecond,
                    $"missing visit or unrelated wheel change for {cause}");
            if (original.Role == MarketRole.Fisher)
                Require(landed > 0 && changed == 0, $"catch ignored {cause}");
            else if (original.Role == MarketRole.Sailor)
                Require(turned && pier && !diverted && first < other, "lookout ignored the closed waterway");
            else Require(first > other && landed == 0 && changed == 0, $"work ignored {cause}");
        }

        static void CallAtCamp(ISettlement town, Village atWork, int id)
        {
            var initial = atWork.Residents[id];
            Point site = town.Homes[id].Workplace;
            var quiet = Reload(town, atWork);
            var called = Reload(town, atWork);
            Point witness = initial.Position + Point.Forward(initial.Yaw).Right * 1.75f;
            var crew = new[] { LifeWitness(town, witness) };
            var call = new[] { new Command(1, default, 0, action: Verb.Call) };
            var ground = new Ground(town, true);
            Require(ground.Dry(witness, 0.34f) && ground.Visible(witness, crew[0].Y + 1.4f,
                    initial.Position, initial.Y + 1.4f), "inaudible call fixture");
            LifeTick(town, quiet, crew);
            LifeTick(town, called, crew, call);
            Require(Tending(quiet.Residents[id], site) && called.Residents[id].Job == Job.Startled,
                    "camp did not react to the nearby call");
            var replay = Reload(town, called);
            int resume = 0, normal = 0, delayed = 0;
            float retreat = 0;
            for (int n = 1; n <= Rules.Hz * 70 && (normal == 0 || delayed == 0); n++)
            {
                LifeTick(town, quiet, crew);
                LifeTick(town, called, crew);
                LifeTick(town, replay, crew);
                SameLifeEvents(called, replay);
                var r = called.Residents[id];
                if (resume == 0)
                {
                    retreat = MathF.Max(retreat, r.Position.Distance(initial.Position));
                    if (Tending(r, site))
                    {
                        Require(r.Position.Distance(initial.Position) < 0.05f, "resumed from a distance");
                        resume = n;
                    }
                }
                if (normal == 0 && !quiet.Residents[id].Destination.Equals(site)) normal = n;
                if (delayed == 0 && !r.Destination.Equals(site)) delayed = n;
            }
            Require(resume > 0 && retreat > 0.15f && normal > 0 && delayed > normal &&
                    called.Save().AsSpan().SequenceEqual(replay.Save()), "lost a pause or changed the resumed shift");
            Console.WriteLine($"  {initial.Role} {id} called at {atWork.Tick}, stepped back {retreat:F2}m, " +
                              $"resumed +{resume}, finished +{normal}/+{delayed} with replay");
        }

        // Advance just the clock after a real collection. Running out
        // of daylight must leave the goods and the lateness in the world.
        static void LateParcel(ISettlement town, Village morning, int id)
        {
            var start = morning.Residents[id];
            var late = Reload(town, morning);
            var crew = Array.Empty<Sailor>();
            late.Step(late.Tick + 1, Rules.Night, crew);
            var first = late.Residents[id];
            Require(start.LoadKg > 0 && first.Load == start.Load && first.LoadKg == start.LoadKg &&
                    first.Position.Distance(start.Position) < 0.06f && first.Errand == start.Errand &&
                    first.Identity.Equals(start.Identity) && first.CapacityKg == start.CapacityKg,
                    "nightfall changed a committed parcel or its carrier");
            var replay = Reload(town, late);
            int delivered = 0;
            var previous = first;
            for (int n = 2; n <= 180 * Rules.Hz; n++)
            {
                LifeTick(town, late, crew);
                LifeTick(town, replay, crew);
                SameLifeEvents(late, replay);
                var carrier = late.Residents[id];
                Require(carrier.Position.Distance(previous.Position) < 0.06f &&
                        carrier.DelayedTicks >= previous.DelayedTicks, "late carrier jumped or lost a delay");
                foreach (var e in late.Events)
                {
                    if (e.Source != Source.Resident || e.Id != id || e.Cue != LifeCue.Deliver) continue;
                    Require(delivered == 0 && e.Goods == start.Load && e.Amount == start.LoadKg &&
                            e.Position.Distance(start.Destination) <= 0.82f, "late shipment changed or paid twice");
                    delivered = n;
                }
                if (delivered == 0)
                    Require(carrier.Load == start.Load && carrier.LoadKg == start.LoadKg, "lost the late parcel en route");
                if (carrier.InBed) break;
                previous = carrier;
            }
            var end = late.Residents[id];
            Require(delivered > 0 && end.InBed && end.LoadKg == 0 && end.Deliveries == start.Deliveries + 1 &&
                    end.Misses == start.Misses + 1 && late.Save().AsSpan().SequenceEqual(replay.Save()),
                    "late delivery lost its miss, return or replay");
            Console.WriteLine($"  {start.Role} {id} at night, {start.LoadKg}kg delivered +{delivered}, " +
                              $"home +{late.Tick - morning.Tick}, one miss, {end.DelayedTicks} delayed ticks with replay");
        }

        static void OccupationChecks()
        {
            // Retain the first stranded return as a named regression. Mount
            // the public archive again before observing either day.
            var charts = Surveyor.Create(1, null, default);
            var town = (ISettlement)Surveyor.Read(charts.Encode(), 1).First;
            var village = new Village(town);
            foreach (var resident in village.Residents) CheckRestObservation(town, resident);
            var crew = Array.Empty<Sailor>();
            int Id(MarketRole role) => Array.FindIndex(village.Residents.ToArray(), r => r.Role == role);
            int sailor = Id(MarketRole.Sailor), hunter = Id(MarketRole.Hunter), forester = Id(MarketRole.Forester);
            Require(sailor >= 0 && hunter >= 0 && forester >= 0, "seed 1 lost its working camps or quay");
            var approach = new byte[town.Homes.Count][];
            var visits = new int[approach.Length];
            int fisher = -1;
            bool called = false;
            for (int day = 1; day <= 2; day++)
            {
                Array.Clear(visits, 0, visits.Length);
                ulong start = village.Tick;
                do
                {
                    LifeTick(town, village, crew);
                    foreach (var r in village.Residents)
                    {
                        Point site = town.Homes[r.Id].Workplace;
                        if (day == 1 && r.Job == Job.Walk && r.Destination.Equals(site) && visits[r.Id] == 0 &&
                            r.Position.Distance(site) < 4 && approach[r.Id] == null) approach[r.Id] = village.Save();
                        if (village.Clock < Rules.Dusk && Tending(r, site) && ++visits[r.Id] == 1)
                            CheckStationPose(town, r);
                        if (day == 1 && !called && r.Id == hunter && visits[hunter] == Rules.Hz)
                        {
                            CallAtCamp(town, village, hunter);
                            called = true;
                        }
                    }
                    foreach (var e in village.Events)
                    {
                        if (e.Cue != LifeCue.Collect || e.Goods != Goods.Fish) continue;
                        var carrier = village.Residents[e.Id];
                        if (carrier.Errand == Errand.Inn)
                        {
                            Require(e.Position.Distance(town.Port.Market) <= 0.82f,
                                    "kitchen parcel taken away from the market");
                            continue;
                        }
                        Require(carrier.Role == MarketRole.Fisher && carrier.Errand == Errand.Market &&
                                e.Position.Distance(town.Port.Landing) <= 0.82f, "catch away from its landing");
                        if (fisher < 0 && day == 1)
                        {
                            fisher = e.Id;
                            LateParcel(town, village, fisher);
                        }
                    }
                    if (village.Clock == Rules.Night) village = Reload(town, village);
                } while (village.Clock != 0 && village.Tick - start < 3 * Rules.Day);
                foreach (var r in village.Residents)
                {
                    CheckRestObservation(town, r);
                    Require(visits[r.Id] >= Rules.Hz && r.InBed, $"day {day} lost {r.Id} {r.Role}, " +
                            $"{visits[r.Id]} ticks of work, {r.Job}/{r.Errand} at {r.Position}");
                }
                Console.WriteLine($"  day {day} seed {town.Seed} {visits.Length} workers, shortest duty {visits.Min()} ticks, " +
                                  $"harvests {village.Harvests}, meals {village.Meals}, bed through dawn {village.Tick}");
            }
            Require(called && fisher >= 0, "no observer or physical catch");
            WorkCause(town, new WorkSurvey(town, sailor, dry: true), sailor, approach[sailor], "dry approach");
            WorkCause(town, new WorkSurvey(town, fisher, dry: true), fisher, approach[fisher], "dry fishery");
            WorkCause(town, new WorkSurvey(town, fisher, c => { c.Fish = 0; return c; }),
                      fisher, approach[fisher], "empty shoal");
            WorkCause(town, new WorkSurvey(town, hunter, c => { c.Game = 0; return c; }),
                      hunter, approach[hunter], "no game sign");
            WorkCause(town, new WorkSurvey(town, hunter, predators: true),
                      hunter, approach[hunter], "predator pressure");
            WorkCause(town, new WorkSurvey(town, forester, c => { c.Timber = 0; return c; }),
                      forester, approach[forester], "cleared woodlot");
        }
    }
}
