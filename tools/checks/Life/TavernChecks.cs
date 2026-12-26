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

        // Fork an actual reach. A caller who stays gets one answer,
        // after the guest has swallowed. Turning away cancels the reply.
        static void CallAtTable(ISettlement town, Village day, int id, DiningPlace place)
        {
            var toward = (place.End - place.At).Unit;
            Point at = place.End + place.Facing * .68f + toward * .09f;
            var visitor = LifeWitness(town, at, (place.Seat - at).Yaw);
            visitor.Y = day.Residents[id].Y;
            var ground = new Ground(town, day.Farmer >= 0);
            var inn = day.Residents[ServingInn(town, out _)].Home;
            Require(ground.Clear(at, at, .325f, inn.Plot, inn) && !day.CanAnswer(id, visitor),
                    $"Blocked caller or conversation while lifting cup on {town.Seed}/{id}");
            var call = new[] { new Command(1, default, visitor.Yaw, action: Verb.Call) };
            foreach (bool stay in new[] { true, false })
            {
                var company = Planted(town, Reload(town, day));
                var crew = new[] { visitor };
                Village replay = null;
                int heard = 0, keeper = ServingInn(town, out var room);
                ulong invitation = 0;
                for (int t = 0; t < 5 * Rules.Hz; ++t)
                {
                    if (!stay && t == 9) crew[0].Yaw += MathF.PI;
                    LifeTick(town, company, crew, t == 0 ? call : null);
                    if (replay != null)
                    {
                        LifeTick(town, replay, crew);
                        SameLifeEvents(company, replay);
                    }
                    if (t == Rules.Hz / 2) replay = Planted(town, Reload(town, company));
                    foreach (var e in company.Events)
                    {
                        if (e.Source != Source.Resident || e.Cue != LifeCue.Greet) continue;
                        var server = company.Residents[keeper];
                        if (e.Id == keeper && server.Job == Job.Greet && server.Gaze.Equals(place.Seat) &&
                            e.Position.Distance(room.Host) < .05f) invitation = e.Tick;
                        if (e.Id == id)
                        {
                            var speaker = company.Residents[id];
                            // Once the caller turns away, the seated person
                            // can answer a different, audible invitation.
                            if (!stay && invitation != 0 && e.Tick == invitation + Rules.Hz &&
                                speaker.Gaze.Equals(server.Position) && server.Gaze.Equals(place.Seat) &&
                                server.Job == Job.Greet && e.Position.Equals(place.Seat)) continue;
                            Require(e.Position.Equals(place.Seat) && t >= Rules.Hz &&
                                    speaker.Gaze.Equals(at) && (speaker.Phase == 0 || speaker.Phase >= .86f),
                                    $"Spoke out of turn on {town.Seed}/{id} at {company.Tick}");
                            ++heard;
                        }
                    }
                }
                Require(heard == (stay ? 1 : 0) && replay != null && company.Save().AsSpan().SequenceEqual(replay.Save()),
                        $"Tavern call on {town.Seed}/{id}, stayed {stay}, heard {heard}");
            }
        }

        // After a real drink, keep the same observer in the aisle in both
        // visits. One call to the keeper should end a pending answer. The
        // mug has already been paid for and must never be drawn again.
        static bool InterruptedService(ISettlement town, Village day, int host, int id, Interior room)
        {
            var floor = new Ground(town, day.Farmer >= 0);
            var home = day.Residents[host].Home;
            bool Free(Point at)
            {
                if (!floor.Clear(at, at, .325f, home.Plot, home) ||
                    !floor.Visible(at, room.Floor + 1.4f, room.Host, room.Floor + 1.4f)) return false;
                foreach (var r in day.Residents)
                    if (r.Position.Distance(at) < .94f) return false;
                return true;
            }
            var foot = room.ServiceTurn;
            if (!Free(foot)) foot = (room.Turn + room.ServiceTurn) * .5f;
            if (!Free(foot)) return false;
            var visitor = LifeWitness(town, foot, (room.Host - foot).Yaw);
            visitor.Y = room.Floor;

            var call = new[] { new Command(1, default, visitor.Yaw, action: Verb.Call) };
            foreach (bool hail in new[] { false, true })
            {
                var village = Planted(town, Reload(town, day));
                var crew = new[] { visitor };
                Village replay = null;
                int heard = 0;
                for (int t = 1; t <= Rules.Hz + 9; ++t)
                {
                    if (t == 2) crew[0] = default;
                    LifeTick(town, village, crew, hail && t == 1 ? call : null);
                    if (t == 1) Require((village.Residents[host].Job == Job.Startled) == hail,
                                        $"Wrong listener at the counter on {town.Seed}");
                    if (replay != null)
                    {
                        LifeTick(town, replay, crew);
                        SameLifeEvents(village, replay);
                    }
                    if (t == 9) replay = Planted(town, Reload(town, village));
                    foreach (var e in village.Events)
                        if (e.Source == Source.Resident && e.Id == id)
                        {
                            Require(e.Cue != LifeCue.Drink, "Repeating a reply refilled a cup");
                            if (e.Cue == LifeCue.Greet)
                            {
                                Require(t == Rules.Hz && village.Residents[id].Gaze.Distance(room.Host) < .05f,
                                        $"Spoke over the keeper on {town.Seed} after {t} ticks");
                                heard++;
                            }
                        }
                }
                Require(heard == (hail ? 0 : 1) && replay != null && village.Save().AsSpan().SequenceEqual(replay.Save()),
                        $"Counter call on {town.Seed}/{id}, hailed {hail}, heard {heard}");
            }
            Console.WriteLine($"Counter {town.Seed} at {day.Tick}, {id} replied to {host} unless interrupted");
            return true;
        }

        // Keep the opening occupied while the keeper is coming back
        // empty-handed. Once it clears, both visits still need the walk
        // through the turn and round the end of the serving board.
        const int DoorWatch = 120 * Rules.Hz;
        static bool OccupiedDoor(ISettlement town, Village day, int host, Interior room)
        {
            foreach (var r in day.Residents)
                if (r.Position.Distance(room.Door) < 1) return false;
            var visitor = LifeWitness(town, room.Door);
            visitor.Y = room.Floor;
            var crew = new[] { visitor };
            var nobody = Array.Empty<Sailor>();
            var clear = Planted(town, Reload(town, day));
            var queue = Planted(town, Reload(town, day));
            Village replay = null;
            int direct = 0, delayed = 0;
            const int held = 9 * Rules.Hz;
            float nearest = 9;
            for (int t = 1; t <= DoorWatch; t++)
            {
                LifeTick(town, clear, nobody);
                var party = t <= held ? crew : nobody;
                LifeTick(town, queue, party);
                if (replay != null)
                {
                    LifeTick(town, replay, party);
                    SameLifeEvents(queue, replay);
                }
                if (t == held - Rules.Hz) replay = Planted(town, Reload(town, queue));
                var a = clear.Residents[host];
                var b = queue.Residents[host];
                if (t <= held)
                {
                    nearest = MathF.Min(nearest, b.Position.Distance(room.Door));
                    Require(!b.Home.Inside(b.Position) && b.LoadKg == 0, "keeper walked through a busy opening");
                }
                if (direct == 0 && a.Job == Job.Tend && a.Position.Distance(room.Host) < .05f) direct = t;
                if (delayed == 0 && b.Job == Job.Tend && b.Position.Distance(room.Host) < .05f) delayed = t;
                if (direct > 0 && delayed > 0) break;
            }
            // A queue can clear sooner if the obstruction made a
            // visitor move on. Both walks still have to finish.
            Require(direct > 0 && delayed > held && nearest > .55f && replay != null &&
                    queue.Save().AsSpan().SequenceEqual(replay.Save()),
                    $"Kitchen on {town.Seed} after {day.Tick}, return {direct}/{delayed}, nearest {nearest:F3} m");
            Console.WriteLine($"Kitchen door {town.Seed} at {day.Tick}, service in {direct}/{delayed} ticks, " +
                              $"nearest {nearest:F2} m");
            return true;
        }

        // Follow a real handoff of the single turn between the door and
        // the beds. A returning owner used to meet an outgoing relative
        // halfway down this narrow passage and stay there until morning.
        static bool FamilyDoor(ISettlement town, Village day, int id)
        {
            var owner = day.Residents[id];
            foreach (var mate in day.Residents)
            {
                if (mate.Errand != Errand.Leave || mate.Home.Plot != owner.Home.Plot) continue;
                var nobody = Array.Empty<Sailor>();
                var ordinary = Planted(town, Reload(town, day));
                Village resumed = null;
                float gap = 9;
                int clear = 0;
                for (int t = 1; t <= 45 * Rules.Hz; ++t)
                {
                    if (t == 2) resumed = Planted(town, Reload(town, ordinary));
                    LifeTick(town, ordinary, nobody);
                    if (resumed != null)
                    {
                        LifeTick(town, resumed, nobody);
                        SameLifeEvents(ordinary, resumed);
                    }
                    var a = ordinary.Residents[id];
                    var b = ordinary.Residents[mate.Id];
                    gap = Math.Min(gap, a.Position.Distance(b.Position));
                    if (clear == 0 && b.Errand != Errand.Leave && !b.Home.Inside(b.Position)) clear = t;
                    if (!a.Home.Inside(a.Position)) continue;
                    Require(clear != 0 && gap > .49f && resumed != null &&
                            ordinary.Save().AsSpan().SequenceEqual(resumed.Save()),
                            $"household on {town.Seed}, {id}/{mate.Id} crossed before clear at {ordinary.Tick}, gap {gap:F3}");
                    Console.WriteLine($"House door {town.Seed} at {day.Tick}, {mate.Id} out in {clear} ticks, " +
                                      $"{id} in after {t}, nearest {gap:F3} m, reloaded");
                    return true;
                }
                throw new InvalidOperationException($"household on {town.Seed}, {id}/{mate.Id} jammed from {day.Tick}");
            }
            return false;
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
                var poured = new bool[v.Residents.Length];
                var prior = v.Residents.ToArray();
                var nobody = Array.Empty<Sailor>();
                int patrons = 0, high = 0, working = 0, portions = 0, kg = 0;
                int draws = 0, served = 0, dry = 0, returned = 0, drinks = 0, replies = 0;
                bool replay = false, called = false, door = false, interrupted = false;
                var family = new bool[v.Households];
                int invited = -1, servedAtBar = 0;
                ulong invitation = 0;
                ulong voice = 0;
                float gap = 9;
                do
                {
                    int water = v.Inventory(Errand.Inn, Goods.Water), meals = v.Meals;
                    LifeTick(town, v, nobody);
                    var residents = v.Residents;
                    int seated = 0;
                    for (int i = 0; i < residents.Length; ++i)
                    {
                        ref readonly var r = ref residents[i];
                        if (i < v.Households && !family[i] && r.Errand == Errand.Return &&
                            r.Position.Distance(r.Home.Approach) < 2.2f && !r.Home.Inside(r.Position))
                            family[i] = FamilyDoor(town, v, i);
                        if (i == host && !door && r.Errand == Errand.Inn && r.LoadKg == 0 &&
                            r.Destination.Equals(home.Approach) && !home.Inside(r.Position) &&
                            r.Position.Distance(home.Approach) is > 1 and < 3.5f && v.Clock + DoorWatch < Rules.Dusk)
                            door = OccupiedDoor(town, v, host, room);
                        if (!home.Inside(r.Position) && !home.Inside(prior[i].Position)) continue;
                        Require(r.Position.Distance(prior[i].Position) < .08f && MathF.Abs(r.Y - prior[i].Y) < .29f,
                                $"resident {i} jumped in the hall on {town.Seed} at {v.Tick}");
                        for (int j = 0; j < i; j++)
                            if (MathF.Abs(residents[j].Y - r.Y) < 1.4f)
                                gap = MathF.Min(gap, residents[j].Position.Distance(r.Position));
                        if (r.Errand == Errand.Pastime && r.Job is Job.Drink or Job.Sit)
                        {
                            bool onBench = DiningPlace.AtTable(town, r.Position, r.Y, out var place);
                            Require(!r.Moving && onBench, $"seated off the bench at {r.Position}");
                            if (r.Job == Job.Sit)
                            {
                                Require(r.Phase == 0, "Lifted a dry cup");
                                if (prior[i].Job == Job.Drink) returned++;
                                else if (prior[i].Job != Job.Sit) poured[i] = false;
                                if (!poured[i]) dry++;
                            }
                            else
                            {
                                if (prior[i].Job != Job.Drink)
                                {
                                    Require(!poured[i], "A guest received a second helping");
                                    poured[i] = true;
                                    served++;
                                }
                                if (prior[i].Phase == 0 && r.Phase > 0) drinks++;
                                if (!called && r.Phase > .2f && r.Phase < .25f)
                                {
                                    CallAtTable(town, v, i, place);
                                    called = true;
                                }
                            }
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
                                if (working++ == 0) AtTheBar(town, r, room);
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
                        if (e.Source != Source.Resident) continue;
                        if (e.Cue == LifeCue.Drink)
                        {
                            Require(e.Goods == Goods.Water && e.Amount == 1 && residents[e.Id].Job == Job.Drink,
                                    "Missing or repeated serving");
                            water--;
                            draws++;
                        }
                        if (e.Cue == LifeCue.Deliver && e.Goods == Goods.Water && prior[e.Id].Errand == Errand.Inn)
                            water += e.Amount;
                        if (e.Cue == LifeCue.Greet && e.Id == host && e.Position.Distance(room.Host) < .05f)
                        {
                            ref readonly var server = ref residents[host];
                            foreach (var seatedGuest in residents)
                            {
                                if (prior[seatedGuest.Id].Job != Job.Drink || seatedGuest.Job is not (Job.Drink or Job.Sit) ||
                                    !DiningPlace.AtTable(town, seatedGuest.Position, seatedGuest.Y, out var bench) ||
                                    !bench.Seat.Equals(server.Gaze)) continue;
                                Require(prior[seatedGuest.Id].Phase >= .86f && server.LoadKg == 0 &&
                                        server.Job == Job.Greet && seatedGuest.Gaze.Equals(server.Position),
                                        $"Greeting before the cup went down on {town.Seed}");
                                TaproomEyes(town, server, seatedGuest, bench);
                                invited = seatedGuest.Id;
                                invitation = v.Tick;
                                if (!interrupted) interrupted = InterruptedService(town, v, host, invited, room);
                                break;
                            }
                        }
                        if (e.Cue == LifeCue.Greet && home.Inside(e.Position) &&
                            residents[e.Id].Job is Job.Sit or Job.Drink)
                        {
                            var guest = residents[e.Id];
                            bool atBar = e.Id == invited && e.Tick == invitation + Rules.Hz &&
                                guest.Gaze.Distance(room.Host) < .05f && residents[host].Job == Job.Greet;
                            if (atBar) servedAtBar++;
                            Require((atBar || seated == 2) && e.Tick - voice >= Rules.Hz &&
                                    DiningPlace.AtTable(town, guest.Position, guest.Y, out var seat) && e.Position.Equals(seat.Seat),
                                    $"Overlapping or unanswered voice on {town.Seed} at {e.Tick}");
                            voice = e.Tick;
                            replies++;
                        }
                        if (e.Position.Distance(room.Caller) >= .05f) continue;
                        if (e.Cue == LifeCue.Deliver) kg += e.Amount;
                        if (e.Cue == LifeCue.Eat) portions++;
                    }
                    water -= v.Meals - meals;
                    Require(water >= 0 && water == v.Inventory(Errand.Inn, Goods.Water),
                            $"Kitchen on {town.Seed} at {v.Tick}, expected {water} L, have {v.Inventory(Errand.Inn, Goods.Water)}");
                    high = Math.Max(high, seated);
                    residents.CopyTo(prior);
                }
                while (v.Clock != 0 && v.Tick <= Rules.Day * 3UL);

                Console.WriteLine($"Taproom {town.Seed} {patrons} visitors, {high} seated together, " +
                    $"keeper {working / (float)Rules.Hz:F1} s, {kg} kg delivered, {portions} meals, nearest {gap:F2} m");
                Console.WriteLine($"Kitchen {town.Seed} served {served} guests from {draws} L, {dry} dry ticks, " +
                    $"{returned} cups back on the board, {replies} calls and replies, {servedAtBar} to the keeper");
                Require(served >= draws && served <= draws * 2 && drinks == served && drinks == returned,
                        $"Tavern on {town.Seed} served {served} from {draws} L, returned {returned} of {drinks}");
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
