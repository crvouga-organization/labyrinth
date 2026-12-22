using System;
using System.Collections.Generic;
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

        const float TowerRadius = 2.2f, ShrineRadius = 1.6f;
        const byte DeckWidthDm = 30;
        const float HalfDeck = DeckWidthDm * 0.05f;
        readonly Stop[] field = new Stop[Nodes];
        readonly List<(Point A, Point B, byte Traffic)> roads = new List<(Point, Point, byte)>();
        Point At(int j) => Frame.ToWorld(SurveyGrid.At(field[j].Cell));

        void Approach(CancellationToken token)
        {
            var entrance = Plan.Works.Entrance;
            Point apron = entrance.Along(-8);
            Search(Cell(apron), token);
            int tower = Lookout(entrance);
            var loads = new byte[Nodes];
            for (int j = tower; j != Root; j = field[j].Previous) loads[j] = 120;
            int shrine = Crossing(apron, At(tower), loads, out int bridge);
            for (int j = bridge >= 0 ? bridge : shrine; j != Root; j = field[j].Previous) loads[j] += 105;
            for (int j = 0; j < loads.Length; j++)
            {
                if (loads[j] == 0) continue;
                Point p = At(j), q = At(field[j].Previous);
                if (j == tower) p = ApproachEnd(p, q, TowerRadius);
                if (j == shrine && bridge < 0) p = ApproachEnd(p, q, ShrineRadius);
                roads.Add((p, q, loads[j]));
            }
            roads.Add((entrance.Center, apron, 225));
            if (apron.Distance(At(Root)) > 0.01f) roads.Add((apron, At(Root), 225));
            Roadbed(At(tower), At(shrine), entrance);
            foreach (var road in roads) Pave(road.A, road.B, 1.6f, road.Traffic, Feature.Road, Cause.Access);
            Retreat(At(tower), At(shrine));
        }

        static Point ApproachEnd(Point p, Point previous, float radius) =>
            p + (previous - p).Unit * (radius + 1.20f);

        // The nearest end of a 4 m diagonal link can be 2.83 m from
        // its midpoint. Inflate a wall by that distance plus the carried
        // half-width, so no line between dry stations can clip a return.
        void ClearWalls(int start)
        {
            foreach (var wall in Plan.Walls)
            {
                Point delta = (Frame.ToGeographic(wall.Center) - SurveyGrid.At(start)) * (1f / SurveyGrid.Step);
                int x = Reach + Round(delta.X), z = Reach + Round(delta.Z);
                for (int v = Scalar.Max(z - 4, 0); v <= Scalar.Min(z + 4, Width - 1); v++)
                for (int u = Scalar.Max(x - 4, 0); u <= Scalar.Min(x + 4, Width - 1); u++)
                {
                    int j = u + v * Width;
                    if (field[j].Dry && wall.Contains(At(j), 3.80f)) field[j].Dry = false;
                }
            }
        }

        // A level footing shortens the last ramp, sometimes to less than
        // a metre. Carry any excess rise back through the preceding links
        // instead of putting a step at the edge of the pier.
        Dictionary<Point, float> RoadProfile(Point watch, Point altar, Point entrance)
        {
            bool AtSpan(Point p) => spanAxis.Squared > 0 && (p.Equals(bearingA) || p.Equals(bearingB));
            bool Rigid(Point p) => p.Equals(entrance) || p.Distance(watch) <= TowerRadius + 1.21f ||
                p.Distance(altar) <= ShrineRadius + 1.21f || AtSpan(p);
            var profile = new Dictionary<Point, float>();
            foreach (var road in roads)
            {
                profile[road.A] = Level(road.A);
                profile[road.B] = Level(road.B);
            }
            // Where two loaded tracks divide, the first bays share a
            // shoulder. Limit the crossfall between those stations like a
            // short ramp. This is a grading constraint, never a new road.
            var grades = new List<(Point A, Point B)>(roads.Count + 2);
            foreach (var road in roads) grades.Add((road.A, road.B));
            for (int i = 0; i < roads.Count; i++)
            for (int j = 0; j < i; j++)
            {
                var left = roads[i];
                var right = roads[j];
                if (!left.B.Equals(right.B) || left.A.Equals(right.A)) continue;
                if (left.A.Distance(right.A) <= SurveyGrid.Step + 0.001f)
                    grades.Add((left.A, right.A));
            }
            // Share the cut equally between unconstrained stations. Stop
            // below the one-centimetre precision of the fitted ground.
            for (int pass = 0; pass < 12; pass++)
            {
                bool moved = false;
                foreach (var road in grades)
                {
                    Point a = road.A, b = road.B;
                    float diff = profile[b] - profile[a];
                    float run = a.Distance(b);
                    // The level gate slab occupies the first part of the
                    // approach. Only the remaining run can take the rise.
                    if (a.Equals(entrance)) run -= Masonry.ThresholdHalf;
                    if (AtSpan(a) || AtSpan(b))
                    {
                        // The deck edge and its supporting one-metre tiles
                        // are level. Project their footprint onto the road
                        // before deciding how much it can climb.
                        Point along = (b - a).Unit;
                        run -= HalfDeck * Scalar.Abs(spanAxis.Right.Dot(along)) +
                               Scalar.Abs(along.X) + Scalar.Abs(along.Z);
                    }
                    float limit = 0.30f * Scalar.Max(0, run);
                    float excess = diff - Rules.Clamp(diff, -limit, limit);
                    if (Scalar.Abs(excess) < 0.005f) continue;
                    bool fixedA = Rigid(a), fixedB = Rigid(b);
                    if (fixedA && fixedB) continue;
                    if (!fixedA) profile[a] += fixedB ? excess : excess * 0.5f;
                    if (!fixedB) profile[b] -= fixedA ? excess : excess * 0.5f;
                    moved = true;
                }
                if (!moved) break;
            }
            return profile;
        }

        // Grade intersecting tracks together. At a bend weight both links
        // by distance so the order of dressing cannot leave a step. Preserve
        // the watercourse, the aperture and each rigid footing.
        void Roadbed(Point watch, Point altar, Portal entrance)
        {
            const float lane = 1, verge = 2, reach = lane + verge;
            var profile = RoadProfile(watch, altar, entrance.Center);
            var levels = new Dictionary<Point, (float Weight, float Sum)>();
            foreach (var road in roads)
            {
                Point a = road.A, b = road.B, axis = b - a;
                float start = profile[a], rise = profile[b] - start;
                if (a.Equals(entrance.Center))
                {
                    a += axis.Unit * Masonry.ThresholdHalf;
                    axis = b - a;
                }
                int x0 = Scalar.Floor(Scalar.Min(a.X, b.X) - reach);
                int z0 = Scalar.Floor(Scalar.Min(a.Z, b.Z) - reach);
                for (int x = x0; x <= Scalar.Max(a.X, b.X) + reach; x++)
                for (int z = z0; z <= Scalar.Max(a.Z, b.Z) + reach; z++)
                {
                    Point p = new Point(x, z);
                    float t = (p - a).Dot(axis) / axis.Squared;
                    float weight = Rules.Ease((reach - p.Distance(a + axis * Saturate(t))) / verge);
                    Point gate = p - entrance.Center;
                    if (weight == 0 || Scalar.Max(Scalar.Abs(gate.X), Scalar.Abs(gate.Z)) <= Masonry.ThresholdHalf ||
                        Footing(p - watch, TowerRadius) || Footing(p - altar, ShrineRadius) || PierSeat(p)) continue;
                    levels.TryGetValue(p, out var sum);
                    // A short tie to a doorstep is all junction. Its two
                    // end caps overlap. Extending the grade across a cap
                    // would raise the shoulder of the adjoining road.
                    float gradePosition = axis.Squared < 4 * lane * lane ? Saturate(t) : t;
                    levels[p] = (sum.Weight + weight, sum.Sum + weight * (start + gradePosition * rise));
                }
            }
            foreach (var pair in levels)
            {
                Point p = pair.Key;
                var ground = Plan.Natural(p);
                if (ground.Depth > 0) continue;
                ref var change = ref Plan.Ground.Edit((int)p.X, (int)p.Z);
                float k = Scalar.Min(1, pair.Value.Weight);
                // Balance cut and fill over the adjacent metre. The mean
                // preserves a straight ramp but rounds a sharp grade break.
                float total = 2 * pair.Value.Sum / pair.Value.Weight;
                foreach (Point d in Axes)
                    total += levels.TryGetValue(p + d, out var n) ? n.Sum / n.Weight : Plan.Sample(p + d).Y;
                float y = Scalar.Max(ground.Water + 0.05f, total / 6);
                change.Rise = Cm(change.Rise * (1 - k) * 0.01f + (y - ground.Y) * k);
            }
        }

        // Keep every one-metre vertex contributing to the rigid foot.
        static bool Footing(Point d, float radius) =>
            Scalar.Max(Scalar.Abs(d.X), Scalar.Abs(d.Z)) < radius * 0.70710678f + 1;

        void Search(int start, CancellationToken token)
        {
            for (int j = 0; j < field.Length; j++)
            {
                int dx = j % Width - Reach, dz = j / Width - Reach;
                int k = start + dz * SurveyGrid.Side + dx;
                if ((uint)k >= SurveyGrid.Count || Scalar.Abs(k % SurveyGrid.Side - start % SurveyGrid.Side) > Reach ||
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
            ClearWalls(start);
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
                    float rise = Scalar.Abs(field[j].Height - next.Height);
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
                    lift = Scalar.Max(lift, (horizon - (entrance.Base + 3) * t) / (1 - t) - stop.Height);
                }
                if (lift > 12) continue;
                best = merit;
                tower = j;
                height = MathF.Ceiling(lift);
            }
            Unless(tower >= 0, "No supported watch site overlooking the approach");
            Point watch = At(tower);
            Plan.Level(watch, new Point(2.6f, 2.6f), field[tower].Height, 4);
            Pier(Feature.Watchtower, watch, (entrance.Center - watch).Unit, TowerRadius, height, 0);
            Mark(watch, Precinct.Tower, 115);

            return tower;
        }

        // Prefer a water shrine on the far bank of an actual crossing.
        // Where no gap warrants a span, compare firm banks and exposed rock.
        int Crossing(Point apron, Point watch, byte[] towerTrail, out int bridge)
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
                if (towerTrail[j] == 0 && merit > best && Foundation(p, 2) && ClearsLookout(j, watch))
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
                        if ((uint)far >= Nodes || Scalar.Abs(far % Width - j % Width) > 8 ||
                            !field[end].Dry || !field[end + delta].Dry || !field[far].Dry) continue;
                        // A span must save a detour or open an otherwise
                        // inaccessible bank. Never build past the shrine
                        // and turn back across the river to serve it.
                        int spanCost = (2 * half + 2) * SurveyGrid.Step * 100 + half * 400;
                        if (field[far].Cost > 0 && field[far].Cost <= stop.Cost + spanCost) continue;
                        int middle = i + across * half;
                        var gap = land[middle];
                        if (gap.Depth < 0.15f && (gap.Form & (Landform.Ravine | Landform.Canyon)) == 0) continue;
                        var other = land[field[end].Cell];
                        float level = Scalar.Max(bank.Height, other.Height) + 0.08f;
                        float sag = level - Scalar.Max(gap.Height, gap.WaterCm * 0.01f);
                        if (sag < 0.75f || other.Slope > 0.38f || Scalar.Abs(bank.Height - other.Height) > 0.50f ||
                            // Leave a full bearing and a level altar at the
                            // ends of the eight-metre rise behind the span.
                            Scalar.Abs(field[far].Height - level) > 1.45f ||
                            Scalar.Abs(field[far].Height - field[end + delta].Height) > 1.5f ||
                            Scalar.Abs(field[end + delta].Height - field[end].Height) > 1.5f) continue;
                        float bid = 25 + 5 * (Bearing(bank) + Bearing(other)) + Scalar.Min(5, sag) -
                                    2 * half - stop.Cost * 0.00023f;
                        if (bid <= best || towerTrail[far] != 0 || Segment(watch, p, At(far)) < 8 ||
                            !Foundation(At(far), 2) || !ClearsLookout(j, watch)) continue;
                        bool clear = true;
                        for (int n = 1; n < 2 * half; n++)
                        {
                            int m = i + across * n;
                            clear &= cells[m].Zone == Precinct.Wild &&
                                     Scalar.Max(land[m].WaterCm, land[m].BedCm) * 0.01f < level - 0.30f;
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
            Plan.Level(altar, new Point(2.15f, 2.15f), field[shrine].Height, 3.25f);
            Point approach = bridge >= 0 ? At(shrine - step) : At(field[shrine].Previous);
            Pier(Feature.Shrine, altar, (approach - altar).Unit, ShrineRadius, 2.6f, 2, source);
            Mark(altar, Precinct.Shrine, 100);
            if (bridge >= 0)
            {
                int end = shrine - 2 * step;
                Point a = At(bridge), b = At(end);
                bearingA = a;
                bearingB = b;
                spanAxis = (b - a).Unit;
                ClearSpan(a, b);
                Plan.Level(a, new Point(2.1f, 2.1f), deck, 2.45f);
                Plan.Level(b, new Point(2.1f, 2.1f), deck, 2.45f);
                Record(Feature.Bridge, Cause.Crossing, (a + b) * 0.5f, (b - a).Unit,
                       a.Distance(b) / 2, 0.28f, DeckWidthDm, deck, source);
                for (int n = bridge + step; n != end; n += step)
                {
                    int k = field[n].Cell;
                    cells[k].Zone = Precinct.Bridge;
                    cells[k].Traffic = 160;
                    cells[k].LevelCm = Cm(deck);
                }
                roads.Add((b, approach, 120));
                roads.Add((approach, ApproachEnd(altar, approach, ShrineRadius), 120));
            }

            return shrine;
        }

        // Remove stems in the shade of the intact deck. Preserve the bed,
        // water and wear underneath it. Only the banks carry the approach.
        void ClearSpan(Point a, Point b)
        {
            int x0 = (int)MathF.Ceiling(Scalar.Min(a.X, b.X) - HalfDeck);
            int z0 = (int)MathF.Ceiling(Scalar.Min(a.Z, b.Z) - HalfDeck);
            for (int x = x0; x <= Scalar.Max(a.X, b.X) + HalfDeck; x++)
            for (int z = z0; z <= Scalar.Max(a.Z, b.Z) + HalfDeck; z++)
                if (Segment(new Point(x, z), a, b) <= HalfDeck) Plan.Ground.Edit(x, z).Clear = 255;
        }

        Point bearingA, bearingB, spanAxis;
        bool PierSeat(Point p)
        {
            // A vertex can only carry a bearing through its adjacent
            // one-metre tiles. Intersect that square with each actual
            // end line. Extruding the bank in deck coordinates alone
            // would also freeze the uphill corner of a diagonal ramp.
            if (spanAxis.Squared == 0) return false;
            float x = Scalar.Abs(spanAxis.X), z = Scalar.Abs(spanAxis.Z);
            bool End(Point d) => Scalar.Abs(d.X) < 1 + HalfDeck * z &&
                                 Scalar.Abs(d.Z) < 1 + HalfDeck * x &&
                                 Scalar.Abs(d.Dot(spanAxis)) < x + z;
            return End(p - bearingA) || End(p - bearingB);
        }

        // A square pier needs its corner stones on solid ground. Keep the
        // intended crown height, extending the toe into the cut below it.
        internal void Pier(Feature kind, Point p, Point face, float radius, float height, byte type, int source = -1)
        {
            float top = Level(p) + height, bed = Level(p);
            float half = radius / MathF.Sqrt(2);
            for (int z = -4; z <= 4; z++)
            for (int x = -4; x <= 4; x++)
                bed = Scalar.Min(bed, Level(p + new Point(x, z) * (half / 4)));
            // Sink one course below the low point. The rotated natural
            // surface and metre-grid paving can meet between soundings.
            bed -= PavingCourse;
            Record(kind, kind == Feature.Shrine ? Cause.Worship : Cause.Defense, p, face, radius,
                   top - bed, type, bed, source);
        }

        bool ClearsLookout(int j, Point watch)
        {
            while (j != Root)
            {
                int next = field[j].Previous;
                if (Segment(watch, At(j), At(next)) < TowerRadius + 1.2f) return false;
                j = next;
            }
            return true;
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
                    score += Scalar.Max(0, land[i + delta].Height - bank.Height);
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
                if (s.Depth > 0 || cells[Cell(q)].Zone != Precinct.Wild || Scalar.Abs(s.Y - y) > radius * 0.32f)
                    return false;
            }
            return true;
        }
    }
}
