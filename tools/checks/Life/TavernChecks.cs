using System;
using System.IO;
using Labyrinth.Contracts;
using Labyrinth.Life;
using Labyrinth.Player;
using Labyrinth.World;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // Fork an actual indoor delivery after the porter has crossed
        // the threshold. Compare the same parcel, clock and stock rules.
        static void OccupiedBar(ISettlement town, Village day, int id, Interior room)
        {
            var start = day.Residents[id];
            var ordinary = Planted(town, Reload(town, day));
            var held = Planted(town, Reload(town, day));
            Village resumed = null;
            var visitor = LifeWitness(town, room.Caller);
            visitor.Y = room.Floor;
            var block = new[] { visitor };
            var empty = Array.Empty<Sailor>();
            int clear = 0, late = 0;
            float nearest = 9;
            const int hold = 9 * Rules.Hz;
            for (int t = 1; t < 26 * Rules.Hz; t++)
            {
                LifeTick(town, ordinary, empty);
                var crew = t <= hold ? block : empty;
                LifeTick(town, held, crew);
                if (resumed != null)
                {
                    LifeTick(town, resumed, crew);
                    SameLifeEvents(held, resumed);
                }
                else if (t == hold - Rules.Hz) resumed = Planted(town, Reload(town, held));
                Require(ordinary.WheelPhase == held.WheelPhase && ordinary.Clock == held.Clock,
                        "a visitor changed the stream or the time of day");
                if (ordinary.Residents[id].Deliveries != start.Deliveries && clear == 0) clear = t;
                var now = held.Residents[id];
                if (t <= hold)
                {
                    nearest = MathF.Min(nearest, now.Position.Distance(visitor.Position));
                    Require(now.Load == start.Load && now.LoadKg == start.LoadKg &&
                            now.Deliveries == start.Deliveries, "delivered around somebody at the bar");
                }
                if (now.Deliveries == start.Deliveries) continue;
                late = t;
                bool parcel = false;
                foreach (var e in held.Events)
                    parcel |= e.Source == Source.Resident && e.Id == id && e.Cue == LifeCue.Deliver &&
                              e.Amount == start.LoadKg && e.Goods == start.Load && e.Position.Distance(room.Caller) < .05f;
                Require(parcel && now.LoadKg == 0, "lost or duplicated a delivery during the wait");
                break;
            }
            Require(resumed != null && held.Save().AsSpan().SequenceEqual(resumed.Save()) &&
                    clear > 0 && late > hold && late > clear && nearest > .55f,
                    $"Counter replay on {town.Seed}, arrival {clear}/{late}, nearest {nearest:F2} m");
            Console.WriteLine($"Bar replay {town.Seed} delivered {start.LoadKg} kg {start.Load} in {clear}/{late} ticks, " +
                              $"nearest {nearest:F2} m");
        }

        // The busiest kitchen serves the town. Only a fitted hall admits
        // patrons and deliveries beyond the door.
        static int ServingInn(ISettlement town, out Interior room)
        {
            room = default;
            if (town == null || town.Port.Abandoned) return -1;
            int host = -1;
            for (int i = 0; i < town.Homes.Count; i++)
                if (town.Homes[i].Work == Trade.Inn &&
                    (host < 0 || town.Homes[i].Trips > town.Homes[host].Trips)) host = i;
            return host >= 0 && Interior.TryGet(town, host, out room) && room.Loft.Built ? host : -1;
        }

        static void TavernDays(string[] surveys)
        {
            int service = 0, places = 0, deliveries = 0;
            foreach (string spec in surveys)
            {
                var town = (ISettlement)(File.Exists(spec) ? Surveyor.Read(File.ReadAllBytes(spec)).First :
                    Surveyor.Survey(Rules.ParseSeed(spec), 1, null, default));
                int host = ServingInn(town, out var room);
                if (host < 0)
                {
                    Console.WriteLine($"Taproom {town.Seed} no operating hall");
                    continue;
                }
                var v = Planted(town, new Village(town, families: true));
                var home = v.Residents[host].Home;
                var here = new bool[v.Residents.Length];
                var prior = v.Residents.ToArray();
                var nobody = Array.Empty<Sailor>();
                int patrons = 0, high = 0, working = 0, portions = 0, kg = 0;
                bool replay = false;
                float gap = 9;
                do
                {
                    LifeTick(town, v, nobody);
                    var residents = v.Residents;
                    int seated = 0;
                    for (int i = 0; i < residents.Length; ++i)
                    {
                        ref readonly var r = ref residents[i];
                        if (!home.Inside(r.Position) && !home.Inside(prior[i].Position)) continue;
                        Require(r.Position.Distance(prior[i].Position) < .08f && MathF.Abs(r.Y - prior[i].Y) < .29f,
                                $"resident {i} jumped in the hall on {town.Seed} at {v.Tick}");
                        for (int j = 0; j < i; j++)
                            if (MathF.Abs(residents[j].Y - r.Y) < 1.4f)
                                gap = MathF.Min(gap, residents[j].Position.Distance(r.Position));
                        if (r.Job == Job.Drink)
                        {
                            Require(!r.Moving && DiningPlace.AtTable(town, r.Position, r.Y, out _),
                                    $"drinking off the bench at {r.Position}");
                            seated++;
                            if (!here[i]) { patrons++; here[i] = true; }
                        }
                        if (i == host && r.Job == Job.Tend && r.Position.Distance(room.Host) < .05f &&
                            r.Gaze.Distance(room.Caller) < .01f && Point.Forward(r.Yaw).Dot(room.Counter.Face) > .98f)
                        {
                            var actor = new ActorPose(i, ActorKind.Resident, new PropPose(r.Position, r.Y, r.Yaw),
                                r.Velocity, r.Gaze, r.LoadKg, r.Phase, pose: (byte)r.Job);
                            if (r.LoadKg == 0)
                            {
                                Require(WorkObservation.Observe(town, actor, actor, 1).Role == MarketRole.Innkeeper,
                                        $"lost the keeper's hands on {town.Seed}");
                                working++;
                            }
                        }
                        if (!replay && r.LoadKg > 0 && r.Destination.Equals(room.Caller) &&
                            r.Position.Distance(room.Caller) is > 1.75f and < 2.1f)
                        {
                            OccupiedBar(town, v, i, room);
                            replay = true;
                        }
                    }
                    foreach (var e in v.Events)
                    {
                        if (e.Source != Source.Resident || e.Position.Distance(room.Caller) >= .05f) continue;
                        if (e.Cue == LifeCue.Deliver) kg += e.Amount;
                        if (e.Cue == LifeCue.Eat) portions++;
                    }
                    high = Math.Max(high, seated);
                    residents.CopyTo(prior);
                }
                while (v.Clock != 0 && v.Tick <= Rules.Day * 3UL);

                Console.WriteLine($"Taproom {town.Seed} {patrons} visitors, {high} seated together, " +
                    $"keeper {working / (float)Rules.Hz:F1} s, {kg} kg delivered, {portions} meals, nearest {gap:F2} m");
                Require(v.Clock == 0 && gap > .5f && high <= DiningPlace.Count && working > Rules.Hz,
                        $"lost room, time or service at the tavern on {town.Seed}");
                foreach (var r in v.Residents)
                    if (!r.InBed && (here[r.Id] || r.Home.Plot == home.Plot || home.Inside(r.Position)))
                        throw new InvalidDataException($"Taproom {town.Seed} resident {r.Id} failed to return, " +
                            $"{r.Job}/{r.Errand} at {r.Position}, {r.DelayedTicks} ticks late");
                service += working;
                places += patrons;
                if (kg > 0 && replay) deliveries++;
            }
            Require(service > 0 && places > 0 && deliveries > 0, "no working tavern, seated guests or observed delivery");
        }
    }
}
