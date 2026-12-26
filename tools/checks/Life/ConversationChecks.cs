using System;
using System.Collections.Generic;
using System.Linq;
using Labyrinth.Contracts;
using Labyrinth.Life;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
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
