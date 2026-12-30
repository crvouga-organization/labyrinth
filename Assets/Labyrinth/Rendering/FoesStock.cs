using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.Rendering
{
    // The bodies as the content keeps them. The workshop grew them with
    // FoesForms and packs them here (tools/ingredients/Foes), the game only
    // turns the numbers back into corners. A body is the same on every island.
    // Each kind has runs of its own, so that an island pays for its own foes.
    internal static class FoesStock
    {
        // Steps in a metre of a place and of the cloth, in half the width of
        // the square a direction is laid out on, and in a whole share.
        public const int Place = 8192, Weave = 4096, Way = 2047, Part = 1024;
        // The joints. Nearby: place, way, cloth, green and how far red and blue
        // are from it, hide, two joints, share, faces. From far off: which of
        // those corners are left, their way, faces.
        const int Skin = 1, Faces = 15, Which = 18, Bent = 19, Fewer = 21;
        public const int Columns = 24, Runs = (int)FoeKind.Count * Columns;
        public const int MaxFaces = 12000, MaxJoints = 63;

        static int Whole(float v) => (int)Round(v);

        public static int[][] Pack(Flesh near, Flesh far)
        {
            var runs = new int[Columns][];
            Column(0, near.Joints.Length * 3, i => { var j = near.Joints[i / 3]; return BitConverter.SingleToInt32Bits(i % 3 == 0 ? j.X : i % 3 == 1 ? j.Y : j.Z); });
            void Column(int run, int count, Func<int, int> of)
            {
                runs[run] = new int[count];
                for (int i = 0; i < count; i++) runs[run][i] = of(i);
            }
            void Ways(int run, Flesh.Corner[] of)
            {
                Column(run, of.Length, i => TreeParts.Flat(of[i].Normal, Way).Item1);
                Column(run + 1, of.Length, i => TreeParts.Flat(of[i].Normal, Way).Item2);
            }
            var c = near.Corners;
            Column(Skin, c.Length, i => Whole(c[i].At.X * Place)); Column(Skin + 1, c.Length, i => Whole(c[i].At.Y * Place)); Column(Skin + 2, c.Length, i => Whole(c[i].At.Z * Place));
            Ways(Skin + 3, c);
            Column(Skin + 5, c.Length, i => Whole(c[i].Cloth.X * Weave)); Column(Skin + 6, c.Length, i => Whole(c[i].Cloth.Y * Weave));
            int Dye(int i, int shift) => (int)(c[i].Dye >> shift & 255);
            Column(Skin + 7, c.Length, i => Dye(i, 8)); Column(Skin + 8, c.Length, i => Dye(i, 16) - Dye(i, 8)); Column(Skin + 9, c.Length, i => Dye(i, 0) - Dye(i, 8));
            Column(Skin + 10, c.Length, i => (int)c[i].Hide); Column(Skin + 11, c.Length, i => c[i].One); Column(Skin + 12, c.Length, i => c[i].Two);
            Column(Skin + 13, c.Length, i => Whole(c[i].Share * Part));
            Lay(runs, Faces, near.Indices);
            // Whatever is left in the distance was a corner nearby. Only the way
            // it faces is new, where a seam has closed.
            var seat = new Dictionary<(Vector3, Hide), int>();
            for (int i = 0; i < c.Length; i++) seat.TryAdd((c[i].At, c[i].Hide), i);
            Column(Which, far.Corners.Length, i =>
            {
                ref readonly var f = ref far.Corners[i];
                if (!seat.TryGetValue((f.At, f.Hide), out int k) || f.Cloth != c[k].Cloth || f.Dye != c[k].Dye || f.One != c[k].One || f.Two != c[k].Two || f.Share != c[k].Share)
                    throw new InvalidDataException("A body has another skin in the distance.");
                return k;
            });
            Ways(Bent, far.Corners);
            Lay(runs, Fewer, far.Indices);
            return runs;
        }

        // Each face begins behind its latest corner, which mostly is a new one.
        static void Lay(int[][] runs, int run, int[] faces)
        {
            int count = faces.Length / 3, next = 0;
            for (int k = 0; k < 3; k++) runs[run + k] = new int[count];
            for (int i = 0; i < count; i++)
            {
                int a = faces[3 * i], b = faces[3 * i + 1], c = faces[3 * i + 2];
                while (c < a || c < b) (a, b, c) = (b, c, a);
                runs[run][i] = next - c; runs[run + 1][i] = c - a; runs[run + 2][i] = b - a;
                next = Math.Max(next, c + 1);
            }
        }

        static int[] Turn(Func<int, int[]> runs, int run, int corners)
        {
            int[] last = runs(run), first = runs(run + 1), second = runs(run + 2);
            Sound(last.Length > 0 && last.Length <= MaxFaces && first.Length == last.Length && second.Length == last.Length);
            var faces = new int[last.Length * 3];
            for (int i = 0, next = 0; i < last.Length; i++)
            {
                int c = next - last[i], a = c - first[i], b = a + second[i];
                Sound((uint)c < (uint)corners && (uint)a < (uint)c && (uint)b < (uint)c && a != b);
                faces[3 * i] = a; faces[3 * i + 1] = b; faces[3 * i + 2] = c;
                if (c >= next) next = c + 1;
            }
            return faces;
        }

        static void Sound(bool good) { if (!good) throw new InvalidDataException("Invalid creature mesh data."); }

        static Vector3 Direction(int x, int y)
        {
            Sound(x >= -Way && x <= Way && y >= -Way && y <= Way);
            return TreeParts.Round(x, y, Way);
        }

        // Graft can carry the same materials as a real chest. Its fixed
        // boards use their ordinary finish, moving boards bind to the hide.
        static bool Surface(int code)
        {
            int body = code >> 3, family = code & 7;
            return body is 0 or 4 ? family is 0 or 1 or 2 or 3 or 5 :
                family == 0 && body is 1 or 2 or 3 or 5;
        }

        public static Flesh Near(Func<int, int[]> all, FoeKind kind)
        {
            int[] Run(int run) => all((int)kind * Columns + run);
            int[] bones = Run(0);
            Sound(bones.Length > 0 && bones.Length <= 3 * MaxJoints && bones.Length % 3 == 0);
            var joints = new Vector3[bones.Length / 3];
            for (int i = 0; i < joints.Length; i++)
            {
                joints[i] = new Vector3(BitConverter.Int32BitsToSingle(bones[3 * i]), BitConverter.Int32BitsToSingle(bones[3 * i + 1]), BitConverter.Int32BitsToSingle(bones[3 * i + 2]));
                Sound(joints[i].LengthSquared() < float.PositiveInfinity);
            }
            int[] x = Run(Skin), y = Run(Skin + 1), z = Run(Skin + 2), n = Run(Skin + 3), m = Run(Skin + 4), u = Run(Skin + 5), v = Run(Skin + 6),
                green = Run(Skin + 7), red = Run(Skin + 8), blue = Run(Skin + 9), hide = Run(Skin + 10), one = Run(Skin + 11), two = Run(Skin + 12), share = Run(Skin + 13);
            Sound(x.Length > 0 && x.Length <= ushort.MaxValue);
            var corners = new Flesh.Corner[x.Length];
            foreach (var run in new[] { y, z, n, m, u, v, green, red, blue, hide, one, two, share }) Sound(run.Length == corners.Length);
            for (int i = 0; i < corners.Length; i++)
            {
                Sound((uint)one[i] < (uint)joints.Length && (uint)two[i] < (uint)joints.Length && (uint)share[i] <= Part / 2);
                int g = green[i], r = red[i] + g, b = blue[i] + g;
                Sound((uint)(r | g | b) <= 255);
                Sound(Surface(hide[i]));
                ref var c = ref corners[i];
                c.At = new Vector3(x[i] / (float)Place, y[i] / (float)Place, z[i] / (float)Place);
                c.Normal = Direction(n[i], m[i]);
                c.Cloth = new Vector2(u[i] / (float)Weave, v[i] / (float)Weave);
                c.Dye = (uint)(r << 16 | g << 8 | b);
                c.Hide = (Hide)hide[i]; c.One = (byte)one[i]; c.Two = (byte)two[i];
                c.Share = share[i] / (float)Part;
            }
            return new Flesh(joints, corners, Turn(all, (int)kind * Columns + Faces, corners.Length));
        }

        public static Flesh Far(Func<int, int[]> all, FoeKind kind, Flesh near)
        {
            int at = (int)kind * Columns;
            int[] which = all(at + Which), n = all(at + Bent), m = all(at + Bent + 1);
            Sound(which.Length > 0 && which.Length <= near.Corners.Length && n.Length == which.Length && m.Length == which.Length);
            var corners = new Flesh.Corner[which.Length];
            for (int i = 0; i < corners.Length; i++)
            {
                Sound((uint)which[i] < (uint)near.Corners.Length);
                corners[i] = near.Corners[which[i]];
                corners[i].Normal = Direction(n[i], m[i]);
            }
            return new Flesh(near.Joints, corners, Turn(all, at + Fewer, corners.Length));
        }
    }
}
