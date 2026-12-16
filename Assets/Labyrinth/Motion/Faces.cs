using System;
using System.Numerics;
using Labyrinth.Contracts;
using static Labyrinth.Motion.Wardrobe;

namespace Labyrinth.Motion
{
    internal sealed partial class Tailor
    {
        void Face(ulong identity, Wardrobe cloth)
        {
            float trait = Rules.Unit(cloth.People, 0x90);
            float age = Rules.Ease((cloth.Age - 26) / 46f);
            float cheek = 0.0505f + 0.01f * Rules.Unit(identity, 0x55) + 0.002f * trait;
            float jaw = 0.032f + 0.017f * Rules.Unit(identity, 0x56) + 0.0015f * age;
            float chin = 0.059f + 0.012f * Rules.Unit(identity, 0x57);
            float bridge = 0.006f + 0.005f * trait + 0.002f * Rules.Unit(identity, 0x58);
            float tip = 0.058f + 0.006f * Rules.Unit(identity, 0x59);
            uint skin = cloth.Skin;
            uint lip = Mix(skin, 0x702e32, 0.54f);
            uint brow = Mix(cloth.Hair, 0x392628, 0.41f);
            uint iris = Mix(0x422b24, 0x335b55, Rules.Unit(identity, 0x5a));
            float width = 0.014f + 0.007f * Rules.Unit(identity, 0x5b);
            Panel(Bone.Head, skin, Matte, 18,
                new Ring(-chin, jaw * 0.48f, 0.025f, 0, 0.022f),
                new Ring(-chin + 0.0065f, jaw * 0.77f, 0.037f, 0, 0.015f),
                new Ring(-0.045f, jaw, 0.045f, 0, 0.010f),
                new Ring(-0.024f, cheek * 0.93f, 0.052f, 0, 0.004f, 0.17f),
                new Ring(-0.008f, cheek, 0.055f, fullness: 0.36f),
                new Ring(0.007f, cheek * 0.985f, 0.053f, fullness: 0.42f),
                new Ring(0.025f, cheek, 0.058f, fullness: 0.23f),
                new Ring(0.066f, 0.043f, 0.046f));
            Panel(Bone.Head, skin, Matte, 9,
                new Ring(-0.021f, bridge * 0.68f, 0.004f, 0, 0.055f),
                new Ring(-0.016f, bridge, 0.006f, 0, tip),
                new Ring(-0.011f, bridge * 0.72f, 0.006f, 0, tip - 0.002f),
                new Ring(0.001f, bridge * 0.54f, 0.005f, 0, 0.054f),
                new Ring(0.016f, bridge * 0.73f, 0.003f, 0, 0.052f));
            float smile = 0.012f * Rules.Unit(identity, 0x5f) - 0.0025f;
            Oval(Bone.Mouth, lip, Matte, 10, 0, -0.003f, -0.0005f, width * 0.79f, 0.006f, 0.0027f);
            Stroke(Bone.Mouth, 0x522931, new Vector3(-width, smile, -0.0026f),
                new Vector3(0, -smile, 0.008f), new Vector3(width, smile, -0.0026f), 0.0036f, 0.0016f);
            float aperture = 0.0068f + 0.0018f * Rules.Unit(identity, 0x5c) - age * 0.0011f;
            float slant = 0.006f * (Rules.Unit(identity, 0x5d) - 0.5f);
            float browHeight = 0.017f + 0.006f * Rules.Unit(identity, 0x5e);
            for (int s = -1; s <= 1; s += 2)
            {
                var eye = s < 0 ? Bone.EyeL : Bone.EyeR;
                Oval(Bone.Head, skin, Matte, 9, cheek * s, -0.009f, -0.005f, 0.009f, 0.018f, 0.014f);
                Oval(Bone.Head, Mix(skin, lip, 0.68f), Matte, 8, s * bridge * 0.54f, -0.0187f, tip,
                     0.0024f, 0.0012f, 0.002f);
                // The entire lid and iris follow the same blink transform.
                Stroke(eye, 0xffe3be, new Vector3(-0.013f * s, -0.0005f, -0.0009f),
                    new Vector3(0.001f * s, 0, 0.0028f), new Vector3(0.014f * s, 0.0007f, -0.007f),
                    aperture, 0.0058f);
                Stroke(eye, brow, new Vector3(-0.0125f * s, -0.0008f, 0.0005f),
                    new Vector3(0.0005f * s, aperture * 1.85f, 0.0073f),
                    new Vector3(0.014f * s, 0.001f + slant, -0.002f), 0.0017f, 0.0015f);
                Oval(eye + 1, iris, Matte, 9, 0, 0, -0.0008f, 0.0058f, aperture * 0.88f, 0.0015f);
                Oval(eye + 1, 0x211b23, Matte, 8, 0, 0, 0.0003f, 0.0036f, aperture * 0.68f, 0.0012f);
                Oval(eye + 1, 0xfff1d2, Matte, 6, -0.0017f, 0.0024f, 0.0015f, 0.0015f, 0.0015f, 0.0007f);
                Stroke(Bone.Head, brow, new Vector3(0.008f * s, browHeight - slant, 0.056f),
                    new Vector3(0.023f * s, browHeight + 0.0067f, 0.059f),
                    new Vector3(0.041f * s, browHeight - 0.001f, 0.046f), 0.0031f, 0.0025f);
                if (age > 0.46f)
                    Stroke(Bone.Head, Mix(skin, lip, 0.43f), new Vector3(s * 0.018f, -0.004f, 0.050f),
                        new Vector3(0.028f * s, -0.008f, 0.049f),
                        new Vector3(0.04f * s, -0.003f, 0.037f), 0.00087f, 0.001f);
            }
            Hair(identity, cloth, cheek, chin);
        }

        // A taper along a quadratic arc lets the lids and brows follow the cheek.
        void Stroke(Bone joint, uint color, Vector3 from, Vector3 control, Vector3 to, float width, float depth)
        {
            const int samples = 7, sides = 6;
            int start = Vertices.Count;
            for (int i = 0; i < samples; i++)
            {
                float t = i / (samples - 1f);
                var left = Vector3.Lerp(from, control, t);
                var right = Vector3.Lerp(control, to, t);
                var center = Vector3.Lerp(left, right, t);
                var along = Vector3.Normalize(right - left);
                var up = Vector3.Normalize(Vector3.Cross(Vector3.UnitZ, along));
                var front = Vector3.Cross(along, up);
                float taper = 0.15f + 0.85f * MathF.Sin(MathF.PI * t);
                for (int j = 0; j < sides; ++j)
                {
                    float angle = j * 2 * MathF.PI / sides;
                    var vertical = -up * MathF.Sin(angle);
                    var outward = front * MathF.Cos(angle);
                    var at = center + (vertical * width + outward * depth) * taper;
                    Vertices.Add(new Sample(at * h, vertical + outward, color, Matte, joint));
                    if (i == 0) continue;
                    int a = start + (i - 1) * sides + j, b = start + (i - 1) * sides + (j + 1) % sides;
                    Triangle(a, b, b + sides); Triangle(a, b + sides, a + sides);
                }
            }
        }

        void Hair(ulong id, Wardrobe cloth, float cheek, float chin)
        {
            float side = Rules.Unit(id, 0x64) < 0.5f ? 1 : -1;
            int cut = (int)(Rules.Stream(id, 0x65) % 6);
            uint hair = cloth.Hair;
            uint light = Mix(hair, 0xcc9e6f, 0.18f);
            float fall = cut == 2 || cut == 4 ? -0.091f : -0.046f;
            Panel(Bone.Head, hair, Matte, 16,
                new Ring(fall, 0.037f, 0.018f, 0, -0.049f),
                new Ring(-0.015f, cheek + 0.002f, 0.045f, 0, -0.033f),
                new Ring(0.015f, cheek + 0.003f, 0.052f, 0, -0.021f),
                new Ring(0.045f, cheek + 0.006f, 0.067f, 0, -0.004f),
                new Ring(0.067f, 0.055f, 0.055f), new Ring(0.081f, 0.026f, 0.025f, -0.009f * side));
            if (cut == 0)
            {
                // Gathered at the nape with a coloured tie.
                Oval(Bone.Head, hair, Matte, 12, side * 0.029f, 0.068f, -0.056f,
                     0.041f, 0.035f, 0.044f);
                Oval(Bone.Head, light, Matte, 12, side * 0.013f, 0.066f, -0.053f,
                     0.046f, 0.033f, 0.045f);
                Panel(Bone.Head, cloth.Sash, Cloth, 12,
                    new Ring(0.033f, cheek + 0.011f, 0.071f, 0, -0.002f),
                    new Ring(0.04f, cheek + 0.013f, 0.073f, 0, -0.002f),
                    new Ring(0.054f, cheek + 0.012f, 0.072f, 0, -0.003f));
                Oval(Bone.Head, cloth.Sash, Cloth, 8, -0.066f * side, 0.037f, -0.001f, 0.013f, 0.015f, 0.022f);
                for (int i = 0; i < 3; i++)
                    Panel(Bone.Head, i == 1 ? hair : light, Matte, 8,
                        new Ring(0.018f + i * 0.004f, 0.002f, 0.003f, (0.035f - 0.012f * i) * side, 0.059f),
                        new Ring(0.037f, 0.011f, 0.007f, (0.031f - 0.016f * i) * side, 0.06f));
                for (int s = -1; s <= 1; s += 2)
                    Panel(Bone.Head, light, Matte, 8,
                        new Ring(-0.037f, 0.003f, 0.003f, s * cheek, 0.017f),
                        new Ring(0.012f, 0.008f, 0.014f, s * cheek, 0.024f),
                        new Ring(0.044f, 0.01f, 0.02f, s * 0.049f, 0.021f));
            }
            else if (cut == 1)
            {
                // Shallow watch cap with an off-centre crown.
                var wool = Mix(cloth.Coat, Ink, 0.53f);
                float offset = (0.01f + 0.029f * Rules.Unit(id, 0x68)) * side;
                float rise = 0.09f + 0.022f * Rules.Unit(id, 0x69);
                Panel(Bone.Head, wool, Cloth, 16,
                    new Ring(0.036f, cheek + 0.009f, 0.072f), new Ring(0.058f, 0.071f, 0.073f),
                    new Ring(0.074f, 0.069f, 0.067f, offset * 0.46f, -0.007f),
                    new Ring(rise - 0.007f, 0.046f, 0.049f, offset * 0.82f, -0.018f),
                    new Ring(rise, 0.026f, 0.022f, offset, -0.027f),
                    new Ring(rise + 0.002f, 0.011f, 0.01f, offset, -0.03f));
                uint roll = Mix(wool, cloth.Sash, 0.25f);
                Panel(Bone.Head, roll, Cloth, 16,
                    new Ring(0.033f, 0.067f, 0.072f), new Ring(0.037f, 0.074f, 0.077f),
                    new Ring(0.049f, 0.076f, 0.079f), new Ring(0.054f, 0.071f, 0.075f));
                Panel(Bone.Head, Mix(roll, cloth.Sash, 0.44f), Cloth, 16,
                    new Ring(0.042f, 0.076f, 0.079f), new Ring(0.045f, 0.077f, 0.08f));
                for (int s = -1; s <= 1; s += 2)
                    Panel(Bone.Head, hair, Matte, 8,
                        new Ring(-0.007f, 0.004f, 0.006f, s * cheek, 0.02f),
                        new Ring(0.02f, 0.011f, 0.017f, s * cheek, 0.024f),
                        new Ring(0.039f, 0.012f, 0.024f, s * 0.045f, 0.025f));
            }
            else if (cut == 2)
            {
                // A soft brim, leather band and hair over one shoulder.
                float brim = 0.093f + 0.027f * Rules.Unit(id, 0x67);
                Panel(Bone.Head, Mix(Leather, cloth.Linen, Rules.Unit(id, 0x69) * 0.64f), Hide, 18,
                    new Ring(0.042f, brim, brim), new Ring(0.046f, brim + 0.004f, brim + 0.005f),
                    new Ring(0.054f, 0.067f, 0.068f), new Ring(0.089f, 0.059f, 0.061f),
                    new Ring(0.096f, 0.054f, 0.052f), new Ring(0.099f, 0.043f, 0.044f, 0.004f * side));
                Panel(Bone.Head, cloth.Sash, Cloth, 16,
                    new Ring(0.054f, 0.069f, 0.07f), new Ring(0.067f, 0.065f, 0.068f));
                Panel(Bone.Head, hair, Matte, 10,
                    new Ring(-0.126f, 0.014f, 0.013f, side * 0.067f, 0.021f),
                    new Ring(-0.061f, 0.023f, 0.022f, side * 0.058f, -0.018f),
                    new Ring(0.037f, 0.021f, 0.03f, side * 0.045f, -0.027f));
            }
            else if (cut == 3)
            {
                // Short, uneven curls around a high forehead.
                for (int i = 0; i < 12; ++i)
                {
                    float angle = 2 * MathF.PI * i / 12;
                    float r = 0.017f + 0.009f * Rules.Unit(id, (ulong)(0x101 + i));
                    Oval(Bone.Head, i % 3 == 0 ? light : hair, Matte, 8,
                         MathF.Sin(angle) * cheek * 0.88f, 0.051f + 0.005f * MathF.Sin(3 * angle),
                         MathF.Cos(angle) * 0.053f, r, r * 1.18f, r);
                }
                Oval(Bone.Head, hair, Matte, 12, 0, 0.07f, -0.01f, 0.061f, 0.027f, 0.059f);
            }
            else
            {
                // Side part with temple wisps. The longer cut frames the jaw.
                int locks = cut == 4 ? 3 : 5;
                for (int i = 0; i < locks; ++i)
                {
                    float x = side * (i / (locks - 1f) - 0.5f) * 0.083f;
                    float y = 0.016f + 0.027f * Rules.Unit(id, (ulong)(0x121 + i));
                    Panel(Bone.Head, i % 3 == 1 ? light : hair, Matte, 8,
                        new Ring(y, 0.002f, 0.003f, x + side * 0.014f, 0.061f - x * x * 9),
                        new Ring(0.052f, 0.018f, 0.013f, x, 0.053f - x * x * 8),
                        new Ring(0.076f, 0.018f, 0.014f, x * 0.61f - 0.017f * side, 0.027f));
                }
                for (int s = -1; s <= 1; s += 2)
                    Panel(Bone.Head, hair, Matte, 8,
                        new Ring(cut == 4 ? -0.082f : -0.015f, 0.009f, 0.008f, s * cheek, 0.018f),
                        new Ring(0, 0.014f, 0.019f, s * cheek, 0.018f),
                        new Ring(0.046f, 0.017f, 0.023f, s * 0.05f, 0.012f));
            }
            if (Rules.Unit(id, 0x66) > 0.72f && cloth.Age >= 26)
                Panel(Bone.Head, hair, Matte, 12,
                    new Ring(-chin - 0.017f, 0.016f, 0.015f, 0, 0.031f),
                    new Ring(-0.058f, 0.036f, 0.031f, 0, 0.027f),
                    new Ring(-0.041f, 0.043f, 0.044f, 0, 0.013f));
        }
    }
}
