using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Labyrinth.Contracts;
using V = System.Numerics.Vector3;

namespace Labyrinth.Rendering
{
    // Twenty bytes. LabyrinthTree.shader reads the same fields.
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    internal struct TreeCorner
    {
        public short X, Y, Z, Phase;           // share of Reach metres, sway phase of the limb
        public sbyte NX, NY, NZ, Slice;        // 0 for bark, else the leaf slice plus one
        public byte Sky, Sway, Flutter, Skin;  // open sky, bending of the limb, shaking of the leaf, scan of the bark
        public ushort U, W;                    // sixteenths of the scan for bark, share of the slice for leaves

        public const float Reach = 32, Tiles = 16;
        public const int Bytes = 20;

        static short Short(float v) => (short)MathF.Round(Rules.Clamp(v, -1, 1) * 32767);
        static sbyte Small(float v) => (sbyte)MathF.Round(Rules.Clamp(v, -1, 1) * 127);
        static byte Byte(float v) => (byte)(Rules.Clamp(v, 0, 1) * 255 + .5f);
        public TreeCorner(V p, V n, float phase, int slice, float sky, float sway, float flutter, int skin, float u, float v)
        {
            X = Short(p.X / Reach); Y = Short(p.Y / Reach); Z = Short(p.Z / Reach); Phase = Short(phase);
            NX = Small(n.X); NY = Small(n.Y); NZ = Small(n.Z); Slice = (sbyte)slice;
            Sky = Byte(sky); Sway = Byte(sway); Flutter = Byte(flutter); Skin = (byte)skin;
            U = (ushort)(Rules.Clamp(u, 0, 1) * 65535 + .5f); W = (ushort)(Rules.Clamp(v, 0, 1) * 65535 + .5f);
        }
        public V Position => new V(X, Y, Z) * (Reach / 32767);
        public V Normal => new V(NX, NY, NZ) / 127;
    }

    internal sealed class TreeShape
    {
        public readonly List<TreeCorner> Corners = new List<TreeCorner>();
        public readonly List<int> Faces = new List<int>();
        public int Triangles => Faces.Count / 3;
        // Square metres of leaf card, which is what a crown costs to draw.
        public float Cards()
        {
            float sum = 0;
            for (int f = 0; f < Faces.Count; f += 3)
                if (Corners[Faces[f]].Slice > 0)
                    sum += V.Cross(Corners[Faces[f + 1]].Position - Corners[Faces[f]].Position, Corners[Faces[f + 2]].Position - Corners[Faces[f]].Position).Length() * .5f;
            return sum;
        }
    }

    // One spray of leaves on a twig.
    internal struct Spray
    {
        public V Root, Along, Face;
        public float Size, Phase, Sky;
        public int Cell;                       // on the painted pages
        public V Middle => Root + Along * (Size * .5f);
    }

    // From wood to triangles, at three levels of care.
    internal sealed class TreeCarver
    {
        readonly TreeWood wood;
        readonly TreeHabit habit;
        public readonly List<Spray> Sprays = new List<Spray>();
        readonly V low, high;
        // How much leaf stands in each half metre of the crown.
        const float Cell = .55f;
        readonly int nx, ny, nz;
        readonly float[] leaf;

        // Gives the outline of a cell for a number of cuts.
        public delegate (float From, float To, float[] Left, float[] Right) Trim(int cell, int cuts);
        readonly Trim trim;

        public TreeCarver(TreeWood wood, ulong seed, Trim trim)
        {
            this.wood = wood; this.trim = trim;
            habit = wood.Habit;
            var dice = new TreeDice(Rules.Stream(seed, 0x4c454146));
            if (habit.Fronds > 0) Crown(dice);
            else if (habit.Whorls) Fringe(dice);
            else if (habit.Cards > 0) Leaf(dice);
            low = new V(1e9f); high = new V(-1e9f);
            foreach (var s in Sprays) { low = V.Min(low, s.Middle); high = V.Max(high, s.Middle); }
            if (Sprays.Count == 0) { low = default; high = new V(1); }
            low -= new V(1.2f); high += new V(1.2f);
            nx = (int)((high.X - low.X) / Cell) + 1; ny = (int)((high.Y - low.Y) / Cell) + 1; nz = (int)((high.Z - low.Z) / Cell) + 1;
            leaf = new float[nx * ny * nz];
            foreach (var s in Sprays) leaf[At(s.Middle)] += s.Size * s.Size;
        }

        // How deep in the crown each spray hangs. Those on the outside go
        // first, so that they hide the rest before it is drawn.
        public IEnumerable<bool> Settle()
        {
            for (int i = 0; i < Sprays.Count; i++)
            {
                var s = Sprays[i];
                s.Sky = Open(s.Middle);
                Sprays[i] = s;
                if (i % 400 == 399) yield return false;
            }
            var order = new int[Sprays.Count]; var deep = new float[Sprays.Count]; var old = Sprays.ToArray();
            for (int i = 0; i < order.Length; i++) { order[i] = i; deep[i] = MathF.Round(-old[i].Sky * 512) * 8192 + i; }
            Array.Sort(deep, order);
            for (int i = 0; i < order.Length; i++) Sprays[i] = old[order[i]];
        }

        int At(V p)
        {
            V q = (p - low) / Cell;
            int x = Math.Clamp((int)q.X, 0, nx - 1), y = Math.Clamp((int)q.Y, 0, ny - 1), z = Math.Clamp((int)q.Z, 0, nz - 1);
            return (y * nz + z) * nx + x;
        }

        static readonly V[] Looks = Dome();
        static V[] Dome()
        {
            var all = new V[11];
            for (int i = 0; i < all.Length; i++)
            {
                float y = 1 - (i + .5f) / all.Length * 1.05f, r = MathF.Sqrt(MathF.Max(0, 1 - y * y)), a = i * 2.39996f;
                all[i] = new V(MathF.Cos(a) * r, y, MathF.Sin(a) * r);
            }
            return all;
        }

        // The share of the sky that finds its way through the crown.
        public float Open(V p)
        {
            float sum = 0;
            foreach (V look in Looks)
            {
                float met = 0;
                for (int k = 1; k <= 8; k++)
                {
                    V q = p + look * (Cell * (k * 1.05f));
                    if (q.Y > high.Y || q.X < low.X || q.X > high.X || q.Z < low.Z || q.Z > high.Z) break;
                    if (q.Y > low.Y) met += leaf[At(q)];
                }
                sum += MathF.Exp(-.42f * met);
            }
            return .16f + .84f * sum / Looks.Length;
        }

        void Leaf(TreeDice dice)
        {
            int n = wood.At.Count;
            float crown = habit.Height * habit.Bare;
            for (int i = 1; i < n; i++)
            {
                if (!wood.Live[i] || wood.Radius[i] > .021f) continue;
                bool tip = wood.Shoots[i] == 0;
                int count = tip ? habit.Cards : dice.Next() < habit.Side ? 1 : 0;
                V at = wood.At[i], way = V.Normalize(at - wood.At[wood.Parent[i]]);
                V middle = new V(at.X * .25f, crown + (at.Y - crown) * .45f, at.Z * .25f);
                V outward = V.Normalize(at - middle + new V(0, .01f, 0));
                for (int k = 0; k < count; k++)
                {
                    V along = V.Normalize(way * .75f + outward * .35f + dice.Ball() * (k == 0 ? .35f : .95f));
                    V face = V.Normalize(V.UnitY * habit.Lift + outward * .55f + dice.Ball() * .62f);
                    face -= along * V.Dot(face, along);
                    if (face.LengthSquared() < .01f) continue;
                    float size = habit.Card * dice.Span(.8f, 1.24f);
                    Sprays.Add(new Spray { Root = at - along * (size * .12f), Along = along, Face = V.Normalize(face), Size = size, Phase = dice.Next(), Cell = TreeLeaf.Pick(habit.Leaf, dice.Next()) });
                }
            }
        }

        // Boughs of a fir carry their sprays flat, left and right.
        void Fringe(TreeDice dice)
        {
            for (int i = 1; i < wood.At.Count; i++)
            {
                if (!wood.Live[i]) continue;
                V at = wood.At[i], way = at - wood.At[wood.Parent[i]];
                float step = way.Length();
                way /= step;
                V side = V.Normalize(V.Cross(V.UnitY, way)), up = V.Cross(way, side);
                bool tip = wood.Shoots[i] == 0;
                float out_ = new V(at.X, 0, at.Z).Length() / habit.Spread;
                for (int hand = tip ? 0 : -1; hand <= 1; hand += 2)
                {
                    float open = dice.Span(.55f, .95f) * hand;
                    V along = V.Normalize(way * MathF.Cos(open) + side * MathF.Sin(open) - V.UnitY * dice.Span(.02f, .30f) + dice.Ball() * .12f);
                    V face = up + dice.Ball() * .28f;
                    face = V.Normalize(face - along * V.Dot(face, along));
                    float size = habit.Card * dice.Span(.72f, 1.1f) * (.62f + .38f * MathF.Min(1, out_ * 1.6f)) * MathF.Min(1, .5f + step * 2.4f);
                    Sprays.Add(new Spray { Root = at - along * (size * .1f), Along = along, Face = face, Size = size, Phase = dice.Next(), Cell = TreeLeaf.Pick(habit.Leaf, dice.Next()) });
                }
            }
        }

        // Long leaves from one bud. The oldest hang.
        void Crown(TreeDice dice)
        {
            int last = wood.At.Count - 1;
            V bud = wood.At[last], up = V.Normalize(bud - wood.At[last - 1]);
            for (int k = 0; k < habit.Fronds; k++)
            {
                float age = (k + .5f) / habit.Fronds, a = k * 2.39996f + dice.Even() * .15f, rise = 1.25f - 1.75f * age + dice.Even() * .12f;
                V along = V.Normalize(new V(MathF.Cos(a) * MathF.Cos(rise), MathF.Sin(rise), MathF.Sin(a) * MathF.Cos(rise)) + up * .1f);
                V face = V.UnitY - along * along.Y;
                Sprays.Add(new Spray { Root = bud - up * (.25f * age), Along = along, Face = V.Normalize(face), Size = habit.Spread * dice.Span(.88f, 1.1f) * (.7f + .5f * MathF.Sin(age * 3)), Phase = dice.Next(), Cell = TreeLeaf.Pick(habit.Leaf, dice.Next()) });
            }
        }

        // One long leaf arched under its own weight, folded along the rib.
        void Fronds(TreeShape shape, int cuts, bool folded)
        {
            foreach (var s in Sprays)
            {
                V side = V.Normalize(V.Cross(s.Along, s.Face)) * (s.Size * .25f), flat = V.Normalize(new V(s.Along.X, 0, s.Along.Z) + new V(1e-4f, 0, 0));
                int first = shape.Corners.Count, across = folded ? 3 : 2;
                var (slice, u0, v0, u1, v1) = Patch(folded ? s.Cell : ~habit.Leaf);
                float sag = .55f + .25f * s.Phase;
                for (int i = 0; i <= cuts; i++)
                {
                    float t = i / (float)cuts;
                    V p = s.Root + s.Along * (s.Size * t * (1 - .16f * t)) - V.UnitY * (s.Size * sag * t * t) + flat * (s.Size * .1f * t * t);
                    V n = V.Normalize(s.Face + s.Along * (sag * 1.6f * t));
                    for (int k = 0; k < across; k++)
                    {
                        float x = folded ? k - 1 : 2 * k - 1;
                        V q = p + side * x - n * (folded ? MathF.Abs(x) * s.Size * .055f : 0);
                        shape.Corners.Add(new TreeCorner(q, V.Normalize(n + side * (x * .5f)), s.Phase, slice, s.Sky * (.75f + .25f * t), .35f + .65f * t, .15f + .4f * t, habit.Leaf, u0 + (u1 - u0) * (.5f + .5f * x), v0 + (v1 - v0) * t));
                    }
                    if (i == 0) continue;
                    for (int k = 0; k + 1 < across; k++)
                    {
                        int b = first + i * across + k, a = b - across;
                        shape.Faces.Add(a); shape.Faces.Add(a + 1); shape.Faces.Add(b + 1);
                        shape.Faces.Add(a); shape.Faces.Add(b + 1); shape.Faces.Add(b);
                    }
                }
            }
        }

        // Light on foliage follows the crown, not the card.
        V Round(V p, V face)
        {
            float crown = habit.Height * habit.Bare, mid = crown + (habit.Height - crown) * .42f;
            V whole = new V(p.X, (p.Y - mid) * .72f, p.Z) / MathF.Max(.5f, habit.Spread);
            // The nearest thinning of the leaves tells which way is out.
            float d = Cell;
            V thin = new V(Mass(p - V.UnitX * d) - Mass(p + V.UnitX * d), Mass(p - V.UnitY * d) - Mass(p + V.UnitY * d), Mass(p - V.UnitZ * d) - Mass(p + V.UnitZ * d));
            V n = whole * 1.1f + thin * .55f + V.UnitY * .22f;
            n = n.LengthSquared() < 1e-4f ? V.UnitY : V.Normalize(n);
            if (V.Dot(face, n) < 0) face = -face;
            return V.Normalize(n + face * .42f);
        }

        float Mass(V p)
        {
            if (p.X < low.X || p.Y < low.Y || p.Z < low.Z || p.X > high.X || p.Y > high.Y || p.Z > high.Z) return 0;
            return MathF.Min(1.2f, leaf[At(p)]);
        }

        float Sway(V p) => Rules.Clamp(new V(p.X, 0, p.Z).Length() / (habit.Spread * 1.1f), 0, 1);

        // Where a cell lies: a painted page, or below zero one of the boughs.
        public static (int Slice, float U0, float V0, float U1, float V1) Patch(int cell)
        {
            if (cell >= 0)
            {
                ref readonly var c = ref Leaves.At(cell);
                return (c.Slice + 1, c.U0, c.V0, c.U1, c.V1);
            }
            const float side = TreeLeaf.Cell / (float)TreeLeaf.Sheet, rim = 1.5f / TreeLeaf.Sheet;
            float u = (~cell & 3) * side, v = (~cell >> 2) * side;
            return (TreeLeaf.Bough + 1, u + rim, v + rim, u + side - rim, v + side - rim);
        }

        void Card(TreeShape shape, V root, V along, V face, float length, float width, float droop, int cell, float phase, float sky, int cuts)
        {
            V side = V.Normalize(V.Cross(along, face)) * (width * .5f);
            int first = shape.Corners.Count;
            var (slice, u0, v0, u1, v1) = Patch(cell);
            var (from, to, left, right) = trim(cell, cuts);
            for (int i = 0; i <= cuts; i++)
            {
                float t = from + (to - from) * i / cuts;
                V p = root + along * (length * t) - V.UnitY * (droop * length * t * t) + face * (length * .06f * MathF.Sin(t * 3.1f));
                for (int k = 0; k < 2; k++)
                {
                    float x = k == 0 ? left[i] : right[i];
                    V q = p + side * x;
                    shape.Corners.Add(new TreeCorner(q, Round(q, face), phase, slice, sky * (.86f + .14f * t), Sway(q), .25f + .75f * t, habit.Leaf, u0 + (u1 - u0) * (.5f + .5f * x), v0 + (v1 - v0) * t));
                }
                if (i == 0) continue;
                int a = first + 2 * i - 2;
                shape.Faces.Add(a); shape.Faces.Add(a + 1); shape.Faces.Add(a + 3);
                shape.Faces.Add(a); shape.Faces.Add(a + 3); shape.Faces.Add(a + 2);
            }
        }

        // Rings along a limb. A child starts inside its parent.
        void Limb(TreeShape shape, List<(V At, float R)> path, int sides, float phase, bool foot, float metres)
        {
            if (path.Count < 2) return;
            V axis = V.Normalize(path[1].At - path[0].At), u = V.Normalize(V.Cross(MathF.Abs(axis.Y) > .9f ? V.UnitX : V.UnitY, axis));
            float tiles = MathF.Max(1, MathF.Round(6.2832f * path[0].R / metres * 1.15f)), run = 0;
            if (sides < 6 && path[0].R < .07f) tiles = 1;
            int last = -1;
            for (int i = 0; i < path.Count; i++)
            {
                V next = i + 1 < path.Count ? V.Normalize(path[i + 1].At - path[i].At) : axis;
                V bend = V.Normalize(axis + next);
                u = V.Normalize(u - bend * V.Dot(u, bend));
                V v = V.Cross(bend, u);
                axis = next;
                if (i > 0) run += (path[i].At - path[i - 1].At).Length();
                float r = path[i].R, y = path[i].At.Y;
                int row = shape.Corners.Count;
                float sky = foot ? MathF.Min(1, .5f + .5f * MathF.Max(0, y) / .5f) : 1;
                sky *= .30f + .70f * Open(path[i].At);
                for (int k = 0; k <= sides; k++)
                {
                    float a = k * 6.2832f / sides;
                    V ray = u * MathF.Cos(a) + v * MathF.Sin(a);
                    float wide = r;
                    if (foot)
                    {
                        // Roots run into the bole as ridges.
                        float low = MathF.Exp(-MathF.Max(0, y + .1f) / .34f);
                        wide *= 1 + habit.Flare * low * (.62f + .55f * MathF.Sin(5 * a + 1.3f) * MathF.Sin(2 * a + .4f)) + .05f * MathF.Sin(3 * a + y * 1.1f) + .03f * MathF.Sin(7 * a - y * .8f);
                    }
                    V p = path[i].At + ray * wide;
                    shape.Corners.Add(new TreeCorner(p, ray, phase, 0, sky, Sway(p), 0, habit.Skin,
                        k / (float)sides * tiles / TreeCorner.Tiles, run / metres / TreeCorner.Tiles));
                }
                if (last >= 0)
                    for (int k = 0; k < sides; k++)
                    {
                        shape.Faces.Add(last + k); shape.Faces.Add(row + k); shape.Faces.Add(row + k + 1);
                        shape.Faces.Add(last + k); shape.Faces.Add(row + k + 1); shape.Faces.Add(last + k + 1);
                    }
                last = row;
            }
        }

        // Metres of bark in one repeat of its scan.
        float Bark => habit.Skin == 24 ? 2 : habit.Skin == 25 ? 1.8f : .8f;

        IEnumerable<bool> Timbers(TreeShape shape, float finest, int stout, int thin, float straight, float farthest)
        {
            int n = wood.At.Count;
            var path = new List<(V, float)>();
            int made = 0;
            for (int i = 0; i < n; i++)
            {
                int parent = wood.Parent[i];
                if (parent >= 0 && wood.Heir[parent] == i || wood.Radius[i] < finest) continue;
                path.Clear();
                bool foot = parent < 0;
                if (foot)
                {
                    V down = V.Normalize(wood.At[0] - wood.At[1]);
                    path.Add((wood.At[0] + down * .55f, wood.Radius[0] * 1.04f));
                    path.Add((wood.At[0], wood.Radius[0]));
                }
                else path.Add((wood.At[parent], MathF.Min(wood.Radius[parent] * .8f, wood.Radius[i] * 1.25f)));
                V from = path[path.Count - 1].Item1, way = default;
                float width = path[path.Count - 1].Item2;
                float phase = Rules.Unit(0x5357, (ulong)i);
                for (int j = i; j >= 0; j = wood.Heir[j])
                {
                    int next = wood.Heir[j];
                    bool end = next < 0 || wood.Radius[j] < finest;
                    if ((wood.At[j] - from).LengthSquared() < 1e-4f) { if (end) break; continue; }
                    if (!end)
                    {
                        // Leave out rings that change nothing.
                        V ahead = V.Normalize(wood.At[next] - wood.At[j]);
                        float gone = (wood.At[j] - from).Length();
                        bool flare = foot && wood.At[j].Y < 1.3f && straight < .2f;
                        if (!flare && gone < farthest && V.Dot(ahead, way) > 1 - straight && wood.Radius[j] > width * .72f) continue;
                        way = ahead;
                    }
                    from = wood.At[j]; width = wood.Radius[j];
                    path.Add((from, end ? MathF.Max(.003f, width * .5f) : width));
                    if (end) break;
                }
                float r = wood.Radius[i];
                int sides = foot ? stout : Math.Max(3, (int)MathF.Round(thin + (stout - thin) * MathF.Min(1, r / habit.Bole)));
                Limb(shape, path, r < .02f ? 3 : sides, foot ? 0 : phase, foot, Bark);
                if (++made % 80 == 0) yield return false;
            }
        }

        // Roots that show before they go under.
        void Roots(TreeShape shape, TreeDice dice)
        {
            int count = 4 + (int)(dice.Next() * 3);
            float turn = dice.Next() * 6.28f, r = habit.Bole;
            for (int i = 0; i < count; i++)
            {
                float a = turn + (i + .35f * dice.Even()) * 6.2832f / count, reach = r * dice.Span(2.6f, 5.2f);
                V way = new V(MathF.Cos(a), 0, MathF.Sin(a)), across = new V(-way.Z, 0, way.X) * (dice.Even() * .22f);
                float thick = r * dice.Span(.26f, .40f);
                var path = new List<(V, float)>
                {
                    (way * (r * .45f) + V.UnitY * (r * 1.5f), thick * .8f),
                    (way * (r * 1.15f) + V.UnitY * (r * .42f), thick),
                    (way * (r * 1.15f + reach * .35f) + across * reach * .5f + V.UnitY * (thick * .12f), thick * .78f),
                    (way * (r * 1.15f + reach * .7f) + across * reach - V.UnitY * (thick * .35f), thick * .55f),
                    (way * (r * 1.15f + reach) + across * reach * 1.7f - V.UnitY * (thick * 1.1f + .1f), thick * .3f)
                };
                Limb(shape, path, 6, 0, false, Bark);
            }
        }

        public IEnumerable<bool> Near(TreeShape shape, ulong seed)
        {
            if (habit.Fronds > 0) Fronds(shape, 7, true);
            else
                for (int i = 0; i < Sprays.Count; i++)
                {
                    var s = Sprays[i];
                    Card(shape, s.Root, s.Along, s.Face, s.Size, s.Size, .10f, s.Cell, s.Phase, s.Sky, 2);
                    if (i % 300 == 299) yield return false;
                }
            foreach (bool _ in Timbers(shape, .013f, 16, 4, .012f, 1.1f)) yield return false;
            if (habit.Flare > 0) Roots(shape, new TreeDice(Rules.Stream(seed, 0x524f4f54)));
        }

        // Sprays that hang together become one bough, crossed with a second.
        List<(V At, V Along, V Face, float Size, float Sky, float Phase)> Boughs(float room)
        {
            var groups = new Dictionary<(int, int, int), int>();
            var sums = new List<(V At, V Along, V Face, float Sky, int N, float Phase, V Low, V High)>();
            foreach (var s in Sprays)
            {
                V m = s.Middle;
                var key = ((int)MathF.Floor(m.X / room), (int)MathF.Floor(m.Y / room * 1.2f), (int)MathF.Floor(m.Z / room));
                if (!groups.TryGetValue(key, out int g)) { groups.Add(key, g = sums.Count); sums.Add((default, default, default, 0, 0, s.Phase, m, m)); }
                var t = sums[g];
                sums[g] = (t.At + m, t.Along + s.Along, t.Face + s.Face, t.Sky + s.Sky, t.N + 1, t.Phase, V.Min(t.Low, m), V.Max(t.High, m));
            }
            var all = new List<(V, V, V, float, float, float)>();
            foreach (var t in sums)
            {
                V at = t.At / t.N, out_ = V.Normalize(new V(at.X, .12f + (at.Y - habit.Height * .6f) * .12f, at.Z) + new V(1e-3f));
                V along = V.Normalize(t.Along / t.N * .5f + out_), face = t.Face + V.UnitY * (.3f * t.N);
                face -= along * V.Dot(face, along);
                float size = MathF.Max(room * .72f, (t.High - t.Low).Length() * .62f + habit.Card * .72f) * MathF.Min(1, .62f + .1f * t.N);
                all.Add((at, along, V.Normalize(face), size, t.Sky / t.N, t.Phase));
            }
            return all;
        }

        // From the outside in. A bough deep in the crown is seen through gaps
        // only: one card is enough for it, and the deepest need none.
        void Boughs(TreeShape shape, float room, float droop, float wide, float hidden, float crossed)
        {
            var all = Boughs(room);
            all.Sort((a, b) => a.Sky != b.Sky ? b.Sky.CompareTo(a.Sky) : a.Phase.CompareTo(b.Phase));
            foreach (var b in all)
                if (b.Sky > hidden)
                    Card(shape, b.At - b.Along * (b.Size * .55f), b.Along, b.Face, b.Size * 1.1f, b.Size * wide, droop, ~habit.Leaf, b.Phase, b.Sky, 1);
            foreach (var b in all)
                if (b.Sky > crossed)
                    Card(shape, b.At - b.Along * (b.Size * .5f), b.Along, V.Normalize(V.Cross(b.Along, b.Face) + b.Face * .33f), b.Size, b.Size, droop, ~habit.Leaf, b.Phase, b.Sky * .92f, 1);
        }

        public IEnumerable<bool> Middle(TreeShape shape)
        {
            if (habit.Fronds > 0) Fronds(shape, 4, false);
            else Boughs(shape, habit.Card * 1.5f, .06f, 1.1f, .20f, .40f);
            yield return false;
            foreach (bool _ in Timbers(shape, .035f, 8, 3, .05f, 2.6f)) yield return false;
        }

        public IEnumerable<bool> Far(TreeShape shape)
        {
            if (habit.Fronds > 0) Fronds(shape, 2, false);
            else Boughs(shape, habit.Card * 3, 0, 1.15f, .22f, .48f);
            // A sapling is thinner than a big tree's twigs, and still stands on its stem.
            foreach (bool _ in Timbers(shape, MathF.Min(.085f, wood.Radius[0] * .5f), 5, 3, .2f, 5)) yield return false;
        }
    }
}
