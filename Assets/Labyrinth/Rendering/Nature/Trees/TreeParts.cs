using System;
using System.Collections.Generic;
using Labyrinth.Contracts;
using V = System.Numerics.Vector3;

namespace Labyrinth.Rendering
{
    // A spray of leaves, a bough of them or a long leaf.
    internal struct TreeSpray
    {
        public V Root, Along, Face, Out;       // Out leaves the crown the shortest way
        public float Size, Phase, Sky;
        public int Cell;                       // on the painted pages, below zero one of the boughs
    }

    internal struct TreeRing
    {
        public V At;
        public float R, Sky;
        public TreeRing(V at, float r, float sky) { At = at; R = r; Sky = sky; }
    }

    // The narrowest card that holds the leaves of a cell: rows from the foot
    // to the tip as shares of its height and half its width.
    internal struct TreeOutline
    {
        public float From, To;
        public float[] Left, Right;
    }

    // One level of a build in whole numbers. The workshop grows the tree and
    // writes them, the game turns them into triangles. Both see the same tree,
    // because the workshop reads its own numbers back before it goes on.
    internal sealed class TreeParts
    {
        public const int Near = 0, Middle = 1, Far = 2, Columns = 18;
        public enum Limb { Branch, Foot, Root }
        const float Place = 512, Girth = 2048, Extent = 128, Turns = 6.2831853f / 256;
        const int Way = 127, Lean = 31;

        // Sprays: root, along, turn of the card, size, sky, way out, cell.
        // Then rings: place, radius, sky. Then limbs: what, sides, rings.
        readonly List<int>[] columns = new List<int>[Columns];
        public int Crossed;                    // so many boughs have a second card
        public int Sprays => columns[0].Count;
        public int Rings => columns[10].Count;
        public int Limbs => columns[15].Count;

        public TreeParts() { for (int c = 0; c < Columns; c++) columns[c] = new List<int>(); }

        public TreeParts(Func<int, int[]> read, int crossed)
        {
            Crossed = crossed;
            for (int c = 0; c < Columns; c++) columns[c] = new List<int>(read(c));
            int rings = 0;
            foreach (int many in columns[17]) rings += many;
            for (int c = 0; c < Columns; c++)
                if (columns[c].Count != (c < 10 ? Sprays : c < 15 ? rings : Limbs)) throw new System.IO.InvalidDataException("A tree in pieces.");
        }

        public int[] this[int column] => columns[column].ToArray();

        static int Whole(float v) => (int)MathF.Round(v);

        // A direction as a point of an octahedron laid flat. See Cigolla and
        // others 2014, "Survey of Efficient Representations for Independent
        // Unit Vectors".
        internal static (int, int) Flat(V n, int steps)
        {
            n /= MathF.Abs(n.X) + MathF.Abs(n.Y) + MathF.Abs(n.Z);
            float x = n.X, y = n.Z;
            if (n.Y < 0) { x = (1 - MathF.Abs(n.Z)) * (n.X < 0 ? -1 : 1); y = (1 - MathF.Abs(n.X)) * (n.Z < 0 ? -1 : 1); }
            return (Whole(x * steps), Whole(y * steps));
        }

        internal static V Round(int a, int b, int steps)
        {
            float x = a / (float)steps, z = b / (float)steps, y = 1 - MathF.Abs(x) - MathF.Abs(z);
            if (y < 0) { float was = x; x = (1 - MathF.Abs(z)) * (x < 0 ? -1 : 1); z = (1 - MathF.Abs(was)) * (z < 0 ? -1 : 1); }
            return V.Normalize(new V(x, y, z));
        }

        static V Aside(V along) => V.Normalize(V.Cross(along, MathF.Abs(along.Y) < .9f ? V.UnitY : V.UnitX));

        public void Add(in TreeSpray s)
        {
            var (a, b) = Flat(s.Along, Way);
            var (o, p) = Flat(s.Out, Lean);
            // The card turns about the direction that was kept, not the real one.
            V along = Round(a, b, Way), aside = Aside(along), up = V.Cross(along, aside);
            float turn = MathF.Atan2(V.Dot(s.Face, up), V.Dot(s.Face, aside));
            int[] row = { Whole(s.Root.X * Place), Whole(s.Root.Y * Place), Whole(s.Root.Z * Place), a, b,
                          Whole(turn / Turns) & 255, Whole(s.Size * Extent), Whole(s.Sky * 255), (o + Lean) * (2 * Lean + 1) + p + Lean, s.Cell };
            for (int c = 0; c < row.Length; c++) columns[c].Add(row[c]);
        }

        public void Add(Limb kind, int sides, List<TreeRing> path)
        {
            foreach (var r in path)
            {
                int[] row = { Whole(r.At.X * Place), Whole(r.At.Y * Place), Whole(r.At.Z * Place), Math.Max(1, Whole(r.R * Girth)), Whole(r.Sky * 255) };
                for (int c = 0; c < row.Length; c++) columns[10 + c].Add(row[c]);
            }
            columns[15].Add((int)kind); columns[16].Add(sides); columns[17].Add(path.Count);
        }

        public TreeSpray Spray(int i)
        {
            V along = Round(columns[3][i], columns[4][i], Way), aside = Aside(along);
            float turn = columns[5][i] * Turns;
            int lean = columns[8][i];
            return new TreeSpray
            {
                Root = new V(columns[0][i], columns[1][i], columns[2][i]) / Place, Along = along,
                Face = aside * MathF.Cos(turn) + V.Cross(along, aside) * MathF.Sin(turn),
                Out = Round(lean / (2 * Lean + 1) - Lean, lean % (2 * Lean + 1) - Lean, Lean),
                Size = columns[6][i] / Extent, Sky = columns[7][i] / 255f, Cell = columns[9][i],
                // Any draw will do that is not the one beside it.
                Phase = (i * 40503 & 0xffff) / 65536f
            };
        }

        // The triangles of a level. Sprays on the outside of the crown come
        // first and hide the rest before it is drawn.
        public TreeShape Shape(TreeHabit habit, int level, Func<int, TreeOutline> outline)
        {
            var shape = new TreeShape();
            int rows = level == Near ? 3 : 2, cards = Sprays + Crossed;
            int corners = habit.Fronds > 0 ? Sprays * (level == Near ? 24 : 10) : cards * rows * 2, faces = habit.Fronds > 0 ? Sprays * 84 : cards * (rows - 1) * 6;
            for (int i = 0; i < Limbs; i++) { corners += columns[17][i] * (columns[16][i] + 1); faces += columns[17][i] * columns[16][i] * 6; }
            shape.Corners.Capacity = corners; shape.Faces.Capacity = faces;
            if (habit.Fronds > 0)
                for (int i = 0; i < Sprays; i++) shape.Frond(habit, Spray(i), level == Near ? 7 : level == Middle ? 4 : 2, level == Near);
            else if (level == Near)
                for (int i = 0; i < Sprays; i++)
                {
                    var s = Spray(i);
                    shape.Card(habit, s, s.Size, s.Size, .10f, s.Sky, outline(s.Cell));
                }
            else
            {
                float droop = level == Middle ? .06f : 0, wide = level == Middle ? 1.1f : 1.15f;
                for (int i = 0; i < cards; i++)
                {
                    bool second = i >= Sprays;
                    var s = Spray(second ? i - Sprays : i);
                    V at = s.Root;
                    s.Root = at - s.Along * (s.Size * (second ? .5f : .55f));
                    if (second) s.Face = V.Normalize(V.Cross(s.Along, s.Face) + s.Face * .33f);
                    shape.Card(habit, s, second ? s.Size : s.Size * 1.1f, second ? s.Size : s.Size * wide, droop, second ? s.Sky * .92f : s.Sky, outline(s.Cell));
                }
            }
            for (int i = 0, first = 0; i < Limbs; i++)
            {
                var path = new TreeRing[columns[17][i]];
                for (int k = 0; k < path.Length; k++, first++)
                    path[k] = new TreeRing(new V(columns[10][first], columns[11][first], columns[12][first]) / Place, columns[13][first] / Girth, columns[14][first] / 255f);
                var kind = (Limb)columns[15][i];
                shape.Limb(habit, path, columns[16][i], kind == Limb.Branch ? (i * 40503 & 0xffff) / 65536f : 0, kind == Limb.Foot);
            }
            return shape;
        }
    }
}
