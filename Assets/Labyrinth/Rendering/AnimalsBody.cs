using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;
using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.Rendering
{
    public enum AnimalKind : byte
    {
        Sheep, Martin, Gull, Crow, Hen, Dog, Goat, Crab, Fish, Butterfly, Moth, Bat, Frog, Heron, Count
    }

    // What grows on an animal. The shader draws each from bind-space metres,
    // so that a lock of wool stays where it is when the skin moves.
    internal enum Coat : byte { Fleece, Fur, Feather, Horn, Eye, Shell, Membrane, Scale }

    // One corner as the graphics card reads it, 32 bytes.
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    internal struct AnimalCorner
    {
        public const int Size = 32;
        public Vector3 At;
        public uint Normal;     // signed bytes, the last is the share of the second joint
        public uint Dye;        // screen colour, the last is the open sky
        public uint Joints;     // the two joints, what grows here, its grain in millimetres
        public Vector2 Cloth;   // metres, V along the lie of the hair; of an eye, how far from the middle of it
    }

    // One animal in its rest pose at three distances. The same joints serve all.
    internal sealed class AnimalBody
    {
        public const int Levels = 3, MostJoints = 20;
        public readonly struct Cut
        {
            public readonly AnimalCorner[] Corners;
            public readonly ushort[] Faces;
            public int Triangles => Faces.Length / 3;
            public Cut(AnimalCorner[] corners, ushort[] faces) { Corners = corners; Faces = faces; }
        }

        public readonly AnimalKind Kind;
        public readonly Vector3[] Joints;
        public readonly Cut[] Cuts = new Cut[Levels];
        public readonly float Reach;    // metres about the middle, wings spread

        AnimalBody(AnimalKind kind, Flesh first)
        {
            Kind = kind; Joints = first.Joints; Reach = first.Reach;
            if (Joints.Length > MostJoints) throw new InvalidOperationException("Too many joints in a " + kind);
            Cuts[0] = Pack(first);
        }

        static readonly AnimalBody[] grown = new AnimalBody[(int)AnimalKind.Count];
        public static AnimalBody For(AnimalKind kind)
        {
            if (grown[(int)kind] == null) foreach (var _ in Steps(kind)) { }
            return grown[(int)kind];
        }

        internal static void Forget() => Array.Clear(grown, 0, grown.Length);

        // One cut at a time. Nobody finds a body before all of it is there.
        public static IEnumerable<object> Steps(AnimalKind kind)
        {
            if (grown[(int)kind] != null) yield break;
            var body = new AnimalBody(kind, AnimalForms.Grow(kind, 0));
            for (int level = 1; level < Levels; level++)
            {
                yield return null;
                var flesh = AnimalForms.Grow(kind, level);
                if (flesh.Joints.Length != body.Joints.Length) throw new InvalidOperationException("The joints of a " + kind + " changed with distance");
                body.Cuts[level] = Pack(flesh);
            }
            grown[(int)kind] = body;
            yield return null;
        }

        static uint Byte(float share) => (uint)(Rules.Clamp(share, 0, 1) * 255 + .5f);
        static uint Signed(float share) => (uint)(byte)(sbyte)Round(Rules.Clamp(share, -1, 1) * 127);

        static Cut Pack(Flesh flesh)
        {
            if (flesh.Corners.Length > ushort.MaxValue) throw new InvalidOperationException("An animal with too many corners");
            var corners = new AnimalCorner[flesh.Corners.Length];
            for (int i = 0; i < corners.Length; i++)
            {
                ref readonly var c = ref flesh.Corners[i];
                bool eye = ((byte)c.Hide & 7) == (byte)Coat.Eye;
                corners[i] = new AnimalCorner
                {
                    At = c.At, Cloth = eye ? new Vector2(c.Normal.Z, c.Normal.Y) : c.Cloth,
                    Normal = Signed(c.Normal.X) | Signed(c.Normal.Y) << 8 | Signed(c.Normal.Z) << 16 | Signed(c.Share) << 24,
                    Dye = (c.Dye >> 16 & 255) | c.Dye & 0xff00 | (c.Dye & 255) << 16 | 255u << 24,
                    Joints = c.One | (uint)c.Two << 8 | (uint)((byte)c.Hide & 7) << 16 | (uint)((byte)c.Hide >> 3) << 24
                };
            }
            var faces = new ushort[flesh.Indices.Length];
            for (int i = 0; i < faces.Length; i++) faces[i] = (ushort)flesh.Indices[i];
            return new Cut(corners, faces);
        }

        // Twelve numbers a joint: the rows of the matrix that carries a corner
        // from the rest pose into the world.
        public void Write(Flesh.Bone[] bones, Vector3 at, Quaternion turn, float size, float[] sheet, int to)
        {
            for (int k = 0; k < Joints.Length; k++, to += 12)
            {
                ref readonly var b = ref bones[k];
                var q = turn * b.Turn;
                Vector3 j = Joints[k], s = b.Size * size, o = at + Vector3.Transform(b.At * size, turn);
                float x = q.X + q.X, y = q.Y + q.Y, z = q.Z + q.Z;
                float xx = q.X * x, yy = q.Y * y, zz = q.Z * z, xy = q.X * y, xz = q.X * z, yz = q.Y * z, wx = q.W * x, wy = q.W * y, wz = q.W * z;
                Row(sheet, to, (1 - yy - zz) * s.X, (xy - wz) * s.Y, (xz + wy) * s.Z, o.X, j);
                Row(sheet, to + 4, (xy + wz) * s.X, (1 - xx - zz) * s.Y, (yz - wx) * s.Z, o.Y, j);
                Row(sheet, to + 8, (xz - wy) * s.X, (yz + wx) * s.Y, (1 - xx - yy) * s.Z, o.Z, j);
            }
        }

        static void Row(float[] sheet, int to, float a, float b, float c, float o, Vector3 j)
        {
            sheet[to] = a; sheet[to + 1] = b; sheet[to + 2] = c;
            sheet[to + 3] = o - (a * j.X + b * j.Y + c * j.Z);
        }
    }

    internal sealed partial class Sculptor
    {
        // What grows here, and how long its locks, feathers or plates are.
        public void Wear(Coat coat, int millimetres = 0) => Hide = (Hide)((int)coat | Math.Min(31, (millimetres + 4) / 8) << 3);

        // How far out to the right the skin laid so far reaches beside a place,
        // so that what sits on it is neither buried nor adrift.
        public float Side(Vector3 at)
        {
            float far = float.MinValue;
            for (int i = 0; i < indices.Count; i += 3)
            {
                Vector3 a = corners[indices[i]].At, b = corners[indices[i + 1]].At, c = corners[indices[i + 2]].At;
                float u = (c.Y - b.Y) * (at.Z - b.Z) - (c.Z - b.Z) * (at.Y - b.Y), v = (a.Y - c.Y) * (at.Z - c.Z) - (a.Z - c.Z) * (at.Y - c.Y), w = (b.Y - a.Y) * (at.Z - a.Z) - (b.Z - a.Z) * (at.Y - a.Y), all = u + v + w;
                if (all != 0 && u / all >= 0 && v / all >= 0 && w / all >= 0) far = MathF.Max(far, (u * a.X + v * b.X + w * c.X) / all);
            }
            return far == float.MinValue ? at.X : far;
        }

        // A thin skin seen from both sides in two colours: a wing, a fin, an ear.
        public void Blade(Func<float, float, Vector3> shape, Func<float, float, (int One, int Two, float Share)> held, int across, int down,
                          Func<float, float, uint> over, Func<float, float, uint> under, Func<float, float, Vector2> cloth = null, float thick = .003f)
        {
            for (int face = 0; face < 2; face++)
            {
                int first = corners.Count;
                for (int j = 0; j <= down; j++) for (int i = 0; i <= across; i++)
                {
                    float u = i / (float)across, v = j / (float)down, e = .03f;
                    Vector3 p = shape(u, v), du = shape(Min(1, u + e), v) - shape(Max(0, u - e), v), dv = shape(u, Min(1, v + e)) - shape(u, Max(0, v - e));
                    Vector3 n = Vector3.Cross(du, dv);
                    n = n.LengthSquared() > 1e-16f ? Vector3.Normalize(n) : Vector3.UnitY;
                    if (n.Y < 0) n = -n;
                    if (face == 1) n = -n;
                    var (one, two, share) = held(u, v);
                    if (share > .5f) (one, two, share) = (two, one, 1 - share);
                    Add(p + n * thick * .5f, n, cloth?.Invoke(u, v) ?? new Vector2(p.X, -p.Z), face == 0 ? over(u, v) : under(u, v), one, two, share);
                }
                for (int j = 0; j < down; j++) for (int i = 0; i < across; i++)
                {
                    int a = first + j * (across + 1) + i;
                    Quad(a, a + 1, a + across + 2, a + across + 1);
                }
            }
        }
    }
}
