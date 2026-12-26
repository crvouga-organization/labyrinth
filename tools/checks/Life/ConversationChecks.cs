using System;
using System.Collections.Generic;
using System.Linq;
using Labyrinth.Contracts;
using Labyrinth.Life;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // Fork the first real opening with room for a nearby observer.
        // A quiet visitor must hear the answer after the same reload. One
        // hail from that spot must interrupt it, even after the caller goes.
        static bool StreetCall(IIsland map, Village source, Dictionary<Point, Point> pairs)
        {
            foreach (var cue in source.Events)
            {
                if (cue.Source != Source.Resident || cue.Cue != LifeCue.Greet || cue.Strength < .31f) continue;
                var from = source.Residents[cue.Id];
                if (!pairs.TryGetValue(from.Destination, out Point at) ||
                    from.Position.Distance(from.Destination) > .12f || cue.Y < from.Y + .8f * from.Identity.Height) continue;
                foreach (var to in source.Residents)
                {
                    if (!to.Destination.Equals(at) || to.Position.Distance(at) > .12f || to.Job != Job.Greet) continue;
                    var middle = (from.Position + to.Position) * .5f;
                    var across = (to.Position - from.Position).Unit.Right;
                    var floor = new Ground(map, source.Farmer >= 0);
                    floor.Plant(Woods.For(map));
                    foreach (float side in new[] { 1.5f, -1.5f, 2.3f, -2.3f })
                    {
                        var foot = middle + across * side;
                        var visitor = LifeWitness(map, foot, (middle - foot).Yaw);
                        if (!floor.Dry(foot, .37f) || !source.CanAnswer(to.Id, visitor) ||
                            source.Residents.ToArray().Any(r => r.Position.Distance(foot) < .92f)) continue;
                        return ListenForAnswer(map, source, visitor, from, to);
                    }
                }
            }
            return false;
        }

        static bool ListenForAnswer(IIsland map, Village source, Sailor visitor, Resident from, Resident to)
        {
            const int hz = Rules.Hz;
            var crew = new[] { visitor };
            var call = new[] { new Command(1, default, visitor.Yaw, action: Verb.Call) };
            var quiet = Planted(map, Reload(map, source));
            var hailed = Planted(map, Reload(map, source));
            Village again = null;
            int delay = 0;
            bool facing = true, heard = false;
            for (int i = 1; i <= hz + 3; ++i)
            {
                if (i == 2) crew[0] = default;
                if (i == 6) again = Planted(map, Reload(map, quiet));
                LifeTick(map, quiet, crew);
                LifeTick(map, hailed, crew, i == 1 ? call : null);
                if (again != null)
                {
                    LifeTick(map, again, crew);
                    SameLifeEvents(quiet, again);
                }
                ref readonly var a = ref quiet.Residents[from.Id];
                ref readonly var b = ref quiet.Residents[to.Id];
                facing &= a.Job == Job.Greet && b.Job == Job.Greet && a.Gaze.Distance(b.Position) < .3f &&
                          b.Gaze.Distance(a.Position) < .3f && !a.Moving && !b.Moving;
                foreach (var e in quiet.Events)
                {
                    if (e.Source != Source.Resident || e.Cue != LifeCue.Greet ||
                        e.Id != from.Id && e.Id != to.Id || e.Y < a.Y + .7f) continue;
                    Require(e.Id == to.Id && delay == 0 && e.Strength < .31f && e.Position.Distance(b.Position) < .01f &&
                            MathF.Abs(e.Y - b.Y - .86f * b.Identity.Height) < .001f, "talked over a neighbour or misplaced their reply");
                    delay = i;
                }
                foreach (var e in hailed.Events)
                    if (e.Source == Source.Resident && e.Id == to.Id)
                    {
                        if (e.Cue == LifeCue.Startle) heard = true;
                        Require(!heard || e.Cue != LifeCue.Greet, "answered a lost conversation");
                    }
            }
            Require(again.Save().AsSpan().SequenceEqual(quiet.Save()), "conversation changed after reload");
            if (delay == 0 && !facing)
            {
                Console.WriteLine($"Lost conversation {map.Seed} at {source.Tick}, {from.Id} and {to.Id} turned away");
                return false;
            }
            Require(delay > .76f * hz && delay <= hz && heard, $"conversation delay {delay} ticks, interruption {heard}");
            CheckListening(map, to.Id, to.Identity.Height, to.Position, from.Position, delay);
            Console.WriteLine($"Street {map.Seed} at {source.Tick}, {from.Id} heard by {to.Id} at " +
                $"{from.Position.Distance(to.Position):F2} m, replied in {delay} ticks, interrupted from {visitor.Position}");
            return true;
        }

        // A pair formerly chosen from the square on island 7 had a 1.12 m
        // drop between the two people. Another stood across the shop door.
        static Dictionary<Point, Point> Conversations(ISettlement town, Village village, Woods woods)
        {
            var pairs = new Dictionary<Point, Point>();
            if (town.Port.Abandoned) return pairs;
            foreach (var h in village.Haunts)
                if (h.Kind == Village.Pastime.Talk) pairs.Add(h.At, h.Facing);
            if (town.Port.Harbor.Bays == Harbor.IssuedBays) return pairs;
            var floor = new Ground(town, village.Farmer >= 0);
            floor.Plant(woods);
            var street = new Conversation(town, floor);
            float foot = 0, rise = 0;
            int host = -1;
            for (int i = 0; i < town.Homes.Count; i++)
                if (town.Homes[i].Work == Trade.Inn && (host < 0 || town.Homes[i].Trips > town.Homes[host].Trips))
                    host = i;
            Interior hall = default;
            bool open = host >= 0 && Interior.TryGet(town, host, out hall) && hall.Loft.Built;
            bool offered = false;
            foreach (var h in village.Haunts)
            {
                if (h.Kind is not (Village.Pastime.Talk or Village.Pastime.Tavern)) continue;
                Point at = h.At;
                if (h.Kind == Village.Pastime.Tavern)
                {
                    offered = true;
                    if (open && at.Equals(hall.Turn)) continue;
                }
                Require(street.Stance(at, out float step), $"No steady place to wait on {town.Seed} at {at}");
                foot = MathF.Max(foot, step);
                foreach (var home in town.Homes)
                    Require(Village.Beside(home.Door, home.Approach, at) > 1.4f,
                            $"Waiting in the opening of {home.Plot} on {town.Seed}");
                if (h.Kind != Village.Pastime.Talk) continue;
                Point to = h.Facing;
                float eye = floor.Height(at) + 1.45f, partner = floor.Height(to) + 1.45f;
                rise = MathF.Max(rise, MathF.Abs(eye - partner));
                Require(at.Distance(to) is > 1.30f and < 1.34f && floor.Visible(at, eye, to, partner) &&
                        floor.Clear(at, to, .34f), $"Cannot face a neighbour on {town.Seed} at {at}");
            }
            Require(foot <= .08f && rise <= .171f, $"A conversation on a bank on {town.Seed}");
            Require(!open || offered, $"Nobody can visit the tavern on {town.Seed}");
            if (pairs.Count == 0) return pairs;

            // A delivery lane through just one pair makes both ends unfit.
            // Use the identical ground and measure every other pair again.
            var first = pairs.First();
            var altered = new WorkSurvey(town, new[] { first.Key, first.Value });
            var delivery = new Conversation(altered, floor);
            foreach (var q in pairs)
            {
                bool across = q.Key.Equals(first.Key) || q.Key.Equals(first.Value);
                Require(street.Pair(q.Key, q.Value, out float was) &&
                        delivery.Pair(q.Key, q.Value, out float now) != across && (across || now == was),
                        $"Counter traffic did not affect its own verge on {town.Seed}");
            }
            foreach (var p in pairs)
                Require(pairs.TryGetValue(p.Value, out var other) && other.Equals(p.Key),
                        $"No room for a listener at {p.Key}");
            Console.WriteLine($"Waiting on {town.Seed}, largest rise at feet {foot:F3} m, " +
                              $"between neighbours {rise:F3} m");
            return pairs;
        }
    }
}
