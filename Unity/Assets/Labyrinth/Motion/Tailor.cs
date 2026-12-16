using System;
using System.Collections.Generic;
using System.Numerics;
using Labyrinth.Contracts;

namespace Labyrinth.Motion
{
    // sRGB dyes, independent of occupation. A village may supply its own cloth
    // and an actor's recorded appearance instead of the default wardrobe.
    public readonly struct Wardrobe
    {
        public readonly uint Skin, Hair, Coat, Sash, Linen;
        public Wardrobe(uint skin, uint hair, uint coat, uint sash, uint linen = 0xffe3a2)
        {
            Skin = skin; Hair = hair; Coat = coat; Sash = sash; Linen = linen;
        }

        static readonly uint[] SkinTones = { 0x965b45, 0xc08358, 0xa9694e, 0xe5aa79, 0x794634, 0xce916e };
        static readonly uint[] HairTones = { 0x33242a, 0x5c372b, 0x6f4731, 0x282333, 0x875439, 0xada492 };
        static readonly uint[] Dyes = { 0x398c80, 0x386183, 0x914835, 0x704660, 0x38696d, 0x436253 };
        public static Wardrobe For(ulong identity) => new Wardrobe(
            SkinTones[Rules.Stream(identity, 0x51) % (ulong)SkinTones.Length],
            HairTones[Rules.Stream(identity, 0x52) % (ulong)HairTones.Length],
            Dyes[Rules.Stream(identity, 0x53) % (ulong)Dyes.Length],
            Rules.Unit(identity, 0x54) < 0.5f ? 0xf4ac50u : 0xe97c47u);
    }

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
    internal sealed class Tailor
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
            public readonly float Y, W, D, X, Z;
            public Ring(float y, float w, float d, float x = 0, float z = 0)
            {
                Y = y; W = w; D = d; X = x; Z = z;
            }
            public Vector3 Point(float x, float z) => new Vector3(X + x * W, Y, Z + z * D);
        }

        public readonly List<Sample> Vertices = new List<Sample>(3600);
        public readonly List<int> Indices = new List<int>(18000);
        readonly float h;

        public Tailor(BodyShape shape, Wardrobe cloth)
        {
            h = shape.Height;
            float wide = shape.Shoulders / h;
            float hip = shape.Hips / h;
            const uint boots = 0x513533, leather = 0x78432d, brass = 0xd79851;
            const uint wool = 0x284759;
            Panel(Bone.Pelvis, wool, 3, 12,
                new Ring(-0.082f, hip * 0.84f, 0.074f), new Ring(-0.023f, hip * 0.89f, 0.072f),
                new Ring(0.05f, hip * 0.72f, 0.064f));
            // Flared hem, narrow waist, full yoke, short standing collar.
            Panel(Bone.Chest, cloth.Coat, 3, 14,
                new Ring(-0.325f, hip * 0.99f, 0.084f), new Ring(-0.21f, hip * 0.80f, 0.068f),
                new Ring(-0.09f, wide * 0.465f, 0.076f), new Ring(-0.015f, wide * 0.55f, 0.071f),
                new Ring(0.025f, wide * 0.49f, 0.06f), new Ring(0.054f, 0.048f, 0.043f));
            Panel(Bone.Chest, leather, 1, 14,
                new Ring(-0.227f, hip * 0.85f, 0.074f), new Ring(-0.192f, hip * 0.84f, 0.073f));
            Panel(Bone.Chest, cloth.Sash, 3, 14,
                new Ring(-0.19f, hip * 0.85f, 0.074f), new Ring(-0.172f, hip * 0.87f, 0.075f));
            Panel(Bone.Chest, cloth.Linen, 3, 9,
                new Ring(-0.122f, 0.005f, 0.005f, 0, 0.074f),
                new Ring(-0.014f, 0.037f, 0.011f, 0, 0.064f),
                new Ring(0.043f, 0.047f, 0.013f, 0, 0.039f));
            for (int i = 0; i < 3; ++i)
                Oval(Bone.Chest, brass, 2, 6, -0.004f, -0.094f + i * 0.037f, 0.08f, 0.006f, 0.006f, 0.003f);
            Oval(Bone.Chest, brass, 2, 8, 0.019f, -0.21f, 0.072f, 0.017f, 0.017f, 0.008f);
            Panel(Bone.Neck, cloth.Skin, 0, 10,
                new Ring(-0.04f, 0.037f, 0.038f), new Ring(0.038f, 0.035f, 0.034f));
            Panel(Bone.Neck, cloth.Sash, 3, 12,
                new Ring(-0.025f, 0.055f, 0.052f), new Ring(-0.009f, 0.058f, 0.056f),
                new Ring(0.009f, 0.051f, 0.047f));
            Face(shape.Identity, cloth);
            for (int s = -1; s <= 1; s += 2)
            {
                var arm = s < 0 ? Bone.ArmL : Bone.ArmR;
                float length = shape.Arm / h, fore = shape.Forearm / h;
                Panel(arm, cloth.Coat, 3, 10,
                    new Ring(-length, 0.035f, 0.037f), new Ring(-length * 0.60f, 0.041f, 0.043f),
                    new Ring(-0.025f, 0.051f, 0.053f), new Ring(0.015f, 0.041f, 0.045f),
                    new Ring(0.034f, 0.017f, 0.021f));
                Panel(arm + 1, cloth.Linen, 3, 10,
                    new Ring(-fore * 0.76f, 0.025f, 0.025f), new Ring(-0.067f, 0.04f, 0.039f),
                    new Ring(0.021f, 0.034f, 0.034f));
                Panel(arm + 1, leather, 1, 10,
                    new Ring(-fore * 0.86f, 0.026f, 0.025f), new Ring(-fore * 0.61f, 0.034f, 0.034f));
                Oval(arm + 2, cloth.Skin, 0, 9, 0, 0, 0, 0.022f, 0.046f, 0.029f);
                Oval(arm + 2, cloth.Skin, 0, 7, -s * 0.015f, 0.004f, 0.021f, 0.012f, 0.025f, 0.014f);
                var thigh = s < 0 ? Bone.ThighL : Bone.ThighR;
                float a = shape.Thigh / h, b = shape.Shin / h;
                Panel(thigh, wool, 3, 11, new Ring(-a - 0.016f, 0.038f, 0.042f),
                    new Ring(-a * 0.7f, 0.049f, 0.051f), new Ring(-0.05f, hip * 0.49f, 0.066f),
                    new Ring(0.022f, hip * 0.48f, 0.063f));
                Panel(thigh + 1, wool, 3, 10,
                    new Ring(-b * 0.48f, 0.038f, 0.044f), new Ring(0.024f, 0.041f, 0.042f));
                Panel(thigh + 1, leather, 1, 11, new Ring(-b, 0.036f, 0.034f),
                    new Ring(-b * 0.72f, 0.034f, 0.041f), new Ring(-b * 0.36f, 0.047f, 0.05f));
                Panel(thigh + 1, boots, 1, 11, new Ring(-b * 0.43f, 0.049f, 0.052f),
                    new Ring(-b * 0.31f, 0.052f, 0.055f));
                Panel(thigh + 2, boots, 1, 12, new Ring(-0.048f, 0.042f, 0.084f, 0, 0.039f),
                    new Ring(-0.037f, 0.044f, 0.086f, 0, 0.039f));
                Panel(thigh + 2, leather, 1, 12, new Ring(-0.037f, 0.043f, 0.083f, 0, 0.039f),
                    new Ring(-0.013f, 0.041f, 0.081f, 0, 0.039f), new Ring(0.02f, 0.035f, 0.037f));
            }
        }

        void Face(ulong identity, Wardrobe cloth)
        {
            float cheek = 0.053f + 0.009f * Rules.Unit(identity, 0x55);
            float jaw = 0.03f + 0.017f * Rules.Unit(identity, 0x56);
            float brow = 0.019f + 0.006f * Rules.Unit(identity, 0x57);
            Panel(Bone.Head, cloth.Skin, 0, 16,
                new Ring(-0.068f, 0.022f, 0.026f, 0, 0.025f),
                new Ring(-0.047f, jaw, 0.044f, 0, 0.011f),
                new Ring(-0.009f, cheek, 0.056f), new Ring(0.032f, cheek, 0.058f),
                new Ring(0.068f, 0.041f, 0.043f));
            Oval(Bone.Head, cloth.Skin, 0, 9, 0, -0.012f, 0.054f, 0.009f, 0.018f, 0.012f);
            Oval(Bone.Mouth, 0x673532, 0, 9, 0, 0, 0, 0.017f, 0.005f, 0.003f);
            for (int s = -1; s <= 1; s += 2)
            {
                Oval(Bone.Head, cloth.Skin, 0, 8, cheek * s, -0.008f, -0.004f, 0.009f, 0.018f, 0.014f);
                var eye = s < 0 ? Bone.EyeL : Bone.EyeR;
                Oval(eye, 0xffebc1, 0, 10, 0, 0, 0, 0.0128f, 0.0076f, 0.005f);
                Oval(eye + 1, 0x2f2729, 0, 8, 0, 0, 0, 0.0056f, 0.007f, 0.0027f);
                Oval(eye + 1, 0xffe3a2, 0, 6, -0.0017f, 0.0029f, 0.002f, 0.0015f, 0.0014f, 0.001f);
                Oval(Bone.Head, cloth.Hair, 0, 8, s * 0.023f, brow, 0.053f, 0.016f, 0.0038f, 0.0036f);
                Panel(Bone.Head, cloth.Hair, 0, 7, new Ring(-0.015f, 0.004f, 0.004f, cheek * s, 0.026f),
                    new Ring(0.036f, 0.013f, 0.022f, s * 0.052f, 0.018f));
            }
            Panel(Bone.Head, cloth.Hair, 0, 14, new Ring(-0.047f, 0.039f, 0.026f, 0, -0.039f),
                new Ring(0.008f, cheek + 0.002f, 0.05f, 0, -0.023f),
                new Ring(0.039f, cheek + 0.006f, 0.067f, 0, -0.004f),
                new Ring(0.066f, 0.055f, 0.056f), new Ring(0.084f, 0.024f, 0.028f, -0.012f));
            float sweep = Rules.Unit(identity, 0x58) < 0.5f ? 1 : -1;
            for (int i = -2; i <= 2; ++i)
                Panel(Bone.Head, cloth.Hair, 0, 7,
                    new Ring(0.02f + 0.013f * Rules.Unit(identity, (ulong)(0x61 + i)),
                        0.003f, 0.004f, i * 0.018f + sweep * 0.008f, 0.059f - i * i * 0.003f),
                    new Ring(0.052f, 0.016f, 0.014f, i * 0.019f, 0.05f - i * i * 0.0026f),
                    new Ring(0.072f, 0.009f, 0.009f, i * 0.016f - sweep * 0.012f, 0.028f));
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
                    var across = new Vector3(z * row.W, 0, -x * row.D);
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
