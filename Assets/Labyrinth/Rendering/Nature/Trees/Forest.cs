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
        public const float Close = 18, Mid = 46, Far = 104, Blend = .14f;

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
        public float Scale(in Trunk t) => t.Height / Of(t).Habit.Height;

        static ushort Share(float metres) => (ushort)(Rules.Clamp(metres / 32, 0, 1) * 65535 + .5f);

        public PlateCorner[] Plates(out int[] faces)
        {
            var all = new PlateCorner[Woods.Count * 4];
            faces = new int[Woods.Count * 6];
            for (int i = 0; i < Woods.Count; i++)
            {
                var t = Woods[i];
                for (int k = 0; k < 4; k++)
                    all[4 * i + k] = new PlateCorner { X = t.At.X, Y = Heights[i], Z = t.At.Z, Size = Scale(t), Side = (byte)(k & 1), Rise = (byte)(k >> 1), Form = (byte)Of(t).Index, Draw = t.Turn, Wide = Share(Of(t).Wide), Tall = Share(Of(t).Tall) };
                int f = 6 * i, v = 4 * i;
                faces[f] = v; faces[f + 1] = v + 1; faces[f + 2] = v + 3; faces[f + 3] = v; faces[f + 4] = v + 3; faces[f + 5] = v + 2;
            }
            return all;
        }
    }
}
