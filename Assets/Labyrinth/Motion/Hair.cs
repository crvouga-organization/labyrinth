using System;
using System.Numerics;
using Labyrinth.Contracts;
using static Labyrinth.Motion.Wardrobe;

namespace Labyrinth.Motion
{
    internal sealed partial class Tailor
    {
        static bool Whiskers(ulong id, int age) => age >= 26 && Rules.Unit(id, 0x66) > 0.72f;

        void Hair(ulong id, Wardrobe cloth, float breadth)
        {
            int side = Rules.Unit(id, 0x64) < 0.5f ? 1 : -1;
            int cut = (int)(Rules.Stream(id, 0x65) % 6);
            uint hair = cloth.Hair;
            float fall = cut == 4 ? -87 : cut == 2 ? -65 : -39;
            float bulk = cut == 3 ? 7 : cut == 4 ? 5 : 3;
            Crown(id, hair, breadth, fall, bulk, side, cut == 1 || cut == 2);
            if (cut == 2)
            {
                Felt(id, cloth, side);
                Plait(hair, cloth.Sash, side, breadth);
            }
            else if (cut == 1)
                WatchCap(id, cloth, side);
            else if (cut == 0)
            {
                // Twist the hair back and upwards into a wrapped coil.
                int first = Vertices.Count;
                for (int j = -2; j <= 2; ++j)
                {
                    float scale = MathF.Sqrt(1 - j * j * 0.24f);
                    Band(12, hair, Hide, 54 + 13 * j, 34 * scale, 29 * scale,
                        side * 12, -50 + 2 * j, 0.2f, 0.24f, j * 0.26f);
                }
                Surface(first, 12, 5, true);
                first = Vertices.Count;
                Band(20, Tone(cloth.Sash, 0.63f), Cloth, 28, 52 * breadth, 65, 0, -4, 0.19f, 0.03f);
                Band(20, cloth.Sash, Cloth, 32, 54 * breadth, 68, 0, -4, 0.18f, 0.08f);
                Band(20, Tone(cloth.Sash, 0.76f), Cloth, 36, 53 * breadth, 67, 0, -4, 0.17f, 0.08f);
                Band(20, cloth.Sash, Cloth, 41, 52 * breadth, 65, 0, -4, 0.2f, 0.06f);
                Surface(first, 20, 4, true);
            }
            if (cut == 3)
            {
                // Irregular ridges follow the nape and temples. The roots of
                // adjacent curls meet below the surface of the hair.
                for (int i = 0; i < 16; ++i)
                {
                    float a = i * (2 * MathF.PI / 16);
                    float x = MathF.Sin(a), z = MathF.Cos(a);
                    var normal = new Vector3(x, 0, z);
                    var tangent = new Vector3(z, 0, -x);
                    float curl = Rules.Unit(id, (ulong)(0x101 + i));
                    float tip = Hairline(z, fall) + 9 * curl - 9;
                    float wave = side * (22 + 17 * curl);
                    Lock(hair, new Vector3(x * 10, 71, z * 12 - 4),
                        new Vector3(x * 70, 55 + 0.22f * tip, z * 85 - 4) + tangent * wave,
                        new Vector3(x * 41, tip, z * 52 - 6) + tangent * (wave * 0.27f),
                        normal, 8.9f + 1.4f * curl);
                }
            }
            else if (cut == 4 || cut == 5)
            {
                const int locks = 8;
                for (int i = 0; i < locks; ++i)
                {
                    float t = i / (locks - 1f);
                    float x = side * ((t - 0.5f) * 80);
                    float y = 27 + Rules.Unit(id, (ulong)(0x121 + i)) * 9 - 8 * t;
                    float z = 51 - x * x * 0.016f;
                    Lock(hair, new Vector3(-side * 25 + x * 0.33f, 63, 21),
                        new Vector3(x + side * 1.9f, 55 + 6 * t, z + 25), new Vector3(x + side * 7, y, z),
                        new Vector3(0.013f * x, 0, 1), 8.3f - 3.7f * t);
                }
            }
            for (int s = -1; s <= 1; s += 2)
            {
                float x = s * 43 * breadth;
                var outward = new Vector3(s * 0.76f, 0, 0.82f);
                int count = cut == 4 ? 5 : 3;
                for (int i = 0; i < count; ++i)
                {
                    float y = cut == 4 ? -69 : cut == 0 || cut == 2 ? -25 : -9;
                    float depth = i * 6;
                    Lock(hair, new Vector3(x * 0.68f, 32, 34),
                        new Vector3(x * (1.22f + 0.029f * i), 20 - i * 8, 34 - depth),
                        new Vector3(x * (0.95f + 0.052f * i), y + i * 7, 12 - depth),
                        outward, 6.7f);
                }
            }
            if (Whiskers(id, cloth.Age))
            {
                // A broken moustache follows the upper lip and a few locks
                // soften the transition from the shaded jaw to the neck.
                for (int s = -1; s <= 1; s += 2)
                {
                    Lock(hair, new Vector3(s * 0.6f, -25, 53),
                        new Vector3(s * 8, -24, 57),
                        new Vector3(s * 16, -35, 45), Vector3.UnitZ, 3.4f);
                    for (int i = 0; i < 3; ++i)
                    {
                        float x = s * (4.1f + i * 7.4f);
                        float z = SkinAt(x, -43);
                        Lock(hair, new Vector3(x, -40, z - 1.7f),
                            new Vector3(x, -55, z + 6.9f), new Vector3(x * 0.72f, -61 + i * 4, z - 11),
                            new Vector3(x * 0.025f, -0.17f, 1), 6.4f);
                    }
                }
            }
        }

        static float Hairline(float front, float fall)
        {
            float nape = fall + (1 - Rules.Ease((-front - 0.04f) / 0.21f)) * (13 - fall);
            return nape + (35 - nape) * Rules.Ease((front - 0.06f) / 0.78f);
        }

        void Crown(ulong id, uint dye, float breadth, float fall, float bulk, int side, bool covered)
        {
            int first = Vertices.Count;
            // Keep only the visible roots and nape under hats.
            int count = covered ? 18 : 24, rows = covered ? 5 : 8;
            float crown = 67 + bulk;
            for (int j = 0; j < rows; ++j)
            for (int i = 0; i < count; ++i)
            {
                float a = i * (MathF.PI * 2 / count);
                float front = MathF.Cos(a);
                float root = Hairline(front, fall) + 8 * (Rules.Unit(id, (ulong)(0x169 + i)) - 0.5f);
                float seed = Rules.Unit(id, (ulong)(0x192 + i));
                float y = j switch
                {
                    0 => root + 2, 1 => root, 2 => root + 6, 3 => 28 + root * 0.49f,
                    4 => 48 + root * 0.22f, 5 => 56 + bulk, 6 => 64 + bulk, _ => crown
                };
                float distance = MathF.Max(0, (y - 30) / (crown - 30));
                float fullness = MathF.Sqrt(1.024f - distance * distance) * (j == 0 ? 0.87f : 1);
                fullness *= 0.99f + seed * 0.06f;
                a += side * distance * 0.29f;
                float nape = 1 - Rules.Ease((9 - y) / 55) * 0.34f;
                float x = (44 + bulk) * MathF.Sin(a) * breadth * fullness * nape - side * distance * 4.3f;
                float z = (58 + bulk) * MathF.Cos(a) * fullness - 4 - (1 - nape) * 33;
                float lightness = (0.77f + seed * 0.31f) * (j == 0 ? 0.68f : j == 4 ? 1.17f : 1);
                Vertices.Add(new Sample(new Vector3(x, y, z) * Unit, default, Tone(dye, lightness), Hide, Bone.Head));
            }
            Surface(first, count, rows, true);
            if (!covered) Cap(first + count * (rows - 1), count, true);
        }

        // Taper a ridge along a quadratic comb line. The widths and colour
        // gradient across it break the silhouette without transparent cards.
        void Lock(uint dye, Vector3 from, Vector3 control, Vector3 to, Vector3 normal, float width)
        {
            int start = Vertices.Count;
            const int rows = 5;
            for (int j = 0; j < rows; ++j)
            {
                float t = j / (rows - 1f);
                var left = Vector3.Lerp(from, control, t);
                var right = Vector3.Lerp(control, to, t);
                var center = Vector3.Lerp(left, right, t);
                var axis = Vector3.Normalize(right - left);
                var across = Vector3.Normalize(Vector3.Cross(axis, normal));
                var outwards = Vector3.Cross(across, axis);
                float extent = (0.27f + MathF.Sin(t * 2.98f)) * (1 - t * t * 0.61f) * width;
                for (int i = 0; i < 4; ++i)
                {
                    float x = i * (2 / 3f) - 1;
                    var p = center + (across * x + outwards * ((1 - x * x) * 0.86f)) * extent;
                    float tone = i switch { 0 => 0.64f, 1 => 1.22f, 2 => 0.94f, _ => 0.71f };
                    uint fiber = Tone(dye, tone * (0.78f + 0.36f * MathF.Sin(t * MathF.PI)));
                    Vertices.Add(new Sample(p * Unit, default, fiber, Hide, Bone.Head));
                }
            }
            Surface(start, 4, rows);
        }

        void Band(int n, uint dye, byte material, float y, float w, float d, float x, float z,
                  float curl = 0, float grain = 0.04f, float twist = 0)
        {
            for (int i = 0; i < n; ++i)
            {
                float angle = i * (MathF.PI * 2 / n) + twist;
                float pleat = MathF.Sin(7 * angle + 0.4f);
                float edge = MathF.Sin(2 * angle + 1) + MathF.Sin(3 * angle + 2) * 0.51f;
                float radius = 1 + grain * 0.16f * pleat;
                var at = new Vector3(x + w * MathF.Sin(angle) * radius, y + curl * edge * 9,
                    z + d * MathF.Cos(angle) * radius);
                Vertices.Add(new Sample(at * Unit, default, Tone(dye, 1 + grain * pleat), material, Bone.Head));
            }
        }

        void Cap(int start, int n, bool top)
        {
            for (int i = 1; i < n - 1; ++i)
            {
                if (top) Triangle(start, start + i, start + i + 1);
                else Triangle(start, start + i + 1, start + i);
            }
        }

        void WatchCap(ulong id, Wardrobe cloth, int side)
        {
            uint wool = Mix(cloth.Coat, Ink, 0.53f);
            uint brim = Mix(wool, cloth.Sash, 0.21f);
            float slope = side * (9 + Rules.Unit(id, 0x68) * 17);
            float rise = 78 + Rules.Unit(id, 0x69) * 17;
            int first = Vertices.Count;
            const int n = 20;
            Band(n, Tone(wool, 0.57f), Cloth, 22, 48, 58, 0, -4, 0.24f);
            Band(n, Tone(brim, 0.79f), Cloth, 24, 55, 65, 0, -4, 0.32f, 0.13f);
            Band(n, brim, Cloth, 29, 57, 66, 0, -4, 0.28f, 0.12f);
            Band(n, Tone(brim, 1.23f), Cloth, 39, 56, 65, 0, -4, 0.19f, 0.12f);
            Band(n, Tone(wool, 0.59f), Cloth, 42, 52, 61, 0, -4, 0.24f);
            Band(n, wool, Cloth, 51, 55, 60, slope * 0.23f, -8, 0.37f, 0.09f);
            Band(n, Tone(wool, 1.09f), Cloth, 66, 47, 54, slope * 0.69f, -13, 0.23f, 0.06f);
            Band(n, wool, Cloth, rise - 4, 34, 32, slope, -22, 0.23f, 0.09f);
            Band(n, Tone(wool, 0.89f), Cloth, rise, 13, 17, slope, -24);
            Surface(first, n, 9, true);
            Cap(first + n * 8, n, true);
        }

        void Felt(ulong id, Wardrobe cloth, int side)
        {
            float radius = 79 + 21 * Rules.Unit(id, 0x67);
            uint felt = Mix(Leather, cloth.Linen, Rules.Unit(id, 0x69) * 0.64f);
            uint rim = Tone(felt, 0.66f);
            int first = Vertices.Count;
            const int n = 18;
            Band(n, rim, Cloth, 31, 47, 54, 0, -3, 0.16f);
            Band(n, Tone(felt, 0.8f), Cloth, 29, radius - 7, radius + 1, 0, -3, 0.49f);
            Band(n, rim, Cloth, 30, radius, radius + 7, 0, -3, 0.6f);
            Band(n, Tone(felt, 1.13f), Cloth, 32, radius + 1, radius + 8, 0, -3, 0.6f);
            Band(n, felt, Cloth, 34, radius - 5, radius + 1, 0, -3, 0.55f);
            Band(n, rim, Cloth, 36, 55, 65, 0, -4, 0.15f);
            Band(n, Tone(cloth.Sash, 0.76f), Cloth, 38, 56, 65, 0, -4, 0.15f);
            Band(n, cloth.Sash, Cloth, 47, 54, 62, 0, -4, 0.15f, 0.09f);
            Band(n, rim, Cloth, 50, 52, 61, 0, -4, 0.14f);
            Band(n, felt, Cloth, 55, 51, 60, 0, -4, 0.09f);
            Band(n, felt, Cloth, 75, 45, 54, side * 3, -6, 0.21f);
            Band(n, Tone(felt, 1.09f), Cloth, 81, 41, 48, side * 4, -6, 0.29f);
            Band(n, felt, Cloth, 83, 33, 41, side * 4, -5, 0.23f);
            Band(n, Tone(felt, 0.81f), Cloth, 75, 18, 31, side * 3, -5);
            Surface(first, n, 14, true);
            Cap(first + n * 13, n, true);
        }

        void Plait(uint hair, uint tie, int side, float breadth)
        {
            int first = Vertices.Count;
            const int n = 8;
            for (int i = 0; i < 12; ++i)
            {
                float t = i / 11f;
                float x = 54 + 6 * MathF.Sin(t * MathF.PI) - t * t * 20;
                float y = -129 + 156 * t;
                float z = 52 - 77 * Rules.Ease(t * 1.6f);
                float width = 3.7f + 11 * Rules.Ease(t * 3);
                // Three intertwined bundles. Vary the ridge depth and tone
                // together to keep the weave visible as it turns.
                for (int k = 0; k < n; ++k)
                {
                    float a = k * (MathF.PI * 2 / n) + side * t * 7.7f;
                    float braid = MathF.Cos(3 * a + side * t * 9.5f);
                    float strand = width * (0.88f + 0.17f * braid);
                    var p = new Vector3(side * (x + (i % 2) * 4) * breadth + MathF.Sin(a) * strand,
                        y + 1.6f * braid, z + MathF.Cos(a) * strand);
                    Vertices.Add(new Sample(p * Unit, default, Tone(hair, 0.9f + 0.31f * braid), Hide, Bone.Head));
                }
            }
            Surface(first, n, 12, true);
            Cap(first, n, false);
            int start = Vertices.Count;
            Band(n, Tone(tie, 0.69f), Cloth, -110, 10, 11, side * 57 * breadth, 45);
            Band(n, tie, Cloth, -104, 12, 13, side * 58 * breadth, 40);
            Surface(start, n, 2, true);
        }
    }
}
