using System;
using System.Collections.Generic;
using System.IO;
using Labyrinth.Contracts;

namespace Labyrinth.Rendering
{
    // The builds every wood is made of. tools/ingredients/Trees grew them, here
    // they only become triangles again. The same on every island, so one set
    // lasts for a session.
    internal sealed class TreeStock
    {
        // The sheet of far trees: every build from eight sides. How they lie
        // is kept at half the side.
        public const int Views = 8, Cell = 128, Sheet = 2048, LieSheet = 1024;
        // Numbers kept for each build before its parts, and a whole outline.
        public const int Facts = 6, Share = 4096;

        public sealed class Build
        {
            public int Index;
            public TreeHabit Habit;
            public TreeShape[] Levels;     // near, middle, far. Let go once a graphics card has them
            public int[] Triangles;
            public float[] Cards;          // square metres of leaf card
            public float Wide, Tall, Low;  // half width and height range of the plate
        }

        readonly Func<int, int[]> runs;
        readonly int[] facts;
        readonly TreeOutline[] cells = new TreeOutline[Leaves.Count], boughs = new TreeOutline[TreeLeaf.Count];
        readonly Build[] builds = new Build[TreeSpecies.Count];

        // Gives a run of the baked trees: the outlines of the leaves, what is
        // known of each build, then the parts of each level.
        public TreeStock(Func<int, int[]> runs)
        {
            this.runs = runs;
            int[] cut = runs(0);
            facts = runs(1);
            if (facts.Length != TreeSpecies.Count * Facts) throw new InvalidDataException("Other trees.");
            for (int at = 0; at < cut.Length;)
            {
                int cell = cut[at], rows = cut[at + 1] + 1;
                var line = new TreeOutline { From = cut[at + 2] / (float)Share, To = cut[at + 3] / (float)Share, Left = new float[rows], Right = new float[rows] };
                for (int k = 0; k < rows; k++) { line.Left[k] = cut[at + 4 + k] / (float)Share; line.Right[k] = cut[at + 4 + rows + k] / (float)Share; }
                if (cell >= 0) cells[cell] = line; else boughs[~cell] = line;
                at += 4 + 2 * rows;
            }
        }

        TreeOutline Outline(int cell) => cell >= 0 ? cells[cell] : boughs[~cell];
        public Build this[int index] => builds[index];

        // Each step is a level of a tree. Gives the index of a build when it is
        // done, otherwise less than zero.
        public IEnumerable<int> Prepare(IReadOnlyList<int> wanted)
        {
            foreach (int i in wanted)
            {
                if (builds[i] != null) continue;
                int at = i * Facts;
                var b = new Build
                {
                    Index = i, Habit = TreeSpecies.Habit(i), Levels = new TreeShape[3], Triangles = new int[3], Cards = new float[3],
                    Wide = facts[at] * .001f, Tall = facts[at + 1] * .001f, Low = facts[at + 2] * .001f
                };
                for (int l = 0; l < 3; l++)
                {
                    int first = 2 + (i * 3 + l) * TreeParts.Columns;
                    b.Levels[l] = new TreeParts(c => runs(first + c), facts[at + 3 + l]).Shape(b.Habit, l, Outline);
                    b.Triangles[l] = b.Levels[l].Triangles; b.Cards[l] = b.Levels[l].Cards();
                    yield return -1;
                }
                builds[i] = b;
                yield return i;
            }
        }
    }
}
