using System;
using System.Collections.Generic;
using Labyrinth.Contracts;
using V = System.Numerics.Vector3;

namespace Labyrinth.Rendering
{
    // One corner of a tree seen from afar: a flat plate that turns to the eye.
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential, Pack = 4)]
    internal struct PlateCorner
    {
        public float X, Y, Z, Size;           // root and scale
        public byte Side, Rise, Form, Draw;   // corner of the plate, build, bearing
        public ushort Wide, Tall;             // half width and top of the build, shares of 32 m
        public const int Bytes = 24;
    }

    // Everything needed to draw the trees of one island. Built once behind
    // the loading screen, a step at a time.
    internal sealed class Forest
    {
        public const int Views = 8, Cell = 128, Sheet = 2048;
        public const int Rooms = Sheet / Cell * (Sheet / Cell) / Views;     // builds that fit the far sheet
        // Metres at which one level hands over to the next, and how long that takes.
        public const float Close = 15, Mid = 46, Far = 128, Blend = .14f;

        public sealed class Build
        {
            public int Index, Room;
            public TreeHabit Habit;
            public TreeShape[] Levels;     // near, middle, far
            public float Wide, Tall, Low;  // half width and height range of the plate
        }

        public readonly Woods Woods;
        public readonly LeafSheet Leaves = new LeafSheet();
        public readonly List<Build> Builds = new List<Build>();
        readonly Build[] byIndex = new Build[TreeSpecies.Count];
        public readonly byte[] PlateLight = new byte[Sheet * Sheet * 4], PlateLie = new byte[Sheet * Sheet * 4];
        public float[] Heights;            // ground under each trunk

        public Forest(Woods woods) => Woods = woods;
        public Build Of(in Trunk t) => byIndex[TreeSpecies.Index(t)];

        public IEnumerable<int> Prepare()
        {
            var used = new bool[TreeSpecies.Count];
            for (int i = 0; i < Woods.Count; i++) used[TreeSpecies.Index(Woods[i])] = true;
            var leaves = new bool[Labyrinth.Rendering.Leaves.Boughs];
            for (int i = 0; i < used.Length; i++) if (used[i]) leaves[TreeSpecies.Habit(i).Leaf] = true;
            for (int s = 0; s < leaves.Length; s++)
            {
                if (!leaves[s]) continue;
                Leaves.Paint(s);
                yield return s;
                Bough(s);
                yield return s;
            }
            for (int i = 0; i < used.Length; i++)
            {
                if (!used[i] || Builds.Count >= Rooms) continue;
                var build = Grow(i);
                build.Room = Builds.Count;
                Builds.Add(build); byIndex[i] = build;
                yield return i;
                Plates(build);
                yield return i;
            }
            LeafSheet.Bleed(PlateLight, PlateLie, Sheet);
        }

        public static Build Grow(int index)
        {
            var habit = TreeSpecies.Habit(index);
            ulong seed = Rules.Stream(0x54524545, (ulong)index);
            var wood = TreeWood.Grow(habit, seed);
            var carver = new TreeCarver(wood, seed);
            var b = new Build { Index = index, Habit = habit, Levels = new[] { carver.Near(seed), carver.Middle(), carver.Far() } };
            float wide = 0, tall = 0;
            foreach (var c in b.Levels[1].Corners) { V p = c.Position; wide = MathF.Max(wide, MathF.Sqrt(p.X * p.X + p.Z * p.Z)); tall = MathF.Max(tall, p.Y); }
            b.Wide = wide * 1.02f; b.Tall = tall * 1.01f; b.Low = -.3f;
            return b;
        }

        // A bough of a species, seen from above, made of its own sprays.
        void Bough(int leaf)
        {
            var shape = new TreeShape();
            var dice = new TreeDice(Rules.Stream(0x424f5547, (ulong)leaf));
            V at = new V(0, 0, 0), way = V.UnitY;
            void Spray(V root, V along, float size, float sky)
            {
                V face = V.Normalize(V.UnitZ * -1 + dice.Ball() * .55f);
                along = V.Normalize(along - face * V.Dot(along, face));
                V side = V.Normalize(V.Cross(along, face)) * (size * .5f);
                int first = shape.Corners.Count;
                for (int k = 0; k < 4; k++)
                    shape.Corners.Add(new TreeCorner(root + side * ((k & 1) * 2 - 1) + along * (size * (k >> 1)), face, 0, leaf + 1, sky, 0, 0, 0, k & 1, k >> 1));
                foreach (int k in new[] { 0, 1, 3, 0, 3, 2 }) shape.Faces.Add(first + k);
            }
            void Twig(V a, V b, float r)
            {
                V side = V.Normalize(V.Cross(b - a, V.UnitZ)) * r;
                int first = shape.Corners.Count;
                foreach (V p in new[] { a - side, a + side, b - side, b + side }) shape.Corners.Add(new TreeCorner(p, -V.UnitZ, 0, 0, .6f, 0, 0, 6, 0, 0));
                foreach (int k in new[] { 0, 1, 3, 0, 3, 2 }) shape.Faces.Add(first + k);
            }
            bool frond = leaf == Labyrinth.Rendering.Leaves.Palm;
            if (frond) { Leaves.Light[leaf + 8] = Leaves.Light[leaf]; Leaves.Lie[leaf + 8] = Leaves.Lie[leaf]; return; }
            float card = leaf == Labyrinth.Rendering.Leaves.Fir ? .50f : .37f;
            for (int k = 0; k < 7; k++)
            {
                V next = at + way * .115f;
                Twig(at, next, .008f - .0007f * k);
                at = next; way = V.Normalize(way + new V(dice.Even(), 0, 0) * .15f);
                for (int hand = -1; hand <= 1; hand += 2)
                {
                    float open = k == 6 ? .35f : dice.Span(.8f, 1.15f), run = (.31f - .03f * k) * dice.Span(.75f, 1.1f);
                    V w = V.Normalize(way * MathF.Cos(open) + V.UnitX * (hand * MathF.Sin(open)));
                    V end = at + w * run + V.UnitZ * (dice.Even() * .1f);
                    Twig(at, end, .005f);
                    for (int j = 0; j < 3; j++)
                        Spray(V.Lerp(at, end, .3f + .3f * j) + V.UnitZ * (dice.Even() * .14f + .04f), V.Normalize(w + dice.Ball() * .7f), card * dice.Span(.7f, 1.05f), .55f + .45f * dice.Next());
                }
            }
            for (int j = 0; j < 3; j++) Spray(at, V.Normalize(way + dice.Ball() * .5f), card, 1);
            // Keep every leaf inside the slice.
            float left = 0, top = 0;
            foreach (var c in shape.Corners) { left = MathF.Max(left, MathF.Abs(c.Position.X)); top = MathF.Max(top, c.Position.Y); }
            var plate = new TreePlate(Leaves, LeafSheet.Size * 2, LeafSheet.Size * 2);
            plate.Draw(shape, V.UnitX, V.UnitY, V.UnitZ, new V(0, top * .47f, 0), left * .94f, top * .47f);
            var light = new byte[LeafSheet.Size * LeafSheet.Size * 4]; var lie = new byte[light.Length];
            plate.Into(light, lie, LeafSheet.Size, 0, 0, LeafSheet.Size, LeafSheet.Size, V.UnitX, V.UnitY, .35f);
            LeafSheet.Bleed(light, lie, LeafSheet.Size);
            Leaves.Light[leaf + 8] = light; Leaves.Lie[leaf + 8] = lie;
        }

        void Plates(Build b)
        {
            var plate = new TreePlate(Leaves, Cell * 4, Cell * 4);
            for (int view = 0; view < Views; view++)
            {
                float a = view * (6.2831853f / Views);
                V ahead = new V(-MathF.Sin(a), 0, -MathF.Cos(a)), right = new V(ahead.Z, 0, -ahead.X);
                float half = (b.Tall - b.Low) * .5f;
                plate.Draw(b.Levels[1], right, V.UnitY, ahead, new V(0, b.Low + half, 0), b.Wide, half);
                int cell = b.Room * Views + view, across = Sheet / Cell;
                plate.Into(PlateLight, PlateLie, Sheet, cell % across * Cell, cell / across * Cell, Cell, Cell, right, V.UnitY, 0);
            }
        }

        // The far sheet with its small copies.
        public (byte[], byte[]) Levelled(out int levels)
        {
            levels = 6;
            var light = new List<byte>(); var lie = new List<byte>();
            byte[] a = PlateLight, b = PlateLie;
            for (int m = 0, n = Sheet; m < levels; m++, n /= 2)
            {
                light.AddRange(a); lie.AddRange(b);
                if (m + 1 == levels) break;
                a = LeafSheet.Shrink(a, n, true, .9f, Cell >> m + 1); b = LeafSheet.Shrink(b, n, false, 0);
            }
            return (light.ToArray(), lie.ToArray());
        }

        static ushort Share(float metres) => (ushort)(Rules.Clamp(metres / 32, 0, 1) * 65535 + .5f);

        public float Scale(in Trunk t) => t.Height / Of(t).Habit.Height;

        public void Settle(Func<Point, float> ground)
        {
            Heights = new float[Woods.Count];
            for (int i = 0; i < Heights.Length; i++)
            {
                // Stand on the lowest side of the bole so no root hangs in the air.
                var t = Woods[i];
                float r = t.Radius * 1.2f, low = ground(t.At);
                for (int k = 0; k < 4; k++) low = MathF.Min(low, ground(t.At + new Point(k == 0 ? r : k == 1 ? -r : 0, k == 2 ? r : k == 3 ? -r : 0)));
                Heights[i] = low - .04f;
            }
        }

        public PlateCorner[] Plates(out int[] faces)
        {
            var all = new PlateCorner[Woods.Count * 4];
            faces = new int[Woods.Count * 6];
            for (int i = 0; i < Woods.Count; i++)
            {
                var t = Woods[i];
                for (int k = 0; k < 4; k++)
                    all[4 * i + k] = new PlateCorner { X = t.At.X, Y = Heights[i], Z = t.At.Z, Size = Scale(t), Side = (byte)(k & 1), Rise = (byte)(k >> 1), Form = (byte)Of(t).Room, Draw = t.Turn, Wide = Share(Of(t).Wide), Tall = Share(Of(t).Tall) };
                int f = 6 * i, v = 4 * i;
                faces[f] = v; faces[f + 1] = v + 1; faces[f + 2] = v + 3; faces[f + 3] = v; faces[f + 4] = v + 3; faces[f + 5] = v + 2;
            }
            return all;
        }
    }
}
