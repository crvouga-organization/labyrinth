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

            // The baked four-material palette groups keratin with hide. Only
            // hair uses it on the head. Split the two for the district shader.
            public int Surface => Joint >= Bone.EyeL && Joint <= Bone.IrisR ? 2 :
                Joint == Bone.Head && Kind == Hide ? 3 : Kind == Matte ? 1 : 4;
            public byte Family => Surface == 3 ? Matte : Kind;
            public Vector3 Texture => new Vector3(At.X + At.Z * 0.61f, At.Y + At.Z * 0.27f, -Surface);
            public Sample(Vector3 at, Vector3 normal, uint dye, byte kind, Bone joint)
            {
                At = at; Normal = normal; Dye = dye; Kind = kind; Joint = joint;
            }
        }

        readonly struct Ring
        {
            public readonly float Y, W, D, X, Z;
            public Ring(float y, float w, float d, float x = 0, float z = 0)
            {
                Y = y; W = w; D = d; X = x; Z = z;
            }
        }

        public readonly List<Sample> Vertices = new List<Sample>(4900);
        public readonly List<int> Indices = new List<int>(27000);
        readonly float h, fold;

        public Tailor(BodyShape shape, Wardrobe cloth)
        {
            h = shape.Height;
            fold = Rules.Unit(shape.Identity, 0xad) * (2 * MathF.PI);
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
                    float scale = 1, y = row.Y;
                    uint color = dye;
                    if (kind == Cloth && rows.Length >= 3)
                    {
                        // The edge is held by its seam. The fabric gathers
                        // where a sleeve compresses or a waistband draws in.
                        float turn = angle + fold + (int)bone * 0.86f;
                        float phase = 0.78f * r;
                        float ridge = MathF.Sin(4 * turn + phase) + 0.47f * MathF.Sin(3 * turn - phase);
                        float lift = MathF.Sin(turn * 2 + 0.27f * phase);
                        bool hem = r == 0 || r == rows.Length - 1;
                        float slack = hem ? 0.013f : 0.043f;
                        scale += slack * ridge;
                        y += lift * (hem ? 0.0022f : 0.0067f);
                        float gathered = (hem ? 0.84f : 0.96f) + ridge * 0.081f;
                        if (!hem && row.W < MathF.Min(rows[r - 1].W, rows[r + 1].W)) gathered *= 0.77f;
                        color = Tone(dye, gathered);
                    }
                    else if (kind == Hide)
                        color = Tone(dye, (r == 0 ? 0.78f : 0.96f) + 0.07f * MathF.Sin(angle * 3 + r));
                    else if (kind == Matte)
                        color = Tone(dye, bone == Bone.Neck ? 0.77f : r == 0 ? 0.84f : 0.94f, 0.042f);
                    var at = new Vector3(row.X + row.W * x * scale, y, row.Z + row.D * z * scale);
                    Vertices.Add(new Sample(at * h, default, color, kind, bone));
                }
            }
            Surface(start, n, rows.Length, true);
            Cap(start, n, false);
            Cap(start + (rows.Length - 1) * n, n, true);
        }

        void Triangle(int a, int b, int c)
        {
            Indices.Add(a); Indices.Add(b); Indices.Add(c);
        }
    }
}
