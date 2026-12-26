using System;
using System.Buffers.Binary;
using System.Security.Cryptography;
using Labyrinth.Player;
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
            public IReadOnlyList<Point> ToCounter { get; }
            public int Attendant => source.Attendant;
            public Point FarmTrailhead => source.FarmTrailhead;
            public IReadOnlyList<Point> Grazing => source.Grazing;
            public IslandAtlas Atlas { get; }

            public WorkSurvey(ISettlement map, IReadOnlyList<Point> route)
            {
                source = map;
                Atlas = ((ILayeredIsland)map).Atlas;
                ToCounter = route;
            }

            public WorkSurvey(ISettlement map, int id, Func<TownCell, TownCell> supply = null,
                              bool dry = false, bool predators = false)
            {
                source = map;
                ToCounter = source.ToCounter;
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
            var harbor = dry.Port.Harbor;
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

        // The shoal is shared. Another fisher can already be testing
        // the water while the first successful catcher is still on
        // the way. Keep that early change and the meeting it causes.
        static byte[] AtTheLanding(ISettlement town, ISettlement dry, int id, byte[] approach)
        {
            var open = Village.Restore(town, approach);
            var shut = Village.Restore(dry, approach);
            var ground = new Ground(dry, shut.Farmer >= 0);
            var site = town.Homes[id].Workplace;
            var nobody = Array.Empty<Sailor>();
            int turned = -1;
            byte[] after = null;
            Village replay = null;
            ulong heard = 0;
            for (int t = 0; t < 30 * Rules.Hz; ++t)
            {
                var before = shut.Residents[id];
                var other = turned < 0 ? default : shut.Residents[turned];
                LifeTick(town, open, nobody);
                LifeTick(dry, shut, nobody);
                if (replay != null)
                {
                    LifeTick(dry, replay, nobody);
                    SameLifeEvents(shut, replay);
                }
                var a = open.Residents[id];
                var b = shut.Residents[id];
                if (turned < 0)
                {
                    foreach (var p in open.Residents)
                    {
                        var q = shut.Residents[p.Id];
                        if (p.Id == id || p.Role != MarketRole.Fisher || p.Errand != Errand.Quay ||
                            q.Errand != Errand.Market || p.Job != Job.Tend || q.Job != Job.Tend ||
                            p.Position.Distance(site) > .82f || !p.Position.Equals(q.Position)) continue;
                        turned = p.Id;
                        // Close the fishery one decision later as the
                        // independent approach control. The first worker
                        // has now chosen a post in both of those runs.
                        after = open.Save();
                        replay = Reload(dry, shut);
                        break;
                    }
                }
                foreach (var e in shut.Events)
                    if (e.Source == Source.Resident && e.Id == turned && e.Cue == LifeCue.Greet) heard = shut.Tick;
                if (a.Position.Equals(b.Position) && a.Metres == b.Metres && Tending(a, site) == Tending(b, site))
                {
                    if (Tending(a, site)) return approach;
                    continue;
                }
                Point to = other.Position - before.Position;
                bool reply = false;
                foreach (var e in shut.Events)
                    if (e.Source == Source.Resident && e.Id == id && e.Cue == LifeCue.Greet &&
                        e.Position.Equals(before.Position)) reply = true;
                Require(turned >= 0 && heard != 0 && heard < shut.Tick && reply && b.Job == Job.Greet &&
                        a.Job == Job.Walk && other.Job == Job.Greet && b.Gaze.Equals(other.Position) &&
                        to.Length is > .62f and < 3.75f && Point.Forward(before.Yaw).Dot(to.Unit) > .24f &&
                        -Point.Forward(other.Yaw).Dot(to.Unit) > .85f &&
                        ground.Visible(before.Position, before.Y + 1.4f, other.Position, other.Y + 1.45f) &&
                        shut.Save().AsSpan().SequenceEqual(replay.Save()),
                        $"unexplained change to the approach at {town.Seed}/{id} on tick {shut.Tick}");
                Console.WriteLine($"  Fisher {turned} turned back at the landing and called at {heard}, " +
                                  $"{id} answered at {shut.Tick} from {to.Length:F2} m after reload");
                return after;
            }
            throw new InvalidOperationException($"lost approach for {town.Seed}/{id}");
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
                bool fishing = original.Role == MarketRole.Fisher && town.Port.Harbor.Wharf.Count > 0;
                if (first == 0 && (fishing ? x.Errand != Errand.Quay : !x.Destination.Equals(site)))
                {
                    first = n;
                    if (x.Load == Goods.Fish) landed = x.LoadKg;
                }
                if (other == 0 && (fishing ? y.Errand != Errand.Quay : !y.Destination.Equals(site)))
                {
                    other = n;
                    if (y.Load == Goods.Fish) changed = y.LoadKg;
                }
                if (original.Role == MarketRole.Sailor)
                {
                    Point head = site - new Point(0, town.Port.Harbor.PierLength - 0.90f);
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
            // The shoulder of a camp may now be a rock or steep bank.
            // Require legal footing on both sides of the same call.
            var ground = new Ground(town, true);
            var crew = new Sailor[1];
            bool clear = false;
            for (int i = 0; i < 16 && !clear; i++)
            {
                Point side = Point.Forward(initial.Yaw + i * MathF.PI / 8).Right;
                Point witness = initial.Position + side * 1.75f;
                crew[0] = LifeWitness(town, witness);
                clear = ground.Dry(witness, 0.34f) &&
                    ground.Clear(initial.Position, initial.Position - side * .56f, .265f) &&
                    ground.Visible(witness, crew[0].Y + 1.4f, initial.Position, initial.Y + 1.4f);
            }
            Require(clear, "inaudible call fixture");
            var call = new[] { new Command(1, default, 0, action: Verb.Call) };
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
            for (int n = 2; n <= Rules.Day && late.Clock != 0; n++)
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
                            e.Position.Distance(town.Port.Market) <= 0.82f, "late shipment changed or paid twice");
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
                    $"late {id} delivery +{delivered}, {end.Errand}, {end.LoadKg}kg, {end.Misses - start.Misses} misses, " +
                    $"{end.DelayedTicks} delayed, {end.Position.Distance(end.Destination):F2}m to go");
            Console.WriteLine($"  {start.Role} {id} at night, {start.LoadKg}kg delivered +{delivered}, " +
                              $"home +{late.Tick - morning.Tick}, one miss, {end.DelayedTicks} delayed ticks with replay");
        }

        // Restore the same hungry visitor twice. Supply exactly one
        // extra portion in one kitchen before the resident finishes work.
        static void KitchenVisit(ISettlement town, Village village, int id)
        {
            var crew = Array.Empty<Sailor>();
            var start = village.Residents[id];
            // A neighbouring diner can take the control portion during
            // service. Fork immediately before this diner finishes.
            var probe = Reload(town, village);
            for (int n = 0; n < 10 * Rules.Hz && probe.Residents[id].Errand == Errand.Inn; n++)
                LifeTick(town, probe, crew);
            village = Reload(town, village);
            while (village.Tick + 1 < probe.Tick) LifeTick(town, village, crew);
            Village Kitchen(int portions)
            {
                var save = village.Save();
                void Shelf(Errand site, Goods goods, int kg)
                {
                    int offset = 85 + 4 * ((int)site * 5 + (int)goods);
                    BinaryPrimitives.WriteInt32LittleEndian(save.AsSpan(offset), kg);
                }
                Shelf(Errand.Inn, Goods.Water, 5);
                Shelf(Errand.Inn, Goods.Fish, 0);
                Shelf(Errand.Inn, Goods.Meal, portions);
                Shelf(Errand.Market, Goods.Meal, 12);
                SHA256.HashData(save.AsSpan(0, save.Length - 32)).CopyTo(save, save.Length - 32);
                return Village.Restore(town, save);
            }
            var empty = Kitchen(0);
            var fed = Kitchen(1);
            LifeTick(town, empty, crew);
            LifeTick(town, fed, crew);
            var diner = empty.Residents[id];
            Require(diner.Errand == Errand.Market && diner.Meals == start.Meals &&
                    fed.Residents[id].Meals == start.Meals + 1 && diner.Position.Equals(fed.Residents[id].Position) &&
                    empty.WheelPhase == fed.WheelPhase && empty.Crop == fed.Crop,
                    $"missing portion failed to change the trip of {id} ({diner.Errand})");
            var replay = Reload(town, empty);
            bool handled = false, picked = false;
            for (int n = 0; n < 120 * Rules.Hz && empty.Residents[id].Deliveries == start.Deliveries; n++)
            {
                LifeTick(town, empty, crew);
                LifeTick(town, replay, crew);
                SameLifeEvents(empty, replay);
                var r = empty.Residents[id];
                if (r.Errand == Errand.Market && r.Job == Job.Tend && r.LoadKg == 0)
                {
                    var actor = new ActorPose(id, ActorKind.Resident, new PropPose(r.Position, r.Y, r.Yaw),
                        r.Velocity, r.Gaze, 0, r.Phase, pose: (byte)r.Job);
                    handled |= WorkObservation.Observe(town, actor, actor, 1).Role == MarketRole.Innkeeper;
                }
                if (!picked && r.LoadKg != 0)
                {
                    Require(r.LoadKg == 1 && r.Load is Goods.Fish or Goods.Meal && r.Errand == Errand.Inn &&
                            r.Position.Distance(town.Port.Market) <= .82f, "diner took the wrong parcel");
                    replay = Reload(town, empty);
                    picked = true;
                }
            }
            var end = empty.Residents[id];
            Require(handled && picked && end.Deliveries == start.Deliveries + 1 && end.Meals == start.Meals + 1 &&
                    end.LoadKg == 0 && empty.Save().AsSpan().SequenceEqual(replay.Save()),
                    $"kitchen trip {id} gesture {handled}, parcel {picked}, ended {end.Errand}, meals {end.Meals - start.Meals}");
            Console.WriteLine($"  {start.Role} {id} fetched 1kg and ate after {end.Metres - start.Metres:F1}m, " +
                              $"two reloads, supplied control ate on site");
        }

        static void OccupiedTable(ISettlement town, Village morning, int id)
        {
            var blocked = Reload(town, morning);
            var start = blocked.Residents[id];
            var witness = LifeWitness(town, start.Destination);
            witness.Y = Harbor.Deck;
            while (blocked.Residents[id].Position.Distance(start.Destination) > 1.25f &&
                   blocked.Tick - morning.Tick < 45 * Rules.Hz)
                LifeTick(town, blocked, Array.Empty<Sailor>());
            var crew = new[] { witness };
            int near = 0;
            while (near < 3 * Rules.Hz && blocked.Tick - morning.Tick < 60 * Rules.Hz)
            {
                LifeTick(town, blocked, crew);
                var r = blocked.Residents[id];
                float gap = r.Position.Distance(witness.Position);
                if (gap < 2 && r.DelayedTicks > start.DelayedTicks) near++;
                Require(gap >= .59f && r.LoadKg == start.LoadKg && r.Destination.Equals(start.Destination) &&
                        r.Deliveries == start.Deliveries, "worked through occupied bench");
            }
            Require(near >= 3 * Rules.Hz, "visitor never intercepted the basket");
            var resumed = Reload(town, blocked);
            crew = Array.Empty<Sailor>();
            for (int n = 0; n < 20 * Rules.Hz && blocked.Residents[id].Destination.Equals(start.Destination); n++)
            {
                LifeTick(town, blocked, crew);
                LifeTick(town, resumed, crew);
                SameLifeEvents(blocked, resumed);
            }
            var end = blocked.Residents[id];
            Require(!end.Destination.Equals(start.Destination) && end.LoadKg == start.LoadKg &&
                    end.Deliveries == start.Deliveries && resumed.Save().AsSpan().SequenceEqual(blocked.Save()),
                    "failed to resume at cleared bench");
        }

        // In the four-person voyage a queue formed on both sides of
        // the slab. One visitor can reproduce it without the voyage.
        static void FishQueue(ISettlement town)
        {
            var h = town.Port.Harbor;
            var stance = h.Wharf.House(h, 0).At(3.97f);
            var empty = Array.Empty<Sailor>();
            var morning = new Village(town, families: true);
            bool Close()
            {
                foreach (ref readonly var r in morning.Residents)
                    if (r.Load == Goods.Fish && r.Destination.Equals(stance) &&
                        r.Position.Distance(stance) < 1.35f) return true;
                return false;
            }
            while (!Close() && morning.Clock < Rules.Dusk) LifeTick(town, morning, empty);
            Require(Close(), "no loaded arrival at the fish house");
            var visitor = LifeWitness(town, stance);
            visitor.Y = Harbor.Deck;
            foreach (int seconds in new[] { 0, 4, 7 })
            {
                var live = Reload(town, morning);
                var crew = new[] { visitor };
                for (int t = 0; t < seconds * Rules.Hz; t++)
                {
                    LifeTick(town, live, crew);
                    foreach (ref readonly var r in live.Residents)
                        if (r.Load == Goods.Fish)
                            Require(r.Position.Distance(stance) >= .59f && r.Destination.Equals(stance),
                                    "worked through a visitor at the fish house");
                }
                var queue = live.Residents.ToArray().Where(r => r.Load == Goods.Fish && r.Destination.Equals(stance)).ToArray();
                Require(queue.Length >= 4 && (seconds == 0 || queue.Any(r => r.DelayedTicks > morning.Residents[r.Id].DelayedTicks)),
                        "no overlapping baskets at the fish house");
                var again = Reload(town, live);
                var served = new HashSet<int>();
                var progress = new float[live.Residents.Length];
                Array.Fill(progress, -1f);
                int ticks = 0;
                while (ticks < 45 * Rules.Hz && queue.Any(r => live.Residents[r.Id].Destination.Equals(stance)))
                {
                    LifeTick(town, live, empty);
                    LifeTick(town, again, empty);
                    SameLifeEvents(live, again);
                    ticks++;
                    foreach (var e in live.Events)
                        if (e.Source == Source.Resident && e.Cue == LifeCue.Work && e.Goods == Goods.Fish)
                            Require(served.Add(e.Id) && e.Position.Distance(stance) <= .12f &&
                                    e.Amount == live.Residents[e.Id].LoadKg, "fish split twice or away from the board");
                    foreach (var first in queue)
                    {
                        var r = live.Residents[first.Id];
                        Require(r.Load == Goods.Fish && r.LoadKg == first.LoadKg && r.Deliveries == first.Deliveries,
                                "lost or sold a basket in the queue");
                        if (r.Job == Job.Tend && served.Contains(r.Id))
                        {
                            Require(r.Phase > progress[r.Id] && r.Phase < 1, "handling cycle wrapped mid-basket");
                            progress[r.Id] = r.Phase;
                        }
                        foreach (var next in queue)
                            if (next.Id > r.Id)
                                Require(r.Position.Distance(live.Residents[next.Id].Position) >= .689f,
                                        "two loaded fishers walked through each other");
                    }
                }
                Require(queue.All(r => served.Contains(r.Id) && progress[r.Id] > .95f &&
                        !live.Residents[r.Id].Destination.Equals(stance)) &&
                        live.Save().AsSpan().SequenceEqual(again.Save()), $"queue stuck after {seconds}s at the table");
                Console.WriteLine($"  visitor {seconds}s, {queue.Length} fishers split {queue.Sum(r => r.LoadKg)}kg in {ticks} ticks, replayed");
            }
        }

        static void QuayDays(string[] seeds)
        {
            foreach (string seed in seeds)
            {
                var town = (ISettlement)Surveyor.Survey(ulong.Parse(seed), 1, null, default);
                if (town.Seed == 8) FishQueue(town);
                var v = new Village(town);
                var h = town.Port.Harbor;
                var crew = Array.Empty<Sailor>();
                int freight = v.Inventory(Errand.Quay, Goods.Meal);
                Console.WriteLine($"{seed} houses {h.Wharf.Count}, abandoned {town.Port.Abandoned}, freight {freight}");
                if (town.Port.Abandoned)
                    Require(v.Residents.Length == 0 && v.Stock > 0 && freight == 0, "deserted wharf employed a carrier");
                var carried = new int[v.Residents.Length];
                var split = new bool[carried.Length];
                int caught = 0, packed = 0, unloaded = 0, delivered = 0;
                var contacts = new int[carried.Length];
                int dips = 0, raised = 0, landed = 0;
                bool hailed = false, net = false, line = false;
                float worst = 0;
                bool replay = false;
                do
                {
                    LifeTick(town, v, crew);
                    foreach (var e in v.Events)
                    {
                        if (e.Source != Source.Resident || h.Wharf.Count == 0) continue;
                        var r = v.Residents[e.Id];
                        if (e.Cue == LifeCue.Work && r.Role == MarketRole.Fisher && r.Errand == Errand.Quay &&
                            LiftNet.Station(h, r.Position, out var post))
                        {
                            var start = new LiftNet(town, post, 0, e.Tick * Rules.Seconds, v.Weather.Rain);
                            Require(start.Active, $"unsound fishing station at {post} for {r.Id}");
                            contacts[r.Id] = 0;
                        }
                        if (e.Cue == LifeCue.NetWater)
                        {
                            Require(r.Job == Job.Tend && r.LoadKg == 0 && r.Role == MarketRole.Fisher,
                                "a carrier sounded a second dip");
                            var water = Waters.For(town).At(e.Position, e.Tick * Rules.Seconds, v.Weather.Rain);
                            Require(!water.Dry && MathF.Abs(e.Y - water.Level) < .001f,
                                $"fisher {r.Id} impact {e.Y:F3} at water {water.Level:F3}, {e.Position} t{e.Tick}");
                            Require(LiftNet.Station(h, r.Position, out var edge), "fishing away from a rail");
                            var live = new LiftNet(town, edge, r.Phase, e.Tick * Rules.Seconds, v.Weather.Rain);
                            if (live.Angling ? !line : !net)
                            {
                                WorkingLine(town, r.Position, r.Id, 1.49f, ref worst);
                                WorkingLine(town, r.Position, r.Id, 1.92f, ref worst);
                                if (live.Angling) line = true; else net = true;
                            }
                            bool outwards = live.Hauling == 0;
                            Require(contacts[r.Id] == (outwards ? 0 : 1),
                                $"repeated or missing water contact for {r.Id} t{e.Tick} at {e.Position}");
                            if (outwards) dips++; else raised++;
                            contacts[r.Id]++;
                            if (!hailed && town.Seed == 8 && !live.Angling && r.Id == 12)
                            {
                                QuaySplash(town, e, r.Position);
                                HoldTheLine(town, v, r.Id);
                                hailed = true;
                            }
                        }
                        if (e.Cue == LifeCue.Work && r.Load == Goods.Fish && carried[e.Id] > 0 && !split[e.Id])
                        {
                            Require(r.Position.Distance(h.Wharf.House(h, 0).At(3.97f)) <= .12f, "split away from table");
                            split[e.Id] = true;
                            packed += r.LoadKg;
                        }
                        if (e.Cue == LifeCue.Collect && r.Errand == Errand.Market && r.Load == Goods.Fish)
                        {
                            Require(h.OnPier(r.Position) && MathF.Abs(r.Position.X - h.Landing.X) > .9f &&
                                    r.Role == MarketRole.Fisher, "fishing in the aisle");
                            Require(contacts[r.Id] == 2, "caught fish without a wet lift");
                            landed++;
                            contacts[r.Id] = 0;
                            caught += r.LoadKg;
                            carried[e.Id] = r.LoadKg;
                            if (!replay)
                            {
                                if (town.Seed == 7) OccupiedTable(town, v, r.Id);
                                LateParcel(town, v, r.Id);
                                replay = true;
                            }
                        }
                        if (e.Cue == LifeCue.Collect && r.Load == Goods.Meal && r.Errand == Errand.Market && h.OnPier(r.Position))
                        {
                            Require(r.Position.Distance(h.Wharf.House(h, 1).At(3.97f)) <= .12f,
                                    "freight away from store");
                            unloaded += r.LoadKg;
                            carried[e.Id] = r.LoadKg;
                        }
                        if (e.Cue == LifeCue.Deliver && carried[e.Id] > 0)
                        {
                            Require(e.Amount == carried[e.Id] && e.Position.Distance(town.Port.Market) <= .82f &&
                                    (e.Goods != Goods.Fish || split[e.Id]), "lost or bypassed parcel");
                            delivered += carried[e.Id];
                            carried[e.Id] = 0;
                            split[e.Id] = false;
                        }
                    }
                } while (v.Clock != 0 && v.Tick < 3 * Rules.Day);
                foreach (var r in v.Residents)
                    if (r.Role is MarketRole.Fisher or MarketRole.Sailor)
                        Console.WriteLine($"  {r.Role} {r.Id} {r.Metres:F1}m, {r.Deliveries} deliveries, {r.Misses} misses, " +
                                          $"{r.DelayedTicks} delayed ticks, {r.LoadKg}kg {r.Errand}");
                Console.WriteLine($"  fish {caught}kg, split {packed}, freight carried {unloaded}, market received {delivered}, meals {v.Meals}");
                Console.WriteLine($"  {dips} dips, {raised} recoveries, {raised - landed} without catch");
                if (town.Seed == 8) Require(hailed && raised > landed, "missed the interrupted cast or the empty lift");
                Require(unloaded + v.Inventory(Errand.Quay, Goods.Meal) == freight &&
                        caught == packed && delivered == caught + unloaded, "unfinished quay trip");
            }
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
            bool called = false, kitchen = false;
            for (int day = 1; day <= 2; day++)
            {
                Array.Clear(visits, 0, visits.Length);
                ulong start = village.Tick;
                int portions = 0, lastWake = 0;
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
                        if (!kitchen && e.Cue == LifeCue.Work && e.Source == Source.Resident)
                        {
                            var diner = village.Residents[e.Id];
                            if (diner.Errand == Errand.Inn && diner.Hunger >= 1 && diner.LoadKg == 0 &&
                                diner.CapacityKg > 0 && diner.Occupation is not (Trade.Inn or Trade.Market))
                            {
                                KitchenVisit(town, village, e.Id);
                                kitchen = true;
                            }
                        }
                        if (e.Cue == LifeCue.Collect && village.Residents[e.Id].Errand == Errand.Inn &&
                            e.Goods is Goods.Meal or Goods.Fish &&
                            village.Residents[e.Id].Occupation is not (Trade.Inn or Trade.Market)) portions++;
                        if (e.Cue == LifeCue.Wake && village.Residents[e.Id].Role == MarketRole.Farmer)
                            lastWake = Math.Max(lastWake, village.Clock);
                        if (e.Cue != LifeCue.Collect || e.Goods != Goods.Fish) continue;
                        var carrier = village.Residents[e.Id];
                        if (carrier.Errand == Errand.Inn)
                        {
                            Require(e.Position.Distance(town.Port.Market) <= 0.82f,
                                    "kitchen parcel taken away from the market");
                            continue;
                        }
                        Require(carrier.Role == MarketRole.Fisher && carrier.Errand == Errand.Market &&
                                (town.Port.Harbor.Wharf.Count == 0 ? e.Position.Distance(town.Port.Landing) <= 0.82f :
                                 town.Port.Harbor.OnPier(e.Position)), "catch away from its landing");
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
                Console.WriteLine($"  last farm wake {lastWake / (float)Rules.Hz:F1}s, diner parcels {portions}, " +
                                  $"worst cumulative wait {village.Residents.ToArray().Max(r => r.DelayedTicks)} ticks");
                Console.WriteLine($"  day {day} seed {town.Seed} {visits.Length} workers, shortest duty {visits.Min()} ticks, " +
                                  $"harvests {village.Harvests}, meals {village.Meals}, bed through dawn {village.Tick}");
            }
            Require(kitchen && called && fisher >= 0, "no observer or physical catch");
            WorkCause(town, new WorkSurvey(town, sailor, dry: true), sailor, approach[sailor], "dry approach");
            var dry = new WorkSurvey(town, fisher, dry: true);
            WorkCause(town, dry, fisher, AtTheLanding(town, dry, fisher, approach[fisher]), "dry fishery");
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
