using System;
using System.Numerics;
using Labyrinth.Contracts;
using static Labyrinth.Motion.Wardrobe;

namespace Labyrinth.Motion
{
    internal sealed partial class Tailor
    {
        const uint Ink = 0x244556, Brass = 0xd79851, Leather = 0x78432d, Sole = 0x452e2d;
        const byte Matte = 0, Hide = 1, Metal = 2, Cloth = 3;

        void Dress(BodyShape shape, Wardrobe cloth)
        {
            float shoulder = shape.Shoulders / h, hip = shape.Hips / h;
            Garment cut = cloth.Cut;
            uint dye = cloth.Coat;
            uint shade = Mix(dye, Ink, 0.56f);
            uint breeches = Mix(0x313547, dye, 0.25f + 0.27f * Rules.Unit(shape.Identity, 0x63));
            uint linen = cloth.Linen;
            Panel(Bone.Pelvis, breeches, Cloth, 14,
                new Ring(-0.043f, hip * 0.83f, 0.06f), new Ring(-0.004f, hip * 0.99f, 0.069f),
                new Ring(0.046f, hip * 0.91f, 0.068f), new Ring(0.093f, hip * 0.78f, 0.063f));
            Panel(Bone.Chest, dye, Cloth, 16,
                new Ring(-0.221f, hip * 0.81f, 0.069f),
                new Ring(-0.186f, hip * 0.84f, 0.071f), new Ring(-0.177f, hip * 0.91f, 0.077f),
                new Ring(-0.165f, hip * 0.89f, 0.075f), new Ring(-0.151f, hip * 0.83f, 0.067f),
                new Ring(-0.132f, shoulder * 0.45f, 0.073f),
                new Ring(-0.105f, shoulder * 0.443f, 0.074f), new Ring(-0.042f, shoulder * 0.524f, 0.079f),
                new Ring(0.013f, shoulder * 0.562f, 0.066f), new Ring(0.036f, shoulder * 0.391f, 0.055f),
                new Ring(0.055f, 0.046f, 0.042f));
            Panel(Bone.Neck, cloth.Skin, Matte, 12,
                new Ring(-0.047f, 0.039f, 0.034f), new Ring(-0.006f, 0.029f, 0.031f),
                new Ring(0.034f, 0.03f, 0.031f));

            if (cut == Garment.Vest)
            {
                // Open lapels and a gathered shirt with a side knot.
                Panel(Bone.Chest, linen, Cloth, 10,
                    new Ring(-0.204f, 0.031f, 0.009f, 0, 0.067f),
                    new Ring(-0.056f, 0.026f, 0.012f, 0, 0.079f),
                    new Ring(0.026f, 0.043f, 0.013f, 0, 0.055f));
                foreach (int side in new[] { -1, 1 })
                    Panel(Bone.Chest, shade, Cloth, 7,
                        new Ring(-0.176f, 0.009f, 0.007f, side * 0.031f, 0.071f),
                        new Ring(-0.027f, 0.015f, 0.012f, side * 0.034f, 0.075f),
                        new Ring(0.036f, 0.013f, 0.024f, side * 0.052f, 0.039f));
                Sash(hip, cloth.Sash, 0.038f);
                Tie(Bone.Chest, cloth.Sash, 0.067f, -0.209f, 0.063f);
            }
            else if (cut == Garment.Smock)
            {
                Skirt(hip, cut, dye, shade, 0.095f);
                Panel(Bone.Neck, cloth.Sash, Cloth, 12, new Ring(-0.047f, 0.082f, 0.068f),
                    new Ring(-0.018f, 0.06f, 0.063f), new Ring(0.002f, 0.049f, 0.051f));
                Tie(Bone.Chest, cloth.Sash, -0.028f, 0.018f, 0.068f);
                Sash(hip, Leather, 0.018f);
                Pocket(hip * 0.67f, -0.202f, 0.066f, Leather, 0.032f);
            }
            else if (cut == Garment.Apron)
            {
                uint canvas = Mix(linen, 0x855637, 0.32f);
                Skirt(hip, cut, canvas, Mix(canvas, shade, 0.41f), 0.174f);
                Panel(Bone.Chest, canvas, Cloth, 12,
                    new Ring(-0.213f, hip * 0.72f, 0.026f, 0, 0.056f),
                    new Ring(-0.054f, 0.061f, 0.016f, 0, 0.077f));
                Sash(hip, shade, 0.029f);
                foreach (int s in new[] { -1, 1 })
                    Panel(Bone.Chest, Leather, Hide, 7,
                        new Ring(-0.08f, 0.008f, 0.006f, s * 0.044f, 0.087f),
                        new Ring(0.005f, 0.009f, 0.008f, s * 0.068f, 0.057f),
                        new Ring(0.043f, 0.009f, 0.02f, s * 0.066f, 0.013f));
                Pocket(-0.017f, -0.206f, 0.087f, shade, 0.046f);
            }
            else if (cut == Garment.Mantle)
            {
                // A close neck and a second, broader shoulder line.
                Panel(Bone.Chest, shade, Cloth, 16,
                    new Ring(-0.083f, shoulder * 0.688f, 0.097f),
                    new Ring(0.016f, shoulder * 0.614f, 0.085f), new Ring(0.06f, 0.06f, 0.056f));
                Panel(Bone.Chest, cloth.Sash, Cloth, 16,
                    new Ring(-0.082f, shoulder * 0.697f, 0.098f),
                    new Ring(-0.073f, shoulder * 0.692f, 0.098f));
                Oval(Bone.Chest, Brass, Metal, 9, 0.052f, -0.023f, 0.085f, 0.02f, 0.02f, 0.009f);
                Sash(hip, cloth.Sash, 0.048f);
            }
            else
            {
                Skirt(hip, cut, dye, Mix(dye, Ink, 0.32f), 0.139f);
                Panel(Bone.Neck, shade, Cloth, 12,
                    new Ring(-0.043f, 0.074f, 0.064f), new Ring(-0.027f, 0.061f, 0.061f),
                    new Ring(-0.019f, 0.063f, 0.064f), new Ring(-0.009f, 0.048f, 0.048f),
                    new Ring(0.002f, 0.051f, 0.05f), new Ring(0.004f, 0.048f, 0.045f));
                Panel(Bone.Chest, Mix(dye, 0xecc588, 0.32f), Cloth, 8,
                    new Ring(-0.196f, 0.014f, 0.006f, -0.027f, 0.079f),
                    new Ring(-0.112f, 0.014f, 0.006f, -0.023f, 0.078f),
                    new Ring(-0.052f, 0.016f, 0.007f, -0.02f, 0.082f),
                    new Ring(-0.023f, 0.017f, 0.009f, 0.001f, 0.082f),
                    new Ring(0.041f, 0.024f, 0.011f, 0.045f, 0.048f));
                for (int i = 0; i < 3; ++i)
                    Oval(Bone.Chest, Brass, Metal, 7, -0.022f, -0.161f + i * 0.053f,
                         0.083f + i * 0.002f, 0.006f, 0.006f, 0.004f);
                Sash(hip, Leather, 0.027f);
                Pocket(-hip * 0.68f, -0.202f, 0.066f, Leather, 0.031f);
            }
            for (int s = -1; s <= 1; s += 2)
            {
                Sleeve(s < 0 ? Bone.ArmL : Bone.ArmR, s, shape, cloth);
                Trouser(s < 0 ? Bone.ThighL : Bone.ThighR, shape, cloth, breeches);
            }
        }

        // Sew the waist to the torso and let each side travel with its thigh.
        // The smock and apron bridge the front. A jacket opens as the legs part.
        void Skirt(float hip, Garment cut, uint dye, uint border, float drop)
        {
            bool apron = cut == Garment.Apron;
            bool open = cut == Garment.Jacket;
            int columns = apron ? 5 : 13;
            int first = Vertices.Count;
            for (int side = -1; side <= 1; side += 2)
            {
                Bone leg = side < 0 ? Bone.ThighL : Bone.ThighR;
                int start = Vertices.Count;
                for (int row = 0; row < 4; ++row)
                for (int i = 0; i < columns; ++i)
                {
                    bool waist = row == 3;
                    float angle = i * MathF.PI / 12;
                    float x = MathF.Sin(angle), z = MathF.Cos(angle);
                    float along = x * (1 + 0.22f * z * z);
                    float outwards = z * (1 + 0.37f * x * x);
                    float ease = row < 2 ? 1.14f : 1.07f;
                    if (i == 0)
                    {
                        along = open ? (row < 2 ? 0.125f : 0.02f) : 0.17f;
                        if (!open) x = 0.17f;
                    }
                    float curve = open ? 0.039f * MathF.Max(0, z) * (1 - x) : 0.009f * x;
                    float level = row < 2 ? -drop + curve + 0.012f * row : -0.012f;
                    float depth = row < 2 ? 0.093f : 0.083f;
                    var at = waist ? new Vector3(side * x * hip * 0.86f, -0.202f, z * 0.074f) :
                        new Vector3(side * hip * (along * ease - 0.5f), level, outwards * depth);
                    var normal = Vector3.Normalize(new Vector3(side * x * 0.82f, -0.116f, z));
                    Vertices.Add(new Sample(at * h, normal, row == 0 ? border : dye, Cloth, waist ? Bone.Chest : leg));
                    if (row == 0) continue;
                    int a = start + (row - 1) * columns + i;
                    if (i > 0)
                    {
                        int l = side > 0 ? a - 1 : a, r = side > 0 ? a : a - 1;
                        Triangle(l, r, r + columns); Triangle(l, r + columns, l + columns);
                    }
                    else if (!open && side > 0)
                    {
                        int l = first + (row - 1) * columns;
                        Triangle(l, a, a + columns); Triangle(l, a + columns, l + columns);
                    }
                }
            }
        }

        void Sash(float hip, uint dye, float width)
        {
            Panel(Bone.Chest, dye, Cloth, 16,
                new Ring(-0.205f - width / 2, hip * 0.914f, 0.086f),
                new Ring(-0.205f - width * 0.29f, hip * 0.932f, 0.089f),
                new Ring(-0.205f + width * 0.29f, hip * 0.922f, 0.088f),
                new Ring(-0.205f + width / 2, hip * 0.898f, 0.085f));
            if (dye == Leather)
            {
                Panel(Bone.Chest, Brass, Metal, 6,
                    new Ring(-0.217f, 0.021f, 0.005f, 0.002f, 0.087f),
                    new Ring(-0.194f, 0.021f, 0.005f, 0.002f, 0.087f));
                Panel(Bone.Chest, Sole, Hide, 6,
                    new Ring(-0.213f, 0.015f, 0.006f, 0.002f, 0.088f),
                    new Ring(-0.198f, 0.015f, 0.006f, 0.002f, 0.088f));
            }
        }

        void Tie(Bone joint, uint color, float x, float y, float z)
        {
            Oval(joint, color, Cloth, 8, x, y, z, 0.024f, 0.021f, 0.019f);
            for (int i = 0; i < 2; ++i)
                Panel(joint, color, Cloth, 7,
                    new Ring(y - 0.112f + 0.031f * i, 0.016f, 0.007f, x + (i == 0 ? -0.02f : 0.026f), z + 0.031f),
                    new Ring(y, 0.011f, 0.009f, x, z + 0.005f));
        }

        void Pocket(float x, float y, float z, uint dye, float size)
        {
            Panel(Bone.Chest, dye, Hide, 9,
                new Ring(y - 0.064f, size * 0.82f, 0.016f, x, z),
                new Ring(y - 0.046f, size, 0.023f, x, z),
                new Ring(y - 0.027f, size, 0.019f, x, z),
                new Ring(y - 0.023f, size * 1.07f, 0.025f, x, z),
                new Ring(y, size, 0.022f, x, z));
            Oval(Bone.Chest, Brass, Metal, 7, x, y - 0.014f, z + 0.023f, 0.006f, 0.006f, 0.004f);
        }

        void Sleeve(Bone arm, int side, BodyShape shape, Wardrobe cloth)
        {
            float a = shape.Arm / h, b = shape.Forearm / h;
            bool rolled = cloth.Cut == Garment.Apron || cloth.Cut == Garment.Vest;
            bool smock = cloth.Cut == Garment.Smock;
            uint upper = cloth.Cut == Garment.Vest ? cloth.Linen : cloth.Coat;
            float cap = rolled ? 0.049f : 0.042f;
            Panel(arm, upper, Cloth, 11,
                new Ring(-a - 0.009f, 0.031f, 0.033f),
                new Ring(-a + 0.009f, 0.039f, 0.041f),
                new Ring(-a + 0.021f, 0.036f, 0.038f),
                new Ring(-a + 0.032f, 0.04f, 0.044f),
                new Ring(-a * 0.75f, cap * 0.87f, cap * 0.92f),
                new Ring(-a * 0.53f, cap * 0.94f, cap * 0.99f),
                new Ring(-0.038f, cap, cap * 1.09f),
                new Ring(0.013f, cap * 0.84f, cap * 0.95f),
                new Ring(0.034f, 0.019f, 0.021f, -side * 0.012f));
            if (rolled)
            {
                Panel(arm + 1, cloth.Skin, Matte, 10,
                    new Ring(-b + 0.024f, 0.016f, 0.018f), new Ring(-0.077f, 0.031f, 0.034f),
                    new Ring(0.022f, 0.032f, 0.032f));
                Panel(arm + 1, cloth.Linen, Cloth, 11, new Ring(-0.054f, 0.037f, 0.038f),
                    new Ring(-0.043f, 0.044f, 0.044f), new Ring(-0.018f, 0.046f, 0.047f),
                    new Ring(0.022f, 0.036f, 0.039f));
            }
            else
            {
                float width = smock ? 0.031f : 0.024f;
                Panel(arm + 1, upper, Cloth, 11,
                    new Ring(-b + 0.068f, width, width),
                    new Ring(-0.102f, 0.037f, 0.038f),
                    new Ring(-0.083f, 0.04f, 0.041f),
                    new Ring(-0.04f, 0.039f, 0.039f),
                    new Ring(-0.026f, 0.043f, 0.044f),
                    new Ring(-0.017f, 0.039f, 0.039f),
                    new Ring(0.021f, 0.033f, 0.035f));
                Panel(arm + 1, cloth.Skin, Matte, 10,
                    new Ring(-b + 0.024f, 0.016f, 0.018f), new Ring(-b + 0.07f, 0.021f, 0.023f));
                Panel(arm + 1, smock ? cloth.Sash : Leather, smock ? Cloth : Hide, 10,
                    new Ring(-b + 0.052f, width, width), new Ring(-b + 0.075f, width + 0.004f, width + 0.004f),
                    new Ring(-b + 0.089f, 0.038f, 0.038f),
                    new Ring(-b + 0.093f, 0.037f, 0.037f));
                Panel(arm + 1, cloth.Linen, Cloth, 10,
                    new Ring(-b + 0.054f, width + 0.001f, width + 0.001f),
                    new Ring(-b + 0.057f, width + 0.002f, width + 0.002f));
            }
            Palm(arm + 2, side, cloth.Skin);
        }

        // The grip origin is inside the bronze tube. Keep the heel of the
        // hand on its near side and curl separate digits around the outside.
        internal const float Finger = 0.006f, Thumb = 0.0075f;

        void Palm(Bone hand, int side, uint skin)
        {
            float rail = Harbor.RailThickness / h;
            Panel(hand, skin, Matte, 10,
                new Ring(rail, 0.011f, 0.024f, side * 0.011f),
                new Ring(rail + 0.008f, 0.016f, 0.026f, side * 0.009f),
                new Ring(rail + 0.020f, 0.015f, 0.020f, side * 0.004f),
                new Ring(rail + 0.028f, 0.010f, 0.014f));
            for (int i = 0; i < 4; ++i)
                Digit(hand, side, skin, rail, (1.5f - i) * 0.0118f,
                      i == 3 ? 0.0053f : Finger, i == 3 ? 3.25f : i == 1 ? 3.86f : 3.62f);
            Digit(hand, side, skin, rail, 0.024f, Thumb, -1.92f);
        }

        void Digit(Bone hand, int side, uint skin, float rail, float z, float radius, float curl)
        {
            const int sides = 7, rows = 9;
            int start = Vertices.Count;
            bool thumb = curl < 0;
            void Face(int a, int b, int c)
            {
                if ((side < 0) == thumb) Triangle(a, b, c);
                else Triangle(a, c, b);
            }
            for (int i = 0; i < rows; ++i)
            {
                float t = i / (rows - 1f);
                float angle = (thumb ? -0.18f : 0.25f) * (1 - t) + curl * t;
                float width = radius * (i == rows - 1 ? 0.51f : i == rows - 2 ? 0.83f :
                                           i == 2 || i == 5 ? 1.035f : 0.95f);
                var radial = new Vector3(side * MathF.Sin(angle), MathF.Cos(angle), 0);
                float offset = thumb ? z * (0.61f + 0.39f * MathF.Sin(t * 2.4f)) : z;
                var center = radial * (rail + radius) + Vector3.UnitZ * offset;
                for (int j = 0; j < sides; ++j)
                {
                    float phi = 2 * MathF.PI * j / sides;
                    var normal = radial * MathF.Cos(phi) + Vector3.UnitZ * MathF.Sin(phi);
                    // Follow the curvature along the rail too. A tangent
                    // cylinder would bury the two outside fingertips.
                    var at = (center + normal * width) * h;
                    float radialDistance = Harbor.RailRadius + at.Y;
                    at.Y = MathF.Sqrt(radialDistance * radialDistance - at.Z * at.Z) - Harbor.RailRadius;
                    var surface = Vector3.Normalize(normal + Vector3.UnitZ * (normal.Y * at.Z / radialDistance));
                    float outside = MathF.Cos(phi);
                    float knuckle = i == 2 || i == 5 ? 0.12f : 0;
                    float crease = i == 3 || i == 6 ? 0.075f : 0;
                    float level = 0.92f + 0.068f * outside - crease - (i == 0 ? 0.13f : 0);
                    uint tint = Tone(skin, level, knuckle + 0.09f * t);
                    if (i >= 6 && i < rows - 1 && outside > 0.51f)
                        tint = Mix(tint, 0xffd9bc, (i == 7 ? 0.24f : 0.14f) * outside);
                    Vertices.Add(new Sample(at, surface, tint, Matte, hand));
                    if (i == 0) continue;
                    int a = start + (i - 1) * sides + j, b = start + (i - 1) * sides + (j + 1) % sides;
                    Face(a, b, b + sides); Face(a, b + sides, a + sides);
                }
            }
            int end = start + (rows - 1) * sides;
            for (int j = 1; j < sides - 1; ++j)
            {
                Face(start, start + j + 1, start + j);
                Face(end, end + j, end + j + 1);
            }
        }

        void Trouser(Bone thigh, BodyShape shape, Wardrobe cloth, uint dye)
        {
            float a = shape.Thigh / h, b = shape.Shin / h;
            bool loose = cloth.Cut == Garment.Mantle || cloth.Cut == Garment.Smock;
            float cuff = cloth.Cut == Garment.Jacket ? 0.24f : loose ? 0.51f : 0.69f;
            float knee = loose ? 0.055f : 0.041f;
            Panel(thigh, dye, Cloth, 11, new Ring(-a - 0.016f, knee, knee * 1.07f),
                new Ring(-a + 0.019f, knee * 1.04f, knee * 1.13f),
                new Ring(-a + 0.042f, knee, knee * 1.04f),
                new Ring(-a * 0.67f, knee + 0.009f, knee + 0.014f),
                new Ring(-0.055f, shape.Hips / h * 0.49f, 0.064f), new Ring(0.023f, shape.Hips / h * 0.48f, 0.061f));
            Panel(thigh + 1, dye, Cloth, 11, new Ring(-b * (cuff + 0.09f), 0.036f, 0.037f),
                new Ring(-b * (cuff - 0.077f), knee, knee), new Ring(0.027f, knee, knee));
            uint boot = cloth.Cut == Garment.Jacket ? Sole : Leather;
            Panel(thigh + 1, boot, Hide, 11, new Ring(-b, 0.034f, 0.034f),
                new Ring(-b * 0.8f, 0.033f, 0.039f), new Ring(-b * cuff, 0.047f, 0.046f));
            Panel(thigh + 1, Mix(boot, Ink, 0.47f), Hide, 11, new Ring(-b * (cuff + 0.083f), 0.046f, 0.049f),
                new Ring(-b * (cuff - 0.026f), 0.051f, 0.054f));
            Panel(thigh + 2, Sole, Hide, 12, new Ring(-0.048f, 0.039f, 0.079f, 0, 0.038f),
                new Ring(-0.036f, 0.041f, 0.081f, 0, 0.038f));
            Panel(thigh + 2, boot, Hide, 12, new Ring(-0.036f, 0.041f, 0.079f, 0, 0.038f),
                new Ring(-0.016f, 0.038f, 0.076f, 0, 0.037f), new Ring(0.021f, 0.034f, 0.037f));
        }
    }
}
