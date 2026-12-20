using System;
using System.Threading;
using Labyrinth.Contracts;
using static Labyrinth.World.Geometry;
using static Labyrinth.World.SiteRejected;

namespace Labyrinth.World
{
    internal sealed partial class BeforeTime
    {
        // Four-metre, north-up haul routes radiate from the actual gateway.
        // A compact local field avoids allocating an island per rejected fit.
        const int Reach = 38, Width = Reach * 2 + 1, Nodes = Width * Width, Root = Nodes / 2;
        static readonly int[] Directions = { 1, Width, -1, -Width, Width+1, Width-1, -Width-1, 1-Width };

        struct Stop
        {
            internal int Cell, Previous, Cost;
            internal bool Dry;
            internal float Height, Friction;
        }

        readonly Stop[] field = new Stop[Nodes];
        Point At(int j) => Frame.ToWorld(SurveyGrid.At(field[j].Cell));

        void Approach(CancellationToken token)
        {
            var entrance = Plan.Works.Entrance;
            Point apron = entrance.Along(-6);
            Search(Cell(apron), token);
            int tower = Lookout(entrance);
            int shrine = Crossing(apron, At(tower), out int bridge);
            var loads = new byte[Nodes];
            for (int j = tower; j != Root; j = field[j].Previous) loads[j] += 120;
            for (int j = bridge >= 0 ? bridge : shrine; j != Root; j = field[j].Previous) loads[j] += 105;
            for (int j = 0; j < loads.Length; j++)
                if (loads[j] != 0) Pave(At(j), At(field[j].Previous), 1.6f, loads[j], Feature.Road, Cause.Access);
            Pave(entrance.Center, apron, 1.6f, 225, Feature.Road, Cause.Access);
            if (apron.Distance(At(Root)) > 0.01f) Pave(apron, At(Root), 1.6f, 225, Feature.Road, Cause.Access);
            Retreat(At(tower), At(shrine));
        }

        void Search(int start, CancellationToken token)
        {
            for (int j = 0; j < field.Length; j++)
            {
                int dx = j % Width - Reach, dz = j / Width - Reach;
                int k = start + dz * SurveyGrid.Side + dx;
                if ((uint)k >= SurveyGrid.Count || Math.Abs(k % SurveyGrid.Side - start % SurveyGrid.Side) > Reach ||
                    dx * dx + dz * dz >= Reach * Reach || cells[k].Zone != Precinct.Wild) continue;
                field[j].Cell = k;
                var bank = land[k];
                if (bank.Catchment == 0 || bank.Height < Harbor.Sea + 0.8f || bank.Depth > 0 || bank.Slope > 0.55f)
                    continue;
                field[j] = new Stop
                {
                    Cell = k, Dry = true, Height = bank.Height,
                    Friction = 1 + (plants[k].Cover + plants[k].Canopy + bank.Flood * 2) / 510f -
                               animals[k].Trail / 510f
                };
            }
            Unless(field[Root].Dry, "No dry shoulder outside the gate");
            var queue = new Frontier(Nodes);
            field[Root].Cost = 1;
            queue.Offer(Root, 1);
            int visited = 0;
            while (queue.Count > 0)
            {
                if ((visited++ & 255) == 0) token.ThrowIfCancellationRequested();
                int j = queue.Take();
                for (int d = 0; d < Directions.Length; d++)
                {
                    int n = j + Directions[d];
                    ref Stop next = ref field[n];
                    if (!next.Dry || (d >= 4 && (!field[j + Directions[d - 4]].Dry ||
                                                !field[j + Directions[(d - 3) % 4]].Dry))) continue;
                    float run = d < 4 ? SurveyGrid.Step : 5.656854f;
                    float rise = MathF.Abs(field[j].Height - next.Height);
                    if (rise > run * 0.42f) continue;
                    int cost = field[j].Cost + Round(100 * (run * next.Friction + rise * (1 + 4 * rise / run)));
                    if (next.Cost != 0 && cost >= next.Cost) continue;
                    next.Cost = cost;
                    next.Previous = j;
                    queue.Offer(n, cost);
                }
            }
        }

        // A lookout needs sight back to the approach above the intervening ground.
        int Lookout(Portal entrance)
        {
            int tower = -1;
            float best = float.MinValue, height = 0;
            for (int j = 0; j < Nodes; j++)
            {
                ref var stop = ref field[j];
                if (stop.Cost == 0 || stop.Cost > 18000) continue;
                var bank = land[stop.Cell];
                if (bank.Slope > 0.3f || bank.Flood > 125) continue;
                Point p = At(j), look = entrance.Center - p;
                if (look.Squared < 24 * 24 || look.Squared > 120 * 120 ||
                    look.Unit.Dot(entrance.Outward) < 0.18f) continue;
                float merit = stop.Height + 10 * Bearing(bank) - bank.Slope * 24 -
                              stop.Cost * 0.00024f - Clearance(p) * 3;
                if (merit <= best || !Foundation(p, 3)) continue;
                float lift = 5;
                for (float m = 4; m < look.Length - 4; m += 4)
                {
                    float t = m / look.Length;
                    Point q = p + look * t;
                    if (cells[Cell(q)].Zone != Precinct.Wild) { lift = 20; break; }
                    float horizon = Plan.Natural(q).Y + 0.8f;
                    lift = MathF.Max(lift, (horizon - (entrance.Base + 3) * t) / (1 - t) - stop.Height);
                }
                if (lift > 12) continue;
                best = merit;
                tower = j;
                height = MathF.Ceiling(lift);
            }
            Unless(tower >= 0, "No supported watch site overlooking the approach");
            Point watch = At(tower);
            Plan.Level(watch, new Point(1.9f, 1.9f), field[tower].Height, 3);
            Record(Feature.Watchtower, Cause.Defense, watch, (entrance.Center - watch).Unit, 2.2f, height);
            Mark(watch, Precinct.Tower, 115);

            return tower;
        }

        // Prefer a water shrine on the far bank of an actual crossing.
        // Where no gap warrants a span, compare firm banks and exposed rock.
        int Crossing(Point apron, Point watch, out int bridge)
        {
            int shrine = -1, step = 0, source = -1;
            bridge = -1;
            float deck = 0, best = float.MinValue;
            for (int j = 0; j < Nodes; j++)
            {
                ref var stop = ref field[j];
                if (stop.Cost == 0 || stop.Cost > 29000) continue;
                Point p = At(j);
                if (p.Distance(apron) < 48 || p.Distance(watch) < 16) continue;
                int i = stop.Cell;
                var bank = land[i];
                float merit = 10 * Bearing(bank) + bank.Moisture / 64f + animals[i].Trail / 50f -
                              stop.Cost * 0.00023f - bank.Slope * 16;
                if (merit > best && Foundation(p, 2))
                {
                    best = merit;
                    shrine = j;
                    bridge = -1;
                    source = i;
                }
                if (bank.Slope > 0.38f) continue;
                for (int d = 0; d < 4; d++)
                {
                    int delta = Directions[d], across = Terrain.Adjacent[d];
                    for (int half = 1; half <= 3; half++)
                    {
                        int end = j + delta * (2 * half), far = end + delta * 2;
                        if ((uint)far >= Nodes || Math.Abs(far % Width - j % Width) > 8 ||
                            !field[end].Dry || !field[end + delta].Dry || !field[far].Dry) continue;
                        int middle = i + across * half;
                        var gap = land[middle];
                        if (gap.Depth < 0.15f && (gap.Form & (Landform.Ravine | Landform.Canyon)) == 0) continue;
                        var other = land[field[end].Cell];
                        float level = MathF.Max(bank.Height, other.Height) + 0.08f;
                        float sag = level - MathF.Max(gap.Height, gap.WaterCm * 0.01f);
                        if (sag < 0.75f || other.Slope > 0.38f || MathF.Abs(bank.Height - other.Height) > 0.50f ||
                            MathF.Abs(field[far].Height - field[end + delta].Height) > 1.5f ||
                            MathF.Abs(field[end + delta].Height - field[end].Height) > 1.5f) continue;
                        float bid = 25 + 5 * (Bearing(bank) + Bearing(other)) + MathF.Min(5, sag) -
                                    2 * half - stop.Cost * 0.00023f;
                        if (bid <= best || Segment(watch, p, At(far)) < 8 || !Foundation(At(far), 2)) continue;
                        bool clear = true;
                        for (int n = 1; n < 2 * half; n++)
                        {
                            int m = i + across * n;
                            clear &= cells[m].Zone == Precinct.Wild &&
                                     Math.Max(land[m].WaterCm, land[m].BedCm) * 0.01f < level - 0.30f;
                        }
                        if (!clear) continue;
                        best = bid;
                        bridge = j;
                        shrine = far;
                        step = delta;
                        source = middle;
                        deck = level;
                    }
                }
            }
            Unless(shrine >= 0, "No accessible outlying service route");
            Point altar = At(shrine);
            Plan.Level(altar, new Point(1.4f, 1.4f), field[shrine].Height, 2.5f);
            Point approach = bridge >= 0 ? At(shrine - step) : At(field[shrine].Previous);
            Record(Feature.Shrine, Cause.Worship, altar, (approach - altar).Unit, 1.6f, 2.6f, 2, source: source);
            Mark(altar, Precinct.Shrine, 100);
            if (bridge >= 0)
            {
                int end = shrine - 2 * step;
                Point a = At(bridge), b = At(end);
                Record(Feature.Bridge, Cause.Crossing, (a + b) * 0.5f, (b - a).Unit,
                       a.Distance(b) / 2, 0.28f, 30, deck, source);
                for (int n = bridge + step; n != end; n += step)
                {
                    int k = field[n].Cell;
                    cells[k].Zone = Precinct.Bridge;
                    cells[k].Traffic = 160;
                    cells[k].LevelCm = Cm(deck);
                }
                Pave(b, approach, 1.6f, 120, Feature.Road, Cause.Access);
                Pave(approach, altar, 1.6f, 120, Feature.Road, Cause.Access);
            }

            return shrine;
        }

        // Beyond the built footprint a sheltered approach to feeding ground
        // matters more than distance from an arbitrary map origin.
        void Retreat(Point watch, Point altar)
        {
            int retreat = -1;
            float best = float.MinValue;
            for (int j = 0; j < Nodes; j++)
            {
                if (field[j].Cost == 0) continue;
                int i = field[j].Cell;
                var bank = land[i];
                Point p = At(j);
                if (p.Distance(altar) < 18 || p.Distance(watch) < 18 ||
                    cells[i].Zone != Precinct.Wild || bank.Slope > 0.4f) continue;
                float score = (255 - bank.Wind + plants[i].Canopy + animals[i].Grazers) / 64f;
                if ((bank.Form & (Landform.Ravine | Landform.Cave | Landform.Talus)) != 0) score += 5;
                foreach (int delta in Terrain.Adjacent)
                    score += MathF.Max(0, land[i + delta].Height - bank.Height);
                if (score <= best || !Foundation(p, 1.6f)) continue;
                bool sheltered = true;
                foreach (var wall in Plan.Walls)
                    if (wall.Contains(p, 24)) { sheltered = false; break; }
                if (!sheltered) continue;
                best = score;
                retreat = j;
            }
            Unless(retreat >= 0, "No sheltered exterior refuge");
            Point den = At(retreat);
            bool forage = animals[field[retreat].Cell].Grazers > 0;
            Record(Feature.Guardian, forage ? Cause.Hunting : Cause.Shelter, den,
                   (At(field[retreat].Previous) - den).Unit, 1.6f, 2.7f, 2,
                   from: forage ? Epoch.Animals : Epoch.Land);
        }

        bool Foundation(Point p, float radius)
        {
            float y = Plan.Natural(p).Y;
            foreach (Point axis in Axes)
            {
                Point q = p + axis * radius;
                var s = Plan.Natural(q);
                if (s.Depth > 0 || cells[Cell(q)].Zone != Precinct.Wild || MathF.Abs(s.Y - y) > radius * 0.32f)
                    return false;
            }
            return true;
        }
    }
}
