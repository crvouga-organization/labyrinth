using System;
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
            float tip = 0.056f + 0.008f * Rules.Unit(identity, 0x59);
            uint skin = cloth.Skin;
            uint lip = Mix(skin, 0x702e32, 0.54f);
            uint brow = Mix(cloth.Hair, 0x392628, 0.41f);
            uint iris = Mix(0x422b24, 0x335b55, Rules.Unit(identity, 0x5a));
            float width = 0.013f + 0.007f * Rules.Unit(identity, 0x5b);
            Panel(Bone.Head, skin, Matte, 18,
                new Ring(-chin, jaw * 0.59f, 0.027f, 0, 0.022f),
                new Ring(-0.046f, jaw, 0.045f, 0, 0.010f),
                new Ring(-0.024f, cheek * 0.93f, 0.052f, 0, 0.004f),
                new Ring(-0.008f, cheek, 0.055f),
                new Ring(0.007f, cheek * 0.985f, 0.053f),
                new Ring(0.025f, cheek, 0.058f),
                new Ring(0.066f, 0.043f, 0.046f));
            Panel(Bone.Head, skin, Matte, 9,
                new Ring(-0.021f, bridge * 0.68f, 0.004f, 0, 0.055f),
                new Ring(-0.015f, bridge, 0.007f, 0, tip),
                new Ring(-0.005f, bridge * 0.68f, 0.005f, 0, 0.055f),
                new Ring(0.019f, bridge * 0.54f, 0.004f, 0, 0.053f));
            Oval(Bone.Mouth, lip, Matte, 10, 0, -0.002f, -0.0005f, width, 0.0065f, 0.0026f);
            Oval(Bone.Mouth, 0x4b292b, Matte, 10, 0, 0, 0.001f, width * 0.96f, 0.0039f, 0.0024f);
            float aperture = 0.006f + 0.0018f * Rules.Unit(identity, 0x5c) - age * 0.0011f;
            float slant = 0.006f * (Rules.Unit(identity, 0x5d) - 0.5f);
            float browHeight = 0.017f + 0.006f * Rules.Unit(identity, 0x5e);
            for (int s = -1; s <= 1; s += 2)
            {
                var eye = s < 0 ? Bone.EyeL : Bone.EyeR;
                Oval(Bone.Head, skin, Matte, 9, cheek * s, -0.009f, -0.005f, 0.009f, 0.018f, 0.014f);
                Oval(Bone.Head, lip, Matte, 8, s * bridge * 0.52f, -0.0187f, tip + 0.001f,
                     0.0027f, 0.0014f, 0.003f);
                // The entire lid and iris follow the same blink transform.
                Oval(eye, 0xe5cdab, Matte, 10, 0, 0, -0.0004f, 0.0122f, aperture, 0.0049f);
                Oval(eye, brow, Matte, 9, s * 0.001f, aperture * 0.72f, 0.002f, 0.0127f, 0.0019f, 0.0021f);
                Oval(eye + 1, iris, Matte, 9, 0, 0, 0, 0.0057f, aperture * 0.93f, 0.0027f);
                Oval(eye + 1, 0x211b23, Matte, 8, 0, 0, 0.002f, 0.0037f, aperture * 0.80f, 0.0017f);
                Oval(eye + 1, 0xffefd1, Matte, 6, -0.0017f, 0.0026f, 0.0037f, 0.0014f, 0.0014f, 0.0008f);
                Oval(Bone.Head, brow, Matte, 8, s * 0.018f, browHeight - slant, 0.054f, 0.011f, 0.003f, 0.0037f);
                Oval(Bone.Head, brow, Matte, 8, s * 0.031f, browHeight, 0.048f, 0.01f, 0.0028f, 0.0032f);
                if (age > 0.46f)
                    Oval(Bone.Head, Mix(skin, lip, 0.23f), Matte, 8, s * 0.029f, -0.006f, 0.047f,
                         0.009f, 0.0011f, 0.0024f);
            }
            Hair(identity, cloth, cheek, chin);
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
                Oval(Bone.Head, hair, Matte, 12, side * 0.011f, 0.059f, -0.056f,
                     0.048f, 0.046f, 0.05f);
                Panel(Bone.Head, cloth.Sash, Cloth, 12,
                    new Ring(0.036f, cheek + 0.008f, 0.068f, 0, -0.004f),
                    new Ring(0.055f, cheek + 0.006f, 0.069f, 0, -0.006f));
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
                Panel(Bone.Head, wool, Cloth, 14,
                    new Ring(0.025f, 0.068f, 0.072f), new Ring(0.062f, 0.071f, 0.073f),
                    new Ring(0.091f, 0.058f, 0.061f, side * 0.012f, -0.009f),
                    new Ring(0.106f, 0.038f, 0.039f, side * 0.023f, -0.021f));
                Panel(Bone.Head, Mix(wool, cloth.Sash, 0.23f), Cloth, 16,
                    new Ring(0.023f, 0.068f, 0.072f), new Ring(0.029f, 0.073f, 0.077f),
                    new Ring(0.049f, 0.071f, 0.076f));
            }
            else if (cut == 2)
            {
                // A soft brim, leather band and hair over one shoulder.
                Panel(Bone.Head, Leather, Hide, 18,
                    new Ring(0.044f, 0.108f, 0.115f), new Ring(0.049f, 0.111f, 0.116f),
                    new Ring(0.054f, 0.067f, 0.068f), new Ring(0.091f, 0.059f, 0.061f),
                    new Ring(0.097f, 0.051f, 0.052f));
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
