using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Labyrinth.Art;
using Labyrinth.Contracts;
using Labyrinth.Materials;
using Labyrinth.Rendering;
using V = System.Numerics.Vector3;

namespace Labyrinth.Baking
{
    // Grows every build a wood can be made of, paints its boughs from the leaf
    // pages and its picture from eight sides, and writes what the game loads.
    internal sealed class TreeNursery
    {
        internal readonly LeafSheet Boughs = new LeafSheet(TreeLeaf.Sheet), Plates = new LeafSheet(TreeStock.Sheet);
        internal readonly TreeStock Stock;
        readonly LeafSheet[] pages = new LeafSheet[Leaves.Pages.Length];
        readonly List<int[]> runs = new List<int[]>();

        LeafSheet Of(int slice) => slice >= TreeLeaf.Bough ? Boughs : pages[slice];

        internal static IngredientFamily Grow()
        {
            var foliage = Slices.Foliage().Surfaces;
            var made = new TreeNursery(page => foliage[page]);
            return new IngredientFamily(surfaces: new[]
            {
                Coded("boughs", made.Boughs, TreeLeaf.Cell, 0),
                Coded("plates", made.Plates, TreeStock.Cell, 1)
            }, runs: Pack(made.runs));
        }

        TreeNursery(Func<int, IngredientSurface> painted)
        {
            var outlines = new List<int>();
            void Outline(int cell, int cuts)
            {
                var (slice, u0, v0, u1, v1) = TreeLeaf.Patch(cell);
                var (from, to, left, right) = Of(slice - 1).Outline(u0, v0, u1, v1, cuts);
                // Never inside the leaf that was measured.
                int Low(float v) => (int)MathF.Floor(v * TreeStock.Share);
                int High(float v) => (int)MathF.Ceiling(v * TreeStock.Share);
                outlines.Add(cell); outlines.Add(cuts); outlines.Add(Low(from)); outlines.Add(High(to));
                foreach (float x in left) outlines.Add(Low(x));
                foreach (float x in right) outlines.Add(High(x));
            }
            for (int s = 0; s < TreeLeaf.Count; s++)
            {
                int page = TreeLeaf.Page(s);
                pages[page] ??= LeafSheet.Read(painted(page), 256);
                Bough(s);
                for (int k = 0; k < TreeLeaf.Many(s); k++) Outline(TreeLeaf.Pick(s, (k + .5f) / TreeLeaf.Many(s)), 2);
                Outline(~s, 1);
            }
            var levels = new TreeParts[TreeSpecies.Count, 3];
            Parallel.For(0, TreeSpecies.Count, new ParallelOptions { MaxDegreeOfParallelism = 4 }, i =>
            {
                ulong seed = Rules.Stream(0x54524545, (ulong)i);
                var wood = new TreeWood(TreeSpecies.Habit(i));
                wood.Grow(seed);
                var carver = new TreeCarver(wood, seed);
                carver.Settle();
                levels[i, 0] = carver.Near(seed); levels[i, 1] = carver.Middle(); levels[i, 2] = carver.Far();
            });
            var facts = new int[TreeSpecies.Count * TreeStock.Facts];
            runs.Add(outlines.ToArray()); runs.Add(facts);
            for (int i = 0; i < TreeSpecies.Count; i++)
                for (int l = 0; l < 3; l++)
                {
                    for (int c = 0; c < TreeParts.Columns; c++) runs.Add(levels[i, l][c]);
                    facts[i * TreeStock.Facts + 3 + l] = levels[i, l].Crossed;
                }
            // From here on only what the game will read counts.
            for (int pass = 0; pass < 2; pass++)
            {
                var stock = new TreeStock(run => runs[run]);
                foreach (int _ in stock.Prepare(Enumerable.Range(0, TreeSpecies.Count).ToArray())) { }
                if (pass == 1) { Stock = stock; break; }
                for (int i = 0; i < TreeSpecies.Count; i++)
                {
                    float wide = 0, tall = 0;
                    // A snag keeps its longest limb only where it is seen from near.
                    foreach (var c in stock[i].Levels.SelectMany(l => l.Corners)) { V p = c.Position; wide = MathF.Max(wide, MathF.Sqrt(p.X * p.X + p.Z * p.Z)); tall = MathF.Max(tall, p.Y); }
                    facts[i * TreeStock.Facts] = (int)(wide * 1020); facts[i * TreeStock.Facts + 1] = (int)(tall * 1010); facts[i * TreeStock.Facts + 2] = -300;
                }
            }
            Parallel.For(0, TreeSpecies.Count, new ParallelOptions { MaxDegreeOfParallelism = 4 }, i => Plate(Stock[i]));
            Tear();
        }

        // Sprays lose leaves here and there, and the sky comes through. The
        // small patches of the walls are about as fine as a leaf. Far trees
        // are painted by now: a plate has no second spray behind the first. The
        // frond of a palm is a single leaf and stays whole.
        void Tear()
        {
            const int n = Macro.Size;
            byte[] marks = Macro.Draw().marks;
            float Mark(int x, int y) => marks[4 * ((y % n + n) % n * n + (x % n + n) % n) + 3] / 255f;
            for (int i = 0; i < Boughs.Size * Boughs.Size; i++)
            {
                if (i / Boughs.Size / TreeLeaf.Cell * 4 + i % Boughs.Size / TreeLeaf.Cell == TreeLeaf.Palm) continue;
                float x = (i % Boughs.Size + .5f) / Boughs.Size * 1.3f * n - .5f, y = (i / Boughs.Size + .5f) / Boughs.Size * 1.3f * n - .5f;
                int a = (int)MathF.Floor(x), b = (int)MathF.Floor(y);
                float u = x - a, v = y - b;
                float mark = (Mark(a, b) * (1 - u) + Mark(a + 1, b) * u) * (1 - v) + (Mark(a, b + 1) * (1 - u) + Mark(a + 1, b + 1) * u) * v;
                ref byte cover = ref Boughs.Light[4 * i + 3];
                cover = (byte)MathF.Max(0, cover - 191 * Rules.Clamp((mark - .57f) * 5, 0, 1));
            }
        }

        static byte[] Pack(List<int[]> runs)
        {
            var packed = new byte[runs.Count][];
            Parallel.For(0, packed.Length, new ParallelOptions { MaxDegreeOfParallelism = 4 }, i =>
            {
                using var one = new MemoryStream();
                using var into = new BinaryWriter(one);
                if (runs[i].Length > 0) Packing.Write(into, runs[i]);
                packed[i] = one.ToArray();
            });
            using var buffer = new MemoryStream();
            using var output = new BinaryWriter(buffer);
            output.Write(runs.Count);
            for (int i = 0; i < packed.Length; i++) { output.Write(runs[i].Length); output.Write(packed[i].Length); }
            foreach (var bytes in packed) output.Write(bytes);
            return buffer.ToArray();
        }

        // Colour and cover to a few parts in 255, the way the leaves face to
        // rather more. Coarse keeps the second picture smaller by so many levels.
        static IngredientSurface Coded(string name, LeafSheet sheet, int cell, int coarse)
        {
            int depth = 1;
            while (1 << (depth - 1) < sheet.Size) depth++;
            byte[][] light = new byte[depth][], lie = new byte[depth][];
            sheet.Shrink(depth, cell, light, lie);
            var colour = new[] { new SurfaceGrade(8), new SurfaceGrade(13, 1.6f), new SurfaceGrade(13, 1.6f), new SurfaceGrade(14, 1.3f, grain: 0) };
            var facing = new[] { new SurfaceGrade(16, 1.6f), new SurfaceGrade(16, 1.6f), new SurfaceGrade(24, 2), new SurfaceGrade(16, 1.6f) };
            double r = 0, g = 0, b = 0, sum = 0;
            foreach (int i in Enumerable.Range(0, sheet.Size * sheet.Size))
            {
                float a = light[0][4 * i + 3];
                r += a * MathF.Pow(light[0][4 * i] / 255f, 2.2f); g += a * MathF.Pow(light[0][4 * i + 1] / 255f, 2.2f); b += a * MathF.Pow(light[0][4 * i + 2] / 255f, 2.2f); sum += a;
            }
            return new IngredientSurface(name, 0, new V((float)(r / sum), (float)(g / sum), (float)(b / sum)),
                SurfaceWriter.Write(light, sheet.Size, true, colour, 1, light),
                SurfaceWriter.Write(lie.Skip(coarse).ToArray(), sheet.Size >> coarse, false, facing, 1, light.Skip(coarse).ToArray()));
        }

        // A bough of a species, seen from above, made of its own sprays.
        void Bough(int leaf)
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
            plate.Draw(shape, V.UnitX, V.UnitY, V.UnitZ, new V(0, top * .5f * trim, 0), left * trim, top * .5f * trim, false);
            plate.Overlap(left * trim / TreeLeaf.Cell);
            plate.Into(Boughs, (leaf & 3) * TreeLeaf.Cell, (leaf >> 2) * TreeLeaf.Cell, TreeLeaf.Cell, TreeLeaf.Cell, V.UnitX, V.UnitY, .35f, leaf == TreeLeaf.Pine || leaf == TreeLeaf.Fir ? 1 : 0);
            Boughs.Bleed((leaf & 3) * TreeLeaf.Cell, (leaf >> 2) * TreeLeaf.Cell, TreeLeaf.Cell);
        }

        void Plate(TreeStock.Build b)
        {
            var plate = new TreePlate(Of, TreeStock.Cell * 2, TreeStock.Cell * 2);
            for (int view = 0; view < TreeStock.Views; view++)
            {
                float a = view * (6.2831853f / TreeStock.Views);
                V ahead = new V(-MathF.Sin(a), 0, -MathF.Cos(a)), right = new V(ahead.Z, 0, -ahead.X);
                float half = (b.Tall - b.Low) * .5f;
                plate.Draw(b.Levels[2], right, V.UnitY, ahead, new V(0, b.Low + half, 0), b.Wide, half, true);
                const int side = TreeStock.Cell, across = TreeStock.Sheet / side;
                int cell = b.Index * TreeStock.Views + view;
                plate.Into(Plates, cell % across * side, cell / across * side, side, side, right, V.UnitY, 0, 1);
                Plates.Bleed(cell % across * side, cell / across * side, side);
            }
        }
    }
}
