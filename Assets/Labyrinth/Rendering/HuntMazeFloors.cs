using System;
using System.Collections.Generic;
using System.Numerics;
using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.Rendering
{
    // Floors that somebody paved. The flags lie with the hill, and where it
    // bends they were cut smaller, because feet are placed on the ground and
    // not on the drawing. No part of a flag is more than four centimetres
    // from it. What is left for time to do is a lip here and a sunk one there.
    // A library has boards, laid the same way: narrow, long and level.
    internal sealed partial class Fittings
    {
        internal const float Lip = .04f;             // metres the top of a flag may stand over the ground

        internal readonly struct FloorFlag
        {
            public readonly float A0, A1, B0, B1;       // along the climb and across it
            public readonly float H00, H10, H11, H01;   // how high its corners lie
            public readonly ulong Key;
            public FloorFlag(float a0, float a1, float b0, float b1, float h00, float h10, float h11, float h01, ulong key)
            { A0 = a0; A1 = a1; B0 = b0; B1 = b1; H00 = h00; H10 = h10; H11 = h11; H01 = h01; Key = key; }
            public bool Holds(float a, float b) => a >= A0 && a < A1 && b >= B0 && b < B1;

            // It is drawn as two triangles along its first diagonal.
            public float Top(float a, float b)
            {
                float u = Rules.Clamp((a - A0) / (A1 - A0), 0, 1), v = Rules.Clamp((b - B0) / (B1 - B0), 0, 1);
                return u > v ? H00 + u * (H10 - H00) + v * (H11 - H10) : H00 + v * (H01 - H00) + u * (H11 - H01);
            }
        }

        // One court's floor: rows of flags square to the steeper way of the
        // ground, long ones where it is gentle.
        internal sealed class Terrace
        {
            // Metres a stone may rock, and the shortest stones for a slight bend and a sharp one.
            const float Reach = 5.5f, Bend = .013f, Least = .55f, Sharp = .024f, Small = .24f;
            readonly List<FloorFlag> flags = new List<FloorFlag>();
            // The flags that reach into each square of the floor. Every edge asks
            // several times what lies beside it, and a court has hundreds.
            const float Mesh = .5f;
            const int Side = (int)(2 * Reach / Mesh) + 1;
            readonly List<int>[] squares = new List<int>[Side * Side];
            internal IReadOnlyList<FloorFlag> Flags => flags;
            readonly IIsland island;
            readonly Point middle;
            readonly bool east, boards;

            Point Out(float a, float b) => middle + (east ? new Point(a, b) : new Point(b, a));
            internal float Ground(float a, float b) => island.Sample(Out(a, b)).Y;

            // Null where the ground itself is the floor.
            public static Terrace Of(IIsland island, AreaKind area, Point middle, ulong seed) => area switch
            {
                AreaKind.Halls => new Terrace(island, middle, seed, 6, Longs), AreaKind.Heart => new Terrace(island, middle, seed, 5, Slabbed),
                AreaKind.Library => new Terrace(island, middle, seed, 4, Sawn, true), _ => null
            };

            Terrace(IIsland island, Point middle, ulong seed, int columns, float[] treads, bool boards = false)
            {
                this.island = island; this.middle = middle; this.boards = boards;
                float ew = 0, ns = 0;
                for (float x = -4.5f; x <= 4.5f; x += 1.5f)
                for (float z = -4.5f; z <= 4.5f; z += 1.5f)
                {
                    ew += Abs(island.Sample(middle + new Point(x + .7f, z)).Y - island.Sample(middle + new Point(x - .7f, z)).Y);
                    ns += Abs(island.Sample(middle + new Point(x, z + .7f)).Y - island.Sample(middle + new Point(x, z - .7f)).Y);
                }
                east = ew > ns;
                // Metres it climbs in one, and so how long a stone was still easy to bed.
                float climb = Max(ew, ns) / (49 * 1.4f), width = 2 * Reach / columns;
                int row = 0, steep = climb < .07f ? 0 : climb < .15f ? 1 : 2;
                for (float a = -Reach; a < Reach - .01f; row++)
                {
                    float tread = treads[steep + (int)(Rules.Unit(seed, (ulong)(row + 6900)) * 2.99f)];
                    float end = a + tread > Reach - (boards ? .15f : .35f) ? Reach : a + tread;
                    float Joint(int k) => k <= 0 ? -Reach : k >= columns ? Reach :
                        -Reach + width * (k + (boards ? .31f * (row * 2 % 3 - 1) : row % 2 == 0 ? .22f : -.22f) + .16f * (Rules.Unit(seed, (ulong)(row * 64 + k + 7000)) - .5f));
                    for (int k = 0; k < columns; k++) Cut(a, end, Joint(k), Joint(k + 1), Rules.Stream(seed, (ulong)(row * 64 + k + 7700)));
                    a = end;
                }
            }

            // Two stones instead of one wherever one would have to rock.
            void Cut(float a0, float a1, float b0, float b1, ulong key)
            {
                var flat = new FloorFlag(a0, a1, b0, b1, Ground(a0, b0), Ground(a1, b0), Ground(a1, b1), Ground(a0, b1), key);
                float low = 0, high = 0;
                const int n = 10;
                for (int i = 0; i <= n; i++)
                for (int j = 0; j <= n; j++)
                {
                    float a = a0 + (a1 - a0) * i / n, b = b0 + (b1 - b0) * j / n, over = Ground(a, b) - flat.Top(a, b);
                    low = Min(low, over); high = Max(high, over);
                }
                float bend = high - low, size = Max(a1 - a0, b1 - b0);
                if (bend > Bend && size >= 2 * Least || bend > Sharp && size >= 2 * Small || boards && bend > .030f && size >= Small)
                {
                    float at = .5f + .12f * (Rules.Unit(key, 1) - .5f);
                    bool along = a1 - a0 > b1 - b0;
                    float a = along ? a0 + (a1 - a0) * at : a1, b = along ? b1 : b0 + (b1 - b0) * at;
                    Cut(a0, a, b0, b, Rules.Stream(key, 2));
                    if (along) Cut(a, a1, b0, b1, Rules.Stream(key, 3)); else Cut(a0, a1, b, b1, Rules.Stream(key, 3));
                    return;
                }
                // Over a real edge in the ground no stone ever lay fast. A board
                // is let in there, a finger into the high side.
                if (bend > (boards ? .055f : .030f)) return;
                // It has to clear the ground under it, and there is this much
                // left to its highest point.
                float bed = high + .003f, room = Lip - .005f - bend, luck = Rules.Unit(key, 4), lip = Min(room, .003f + .012f * Rules.Unit(key, 5));
                float near = bed + lip, far = near, left = 0;
                if (boards) near = far = bed + Min(room, .004f * Rules.Unit(key, 5));    // nailed down
                else if (luck < .06f) near = far = bed;                                     // sunk
                else if (luck < .11f) { near = bed; far = bed + Min(room, .030f); }    // tilted one way
                else if (luck < .15f) { near = bed + Min(room, .030f); far = bed; }    // or the other
                else left = Min(room - lip, .006f) * Rules.Unit(key, 6);
                for (int i = Square(a0); i <= Square(a1); i++)
                for (int j = Square(b0); j <= Square(b1); j++) (squares[i * Side + j] ??= new List<int>()).Add(flags.Count);
                flags.Add(new FloorFlag(a0, a1, b0, b1, flat.H00 + near, flat.H10 + far, flat.H11 + far + left, flat.H01 + near + left, key));
            }

            static int Square(float a) => (int)((a + Reach) / Mesh);

            internal float Over(float a, float b)
            {
                int i = Square(a), j = Square(b);
                var here = i >= 0 && j >= 0 && i < Side && j < Side ? squares[i * Side + j] : null;
                for (int k = 0; here != null && k < here.Count; k++)
                {
                    var g = flags[here[k]];
                    if (g.Holds(a, b)) return g.Top(a, b);
                }
                return Ground(a, b);
            }

            // The top of whatever lies at a place, for marks drawn on it.
            public float Over(Point p)
            {
                var off = p - middle;
                return east ? Over(off.X, off.Z) : Over(off.Z, off.X);
            }

            public void Lay(Fittings f, Vector3 origin, uint stone)
            {
                uint other = boards ? 0x5a3f2b : Dye(stone, 0x55564e, .35f);
                // Boards are pushed together, and the shader draws the joint. The
                // ground must not show under the least step between two of them.
                float gap = boards ? 0 : .007f, seen = boards ? .0005f : .016f;
                byte kind = boards ? Wood : Matte;
                Vector3 On(float a, float b, float y) { var p = Out(a, b); return new Vector3(p.X, y, p.Z) - origin; }
                foreach (var g in flags)
                {
                    if (island.Sample(Out((g.A0 + g.A1) / 2, (g.B0 + g.B1) / 2)).Depth > .02f) continue;
                    float trodden = Rules.Clamp(1.25f - .3f * Abs((g.B0 + g.B1) / 2), 0, 1);
                    uint tone = Dye(Dye(stone, other, Rules.Unit(g.Key, 7)), boards ? 0xa08a6cu : 0xa89f8cu, .26f * trodden);
                    byte panel = boards ? (byte)((uint)(g.Key & 3) << 6 | DistrictPanels.Timber) : Courses((int)(g.Key & 3)), saw = boards ? (byte)(g.Key >> 2 & 7) : (byte)0;
                    float a0 = g.A0 + gap, a1 = g.A1 - gap, b0 = g.B0 + gap, b1 = g.B1 - gap;
                    f.Flat(On(a0, b0, g.H00), On(a1, b0, g.H10), On(a1, b1, g.H11), On(a0, b1, g.H01), tone, kind, panel, saw);
                    // An edge shows only where its neighbour lies lower.
                    void Edge(float a, float b, float a2, float b2, float outA, float outB)
                    {
                        float off = boards ? .004f : .03f;
                        float from = Over(a + outA * off, b + outB * off), to = Over(a2 + outA * off, b2 + outB * off), top = g.Top(a, b), top2 = g.Top(a2, b2);
                        // A long board passes several, and any of them may lie lower.
                        float drop = 0;
                        for (int k = 0; boards && k < 8; k++)
                        {
                            float t = (k + .5f) / 8;
                            drop = Max(drop, top + (top2 - top) * t - Over(a + (a2 - a) * t + outA * off, b + (b2 - b) * t + outB * off));
                        }
                        if (Max(drop, Max(top - from, top2 - to)) < seen) return;
                        Vector3 p = On(a, b, Min(top - drop, from) - .02f), q = On(a2, b2, Min(top2 - drop, to) - .02f), u = On(a2, b2, top2), v = On(a, b, top);
                        var toward = Out(outA, outB) - middle;
                        if (Vector3.Dot(Vector3.Cross(q - p, u - p), new Vector3(toward.X, 0, toward.Z)) < 0) { (p, q) = (q, p); (u, v) = (v, u); }
                        f.Face(p, q, u, boards ? Dye(tone, 0x1d140d, .4f) : Dye(tone, 0x8a8478, .18f), kind, v, panel, saw);
                    }
                    Edge(a0, b0, a0, b1, -1, 0);
                    Edge(a1, b0, a1, b1, 1, 0);
                    Edge(a0, b0, a1, b0, 0, -1);
                    Edge(a0, b1, a1, b1, 0, 1);
                }
            }
        }

        static readonly float[] Longs = { 1.83f, 1.38f, 1.6f, 1.1f, .92f }, Slabbed = { 2.2f, 1.83f, 2.05f, 1.38f, 1.6f }, Sawn = { .30f, .27f, .32f, .25f, .29f };

        static Terrace Levelled(Mason m) => Terrace.Of(m.Island, m.Area, m.Bay.At, Seeded(m.Plan, m.Plan.Maze.Find(m.Bay.At)));
        internal static Terrace Levelled(RunPlan plan, IIsland island, int bay) => Terrace.Of(island, plan.AreaOf(bay), plan.Maze.Bays[bay].At, Seeded(plan, bay));

        static bool Terraced(Mason m)
        {
            var floor = Levelled(m);
            if (floor == null) return false;
            // Boots keep the halls pale. The court lies wet and nobody comes.
            floor.Lay(m.F, m.Origin, m.Area == AreaKind.Library ? new Slabs(m.Area, m.Seed, 0).Stone : m.Area == AreaKind.Halls ? Dye(MazeStone.Fresh(m.Rock), 0x8a8478, .30f) : Dye(MazeStone.Fresh(m.Rock), 0x3c443d, .60f));
            return true;
        }
    }
}
