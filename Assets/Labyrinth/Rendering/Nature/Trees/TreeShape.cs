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
        public short X, Y, Z, Phase;           // share of Reach metres, sway phase of the limb, for a bough see Side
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
        // A bough also says which side of the crown it hangs on, so that all its
        // corners agree on whether the crown hides it: six bits of phase, one for
        // a second card across the first, five of bearing, three of how far to the
        // side it looks and not up. The lowest boughs count less: from below they
        // show under the ones in front. Their second card counts least, as it is
        // the one that faces the eye there; the first alone is a sliver.
        public static float Side(float phase, V way, bool second)
        {
            int limb = (int)(Rules.Clamp(phase, 0, 1) * 63 + .5f) * 2 + (second ? 1 : 0), bearing = (int)MathF.Round(MathF.Atan2(way.Z, way.X) * (16 / MathF.PI)) & 31;
            float low = MathF.Max(0, 1 + (second ? 3 : 2) * MathF.Min(0, way.Y));
            int aside = (int)(MathF.Min(1, MathF.Sqrt(way.X * way.X + way.Z * way.Z) * low) * 7 + .5f);
            return (limb * 256 + bearing * 8 + aside) / 32767f;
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

        static float Sway(V p, TreeHabit habit) => Rules.Clamp(MathF.Sqrt(p.X * p.X + p.Z * p.Z) / (habit.Spread * 1.1f), 0, 1);

        // A spray or a bough: a narrow card, bent a little, lit like the piece
        // of crown it hangs in and not like a card.
        internal void Card(TreeHabit habit, in TreeSpray s, float length, float width, float droop, float sky, in TreeOutline cut, bool second = false)
        {
            V side = V.Cross(s.Along, s.Face) * (width * .5f), middle = s.Root + s.Along * (length * .5f);
            V lean = s.Out + s.Face * (V.Dot(s.Face, s.Out) < 0 ? -.42f : .42f);
            float bend = 1.1f / habit.Spread, phase = s.Cell < 0 ? TreeCorner.Side(s.Phase, s.Out, second) : s.Phase;
            int first = Corners.Count, cuts = cut.Left.Length - 1;
            var (slice, u0, v0, u1, v1) = TreeLeaf.Patch(s.Cell);
            for (int i = 0; i <= cuts; i++)
            {
                float t = cut.From + (cut.To - cut.From) * i / cuts;
                V p = s.Root + s.Along * (length * t) - V.UnitY * (droop * length * t * t) + s.Face * (length * .06f * MathF.Sin(t * 3.1f));
                for (int k = 0; k < 2; k++)
                {
                    float x = k == 0 ? cut.Left[i] : cut.Right[i];
                    V q = p + side * x;
                    Corners.Add(new TreeCorner(q, V.Normalize(lean + (q - middle) * bend), phase, slice, sky * (.86f + .14f * t), Sway(q, habit), .25f + .75f * t, habit.Leaf, u0 + (u1 - u0) * (.5f + .5f * x), v0 + (v1 - v0) * t));
                }
                if (i == 0) continue;
                int a = first + 2 * i - 2;
                Faces.Add(a); Faces.Add(a + 1); Faces.Add(a + 3);
                Faces.Add(a); Faces.Add(a + 3); Faces.Add(a + 2);
            }
        }

        // One long leaf arched under its own weight, folded along the rib.
        internal void Frond(TreeHabit habit, in TreeSpray s, int cuts, bool folded)
        {
            V side = V.Cross(s.Along, s.Face) * (s.Size * .25f), flat = V.Normalize(new V(s.Along.X, 0, s.Along.Z) + new V(1e-4f, 0, 0));
            int first = Corners.Count, across = folded ? 3 : 2;
            var (slice, u0, v0, u1, v1) = TreeLeaf.Patch(folded ? s.Cell : ~habit.Leaf);
            // A frond arches over the whole crown and has no far side. As a bough it
            // has to say so, or the shader takes its phase for one.
            float sag = .55f + .25f * s.Phase, phase = folded ? s.Phase : TreeCorner.Side(s.Phase, V.Zero, false);
            for (int i = 0; i <= cuts; i++)
            {
                float t = i / (float)cuts;
                V p = s.Root + s.Along * (s.Size * t * (1 - .16f * t)) - V.UnitY * (s.Size * sag * t * t) + flat * (s.Size * .1f * t * t);
                V n = V.Normalize(s.Face + s.Along * (sag * 1.6f * t));
                for (int k = 0; k < across; k++)
                {
                    float x = folded ? k - 1 : 2 * k - 1;
                    V q = p + side * x - n * (folded ? MathF.Abs(x) * s.Size * .055f : 0);
                    Corners.Add(new TreeCorner(q, V.Normalize(n + side * (x * .5f)), phase, slice, s.Sky * (.75f + .25f * t), .35f + .65f * t, .15f + .4f * t, habit.Leaf, u0 + (u1 - u0) * (.5f + .5f * x), v0 + (v1 - v0) * t));
                }
                if (i == 0) continue;
                for (int k = 0; k + 1 < across; k++)
                {
                    int b = first + i * across + k, a = b - across;
                    Faces.Add(a); Faces.Add(a + 1); Faces.Add(b + 1);
                    Faces.Add(a); Faces.Add(b + 1); Faces.Add(b);
                }
            }
        }

        // Rings along a limb. A child starts inside its parent.
        internal void Limb(TreeHabit habit, TreeRing[] path, int sides, float phase, bool foot)
        {
            // Metres of bark in one repeat of its scan.
            float metres = habit.Skin == 24 ? 2 : habit.Skin == 25 ? 1.8f : .8f;
            V axis = V.Normalize(path[1].At - path[0].At), u = V.Normalize(V.Cross(MathF.Abs(axis.Y) > .9f ? V.UnitX : V.UnitY, axis));
            float tiles = MathF.Max(1, MathF.Round(6.2832f * path[0].R / metres * 1.15f)), run = 0;
            if (sides < 6 && path[0].R < .07f) tiles = 1;
            int last = -1;
            for (int i = 0; i < path.Length; i++)
            {
                V next = i + 1 < path.Length ? V.Normalize(path[i + 1].At - path[i].At) : axis;
                V bend = V.Normalize(axis + next);
                u = V.Normalize(u - bend * V.Dot(u, bend));
                V v = V.Cross(bend, u);
                axis = next;
                if (i > 0) run += (path[i].At - path[i - 1].At).Length();
                float y = path[i].At.Y;
                int row = Corners.Count;
                for (int k = 0; k <= sides; k++)
                {
                    float a = k * 6.2832f / sides;
                    V ray = u * MathF.Cos(a) + v * MathF.Sin(a);
                    float wide = path[i].R;
                    if (foot)
                    {
                        // Roots run into the bole as ridges.
                        float low = MathF.Exp(-MathF.Max(0, y + .1f) / .34f);
                        wide *= 1 + habit.Flare * low * (.62f + .55f * MathF.Sin(5 * a + 1.3f) * MathF.Sin(2 * a + .4f)) + .05f * MathF.Sin(3 * a + y * 1.1f) + .03f * MathF.Sin(7 * a - y * .8f);
                    }
                    V p = path[i].At + ray * wide;
                    Corners.Add(new TreeCorner(p, ray, phase, 0, path[i].Sky, Sway(p, habit), 0, habit.Skin,
                        k / (float)sides * tiles / TreeCorner.Tiles, run / metres / TreeCorner.Tiles));
                }
                if (last >= 0)
                    for (int k = 0; k < sides; k++)
                    {
                        Faces.Add(last + k); Faces.Add(row + k); Faces.Add(row + k + 1);
                        Faces.Add(last + k); Faces.Add(row + k + 1); Faces.Add(last + k + 1);
                    }
                last = row;
            }
        }
    }
}
