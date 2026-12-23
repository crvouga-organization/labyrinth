using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Labyrinth.Contracts;
using Labyrinth.Rendering;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // Old stone for the maze: solid pieces, the same for the same key, and
        // clad in the scan their dye asks for.
        static void CheckTrim()
        {
            static Fittings Cut(ulong key, Action<Fittings, ulong> make) { var f = new Fittings(); make(f, key); return f; }
            void Whole(string name, int most, float reach, Action<Fittings, ulong> make)
            {
                var one = Cut(41, make);
                for (int i = 0; i < one.Vertices.Count; i++)
                {
                    var v = one.Vertices[i];
                    Require(MathF.Abs(v.Normal.Length() - 1) < .001f && v.Position.Length() < reach, $"{name} has a bad corner {i}: {v.Position}, {v.Normal}");
                }
                Require(one.Vertices.SequenceEqual(Cut(41, make).Vertices) && one.Indices.SequenceEqual(Cut(41, make).Indices),
                        name + " changed between two cuts from one key");
                Require(!one.Vertices.SequenceEqual(Cut(42, make).Vertices), name + " ignores its key");
                Require(one.Indices.Count > 0 && one.Indices.Count <= 3 * most, $"{name} has {one.Indices.Count / 3} triangles");
                for (int i = 0; i < one.Indices.Count; i += 3)
                {
                    Vector3 a = one.Vertices[one.Indices[i]].Position, b = one.Vertices[one.Indices[i + 1]].Position, c = one.Vertices[one.Indices[i + 2]].Position;
                    var n = Vector3.Cross(b - a, c - a);
                    Require(n.LengthSquared() < 1e-12f || Vector3.Dot(n, one.Vertices[one.Indices[i]].Normal) > 0, name + " turns a face inside out");
                }
            }
            Whole("old block", 44, 2, (f, key) => f.OldBlock(default, 1.4f, .8f, .9f, Fittings.Limestone, key));
            Whole("broken top", 44 * 16, 9, (f, key) => f.BrokenTop(default, new Vector3(6, 0, 2), .9f, 1.1f, Fittings.Basalt, key));
            Whole("fallen stones", 44 * 9, 4, (f, key) => f.FallenStones(default, 2, 9, Fittings.Sandstone, key));
            Whole("root", 208, 4, (f, key) => f.Root(new Vector3(0, 2, 0), default, -Vector3.UnitZ, .06f, key));

            // Every face of a block looks away from its middle.
            var block = Cut(7, (f, key) => f.OldBlock(default, 1, 1, 1, Fittings.Limestone, key));
            var middle = new Vector3(0, .5f, 0);
            Require(block.Vertices.All(v => Vector3.Dot(v.Position - middle, v.Normal) > 0), "a block faces its own middle");

            static byte Of(int material, uint rgb, byte panel = 0) =>
                Finishes.Of(material, panel, false, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
            Require(Of(0, Fittings.Limestone) == Finishes.Strata + 1 && Of(0, Fittings.Basalt) == Finishes.Cliff + 1 &&
                    Of(1, 0x7b5b40) == Finishes.Planks + 1 && Of(1, 0x5f7f70) == Finishes.Paint + 1 && Of(2, 0x3b3e41) == Finishes.Iron + 1 &&
                    Of(Finishes.ShakeClad, 0x7b5b40) == Finishes.Shakes + 1 && Of(Finishes.ReedClad, 0xa9916b) == Finishes.Thatch + 1 &&
                    Of(Finishes.RopeClad, 0xa9916b) == Finishes.Cloth + 1 && Finishes.Family(Finishes.RopeClad) == 3 &&
                    Of(Finishes.SoilClad, 0x5c4a36) == Finishes.Soil + 1 && Finishes.Family(Finishes.SoilClad) == 0 &&
                    Finishes.Family(Finishes.SlateClad) == 0 && Finishes.Family(Finishes.ShakeClad) == 1, "a surface took another scan");
            // A leaning brace keeps its grain along itself.
            for (int i = 1; i < 16; i++)
            {
                float lean = i * MathF.PI / 16;
                Vector3 along = new Vector3(MathF.Sin(lean), MathF.Cos(lean), 0), across = new Vector3(along.Y, -along.X, 0) * .1f;
                byte kind = MathF.Abs(along.Y) > MathF.Abs(along.X) ? DistrictPanels.CrossGrain : DistrictPanels.Timber;
                byte cut = Finishes.Cut(Vector3.UnitZ, across, along * 2, kind);
                int turn = cut >> 3;
                float angle = (turn > 15 ? turn - 32 : turn) * MathF.PI / 32 + (kind == DistrictPanels.Timber ? MathF.PI / 2 : 0);
                Finishes.Frame(Vector3.UnitZ, out var side, out var rise);
                var grain = rise * MathF.Cos(angle) + side * MathF.Sin(angle);
                Require(MathF.Abs(Vector3.Dot(grain, along)) > .995f, $"grain leaves a brace at {i}/16 of a turn");
            }
            LeafCells();
        }

        // The fragment shader works out a cell from its number. Work it out the
        // same way here, and it has to land on the cell the page was painted by.
        static void LeafCells()
        {
            var seen = new HashSet<byte>();
            for (int i = 0; i < Leaves.Count; i++)
            {
                var cell = Leaves.At(i);
                if (Leaves.Tiles(cell.Slice)) continue;    // no card, a surface of its own
                byte code = LeafCards.Code(cell);
                Require(code != 0 && seen.Add(code), cell.Name + " shares its number");
                int k = code - 1 & 7, sheet = code - 1 >> 3;
                float x = (k & 1) * .5f, y = (k >> 1) * .5f, wide = .5f, high = .5f;
                if (sheet == 4 || sheet == 5 || sheet == 8)
                {
                    x = k * .25f; y = 0; high = 1;
                    if (sheet == 4 ? k < 2 : sheet == 8 && k > 0) wide = .25f;
                }
                if (sheet == 10) { x = (k & 3) * .25f; y = (k >> 2) * .5f; wide = .25f; }
                Require(sheet == cell.Slice && x == cell.U0 && y == cell.V0 && x + wide == cell.U1 && y + high == cell.V1,
                    cell.Name + " is read from another cell");
            }
            Require(LeafCards.Ivy[0] == 49 && LeafCards.Hedge[0] == 51 && LeafCards.Hedge[1] == 52, "the shader knows ivy and box by number");
            // All four corners of a card agree, whichever sort of growth it is.
            for (int card = 0; card < 64; card++)
                for (int sort = 0; sort < 4; sort++)
                    for (int corner = 1; corner < 4; corner++)
                        Require(LeafCards.Of((byte)(sort * 4 + 1), true, card) == LeafCards.Of((byte)(sort * 4 + 1 + corner), true, card), "a card shows two leaves");
        }
    }
}
