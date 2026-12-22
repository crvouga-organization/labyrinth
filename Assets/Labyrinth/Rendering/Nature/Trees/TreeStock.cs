using System;
using System.Collections.Generic;
using Labyrinth.Contracts;
using V = System.Numerics.Vector3;

namespace Labyrinth.Rendering
{
    // The builds every wood is made of, with their boughs and their pictures
    // from afar. The same on every island, so one set lasts for a session.
    internal sealed class TreeStock
    {
        public const int Views = 8, Cell = 128, Sheet = 2048, Levels = 6;

        public sealed class Build
        {
            public int Index;
            public TreeHabit Habit;
            public TreeShape[] Levels;     // near, middle, far. Let go once a graphics card has them
            public int[] Triangles;
            public float[] Cards;          // square metres of leaf card
            public float Wide, Tall, Low;  // half width and height range of the plate
        }

        public readonly LeafSheet Boughs = new LeafSheet(TreeLeaf.Sheet), Plate = new LeafSheet(Sheet);
        readonly Func<int, (byte[] Light, byte[] Lie)> painted;
        readonly Dictionary<(int, int), (float, float, float[], float[])> outlines = new Dictionary<(int, int), (float, float, float[], float[])>();
        readonly LeafSheet[] pages = new LeafSheet[Leaves.Pages.Length];
        readonly Build[] builds = new Build[TreeSpecies.Count];
        public bool Leafed { get; private set; }

        // Painted gives the coded pictures of a leaf page by its place in
        // Leaves.Pages.
        public TreeStock(Func<int, (byte[], byte[])> painted) => this.painted = painted;
        LeafSheet Of(int slice) => slice >= TreeLeaf.Bough ? Boughs : pages[slice];

        (float, float, float[], float[]) Trim(int cell, int cuts)
        {
            if (outlines.TryGetValue((cell, cuts), out var known)) return known;
            var (slice, u0, v0, u1, v1) = TreeCarver.Patch(cell);
            known = Of(slice - 1).Outline(u0, v0, u1, v1, cuts);
            outlines.Add((cell, cuts), known);
            return known;
        }
        public Build this[int index] => builds[index];

        // Each step is short enough for a loading page. Gives the index of a
        // build when it is done, otherwise less than zero.
        public IEnumerable<int> Prepare(IReadOnlyList<int> wanted)
        {
            if (!Leafed)
            {
                for (int s = 0; s < TreeLeaf.Count; s++)
                {
                    int page = TreeLeaf.Page(s);
                    if (pages[page] == null)
                    {
                        var (light, lie) = painted(page);
                        var sheet = new LeafSheet(256);
                        foreach (bool _ in LeafSheet.Read(light, lie, sheet)) yield return -1;
                        pages[page] = sheet;
                    }
                    foreach (bool _ in Bough(s)) yield return -1;
                    for (int k = 0; k < TreeLeaf.Many(s); k++) Trim(TreeLeaf.Pick(s, (k + .5f) / TreeLeaf.Many(s)), 2);
                    Trim(~s, 1);
                    yield return -1;
                }
                Array.Clear(pages, 0, pages.Length);
                Leafed = true;
            }
            foreach (int i in wanted)
            {
                if (builds[i] != null) continue;
                var b = new Build { Index = i, Habit = TreeSpecies.Habit(i), Levels = new[] { new TreeShape(), new TreeShape(), new TreeShape() } };
                foreach (bool _ in Carve(b, Trim)) yield return -1;
                float wide = 0, tall = 0;
                foreach (var c in b.Levels[1].Corners) { V p = c.Position; wide = MathF.Max(wide, MathF.Sqrt(p.X * p.X + p.Z * p.Z)); tall = MathF.Max(tall, p.Y); }
                b.Wide = wide * 1.02f; b.Tall = tall * 1.01f; b.Low = -.3f;
                b.Triangles = new[] { b.Levels[0].Triangles, b.Levels[1].Triangles, b.Levels[2].Triangles };
                b.Cards = new[] { b.Levels[0].Cards(), b.Levels[1].Cards(), b.Levels[2].Cards() };
                yield return -1;
                foreach (bool _ in Plates(b)) yield return -1;
                builds[i] = b;
                yield return i;
            }
        }

        // The wood of a build and its three levels.
        internal static IEnumerable<bool> Carve(Build b, TreeCarver.Trim trim)
        {
            ulong seed = Rules.Stream(0x54524545, (ulong)b.Index);
            var wood = new TreeWood(b.Habit);
            foreach (bool _ in wood.Grow(seed)) yield return false;
            var carver = new TreeCarver(wood, seed, trim);
            foreach (bool _ in carver.Settle()) yield return false;
            foreach (bool _ in carver.Near(b.Levels[0], seed)) yield return false;
            foreach (bool _ in carver.Middle(b.Levels[1])) yield return false;
            foreach (bool _ in carver.Far(b.Levels[2])) yield return false;
        }

        // A bough of a species, seen from above, made of its own sprays.
        IEnumerable<bool> Bough(int leaf)
        {
            var shape = new TreeShape();
            var dice = new TreeDice(Rules.Stream(0x424f5547, (ulong)leaf));
            V at = default, way = V.UnitY;
            void Quad(V a, V b, V c, V d, V n, int slice, float sky, float u0, float v0, float u1, float v1)
            {
                int first = shape.Corners.Count;
                shape.Corners.Add(new TreeCorner(a, n, 0, slice, sky, 0, 0, 6, u0, v0)); shape.Corners.Add(new TreeCorner(b, n, 0, slice, sky, 0, 0, 6, u1, v0));
                shape.Corners.Add(new TreeCorner(c, n, 0, slice, sky, 0, 0, 6, u0, v1)); shape.Corners.Add(new TreeCorner(d, n, 0, slice, sky, 0, 0, 6, u1, v1));
                shape.Faces.Add(first); shape.Faces.Add(first + 1); shape.Faces.Add(first + 3);
                shape.Faces.Add(first); shape.Faces.Add(first + 3); shape.Faces.Add(first + 2);
            }
            void Spray(V root, V along, float size, float sky)
            {
                V face = V.Normalize(-V.UnitZ + dice.Ball() * .55f);
                along = V.Normalize(along - face * V.Dot(along, face));
                V side = V.Normalize(V.Cross(along, face)) * (size * .5f), up = along * size;
                ref readonly var c = ref Leaves.At(TreeLeaf.Pick(leaf, dice.Next()));
                Quad(root - side, root + side, root - side + up, root + side + up, face, c.Slice + 1, sky, c.U0, c.V0, c.U1, c.V1);
            }
            void Twig(V a, V b, float r)
            {
                V side = V.Normalize(V.Cross(b - a, V.UnitZ)) * r;
                Quad(a - side, a + side, b - side, b + side, -V.UnitZ, 0, .6f, 0, 0, 0, 0);
            }
            if (leaf == TreeLeaf.Palm)
            {
                var c = Leaves.At(TreeLeaf.Pick(leaf, 0));
                Quad(new V(-1, 0, 0), new V(1, 0, 0), new V(-1, 2, 0), new V(1, 2, 0), -V.UnitZ, c.Slice + 1, 1, c.U0, c.V0, c.U1, c.V1);
            }
            else
            {
                // Side twigs carry sprays from their foot on, with sky between.
                bool fir = leaf == TreeLeaf.Fir;
                float card = fir ? .36f : leaf == TreeLeaf.Pine ? .30f : .25f;
                for (int k = 0; k < 9; k++)
                {
                    V next = at + way * .092f;
                    Twig(at, next, .008f - .0006f * k);
                    at = next; way = V.Normalize(way + new V(dice.Even(), 0, 0) * .22f);
                    for (int hand = -1; hand <= 1; hand += 2)
                    {
                        float open = k == 8 ? .4f : dice.Span(.7f, 1.2f), run = (.40f - .034f * k) * dice.Span(.55f, 1.15f);
                        V w = V.Normalize(way * MathF.Cos(open) + V.UnitX * (hand * MathF.Sin(open)));
                        V end = at + w * run + V.UnitZ * (dice.Even() * .1f);
                        Twig(at, end, .004f);
                        int many = Math.Max(2, (int)(run / (fir ? .10f : .085f)));
                        for (int j = 0; j < many; j++)
                        {
                            float side = (j & 1) == 0 ? 1 : -1, t = (j + .3f * dice.Next()) / many;
                            V out_ = V.Normalize(w + V.Cross(w, V.UnitZ) * (side * dice.Span(.3f, 1.1f)) + V.UnitZ * (dice.Even() * .5f));
                            Spray(V.Lerp(at, end, t) + V.UnitZ * (dice.Even() * .10f + .03f), out_, card * dice.Span(.7f, 1.1f), .5f + .5f * dice.Next());
                        }
                        Spray(end, V.Normalize(w + dice.Ball() * .3f), card * dice.Span(.7f, 1), 1);
                    }
                }
                Spray(at, way, card, 1);
            }
            // Keep every leaf inside the cell.
            float left = 0, top = 0;
            foreach (var c in shape.Corners) { left = MathF.Max(left, MathF.Abs(c.Position.X)); top = MathF.Max(top, c.Position.Y); }
            float trim = leaf == TreeLeaf.Palm ? 1 : .94f;
            var plate = new TreePlate(Of, TreeLeaf.Cell * 2, TreeLeaf.Cell * 2);
            foreach (bool _ in plate.Draw(shape, V.UnitX, V.UnitY, V.UnitZ, new V(0, top * .5f * trim, 0), left * trim, top * .5f * trim, false)) yield return false;
            plate.Into(Boughs, (leaf & 3) * TreeLeaf.Cell, (leaf >> 2) * TreeLeaf.Cell, TreeLeaf.Cell, TreeLeaf.Cell, V.UnitX, V.UnitY, .35f, leaf == TreeLeaf.Pine || leaf == TreeLeaf.Fir ? 1 : 0);
            yield return false;
            Boughs.Bleed((leaf & 3) * TreeLeaf.Cell, (leaf >> 2) * TreeLeaf.Cell, TreeLeaf.Cell);
        }

        IEnumerable<bool> Plates(Build b)
        {
            var plate = new TreePlate(Of, Cell * 2, Cell * 2);
            for (int view = 0; view < Views; view++)
            {
                float a = view * (6.2831853f / Views);
                V ahead = new V(-MathF.Sin(a), 0, -MathF.Cos(a)), right = new V(ahead.Z, 0, -ahead.X);
                float half = (b.Tall - b.Low) * .5f;
                foreach (bool _ in plate.Draw(b.Levels[2], right, V.UnitY, ahead, new V(0, b.Low + half, 0), b.Wide, half, true)) yield return false;
                int cell = b.Index * Views + view, across = Sheet / Cell;
                plate.Into(Plate, cell % across * Cell, cell / across * Cell, Cell, Cell, right, V.UnitY, 0, 1);
                Plate.Bleed(cell % across * Cell, cell / across * Cell, Cell);
                yield return false;
            }
        }
    }
}
