using System;
using Labyrinth.Contracts;
using static Labyrinth.World.Geometry;
using static Labyrinth.World.SiteRejected;

namespace Labyrinth.World
{
    internal sealed partial class Masonry
    {
        // Cut a landing into each occupied bench. The verge stops within
        // its own bay, and the original unoccupied height remains queryable.
        void Terrace()
        {
            for (int i = 0; i < Count; i++)
            {
                if (zone[i] == 0) continue;
                Point center = At(i);
                survey.Bench(center);
                for (int z = -5; z <= 5; z++)
                for (int x = -5; x <= 5; x++)
                {
                    Point p = center + new Point(x, z);
                    var soil = plan.Natural(p);
                    float margin = Pitch / 2 - Math.Max(Math.Abs(x), Math.Abs(z));
                    float bed = Rules.Clamp(floor[i] - soil.Y, -0.65f, 0.65f);
                    ref var change = ref plan.Ground.Edit((int)p.X, (int)p.Z);
                    change.Rise = Cm(MathF.Max(soil.Water + 0.05f - soil.Y, bed * MathF.Min(1, margin / 4)));
                    change.Clear = Fraction(MathF.Min(1, margin / 3));
                }
            }
        }

        // Keep a metre of level turning room at each end. A long, rigid
        // shutter or sled bed can interrupt that grade mid-bay. Start the
        // next ramp at its actual edge so the transition cannot double the
        // slope at the junction. Use the same ramps for the tread and load.
        void GradeCrossings(Edge entry, Edge gate, Edge shortcut, Edge sluice)
        {
            bool Fixed(Point p, Edge e, bool load)
            {
                Point d = p - e.Center;
                return MathF.Abs(d.Dot(e.Normal) + (load ? 5 : 0)) <= (load ? 7.5f : ThresholdHalf) &&
                       MathF.Abs(d.Dot(e.Normal.Right)) <= (load ? 5 : ThresholdHalf);
            }
            bool Rigid(Point p) => Fixed(p, gate, true) || Fixed(p, sluice, true) ||
                Fixed(p, entry, false) || Fixed(p, shortcut, false);

            // The pan and runners take most of a bay. A transverse flight
            // can therefore have only six metres of useful run. Cut or
            // raise its free landing before grading any of its other links.
            // Match the grade allowed immediately outside a rigid fitting.
            for (int i = 0; i < Count; i++)
            {
                if (zone[i] == 0 || zone[i] == Cistern || Rigid(At(i))) continue;
                for (int d = 0; d < 4; d++)
                {
                    if ((links[i] & (1 << d)) == 0) continue;
                    for (int m = 1; m <= Pitch; m++)
                    {
                        Point p = At(i) + Axes[d] * m;
                        if (!Rigid(p)) continue;
                        float bearing = plan.Sample(p).Y;
                        float lift = 0.42f * (m > 3 ? m - 1 : m);
                        floor[i] = Rules.Clamp(floor[i], bearing - lift, bearing + lift);
                        break;
                    }
                }
            }

            // Each junction needs the whole turning square. A sloping
            // shoulder there can leave a step between two level ramps.
            for (int i = 0; i < Count; i++)
            {
                if (zone[i] == 0 || zone[i] == Cistern) continue;
                for (int x = -1; x <= 1; x++)
                for (int z = -1; z <= 1; z++)
                {
                    Point p = At(i) + new Point(x, z);
                    if (Rigid(p)) continue;
                    var soil = plan.Natural(p);
                    plan.Ground.Edit((int)p.X, (int)p.Z).Rise = Cm(MathF.Max(floor[i], soil.Water + 0.05f) - soil.Y);
                }
            }
            for (int i = 0; i < Count; i++)
            for (int k = 0; k < 2; k++)
            {
                if (zone[i] == Cistern || (links[i] & (1 << k)) == 0) continue;
                Point origin = At(i), axis = Axes[k];
                for (int x = -3; x <= 3; x++)
                {
                    int previous = 0, offset = Math.Abs(x);
                    Point line = origin + axis.Right * x;
                    float start = floor[i];
                    for (int m = 1; m <= Pitch; m++)
                    {
                        Point q = line + axis * m;
                        if (m < Pitch && !Rigid(q)) continue;
                        float end = m == Pitch ? floor[i + Step[k]] : plan.Sample(q).Y;
                        int a = previous == 0 && m > 3 ? 1 : previous;
                        int b = m == Pitch && m - a > 3 ? Pitch - 1 : m;
                        for (int n = previous + 1; n < m; n++)
                        {
                            if (offset > Math.Min(n, Pitch - n)) continue;
                            Point p = line + axis * n;
                            float level = start + (end - start) * ((n - a) / (float)(b - a));
                            var soil = plan.Natural(p);
                            float cut = MathF.Max(level, soil.Water + 0.05f) - soil.Y;
                            ref var change = ref plan.Ground.Edit((int)p.X, (int)p.Z);
                            float blend = offset < 2 ? 1 : (4 - offset) / 3f;
                            change.Rise = Cm(change.Rise * 0.01f * (1 - blend) + cut * blend);
                        }
                        previous = m;
                        start = end;
                    }
                }
            }
        }

        int Degree(int i)
        {
            int exits = 0;
            for (int d = 0; d < 4; d++) if ((links[i] & (1 << d)) != 0) exits++;
            return exits;
        }

        // Prefer an actual blind return off a turn. Keep the exposed court,
        // both sled strokes and the entire coffer room clear.
        int Alcove(byte course, int exclude)
        {
            var w = plan.Works;
            int best = -1;
            float merit = float.MinValue;
            for (int i = 0; i < Count; i++)
            {
                if (i == exclude || zone[i] != course || Degree(i) != 1) continue;
                Point p = At(i);
                if (p.Distance(w.Entrance.Center) < 12 || p.Distance(w.Lock.Center) < 17 ||
                    p.Distance(w.Sluice.Center) < 17 || p.Distance(w.Shortcut.Center) < 12) continue;
                int d = 0;
                while ((links[i] & (1 << d)) == 0) d++;
                bool turn = (links[i + Step[d]] & (1 << d)) == 0;
                var bank = survey.Ground(p);
                float score = shelter[i] + 10 * BeforeTime.Bearing(bank) + (turn ? 24 : 0) +
                              survey.Clearance(p) * 4 - cut[i] * 3;
                if (score > merit) { merit = score; best = i; }
            }
            return best;
        }

        Point Facing(int i)
        {
            int best = int.MaxValue, direction = 0;
            for (int d = 0; d < 4; d++)
            {
                if ((links[i] & (1 << d)) == 0) continue;
                int cost = HaulCost(i, i + Step[d]);
                if (cost < best) { best = cost; direction = d; }
            }
            return Axes[direction];
        }

        void Cover(Point p, Point through)
        {
            // The level soffit must clear the highest corner and be carried
            // by two continuous wall plates. A guide opening breaks a plate.
            float high = float.MinValue;
            for (int x = -5; x <= 5; x += 2)
            for (int z = -5; z <= 5; z += 2)
                high = MathF.Max(high, plan.Sample(p + new Point(x, z)).Y);
            float soffit = Quantize(high + 3.2f, 100);
            int supports = 0;
            foreach (var wall in plan.Walls)
            {
                Point offset = wall.Center - p;
                if (offset.Dot(through) != 0 || MathF.Abs(offset.Dot(through.Right)) != Pitch / 2 ||
                    wall.Top < soffit + 0.44f || MathF.Max(wall.Half.X, wall.Half.Z) < Pitch / 2) continue;
                supports++;
            }
            if (supports == 2)
                survey.Record(Feature.Roof, Cause.Shelter, p, through, Pitch / 2, 0.44f, y: soffit);
        }

        // The offering is carried round either end of the screen. Extend
        // the hall grade sideways across the two turns, then bench the
        // whole rear landing so the plinth and both bearers share a floor.
        void OfferingBed(Point center, Point face)
        {
            for (int step = -5; step <= 4; step++)
            {
                Point line = center + face * step;
                float level = plan.Sample(step > 0 ? line : center).Y;
                for (int x = -5; x <= 5; x++)
                {
                    Point p = line + face.Right * x;
                    var soil = plan.Natural(p);
                    float mix = Math.Abs(x) == 5 || step == -5 || step == 4 ? 0.5f : 1;
                    float cut = MathF.Max(level, soil.Water + 0.05f) - soil.Y;
                    ref var change = ref plan.Ground.Edit((int)p.X, (int)p.Z);
                    change.Rise = Cm(change.Rise * 0.01f * (1 - mix) + cut * mix);
                }
            }
        }

        void Courts(Edge entry, Edge gate, Edge shortcut, Edge sluice)
        {
            int shrine = Alcove(Upper, -1);
            if (shrine < 0) shrine = Alcove(Lower, -1);
            int lair = Alcove(Lower, shrine);
            if (lair < 0) lair = Alcove(Upper, shrine);
            Unless(shrine >= 0 && lair >= 0, "No pair of sheltered side chambers");
            Point face = Facing(shrine), center = At(shrine);
            OfferingBed(center, face);

            // The paired bays not bearing the latch and coffer are free to
            // collect and hold water. No wall is breached to feed the tank.
            int a = -1, b = -1;
            for (int i = 0; i < Count; i++)
            {
                if (zone[i] == 0) continue;
                Point p = At(i), d = Facing(i);
                int exits = Degree(i);
                bool yard = i == gate.From || i == sluice.From || i == entry.To || i == shortcut.To;
                bool inner = zone[i] == Cistern;
                bool reserve = inner && i != sluice.To && !p.Equals(plan.Works.Chest);
                if (reserve)
                {
                    if (a < 0) a = i;
                    else b = i;
                }
                Precinct type = inner ? Precinct.Sanctuary : yard || exits >= 3 ? Precinct.Court :
                    exits == 1 || cut[i] > 0.72f ? Precinct.Terrace : Precinct.Gallery;
                Feature kind = type == Precinct.Terrace ? Feature.Terrace :
                    type == Precinct.Gallery ? Feature.Gallery : Feature.Court;
                float clear = (Pitch - Thickness) / 2;
                if (!reserve)
                    survey.Record(kind, inner ? Cause.Storage : Cause.Foundation, p, d, clear,
                                  MathF.Max(0.2f, cut[i]), zone[i]);
                for (int z = -5; z <= 5; z += 2)
                for (int x = -5; x <= 5; x += 2)
                    survey.Mark(p + new Point(x, z), type, (byte)(20 + exits * 15));

                // A gallery supported by two parallel full-height walls can
                // carry a covered walk. No roof crosses a shutter guide.
                if (!inner && !yard && (links[i] == 5 || links[i] == 10) &&
                    p.Distance(plan.Works.Lock.Center) > 16 && p.Distance(plan.Works.Sluice.Center) > 16 &&
                    p.Distance(plan.Works.Shortcut.Center) > 12 && shelter[i] >= Pitch * 2)
                    Cover(p, d);

                for (int k = 0; k < 2; k++)
                {
                    if ((links[i] & (1 << k)) == 0) continue;
                    int n = i + Step[k];
                    if (inner) continue;
                    Point start = i == shrine ? p + Axes[k] * 3 : p;
                    Point end = n == shrine ? At(n) - Axes[k] * 3 : At(n);
                    float grade = MathF.Abs(plan.Sample(end).Y - plan.Sample(start).Y) / start.Distance(end);
                    byte traffic = (byte)(85 + 16 * (exits + Degree(n)));
                    survey.Pave(start, end, 2.25f, traffic, grade > 0.16f ? Feature.Stair : Feature.Causeway,
                                grade > 0.16f ? Cause.Foundation : Cause.Traffic);
                }
            }
            Unless(b >= 0, "Cistern catchment lost its free bays");
            int store = survey.Collect(At(a), At(b)).Equals(At(a)) ? b : a;
            survey.Record(Feature.Court, Cause.Storage, At(store), Facing(store), (Pitch - Thickness) / 2,
                          MathF.Max(0.2f, cut[store]), Cistern);

            // A short transverse wall screens an offering stone. Both ends
            // have real turning space, and neither pretends to be a door.
            Point half = face.X == 0 ? new Point(2.45f, Thickness / 2) : new Point(Thickness / 2, 2.45f);
            plan.Walls.Add(new Block(center, half, Quantize(plan.Sample(center).Y + 3.85f, 100)));
            Point altar = center - face * 3;
            survey.Pier(Feature.Shrine, altar, face, 1.1f, 1.45f, 1);
            survey.Mark(altar, Precinct.Shrine);
            Point refuge = At(lair) - Facing(lair) * 2;
            survey.Record(Feature.Guardian, Cause.Shelter, refuge, Facing(lair), 1.25f, 2.35f, 1);
            survey.Mark(refuge, Precinct.Gallery);
        }
    }
}
