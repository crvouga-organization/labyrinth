using System;
using System.Collections.Generic;

namespace Labyrinth.Contracts
{
    public sealed partial class RunPlan
    {
        readonly Point[] roadLine;
        readonly float roadLength;

        Point Nearest(Point p)
        {
            var road = roadLine;
            Point best = road[0];
            float gap = best.Distance(p);
            for (int i = 1; i < road.Length; i++)
            {
                Point a = road[i - 1], edge = road[i] - a;
                Point q = a + edge * Rules.Clamp((p - a).Dot(edge) / MathF.Max(.0001f, edge.Squared), 0, 1);
                float next = q.Distance(p);
                if (next < gap) { best = q; gap = next; }
            }
            return best;
        }

        // Along the road from the harbour to the maze, 0 to 1.
        Point Along(float t, out Point ahead)
        {
            var road = roadLine;
            float left = t * roadLength;
            for (int i = 1; i < road.Length; i++)
            {
                float edge = road[i].Distance(road[i - 1]);
                if (left <= edge || i == road.Length - 1)
                {
                    ahead = (road[i] - road[i - 1]).Unit;
                    return road[i - 1] + ahead * MathF.Min(left, edge);
                }
                left -= edge;
            }
            ahead = new Point(0, 1);
            return road[road.Length - 1];
        }

        IEnumerable<object> SettleIsland(Pitches land, Dice dice)
        {
            if (island.Road.Count < 2) yield break;
            bool harbourFirst = island.Road[0].Distance(island.Port.Landing) <
                                island.Road[island.Road.Count - 1].Distance(island.Port.Landing);
            Town(land);
            yield return null;
            foreach (var _ in Country(land, dice, harbourFirst)) yield return null;
        }

        bool WorkingPort => Edition >= 2 && island is ILayeredIsland history && history.Atlas?.StandHistory == true;

        // Price working frontage from the tradesman's door, along the route
        // customers actually use. The lane from the landing to the market
        // and the road out of town need not be the same street.
        bool Frontage(Pitches land, ISettlement town, Person who, Point door, float room, bool hiring = false)
        {
            Point at = default, face = default;
            Point[] approach = null;
            float best = float.MaxValue;
            void AlongStreet(IReadOnlyList<Point> path)
            {
                for (int i = 1; i < path.Count; ++i)
                {
                    Point d = path[i] - path[i - 1];
                    if (d.Squared < .001f) continue;
                    Point right = d.Unit.Right;
                    int steps = Math.Max(1, (int)MathF.Ceiling(d.Length / 1.5f));
                    for (int j = 0; j < steps; ++j)
                    {
                        Point foot = path[i - 1] + d * ((j + .5f) / steps);
                        if (foot.Distance(door) > MathF.Min(52, best + 5)) continue;
                        for (int sign = -1; sign <= 1; sign += 2)
                        for (float reach = room + 1.35f; reach <= room + 10; reach += 1.4f)
                        {
                            Point outward = right * sign;
                            Point p = foot + outward * reach;
                            float cost = p.Distance(door) + reach * .85f;
                            if (cost >= best || !land.Clear(p, room)) continue;
                            if (hiring && (!Apart(p, 1) || p.Distance(door) < 3)) continue;
                            // Preserve a working aisle in front and price a
                            // short spur more cheaply than crossing a yard.
                            var stall = p - outward * (hiring ? .9f : 2.05f);
                            if (!land.Walk(foot, stall, hiring ? .4f : .5f)) continue;
                            cost += 12 * island.Sample(p).Wear;
                            if (cost >= best) continue;
                            at = p; face = -outward; best = cost;
                            approach = new[] { foot, stall };
                        }
                    }
                }
            }
            AlongStreet(town.ToCounter);
            AlongStreet(island.Road);
            if (approach == null) return false;
            Put(SpotKind.Person, Ring.None, at, face, hiring ? .42f : 1.05f, (int)who);
            land.Keep(at, hiring ? 1.5f : room + 1.6f);
            if (!hiring) trails.Add(approach);
            return true;
        }

        // Each trade keeps a pitch by the building that suits it, facing the
        // street. The four people a crew needs are always there.
        void Town(Pitches land)
        {
            var port = island.Port;
            void Pitch(Person who, Trade near, float room)
            {
                Point want = port.Center;
                foreach (var plot in island.Plots) if (plot.Use == near) { want = plot.Door; break; }
                if (WorkingPort && island is ISettlement town)
                {
                    // Reserve the household's worktop before seeking space
                    // outdoors. A closed lease has no one to lend a counter.
                    for (int id = 0; id < town.Homes.Count; ++id)
                    {
                        if (!ServiceBay.TryGet(island, id, out var bay) || bay.Sign != near) continue;
                        spots.Add(new Spot(SpotKind.Person, Ring.None, bay.Host, bay.Floor, bay.Facing,
                                           ServiceBay.HostClearance, (byte)who, checked((short)id)));
                        land.Keep(bay.Host, .52f);
                        return;
                    }
                    if (Frontage(land, town, who, want, room)) return;
                }
                float best = float.MaxValue;
                Point at = default;
                Point[] path = null;
                for (int z = -26; z <= 26; z += 2)
                for (int x = -26; x <= 26; x += 2)
                {
                    Point p = port.Center + new Point(x, z);
                    Point road = Nearest(p);
                    float cost = p.Distance(want) + 1.4f * p.Distance(road) + 8 * island.Sample(p).Wear;
                    if (cost >= best || !land.Clear(p, room)) continue;
                    var walk = land.Trail(road, p + (road - p).Unit * (room + .5f));
                    if (walk == null) continue;
                    best = cost; at = p; path = walk;
                }
                if (path == null) return;
                Put(SpotKind.Person, Ring.None, at, (Nearest(at) - at).Unit, 1.05f, (int)who);
                land.Keep(at, room + 1.6f);
                trails.Add(path);
            }
            Pitch(Person.Keeper, Contracts.Trade.Inn, 1.9f);
            Pitch(Person.Smith, Contracts.Trade.Mill, 1.9f);
            Pitch(Person.Healer, Contracts.Trade.Garden, 1.9f);
            Pitch(Person.Builder, Contracts.Trade.Market, 1.9f);

            void Beside(SpotKind kind, Point want, float solid, int arg, int coins, Lot a, Lot b = default)
            {
                float best = float.MaxValue;
                Point at = default;
                for (int z = -12; z <= 12; z++)
                for (int x = -12; x <= 12; x++)
                {
                    Point p = want + new Point(x, z) * 1.5f;
                    float cost = p.Distance(want);
                    if (cost >= best || !land.Clear(p, solid + .2f)) continue;
                    Point near = Nearest(p);
                    if (!land.Walk(near, p + (near - p).Unit * (solid + .4f), .4f)) continue;
                    best = cost; at = p;
                }
                if (best == float.MaxValue) return;
                Put(kind, Ring.None, at, (Nearest(at) - at).Unit, solid, arg, -1, coins, a, b);
                land.Keep(at, solid + .8f);
            }
            Beside(SpotKind.Board, port.Landing, .45f, 0, 0, default);
            Beside(SpotKind.Barrel, port.Market, .5f, 0, 2, new Lot(Ware.Bread, 2));
            Beside(SpotKind.Chest, port.Exit, .7f, 0, 3, new Lot(Ware.Flask), new Lot(Ware.Bandage));
        }

        public WoodlandHut Hut { get; private set; }

        IEnumerable<object> Country(Pitches land, Dice dice, bool harbourFirst)
        {
            // The hut has first choice, before any of these paths are
            // reserved. Score each clearing while its nearest bend is
            // known. The dice still roll in the original order in Take.
            float Clearing(Point p, Point road, int stems)
            {
                float score = stems * .35f + p.Distance(road) * .05f;
                if (Edition < 3) return score;
                var home = WoodlandHut.Fit(island, land, p, road, out _);
                return home == null ? float.NegativeInfinity :
                    score - 4 * (home.Deck - home.Base) - home.Steps * .45f + home.Front.Dot((road - p).Unit);
            }

            // Every clear place off the road that can be walked to.
            var places = new List<(Point At, Point[] Trail, int Stems, float T, float Clearing)>();
            var distances = new[] { 46, 38, 31, 25, 20, 16, 12 };
            for (int k = 0; k < 34; k++)
            {
                if (k != 0 && k % 2 == 0) yield return null;
                float t = .1f + .8f * k / 33;
                Point road = Along(harbourFirst ? t : 1 - t, out Point ahead);
                for (int side = -1; side <= 1; side += 2)
                foreach (int far in distances)
                {
                    Point p = road + ahead.Right * (side * far);
                    p = new Point(MathF.Round(p.X), MathF.Round(p.Z));
                    if (Maze.Contains(p) || p.Distance(island.Port.Center) < 30 || !land.Clear(p, 2.6f)) continue;
                    Point near = Nearest(p);
                    var trail = land.Trail(near, p + (near - p).Unit * 2);
                    if (trail == null) continue;
                    int stems = land.Stems(p, 13);
                    places.Add((p, trail, stems, t, Clearing(p, near, stems)));
                }
            }
            yield return null;
            var chosen = new List<Point>();
            bool Take(Func<(Point At, Point[] Trail, int Stems, float T, float Clearing), float> merit, out Point at)
            {
                foreach (float space in new[] { 30f, 21f, 14f })
                {
                    int best = -1;
                    float most = float.MinValue;
                    for (int i = 0; i < places.Count; i++)
                    {
                        bool close = false;
                        foreach (var c in chosen) close |= c.Distance(places[i].At) < space;
                        if (close) continue;
                        float value = merit(places[i]) + dice.Below(100) * .012f;
                        if (value <= most) continue;
                        most = value; best = i;
                    }
                    if (best < 0) continue;
                    at = places[best].At;
                    chosen.Add(at);
                    trails.Add(places[best].Trail);
                    return true;
                }
                at = default;
                return false;
            }
            Point Face(Point p) => (Nearest(p) - p).Unit;

            // The deepest trees hide the hut. The shrine is easier to find.
            if (Take(p => p.Clearing, out var hut))
            {
                Point f = Face(hut);
                if (Edition < 3)
                {
                    Put(SpotKind.Hut, Ring.None, hut - f * .4f, f, 1.6f);
                    Put(SpotKind.Person, Ring.None, hut + f * 1.9f + f.Right * 1.1f, f, .5f, (int)Person.Sedge);
                }
                else
                {
                    Hut = WoodlandHut.Fit(island, land, hut, Nearest(hut), out var walk);
                    trails[trails.Count - 1] = walk;
                    land.Keep(hut, WoodlandHut.Pad);
                    Hut.Index = spots.Count;
                    spots.Add(new Spot(SpotKind.Hut, Ring.None, hut, Hut.Deck, Hut.Front, 0));
                    spots.Add(new Spot(SpotKind.Person, Ring.None, Hut.Host, Hut.Deck, Hut.Front, .4f, (byte)Person.Sedge,
                        (short)(spots.Count - 1)));
                }
            }
            if (Take(p => p.Stems * .2f, out var shrine))
            {
                Point f = Face(shrine);
                Put(SpotKind.Shrine, Ring.None, shrine, f, .8f);
                Put(SpotKind.Mural, Ring.None, shrine + f.Right * 2.3f, f, .55f, 1);
                Put(SpotKind.Herb, Ring.None, shrine - f.Right * 1.9f, f, .2f, 0, -1, 0, new Lot(Ware.Moonwort), new Lot(Ware.Bandage));
            }
            if (Take(p => p.Stems * .25f + p.T, out var hollow))
            {
                Point f = Face(hollow);
                Put(SpotKind.HollowTree, Ring.None, hollow - f * .5f, f, 1.5f, 0, -1, 4, new Lot(Ware.Firepot));
                Put(SpotKind.Fallen, Ring.None, hollow + f * 1.7f + f.Right * 1.2f, f, .45f, 0, -1, 2, new Lot(Ware.Hammerhead));
            }
            if (Take(p => p.T, out var camp))
            {
                Point f = Face(camp);
                Put(SpotKind.Hearth, Ring.None, camp, f, .75f, 1);
                Put(SpotKind.Camp, Ring.None, camp + f.Right * 2, f, .6f, 0, -1, 4, new Lot(Ware.Rope), new Lot(Ware.Flask), new Lot(Ware.Bread, 2));
            }
            if (Take(p => island.Sample(p.At).Y * .06f, out var cairn))
            {
                Point f = Face(cairn);
                Put(SpotKind.Cairn, Ring.None, cairn, f, 1.1f, 0, -1, 5, new Lot(Ware.Spear));
            }
            if (Take(p => -island.Sample(p.At).Y * .08f, out var wreck))
            {
                Point f = Face(wreck);
                if (Edition < 3) Wreck(Wreckage.Hull, wreck, f);
                else
                {
                    yield return null;
                    foreach (var _ in Salvage(land, chosen, wreck, f)) yield return null;
                }
            }
            for (int i = 0; i < 3; i++)
                if (Take(p => p.Stems * .1f, out var den)) lairs.Add(new FoeDen(FoeKind.Hound, den, -1, 2 + i));

            // Two rivals wait in port for somebody else to do the hard part.
            for (int i = 0; i < 2; i++)
                lairs.Add(new FoeDen(FoeKind.Rival, Along(harbourFirst ? .06f + .02f * i : .94f - .02f * i, out _), -1, 1, true));
        }
    }
}
