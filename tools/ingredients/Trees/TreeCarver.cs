using System;
using System.Collections.Generic;
using Labyrinth.Contracts;
using Labyrinth.Rendering;
using V = System.Numerics.Vector3;

namespace Labyrinth.Baking
{
    // From wood to the parts of a tree, at three levels of care.
    internal sealed class TreeCarver
    {
        readonly TreeWood wood;
        readonly TreeHabit habit;
        public readonly List<TreeSpray> Sprays = new List<TreeSpray>();
        readonly V low, high;
        // How much leaf stands in each half metre of the crown.
        const float Cell = .55f;
        readonly int nx, ny, nz;
        readonly float[] leaf;

        static V Middle(in TreeSpray s) => s.Root + s.Along * (s.Size * .5f);

        public TreeCarver(TreeWood wood, ulong seed)
        {
            this.wood = wood;
            habit = wood.Habit;
            var dice = new TreeDice(Rules.Stream(seed, 0x4c454146));
            if (habit.Fronds > 0) Crown(dice);
            else if (habit.Whorls) Fringe(dice);
            else if (habit.Cards > 0) Leaf(dice);
            low = new V(1e9f); high = new V(-1e9f);
            foreach (var s in Sprays) { low = V.Min(low, Middle(s)); high = V.Max(high, Middle(s)); }
            if (Sprays.Count == 0) { low = default; high = new V(1); }
            low -= new V(1.2f); high += new V(1.2f);
            nx = (int)((high.X - low.X) / Cell) + 1; ny = (int)((high.Y - low.Y) / Cell) + 1; nz = (int)((high.Z - low.Z) / Cell) + 1;
            leaf = new float[nx * ny * nz];
            foreach (var s in Sprays) leaf[At(Middle(s))] += s.Size * s.Size;
        }

        // How deep in the crown each spray hangs. Those on the outside go
        // first, so that they hide the rest before it is drawn.
        public void Settle()
        {
            for (int i = 0; i < Sprays.Count; i++)
            {
                var s = Sprays[i];
                s.Sky = Open(Middle(s));
                s.Out = Out(Middle(s));
                Sprays[i] = s;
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
                    Sprays.Add(new TreeSpray { Root = at - along * (size * .12f), Along = along, Face = V.Normalize(face), Size = size, Cell = TreeLeaf.Pick(habit.Leaf, dice.Next()) });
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
                    Sprays.Add(new TreeSpray { Root = at - along * (size * .1f), Along = along, Face = face, Size = size, Cell = TreeLeaf.Pick(habit.Leaf, dice.Next()) });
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
                Sprays.Add(new TreeSpray { Root = bud - up * (.25f * age), Along = along, Face = V.Normalize(face), Size = habit.Spread * dice.Span(.88f, 1.1f) * (.7f + .5f * MathF.Sin(age * 3)), Cell = TreeLeaf.Pick(habit.Leaf, dice.Next()) });
            }
        }

        // Light on foliage follows the crown, not the card.
        V Out(V p)
        {
            float crown = habit.Height * habit.Bare, mid = crown + (habit.Height - crown) * .42f;
            V whole = new V(p.X, (p.Y - mid) * .72f, p.Z) / MathF.Max(.5f, habit.Spread);
            // The nearest thinning of the leaves tells which way is out.
            float d = Cell;
            V thin = new V(Mass(p - V.UnitX * d) - Mass(p + V.UnitX * d), Mass(p - V.UnitY * d) - Mass(p + V.UnitY * d), Mass(p - V.UnitZ * d) - Mass(p + V.UnitZ * d));
            V n = whole * 1.1f + thin * .55f + V.UnitY * .22f;
            return n.LengthSquared() < 1e-4f ? V.UnitY : V.Normalize(n);
        }

        float Mass(V p)
        {
            if (p.X < low.X || p.Y < low.Y || p.Z < low.Z || p.X > high.X || p.Y > high.Y || p.Z > high.Z) return 0;
            return MathF.Min(1.2f, leaf[At(p)]);
        }

        void Limb(TreeParts parts, List<(V At, float R)> path, int sides, TreeParts.Limb kind)
        {
            if (path.Count < 2) return;
            var rings = new List<TreeRing>();
            foreach (var (at, r) in path)
                rings.Add(new TreeRing(at, r, (kind == TreeParts.Limb.Foot ? MathF.Min(1, .5f + MathF.Max(0, at.Y)) : 1) * (.30f + .70f * Open(at))));
            parts.Add(kind, sides, rings);
        }

        void Timbers(TreeParts parts, float finest, int stout, int thin, float straight, float farthest)
        {
            int n = wood.At.Count;
            var path = new List<(V, float)>();
            for (int i = 0; i < n; i++)
            {
                int parent = wood.Parent[i];
                bool foot = parent < 0;
                // A sapling's stem is thinner than the finest limb of a far
                // level. Without this its crown would hang in the air.
                float least = foot ? MathF.Min(finest, wood.Radius[i] * .5f) : finest;
                if (parent >= 0 && wood.Heir[parent] == i || wood.Radius[i] < least) continue;
                path.Clear();
                if (foot)
                {
                    V down = V.Normalize(wood.At[0] - wood.At[1]);
                    path.Add((wood.At[0] + down * .55f, wood.Radius[0] * 1.04f));
                    path.Add((wood.At[0], wood.Radius[0]));
                }
                // The limbs of a fork start as wide as the bole, a twig inside it.
                else if (wood.Radius[i] > wood.Radius[parent] * .5f && wood.Radius[parent] > .08f) path.Add((wood.At[parent], wood.Radius[parent] * .97f));
                else path.Add((wood.At[parent], MathF.Min(wood.Radius[parent] * .8f, wood.Radius[i] * 1.25f)));
                V from = path[path.Count - 1].Item1, way = default;
                float width = path[path.Count - 1].Item2;
                for (int j = i; j >= 0; j = wood.Heir[j])
                {
                    int next = wood.Heir[j];
                    bool end = next < 0 || wood.Radius[j] < least;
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
                    bool snapped = end && foot && habit.Broken > 0;
                    path.Add((from, end && !snapped ? MathF.Max(.003f, width * .5f) : width));
                    // Splinters stand on the side that tore last.
                    if (snapped) path.Add((from + new V(width * .5f, width * 1.3f, width * .2f), width * .12f));
                    if (end) break;
                }
                float r = wood.Radius[i];
                int sides = foot ? stout : Math.Max(3, (int)MathF.Round(thin + (stout - thin) * MathF.Min(1, r / habit.Bole)));
                Limb(parts, path, r < .02f ? 3 : sides, foot ? TreeParts.Limb.Foot : TreeParts.Limb.Branch);
            }
        }

        // Roots that show before they go under.
        void Roots(TreeParts parts, TreeDice dice)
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
                Limb(parts, path, 6, TreeParts.Limb.Root);
            }
        }

        public TreeParts Near(ulong seed)
        {
            var parts = new TreeParts();
            foreach (var s in Sprays) parts.Add(s);
            Timbers(parts, .013f, 16, 4, .012f, 1.1f);
            if (habit.Flare > 0) Roots(parts, new TreeDice(Rules.Stream(seed, 0x524f4f54)));
            return parts;
        }

        // Sprays that hang together become one bough. Those on the outside are
        // crossed with a second. A bough deep in the crown is seen through gaps
        // only: one card is enough for it, and the deepest need none.
        void Boughs(TreeParts parts, float room, float hidden, float crossed)
        {
            if (habit.Fronds > 0) { foreach (var s in Sprays) parts.Add(s); return; }
            var groups = new Dictionary<(int, int, int), int>();
            var sums = new List<(V At, V Along, V Face, float Sky, int N, V Low, V High)>();
            foreach (var s in Sprays)
            {
                V m = Middle(s);
                var key = ((int)MathF.Floor(m.X / room), (int)MathF.Floor(m.Y / room * 1.2f), (int)MathF.Floor(m.Z / room));
                if (!groups.TryGetValue(key, out int g)) { groups.Add(key, g = sums.Count); sums.Add((default, default, default, 0, 0, m, m)); }
                var t = sums[g];
                sums[g] = (t.At + m, t.Along + s.Along, t.Face + s.Face, t.Sky + s.Sky, t.N + 1, V.Min(t.Low, m), V.Max(t.High, m));
            }
            var all = new List<(TreeSpray Bough, int Order)>();
            foreach (var t in sums)
            {
                float sky = t.Sky / t.N;
                if (sky <= hidden) continue;
                V at = t.At / t.N, out_ = V.Normalize(new V(at.X, .12f + (at.Y - habit.Height * .6f) * .12f, at.Z) + new V(1e-3f));
                V along = V.Normalize(t.Along / t.N * .5f + out_), face = t.Face + V.UnitY * (.3f * t.N);
                face -= along * V.Dot(face, along);
                float size = MathF.Max(room * .72f, (t.High - t.Low).Length() * .62f + habit.Card * .72f) * MathF.Min(1, .62f + .1f * t.N);
                all.Add((new TreeSpray { Root = at, Along = along, Face = V.Normalize(face), Size = size, Sky = sky, Out = Out(at), Cell = ~habit.Leaf }, all.Count));
            }
            all.Sort((a, b) => a.Bough.Sky != b.Bough.Sky ? b.Bough.Sky.CompareTo(a.Bough.Sky) : a.Order.CompareTo(b.Order));
            foreach (var (bough, _) in all) { parts.Add(bough); if (bough.Sky > crossed) parts.Crossed++; }
        }

        public TreeParts Middle()
        {
            var parts = new TreeParts();
            Boughs(parts, habit.Card * 1.5f, .20f, .40f);
            Timbers(parts, .035f, 8, 3, .05f, 2.6f);
            return parts;
        }

        public TreeParts Far()
        {
            var parts = new TreeParts();
            Boughs(parts, habit.Card * 3, .22f, .48f);
            Timbers(parts, .085f, 5, 3, .2f, 5);
            return parts;
        }
    }
}
