using System;
using Labyrinth.Contracts;

namespace Labyrinth.Life
{
    public sealed partial class Village
    {
        // The kitchen with the most actual trade has the common shelf.
        // A short building keeps the door service of its original chart.
        sealed class Taproom
        {
            public readonly int Keeper;
            public readonly Home Home;
            public readonly Interior Room;
            public readonly DiningPlace[] Places = new DiningPlace[DiningPlace.Count];

            Taproom(ISettlement town, int keeper, Interior hall)
            {
                Keeper = keeper;
                Home = new Home(town.Homes[keeper], town);
                Room = hall;
                for (int i = 0; i < Places.Length; i++) Places[i] = new DiningPlace(hall, i);
            }

            public static Taproom Open(ISettlement town)
            {
                if (town == null || town.Port.Abandoned) return null;
                int host = Busiest(town, Trade.Inn);
                return host >= 0 && Interior.TryGet(town, host, out var room) && room.Loft.Built
                    ? new Taproom(town, host, room) : null;
            }
        }

        readonly Taproom hall;

        // Go through the same opening either way. A loaded porter takes
        // the shorter turn in front of the counter. The keeper has to
        // walk all the way around it. Save every remaining bend as usual.
        static void Start(Footpath path, Point destination)
        {
            path.Reset();
            path.Goal = destination;
        }

        static void Bend(Footpath path, Point at) => path.Points[path.Count++] = at;

        // The street search cannot start inside a building. The same
        // bends take a host round the counter or a visitor straight out.
        // Forecast without a path, then append them to the actual walk.
        float OutOfHall(Point from, bool host, Footpath path = null)
        {
            var door = hall.Home.Approach;
            if (path != null) Start(path, door);
            float metres = 0;
            void Turn(Point next)
            {
                metres += from.Distance(next);
                from = next;
                if (path != null) Bend(path, next);
            }
            if (host) Turn(hall.Room.ServiceTurn);
            Turn(hall.Room.Turn);
            Turn(door);
            return metres;
        }

        Point Street(in Resident r, float pace, float load, ref float seconds)
        {
            if (hall == null || r.Errand != Errand.Inn || r.Position.Distance(r.Destination) > .05f) return r.Position;
            bool host = r.Destination.Equals(hall.Room.Host);
            if (!host && !r.Destination.Equals(hall.Room.Caller)) return r.Position;
            float inside = OutOfHall(r.Position, host);
            seconds -= inside * load * 1.28f / MathF.Min(HallPace, pace);
            return hall.Home.Approach;
        }

        const float HallPace = 1.02f;

        bool InHall(ref Resident r, Mind m, Point target)
        {
            float pace = MathF.Min(HallPace, m.Pace * m.Tempo * (1 - .13f * r.Fatigue));
            if (Travel(Source.Resident, r.Id, ref r.Motion, m.Path, target, .032f,
                       pace, m.Stride, r.LoadKg, hall.Home)) return true;
            r.Job = m.Path.Stalled > 0 ? Job.Rest : Job.Walk;
            if (m.Path.Stalled > 0) r.DelayedTicks++;
            return false;
        }

        bool LeavingHall(Footpath path) =>
            path.Count > 0 && path.Goal.Equals(hall.Home.Approach) &&
            (path.Points[0].Equals(hall.Room.Turn) || path.Points[0].Equals(hall.Room.ServiceTurn) ||
             path.Count == 4 && path.Points[0].Equals(path.Points[2]));

        // A caller crossing the hall calls out from the open threshold.
        // Within earshot in this one room, wait where there is space:
        // on a bench, behind the counter or out in the yard. Never start
        // a second trip in the same tick as someone getting up.
        bool Crossing(in Resident r)
        {
            var door = hall.Home;
            var room = hall.Room;
            for (int i = 0; i < people.Length; i++)
            {
                if (i == r.Id) continue;
                ref readonly var other = ref people[i];
                bool inside = door.Inside(other.Position);
                bool near = other.Position.Distance(door.Approach) < 1.8f;
                var path = minds[i].Path;
                if (other.Destination.Equals(room.Turn) && (near || inside ||
                    other.Position.Distance(door.Approach) < 5 && ground.Visible(r.Position, r.Y + 1.4f,
                        other.Position, other.Y + 1.4f))) return true;
                if (!near && !inside) continue;
                if (other.Home.Plot == door.Plot && (other.Errand == Errand.Leave ||
                    other.Errand == Errand.Bed && other.Position.Distance(other.Home.Bed) > .06f)) return true;
                if (path.Count == 0) continue;
                if (LeavingHall(path) || path.Goal.Equals(room.Caller) || path.Goal.Equals(room.Host)) return true;
                if (other.Errand != Errand.Pastime) continue;
                if (other.Destination.Equals(door.Approach)) return true;
                foreach (var place in hall.Places)
                    if (other.Destination.Equals(place.At)) return true;
            }
            return false;
        }

        // Wait beyond an arm's length of the opening. Stopping as soon
        // as a neighbour gets up can otherwise occupy their last step.
        void WaitInYard(ref Resident r, Mind m)
        {
            var home = r.Home;
            Point away = r.Position - home.Approach;
            if (away.Length < 1.1f)
            {
                Point side = home.Outward.Right * (away.Dot(home.Outward.Right) < 0 ? -1 : 1);
                Point wait = home.Approach + home.Outward * .94f + side * 1.20f;
                if (Walk(ref r, m, wait, .08f)) Pause(ref r, m, Job.Rest, home.Door);
                return;
            }
            Pause(ref r, m, Job.Rest, home.Door);
        }

        bool TakingDelivery()
        {
            // The previous caller is still conducting business here
            // if they have announced their parcel or are at the rail.
            foreach (ref readonly var server in people.AsSpan())
                if (server.Position.Distance(hall.Room.Caller) < .8f ||
                    server.Destination.Equals(hall.Room.Caller) &&
                    (hall.Home.Inside(server.Position) || server.Position.Distance(hall.Home.Approach) < 1.8f))
                    return true;
            return false;
        }

        bool BusyDoor(in Resident r)
        {
            var door = hall.Home;
            foreach (ref readonly var other in before.AsSpan())
            {
                if (other.Id == r.Id || MathF.Abs(other.Y - r.Y) > 1.4f) continue;
                if (Beside(door.Approach, door.Turn, other.Position) > .86f ||
                    !ground.Visible(r.Position, r.Y + 1.41f, other.Position, other.Y + 1.41f)) continue;
                return true;
            }
            foreach (var s in visitors)
                if (s.Online && s.Life != Condition.Dead && MathF.Abs(s.Y - r.Y) < 1.4f &&
                    Beside(door.Approach, door.Turn, s.Position) < .95f &&
                    ground.Visible(r.Position, r.Y + 1.41f, s.Position, s.Y + 1.41f)) return true;
            return false;
        }

        bool Vacant(in Resident r, Point at)
        {
            foreach (ref readonly var other in people.AsSpan())
                if (other.Id != r.Id && MathF.Abs(other.Y - hall.Home.Floor) < 1.4f &&
                    (other.Position.Distance(at) < .94f || other.Destination.Equals(at)) &&
                    ground.Visible(r.Position, r.Y + 1.41f, other.Position, other.Y + 1.41f)) return false;
            foreach (var s in visitors)
                if (s.Online && s.Life != Condition.Dead && MathF.Abs(s.Y - hall.Home.Floor) < 1.4f &&
                    s.Position.Distance(at) < .94f && ground.Visible(r.Position, r.Y + 1.41f, s.Position, s.Y + 1.41f))
                    return false;
            return true;
        }

        // Where the ground allows, gather outside. Else make a direct
        // visit and move on if the opening is busy. Enter singly and
        // look for a place by the table only once inside.
        bool VisitHall(ref Resident r, Mind m)
        {
            if (hall == null || r.Errand != Errand.Pastime || m.Haunt < 0 ||
                haunts[m.Haunt].Kind != Pastime.Tavern) return false;
            var visit = haunts[m.Haunt];
            var room = hall.Room;
            var door = hall.Home;
            var path = m.Path;
            bool yard = !visit.At.Equals(room.Turn);
            if (yard && r.Destination.Equals(visit.At))
            {
                // A guest delayed by a crossing looks again as the queue moves.
                if (m.Work % (4 * Hz) != 0 || r.Position.Distance(visit.At) > .36f || BusyDoor(r) || Crossing(r) ||
                    !ground.Visible(r.Position, r.Y + 1.41f, door.Approach, room.Floor + 1.41f)) return false;
                Assign(ref r, m, Errand.Pastime, room.Turn);
            }
            if (r.Destination.Equals(door.Approach))
            {
                if (InHall(ref r, m, door.Approach)) Wander(ref r, m);
                return true;
            }
            if (r.Destination.Equals(room.Turn))
            {
                if (!path.Goal.Equals(room.Turn))
                {
                    bool reached = Walk(ref r, m, door.Approach, .043f);
                    if (!reached && path.Stalled < 3 * Hz) return true;
                    if (!reached || Crossing(r) || !yard && BusyDoor(r))
                    {
                        if (!yard) Wander(ref r, m);
                        else
                        {
                            Assign(ref r, m, Errand.Pastime, visit.At);
                            m.Work = Spell(visit.Kind, m);
                        }
                        return true;
                    }
                    Start(path, room.Turn);
                    Bend(path, room.Turn);
                    Cue(Source.Resident, r.Id, LifeCue.Greet, r.Motion, .35f);
                }
                if (!InHall(ref r, m, room.Turn)) return true;
                foreach (var place in hall.Places)
                {
                    if (!Vacant(r, place.At)) continue;
                    LeaveTable(m);
                    r.Destination = place.At;
                    Start(path, place.At);
                    Bend(path, place.DoorTurn);
                    Bend(path, place.Aisle);
                    Bend(path, place.End);
                    Bend(path, place.At);
                    return true;
                }
                r.Destination = door.Approach;
                Start(path, door.Approach);
                Bend(path, door.Approach);
                return true;
            }
            foreach (var place in hall.Places)
            {
                if (!r.Destination.Equals(place.At)) continue;
                bool there = InHall(ref r, m, place.At);
                if (there)
                {
                    if (m.Work == 0) m.Work = Spell(visit.Kind, m);
                    AtSupper(ref r, m, place);
                    if (--m.Work > 0 && !Homeward(r, m, r.Position, 14)) return true;
                    if (Crossing(r))
                    {
                        m.Work = 1;
                        return true;
                    }
                    LeaveTable(m);
                }
                else if (path.Stalled < 4 * Hz) return true;

                // If somebody blocks a seat, double back only along
                // the part of the approach that was actually walked.
                int reached = there ? 3 : path.Index;
                r.Destination = door.Approach;
                Start(path, door.Approach);
                if (reached >= 3) Bend(path, place.End);
                if (reached >= 2) Bend(path, place.Aisle);
                if (reached >= 1) Bend(path, place.DoorTurn);
                Bend(path, room.Turn);
                Bend(path, door.Approach);
                return true;
            }
            return false;
        }

        // Once a parcel is on the shelf the keeper can serve again.
        // Pick the next supply by what was left in this kitchen. A visit
        // to an empty supplier is remembered, not a view of it from here.
        bool KitchenDuty(ref Resident r, Mind m)
        {
            if (hall == null || r.Id != hall.Keeper || m.Site == null) return false;
            if (r.Errand == Errand.Market && m.Seen[(int)Errand.Market] == 0 &&
                m.Seen[(int)Errand.Inn] > 0)
            {
                if (Fits(r, m, Errand.Inn, 0)) Assign(ref r, m, Errand.Inn, hall.Home.Approach);
                else Assign(ref r, m, Errand.Return);
                return true;
            }
            if (r.Errand != Errand.Inn) return false;
            var room = hall.Room;
            bool behind = r.Destination.Equals(room.Host);
            int portions = Inventory(Errand.Inn, Goods.Fish) + Inventory(Errand.Inn, Goods.Meal);
            int water = Inventory(Errand.Inn, Goods.Water);
            bool thirsty = false;
            if (behind && water <= Math.Max(2, portions))
            {
                for (int i = households; i < before.Length; ++i)
                {
                    ref readonly var guest = ref before[i];
                    if (guest.Job == Job.Sit && Guest(guest, out var place) &&
                        ground.Visible(r.Position, r.Y + .86f * r.Identity.Height, place.Seat, Eyes(guest, place)))
                    {
                        thirsty = true;
                        break;
                    }
                }
            }
            Errand source = water == 0 || thirsty ? Errand.Well : Errand.Market;
            bool ready = source == Errand.Well || m.Seen[(int)source] != 0 || m.Since[(int)source] >= 23 * Hz;
            if ((water == 0 || portions == 0 || thirsty) && r.CapacityKg > 0 && ready && Fits(r, m, source, 0))
            {
                Assign(ref r, m, source);
                return true;
            }

            if (TimeAtBar(r, m, behind) >= HandlingSeconds)
                Assign(ref r, m, Errand.Inn, behind ? room.Host : hall.Home.Approach);
            else Assign(ref r, m, Errand.Return);
            return true;
        }

        // A keeper who has already checked the cellar may still be
        // outside, e.g. after handing over a load at a crowded door.
        bool WaitingToServe(ref Resident r, Mind m)
        {
            if (r.Id != hall.Keeper || r.Errand != Errand.Inn || r.LoadKg != 0 ||
                m.Work != 0 || !r.Destination.Equals(hall.Home.Approach)) return false;
            if (TimeAtBar(r, m, false) < HandlingSeconds)
            {
                Assign(ref r, m, Errand.Return);
                return true;
            }
            var door = hall.Home;
            if (r.Position.Distance(door.Approach) <= 3.5f &&
                (BusyDoor(r) || Crossing(r) || TakingDelivery()))
            {
                WaitInYard(ref r, m);
                return true;
            }
            if (!Walk(ref r, m, door.Approach, .043f)) return true;
            ToCounter(ref r, m.Path, true);
            return true;
        }

        void ToCounter(ref Resident r, Footpath path, bool keeper)
        {
            r.Destination = keeper ? hall.Room.Host : hall.Room.Caller;
            Start(path, r.Destination);
            Bend(path, hall.Room.Turn);
            if (keeper) Bend(path, hall.Room.ServiceTurn);
            Bend(path, r.Destination);
        }

        // Keep the final service short enough to walk the actual
        // counter, threshold and home bends. Handling can add 100 ticks.
        int TimeAtBar(in Resident r, Mind m, bool behind)
        {
            var room = hall.Room;
            float inside = OutOfHall(behind ? r.Position : room.Host, true);
            float entry = behind ? 0 : r.Position.Distance(hall.Home.Approach) + inside;
            float walk = inside + hall.Home.Approach.Distance(room.Turn) + room.Turn.Distance(r.Home.Bed);
            float spare = (Rules.Dusk - Clock) * Dt - SecondsHome(r, m, entry + walk) - 5;
            return Math.Min(18 + Math.Min(24, households), (int)MathF.Floor(spare));
        }

        // A porter can put the parcel down at the kitchen door while
        // the aisle is busy. Whenever the way is clear, take it inside.
        bool ServeHall(ref Resident r, Mind m)
        {
            if (hall == null || r.Errand == Errand.Bed) return false;
            var room = hall.Room;
            var door = hall.Home;
            var path = m.Path;
            bool keeper = r.Id == hall.Keeper;
            if (keeper && r.Errand == Errand.Leave && r.Position.Distance(room.Turn) < .065f)
            {
                Assign(ref r, m, Errand.Inn, room.Host);
                Start(path, room.Host);
                Bend(path, room.ServiceTurn);
                Bend(path, room.Host);
            }
            if (r.Errand != Errand.Leave && LeavingHall(path))
            {
                // Put down a completed delivery before joining the queue
                // for the door. Keep the aisle clear while waiting.
                if (path.Index == 0 && r.Position.Distance(room.Caller) < .05f && Crossing(r))
                {
                    Pause(ref r, m, Job.Rest, room.Turn);
                    r.DelayedTicks++;
                    return true;
                }
                InHall(ref r, m, door.Approach);
                return true;
            }
            if (keeper && r.Errand == Errand.Return && r.Position.Distance(door.Approach) < 2.5f && Crossing(r))
            {
                WaitInYard(ref r, m);
                return true;
            }
            if (r.Errand != Errand.Inn) return false;
            if (WaitingToServe(ref r, m)) return true;
            ref readonly var server = ref before[hall.Keeper];
            if (r.Destination.Equals(sites[(int)Errand.Inn]) && m.Work == 0 &&
                r.Position.Distance(door.Approach) < 1.40f &&
                (r.LoadKg > 0 || keeper || m.Hunger > 20 * Hz && server.Job == Job.Tend &&
                    server.Position.Distance(room.Host) < .05f &&
                    ground.Visible(r.Position, r.Y + 1.38f, server.Position, server.Y + 1.38f)) &&
                !BusyDoor(r) && !Crossing(r) && !TakingDelivery() &&
                ground.Visible(r.Position, r.Y + 1.38f, room.Door, room.Floor + 1.38f))
            {
                if (!path.Waiting && path.Points[path.Count - 1].Distance(door.Approach) > .043f) path.Reset();
                if (!Walk(ref r, m, door.Approach, .043f)) return true;
                Cue(Source.Resident, r.Id, LifeCue.Greet, r.Motion, .35f);
                ToCounter(ref r, path, keeper);
            }
            bool host = r.Destination.Equals(room.Host);
            if (!host && !r.Destination.Equals(room.Caller)) return false;
            if (r.LoadKg > 0 && Clock >= Rules.Dusk) Miss(ref r, m);
            if (!InHall(ref r, m, r.Destination)) return true;

            if (React(ref r, m) || host && EmptyCup(ref r, m)) return true;
            if (m.Work == 1 && (host || r.LoadKg == 0) && Crossing(r))
            {
                Pause(ref r, m, Job.Rest, host ? room.Caller : room.Host);
                return true;
            }
            Service(ref r, m);
            if (r.Destination.Equals(room.Host) || r.Destination.Equals(room.Caller)) return true;
            OutOfHall(r.Position, host, path);
            return true;
        }
    }
}
