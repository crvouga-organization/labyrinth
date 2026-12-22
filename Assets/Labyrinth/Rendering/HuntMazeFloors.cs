using System;
using System.Collections.Generic;
using System.Numerics;
using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.Rendering
{
    // Floors that somebody levelled. The hill still rises under them, so the
    // flags go up it in steps. Each has the slight fall that lets a floor
    // drain, lies just clear of the highest ground under it, and is never far
    // from the ground that feet are placed on.
    internal sealed partial class Fittings
    {
        const float Off = .075f, Drain = .035f;      // metres a flag may stand over the ground, and its fall per metre

        readonly struct FloorFlag
        {
            public readonly float A0, A1, B0, B1, Level, Rise;  // along the climb, across it, how high at A0 and its fall
            public readonly bool Tilted;                        // lies on the ground as that is, and Level over it
            public FloorFlag(float a0, float a1, float b0, float b1, float level, float rise, bool tilted) { A0 = a0; A1 = a1; B0 = b0; B1 = b1; Level = level; Rise = rise; Tilted = tilted; }
            public float Top(float a) => Level + Rise * (a - A0);
        }

        // One court's floor: rows of flags that climb with the steeper way of
        // the ground. `treads` run from long to short, and each row takes the
        // longest that stays level enough.
        sealed class Terrace
        {
            const float Reach = 5.5f;
            public readonly List<FloorFlag[]> Rows = new List<FloorFlag[]>();
            public readonly int Columns;
            readonly Mason m;
            readonly Point middle;
            readonly bool east;

            public Point Out(float a, float b) => middle + (east ? new Point(a, b) : new Point(b, a));
            public float Ground(float a, float b) => m.Ground(Out(a, b));

            // The ground under a flag, measured from the plane the flag would lie in.
            (float Low, float High) Span(float a0, float a1, float b0, float b1, float rise)
            {
                float low = float.MaxValue, high = float.MinValue;
                for (int i = 0; i < 4; i++)
                for (int j = 0; j < 4; j++)
                {
                    float a = a0 + (a1 - a0) * i / 3, y = Ground(a, b0 + (b1 - b0) * j / 3) - rise * (a - a0);
                    low = Min(low, y); high = Max(high, y);
                }
                return (low, high);
            }

            // A flag is flat and the ground under it swells. How high its four
            // corners have to lie for it to clear the swelling.
            float Bedded(float a0, float a1, float b0, float b1)
            {
                float g00 = Ground(a0, b0), g10 = Ground(a1, b0), g01 = Ground(a0, b1), g11 = Ground(a1, b1), most = 0;
                for (int i = 0; i <= 4; i++)
                for (int j = 0; j <= 4; j++)
                {
                    float u = i / 4f, v = j / 4f;
                    // The quad is drawn as two triangles along its first diagonal.
                    float flat = u > v ? g00 + u * (g10 - g00) + v * (g11 - g10) : g00 + v * (g01 - g00) + u * (g11 - g01);
                    most = Max(most, Ground(a0 + (a1 - a0) * u, b0 + (b1 - b0) * v) - flat);
                }
                return Min(.08f, most + .02f);
            }

            public Terrace(Mason mason, int columns, float[] treads)
            {
                m = mason; middle = m.Bay.At; Columns = columns;
                ulong seed = Seeded(m.Plan, m.Plan.Maze.Find(middle));
                float ew = 0, ns = 0;
                for (float x = -4.5f; x <= 4.5f; x += 1.5f)
                for (float z = -4.5f; z <= 4.5f; z += 1.5f)
                {
                    ew += Abs(m.Ground(middle + new Point(x + .7f, z)) - m.Ground(middle + new Point(x - .7f, z)));
                    ns += Abs(m.Ground(middle + new Point(x, z + .7f)) - m.Ground(middle + new Point(x, z - .7f)));
                }
                east = ew > ns;
                float width = 2 * Reach / columns;
                for (float a = -Reach; a < Reach - .01f;)
                {
                    int row = Rows.Count;
                    float Joint(int k) => k <= 0 ? -Reach : k >= columns ? Reach :
                        -Reach + width * (k + (row % 2 == 0 ? .22f : -.22f) + .16f * (Rules.Unit(seed, (ulong)(row * 64 + k + 7000)) - .5f));
                    float Rise(float t)
                    {
                        float sum = 0, b = Min(Reach, a + t);
                        for (int k = 0; k <= 4; k++) sum += Ground(b, Reach * (k / 2f - 1)) - Ground(a, Reach * (k / 2f - 1));
                        return Rules.Clamp(sum / (5 * (b - a)), -Drain, Drain);
                    }
                    float tread = treads[treads.Length - 1];
                    foreach (float t in treads)
                    {
                        int level = 0;
                        for (int k = 0; k < columns; k++) { var (low, high) = Span(a, Min(Reach, a + t), Joint(k), Joint(k + 1), Rise(t)); if (high - low <= Off) level++; }
                        if (5 * level < 3 * columns) continue;
                        tread = t;
                        break;
                    }
                    float end = a + tread > Reach - .3f ? Reach : a + tread, rise = Rise(end - a);
                    var flags = new FloorFlag[columns];
                    for (int k = 0; k < columns; k++)
                    {
                        var (low, high) = Span(a, end, Joint(k), Joint(k + 1), rise);
                        // Two flags at nearly one height were bedded as one floor.
                        bool tilted = high - low > 1.7f * Off;
                        flags[k] = new FloorFlag(a, end, Joint(k), Joint(k + 1), tilted ? Bedded(a, end, Joint(k), Joint(k + 1)) : Ceiling(high / .03f) * .03f + .004f, rise, tilted);
                    }
                    Rows.Add(flags);
                    a = end;
                }
            }

            // The top of whatever lies at a place, for marks drawn on it.
            public float Over(Point p)
            {
                float a = (p - middle).Dot(Out(1, 0) - middle), b = (p - middle).Dot(Out(0, 1) - middle), y = m.Ground(p);
                foreach (var row in Rows)
                {
                    if (a < row[0].A0 || a >= row[0].A1) continue;
                    foreach (var g in row) if (b >= g.B0 && b < g.B1) return g.Tilted ? y + g.Level : Max(y, g.Top(a));
                }
                return y;
            }
        }

        static readonly float[] Longs = { 1.83f, 1.38f, 1.1f, .92f, .69f, .46f }, Slabbed = { 2.2f, 1.83f, 1.38f, .92f, .61f };

        // Null where the ground itself is the floor.
        static Terrace Levelled(Mason m) => m.Area switch
        {
            AreaKind.Halls => new Terrace(m, 6, Longs), AreaKind.Heart => new Terrace(m, 5, Slabbed), _ => null
        };

        static bool Terraced(Mason m)
        {
            var floor = Levelled(m);
            if (floor == null) return false;
            // Boots keep the halls pale. The court lies wet and nobody comes.
            uint stone = m.Area == AreaKind.Halls ? Dye(MazeStone.Fresh(m.Rock), 0x8a8478, .30f) : Dye(MazeStone.Fresh(m.Rock), 0x3c443d, .60f), other = Dye(stone, 0x55564e, .35f);
            var rows = floor.Rows;
            int columns = floor.Columns;
            Point Out(float a, float b) => floor.Out(a, b);
            for (int r = 0; r < rows.Count; r++)
            for (int k = 0; k < columns; k++)
            {
                var g = rows[r][k];
                if (m.Island.Sample(Out((g.A0 + g.A1) / 2, (g.B0 + g.B1) / 2)).Depth > .02f) continue;
                ulong id = Rules.Stream(m.Seed, (ulong)(r * 64 + k + 7700));
                const float gap = .007f;
                float trodden = Rules.Clamp(1.25f - .3f * Abs((g.B0 + g.B1) / 2), 0, 1);
                uint tone = Dye(Dye(stone, other, Rules.Unit(id, 3)), 0xa89f8c, .26f * trodden);
                byte panel = Courses((int)(id & 3));
                Vector3 On(float a, float b, float y) => m.Put(Out(a, b), y);
                float Top(float a, float b) => g.Tilted ? m.Ground(Out(a, b)) + g.Level : g.Top(a);
                float a0 = g.A0 + gap, a1 = g.A1 - gap, b0 = g.B0 + gap, b1 = g.B1 - gap;
                m.F.Flat(On(a0, b0, Top(a0, b0)), On(a1, b0, Top(a1, b0)), On(a1, b1, Top(a1, b1)), On(a0, b1, Top(a0, b1)), tone, Matte, panel);
                if (g.Tilted) continue;
                // The front of a flag shows only where the next lies lower.
                float Lower(int row, float from, float to)
                {
                    float low = float.MaxValue, edge = row < r ? g.A0 : g.A1;
                    if (row < 0 || row >= rows.Count) return Min(m.Ground(Out(edge, from)), m.Ground(Out(edge, to)));
                    foreach (var n in rows[row]) if (n.B1 > from + .02f && n.B0 < to - .02f) low = Min(low, n.Tilted ? m.Ground(Out(edge, (from + to) / 2)) : n.Top(edge));
                    return low;
                }
                void Front(float a, float b, float a2, float b2, Point toward, float low)
                {
                    if (low > Min(g.Top(a), g.Top(a2)) - .022f) return;
                    Vector3 p = On(a, b, low - .03f), q = On(a2, b2, low - .03f), u = On(a2, b2, g.Top(a2)), v = On(a, b, g.Top(a));
                    if (Vector3.Dot(Vector3.Cross(q - p, u - p), new Vector3(toward.X, 0, toward.Z)) < 0) { (p, q) = (q, p); (u, v) = (v, u); }
                    m.F.Face(p, q, u, Dye(tone, 0x4c4a42, .22f), Matte, v, panel);
                }
                Point ahead = Out(1, 0) - m.Bay.At, beside = Out(0, 1) - m.Bay.At;
                Front(a0, b0, a0, b1, ahead * -1, Lower(r - 1, g.B0, g.B1));
                Front(a1, b0, a1, b1, ahead, Lower(r + 1, g.B0, g.B1));
                float Side(int n, float b) => n < 0 || n >= columns ? Min(m.Ground(Out(g.A0, b)), m.Ground(Out(g.A1, b))) :
                    rows[r][n].Tilted ? m.Ground(Out((g.A0 + g.A1) / 2, b)) : rows[r][n].Top(g.Rise > 0 ? g.A0 : g.A1);
                Front(a0, b0, a1, b0, beside * -1, Side(k - 1, g.B0));
                Front(a0, b1, a1, b1, beside, Side(k + 1, g.B1));
            }
            return true;
        }
    }
}
