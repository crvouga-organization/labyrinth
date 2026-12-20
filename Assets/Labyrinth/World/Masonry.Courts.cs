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

        // A level bench alone can leave a sharp step at the boundary.
        // Dress the intervening strip from one landing to the next *before*
        // fitting the level sled and shutter beds. At intersections each
        // arm owns the wedge nearest its centreline. Keep a smooth ramp
        // under the rising treads for the load and for all contact meshes.
        void GradeCrossings()
        {
            for (int i = 0; i < Count; i++)
            for (int k = 0; k < 2; k++)
            {
                if (zone[i] == Cistern || (links[i] & (1 << k)) == 0) continue;
                Point origin = At(i), axis = Axes[k];
                float start = plan.Sample(origin).Y;
                float rise = plan.Sample(origin + axis * Pitch).Y - start;
                for (int m = 1; m < Pitch; m++)
                for (int across = -3; across <= 3; across++)
                {
                    int offset = Math.Abs(across);
                    if (offset > Math.Min(m, Pitch - m)) continue;
                    Point p = origin + axis * m + axis.Right * across;
                    float level = start + rise * ((m - 1f) / (Pitch - 2));
                    var soil = plan.Natural(p);
                    float cut = MathF.Max(level, soil.Water + 0.05f) - soil.Y;
                    ref var change = ref plan.Ground.Edit((int)p.X, (int)p.Z);
                    float blend = offset < 2 ? 1 : (4 - offset) / 3f;
                    change.Rise = Cm(change.Rise * 0.01f * (1 - blend) + cut * blend);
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

        void Courts(Edge entry, Edge gate, Edge shortcut, Edge sluice)
        {
            int shrine = Alcove(Upper, -1);
            if (shrine < 0) shrine = Alcove(Lower, -1);
            int lair = Alcove(Lower, shrine);
            if (lair < 0) lair = Alcove(Upper, shrine);
            Unless(shrine >= 0 && lair >= 0, "No pair of sheltered side chambers");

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
            Point face = Facing(shrine), center = At(shrine);
            Point half = face.X == 0 ? new Point(2.45f, Thickness / 2) : new Point(Thickness / 2, 2.45f);
            plan.Walls.Add(new Block(center, half, Quantize(plan.Sample(center).Y + 3.85f, 100)));
            Point altar = center - face * 3;
            plan.Level(altar, new Point(1, 1), plan.Sample(altar).Y, 1.95f);
            survey.Pier(Feature.Shrine, altar, face, 1.1f, 1.45f, 1);
            survey.Mark(altar, Precinct.Shrine);
            Point refuge = At(lair) - Facing(lair) * 2;
            survey.Record(Feature.Guardian, Cause.Shelter, refuge, Facing(lair), 1.25f, 2.35f, 1);
            survey.Mark(refuge, Precinct.Gallery);
        }
    }
}
