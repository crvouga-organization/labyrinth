using System;
using System.Collections.Generic;
using System.Numerics;
using Labyrinth.Contracts;

namespace Labyrinth.Motion
{
    internal enum Bone
    {
        Pelvis, Chest, Neck, Head, Mouth,
        EyeL, IrisL, EyeR, IrisR,
        ArmL, SleeveL, HandL, ArmR, SleeveR, HandR,
        ThighL, ShinL, BootL, ThighR, ShinR, BootR,
        Count
    }

    // In bind space each panel is sewn around its bone origin. The overlapping
    // cuff, boot and collar rolls cover articulation without a second renderer.
    internal sealed partial class Tailor
    {
        internal readonly struct Sample
        {
            public readonly Vector3 At, Normal;
            public readonly uint Dye;
            public readonly byte Kind;
            public readonly Bone Joint;
            public Sample(Vector3 at, Vector3 normal, uint dye, byte kind, Bone joint)
            {
                At = at; Normal = normal; Dye = dye; Kind = kind; Joint = joint;
            }
        }

        readonly struct Ring
        {
            public readonly float Y, W, D, X, Z, Fullness;
            public Ring(float y, float w, float d, float x = 0, float z = 0, float fullness = 0)
            {
                Y = y; W = w; D = d; X = x; Z = z; Fullness = fullness;
            }
            public Vector3 Point(float x, float z) =>
                new Vector3(X + x * W, Y, Z + z * D * (1 + (z > 0 ? Fullness * x * x : 0)));
            public Vector3 Tangent(float x, float z) =>
                new Vector3(z * W, 0, -x * D * (1 + (z > 0 ? Fullness * (x * x - 2 * z * z) : 0)));
        }

        public readonly List<Sample> Vertices = new List<Sample>(3600);
        public readonly List<int> Indices = new List<int>(18000);
        readonly float h;

        public Tailor(BodyShape shape, Wardrobe cloth)
        {
            h = shape.Height;
            Dress(shape, cloth);
            Face(shape.Identity, cloth);
        }

        void Oval(Bone bone, uint dye, byte kind, int n, float x, float y, float z, float w, float r, float d)
            => Panel(bone, dye, kind, n, new Ring(y - r, w * 0.14f, d * 0.14f, x, z),
                new Ring(y - r * 0.58f, w * 0.83f, d * 0.83f, x, z), new Ring(y, w, d, x, z),
                new Ring(y + r * 0.58f, w * 0.83f, d * 0.83f, x, z), new Ring(y + r, w * 0.14f, d * 0.14f, x, z));

        void Panel(Bone bone, uint dye, byte kind, int n, params Ring[] rows)
        {
            int start = Vertices.Count;
            for (int r = 0; r < rows.Length; ++r)
            {
                Ring row = rows[r];
                for (int i = 0; i < n; ++i)
                {
                    float angle = 2 * MathF.PI * i / n;
                    float x = MathF.Sin(angle), z = MathF.Cos(angle);
                    var up = rows[Math.Min(r + 1, rows.Length - 1)].Point(x, z) -
                             rows[Math.Max(r - 1, 0)].Point(x, z);
                    var across = row.Tangent(x, z);
                    var normal = Vector3.Normalize(Vector3.Cross(across, up));
                    Vertices.Add(new Sample(row.Point(x, z) * h, normal, dye, kind, bone));
                    if (r == 0) continue;
                    int a = start + (r - 1) * n + i, b = start + (r - 1) * n + (i + 1) % n;
                    Triangle(a, b, b + n); Triangle(a, b + n, a + n);
                }
            }
            int last = start + (rows.Length - 1) * n;
            for (int i = 1; i < n - 1; i++)
            {
                Triangle(start, start + i + 1, start + i);
                Triangle(last, last + i, last + i + 1);
            }
        }

        void Triangle(int a, int b, int c)
        {
            Indices.Add(a); Indices.Add(b); Indices.Add(c);
        }
    }
}
