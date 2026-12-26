using System;
using System.Collections.Generic;
using Labyrinth.Contracts;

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

    // The trees of one island, each with the build it grew into.
    internal sealed class Forest
    {
        // Metres at which one level hands over to the next, and how long that
        // takes. LabyrinthTrees.hlsl says the same.
        public const float Close = 18, Mid = 40, Far = 84, Blend = .14f;

        public readonly Woods Woods;
        public readonly TreeStock Stock;
        public readonly float[] Heights;            // ground under each trunk

        // The builds these woods need, the stock must have them all by now.
        public static List<int> Wanted(Woods woods)
        {
            var used = new bool[TreeSpecies.Count];
            for (int i = 0; i < woods.Count; i++) used[TreeSpecies.Index(woods[i])] = true;
            var wanted = new List<int>();
            for (int i = 0; i < used.Length; i++) if (used[i]) wanted.Add(i);
            return wanted;
        }

        public Forest(Woods woods, TreeStock stock, Func<Point, float> ground)
        {
            Woods = woods; Stock = stock;
            Heights = new float[woods.Count];
            for (int i = 0; i < Heights.Length; i++) Heights[i] = ground(woods[i].At) - .03f;
        }

        public TreeStock.Build Of(in Trunk t) => Stock[TreeSpecies.Index(t)];
        // Fit all three axes of the same built tree. A short tree on a
        // windy shoulder can retain long lateral branches. Use its own
        // butt radius where the player can bump into it. The eight floats
        // sent to either renderer still cover the entire instance.
        internal readonly struct Fit
        {
            public readonly float Size, Across, Draw;
            public Fit(in Trunk tree, TreeStock.Build build, bool regional)
            {
                var habit = build.Habit;
                Size = tree.Height / habit.Height;
                Across = 1;
                Draw = tree.Draw / 255f;
                if (!regional || tree.Kind == Timber.Snag) return;
                // Use the envelope of all three built levels, including the
                // longest branch. The workshop pads it 1% above and 2% out.
                // Across is horizontal scale relative to the fitted height.
                Size = tree.Height / build.Tall;
                Across = MathF.Min(tree.Crown / Size, 32) / build.Wide;
                float butt = tree.Radius / (habit.Bole * Size * Across);
                // Negative draws carry the original byte in the whole part
                // and the radial correction at the root in the fraction.
                Draw = -(tree.Draw + Rules.Clamp(butt * .25f, .001f, .999f)) / 256;
            }
        }

        static ushort Share(float metres) => (ushort)(Rules.Clamp(metres / 32, 0, 1) * 65535 + .5f);

        public PlateCorner[] Plates(out int[] faces)
        {
            var all = new PlateCorner[Woods.Count * 4];
            faces = new int[Woods.Count * 6];
            for (int i = 0; i < Woods.Count; i++)
            {
                var t = Woods[i];
                var build = Of(t);
                var fit = new Fit(t, build, Woods.RegionalFlora);
                ushort wide = Share(build.Wide * fit.Across), tall = Share(build.Tall);
                for (int k = 0; k < 4; k++)
                    all[4 * i + k] = new PlateCorner { X = t.At.X, Y = Heights[i], Z = t.At.Z, Size = fit.Size,
                        Side = (byte)(k & 1), Rise = (byte)(k >> 1), Form = (byte)build.Index, Draw = t.Turn,
                        Wide = wide, Tall = tall };
                int f = 6 * i, v = 4 * i;
                faces[f] = v; faces[f + 1] = v + 1; faces[f + 2] = v + 3; faces[f + 3] = v; faces[f + 4] = v + 3; faces[f + 5] = v + 2;
            }
            return all;
        }
    }
}
