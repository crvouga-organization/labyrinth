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
            float fall = cut == 4 ? -81 : cut == 2 ? -42 : -36;
            float bulk = cut == 3 ? 7 : cut == 4 ? 5 : 3;
            bool covered = cut == 1 || cut == 2;
            int firstRoot = Vertices.Count;
            int columns = covered ? 16 : 22;
            Crown(id, cloth, breadth, fall, bulk, side, covered, columns);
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
            Comb(id, hair, side, cut, firstRoot, columns, covered);
            if (Whiskers(id, cloth.Age)) Beard(id, hair);
        }

        // Follow the actual surface of the head through the temples and
        // nape. Adjacent tufts share roots, then split at the hairline.
        void Comb(ulong id, uint hair, int side, int cut, int first, int columns, bool covered)
        {
            Vector3 Scalp(int row, float sample, bool normal = false)
            {
                int i = (int)MathF.Floor(sample);
                int band = first + columns * row;
                var a = Vertices[band + (i + columns) % columns];
                var b = Vertices[band + (i + columns + 1) % columns];
                return normal ? Vector3.Normalize(Vector3.Lerp(a.Normal, b.Normal, sample - i)) :
                    Vector3.Lerp(a.At, b.At, sample - i) / Unit;
            }
            bool swept = cut == 3 || cut == 4 || cut == 5;
            bool longHair = cut == 4;
            for (int i = 0; i < columns; ++i)
            {
                float theta = MathF.PI * 2 * i / columns;
                float sin = MathF.Sin(theta), cos = MathF.Cos(theta);
                if (!swept && cos > 0.76f) continue;
                var normal = new Vector3(sin, 0, cos);
                var tangent = new Vector3(cos, 0, -sin);
                float seed = Rules.Unit(id, (ulong)(0x101 + i));
                float drift = Rules.Unit(id, (ulong)(0x141 + i)) - 0.5f;
                float part = i + 0.42f * drift;
                float curl = swept ? side * (0.33f + seed * 0.68f) : -0.36f * sin;
                float fringe = Rules.Ease((cos - 0.38f) / 0.56f);
                float length = (longHair ? 6 : 4) + seed * 6 + fringe * (cut == 5 ? 4 : -3);
                int high = covered ? 3 : 4;
                var root = Scalp(high, part + curl);
                var knot = Scalp(high - 1, part + curl * 0.33f);
                var end = Scalp(1, part - curl * 0.16f);
                var tip = end - Vector3.UnitY * length + tangent * (drift * 3 - curl);
                tip -= normal * (0.18f * length + 0.51f);
                uint dye = Tone(hair, 0.83f + 0.29f * seed);
                if (!swept && cos < -0.57f)
                {
                    Wisp(dye, knot, end + normal, tip - Vector3.UnitY * (drift * 5), normal, 1.21f);
                    continue;
                }
                var top = Scalp(high, part + curl, true);
                var middle = Scalp(high - 1, part + curl * 0.33f, true);
                var low = Vector3.Normalize(normal + Scalp(1, part - curl * 0.16f, true) * 0.46f);
                int start = Vertices.Count;
                void Row(Vector3 at, Vector3 face, float radius, float shade)
                {
                    for (int k = -1; k <= 1; k++)
                    {
                        var n = Vector3.Normalize(face + tangent * (k * 0.11f));
                        var position = at + tangent * (k * radius) + face * (k == 0 ? 0.85f : -0.37f);
                        uint tint = Tone(dye, shade * (k == 0 ? 1.08f : 0.93f));
                        Vertices.Add(new Sample(position * Unit, n, tint, Hide, Bone.Head));
                    }
                }
                float width = 2.7f + 2.8f * seed;
                Row(end + normal * 0.52f, low, width * 0.49f, 0.81f);
                Row(knot + normal * 0.29f, middle, width, 0.97f);
                Row(root - top, top, width * 0.74f, 1.02f);
                int point = Vertices.Count;
                Vertices.Add(new Sample(tip * Unit, normal, Tone(dye, 0.79f), Hide, Bone.Head));
                for (int k = start; k < start + 2; k++)
                {
                    Triangle(point, k + 1, k);
                    Quad(k, k + 1, k + 4, k + 3, 1);
                    Quad(k + 3, k + 4, k + 7, k + 6, 1);
                }
                if (cut == 0) continue;
                tip += tangent * (drift * 6 + 2.4f) + normal * (1.67f + seed);
                tip.Y -= 2 + 6 * drift;
                Wisp(Tone(dye, 0.82f + seed * 0.38f), knot, end + normal,
                     tip, normal, 0.72f + drift * 0.5f);
                if (swept && cos > 0.29f)
                {
                    var edge = Scalp(1, part - 0.39f);
                    Wisp(Tone(dye, 0.89f), knot - tangent * 5, edge + normal * 2.4f,
                         edge - Vector3.UnitY * (6.8f + drift * 8) - tangent * (3 * side), normal, 0.91f);
                }
            }
        }

        void Beard(ulong id, uint hair)
        {
            // Use the actual fitted cheek and chin stations for the roots.
            // Along the jaw the hairs grow farther down than at the ear.
            const int width = Midline * 2 + 1;
            int start = Vertices.Count;
            float length = 1.8f + 6.5f * Rules.Unit(id, 0x386);
            float cut = 2.5f * Rules.Unit(id, 0x389);
            for (int row = 0; row < 5; ++row)
            for (int i = -Midline; i <= Midline; ++i)
            {
                float side = Stations[Math.Abs(i)] / 43;
                float run = side * side;
                float wave = Rules.Unit(id, (ulong)(0x390 + i));
                float root = 4.73f + 5.91f * run + 8.17f * run * run * run + (wave - 0.5f) * 0.57f;
                root -= cut * Falloff((side - 0.67f) / 0.34f);
                float jaw = 1.21f + 1.86f * run + run * run * 4.24f;
                float level = row switch
                {
                    0 => jaw, 1 => jaw + 0.66f, 2 => jaw + (root - jaw) * 0.49f,
                    3 => root - 0.66f, _ => root
                };
                int index = skull + Midline + i + Around * (int)level;
                var a = Vertices[index];
                var b = Vertices[index + Around];
                var normal = Vector3.Lerp(a.Normal, b.Normal, level - (int)level);
                var at = Vector3.Lerp(a.At, b.At, level - (int)level) / Unit;
                float drop = (1 - 0.78f * run) * (3 + length + wave * 3.5f);
                float loft = row switch { 0 => 1.8f, 1 => 3.2f, 2 => 2.38f, 3 => 0.48f, _ => -0.64f };
                at += normal * (loft + wave * 0.86f);
                at.Y -= row == 0 ? drop : row == 1 ? drop * 0.29f : 0;
                at.Z += row == 0 ? -3.76f : row == 1 ? 0.31f : 0;
                at.X *= row == 0 ? 1.22f - 0.19f * run : row == 1 ? 1.11f - 0.082f * run : 1;
                float shade = row switch { 0 => 0.56f, 1 => 0.94f, 2 => 0.83f, 3 => 0.67f, _ => 0.54f };
                uint tint = Tone(hair, shade + (wave - 0.45f) * 0.39f);
                Vertices.Add(new Sample(at * Unit, default, tint, Hide, Bone.Head));
            }
            Surface(start, width, 5);

            // Break the silhouette in small combed wisps, keeping each one
            // attached to its own patch of the beard through jaw motion.
            for (int i = 1; i < width - 1; i++)
            {
                var root = Vertices[start + 3 * width + i];
                var ridge = Vertices[start + width + i];
                var tip = Vertices[start + i];
                float curl = Rules.Unit(id, (ulong)(0x3c0 + i)) - 0.5f;
                var normal = Vector3.Normalize(ridge.Normal + root.Normal);
                var end = tip.At / Unit + new Vector3(3.2f * curl, -1.5f + 4 * curl, 0.53f);
                var mid = Vector3.Lerp(root.At, tip.At, 0.59f) / Unit + normal * 2.41f;
                mid.X += curl * 1.6f;
                Wisp(Tone(hair, 0.94f + curl * 0.44f), root.At / Unit, mid, end, normal, 1.31f + curl);
            }

            float widthLip = FaceRig.LipWidth(id) + 1.4f;
            for (int side = -1; side <= 1; side += 2)
            {
                start = Vertices.Count;
                for (int row = 0; row < 3; ++row)
                for (int i = 0; i < 9; ++i)
                {
                    float t = i / 8f;
                    float arc = 0.55f + 0.53f * MathF.Sin(t * MathF.PI);
                    float x = side * (0.42f + t * widthLip - (row - 1) * arc * t * 1.6f);
                    float grain = Rules.Unit(id, (ulong)(0x3e0 + side * 10 + i));
                    float y = -26.9f - 7.3f * t * t + (row - 1) * 2.81f * arc - grain * 0.91f;
                    float z = SkinAt(x, y) + (row == 0 ? 1.76f : row == 1 ? 2.91f : 0.16f) + grain * 0.34f;
                    uint tint = Tone(hair, (row == 1 ? 0.92f : 0.69f) + 0.28f * (grain - 0.5f));
                    Vertices.Add(new Sample(new Vector3(x, y, z) * Unit, default, tint, Hide, Bone.Head));
                }
                Surface(start, 9, 3, false, side);
                for (int i = 0; i < 8; i += 2)
                {
                    var root = Vertices[start + 18 + i].At / Unit;
                    var tip = Vertices[start + i + 1].At / Unit;
                    var mid = Vertices[start + 9 + i].At / Unit;
                    Wisp(Tone(hair, 1.09f), root, mid + new Vector3(side * 1.1f, 0, 0.49f),
                         tip + new Vector3(side * 0.6f, -0.87f, 0), Vector3.UnitZ, 0.9f);
                }
            }
        }

        static float Hairline(float front, float fall)
        {
            if (fall < -60) return fall + (34 - fall) * Rules.Ease((front - 0.14f) / 0.68f);
            float nape = fall + (1 - Rules.Ease((-front - 0.04f) / 0.21f)) * (13 - fall);
            float temple = Falloff((front - 0.30f) / 0.34f);
            return nape + (35 - nape) * Rules.Ease((front - 0.06f) / 0.78f) - 19 * temple;
        }

        void Crown(ulong id, Wardrobe cloth, float breadth, float fall, float bulk, int side, bool covered, int count)
        {
            int first = Vertices.Count;
            // Keep only the visible roots and nape under hats.
            int rows = covered ? 4 : 8;
            float crown = 67 + bulk;
            float recession = Rules.Ease((cloth.Age - 27) / 48f) * (3 + 8 * Rules.Unit(id, 0x82));
            for (int j = 0; j < rows; ++j)
            for (int i = 0; i < count; ++i)
            {
                float a = i * (MathF.PI * 2 / count);
                float front = MathF.Cos(a);
                float root = Hairline(front, fall) + 8 * (Rules.Unit(id, (ulong)(0x169 + i)) - 0.5f);
                float seed = Rules.Unit(id, (ulong)(0x192 + i));
                if (fall < -60 && front < 0.44f) root += (seed - 0.5f) * 9;
                root += recession * Falloff((front - 0.73f) / 0.49f);
                if (covered) root = MathF.Min(root, 33.5f);
                float y = j switch
                {
                    0 => root + 2, 1 => root, 2 => root + 6, 3 => 28 + root * 0.49f,
                    4 => 48 + root * 0.22f, 5 => 56 + bulk, 6 => 64 + bulk, _ => crown
                };
                if (covered && j >= 2)
                    y = j == 2 ? MathF.Max(8, root + (38 - root) * 0.34f) : 38;
                float distance = MathF.Max(0, (y - 30) / (crown - 30));
                float fullness = MathF.Sqrt(1.024f - distance * distance) * (j == 0 ? 0.87f : 1);
                fullness *= 0.99f + seed * 0.06f;
                if (covered)
                {
                    if (j == rows - 1) fullness = 0.95f;
                    else fullness *= 1.04f - 0.17f * Rules.Ease((front - 0.35f) / 0.42f) *
                        Rules.Ease((y - 17) / 13);
                }
                a += side * distance * 0.29f;
                float nape = 1 - Rules.Ease((14 - y) / 52) * (fall < -60 ? 0.082f : 0.25f);
                // The longer sides hang outside the helix, then return to
                // the neck. A shorter cut tucks behind the exposed ear.
                float ear = fall < -60 ? 8 * Falloff(front / 0.87f) * Falloff((y + 2) / 78) : 0;
                float x = (44 + bulk + ear) * MathF.Sin(a) * breadth * fullness * nape - side * distance * 4.3f;
                float z = (59 + bulk) * MathF.Cos(a) * fullness - 4 + (1 - nape) * 23;
                float lightness = (0.77f + seed * 0.31f) * (j == 0 ? 0.68f : j == 4 ? 1.17f : 1);
                Vertices.Add(new Sample(new Vector3(x, y, z) * Unit, default, Tone(cloth.Hair, lightness), Hide, Bone.Head));
            }
            Surface(first, count, rows, true);
            if (!covered) Cap(first + count * (rows - 1), count, true);
        }

        // Share a single tapered tip and the normal of the supporting
        // surface. No alpha test or per-strand material.
        void Wisp(uint dye, Vector3 root, Vector3 bend, Vector3 tip, Vector3 normal, float width)
        {
            int start = Vertices.Count;
            var across = Vector3.Normalize(Vector3.Cross(tip - root, normal)) * width;
            void Add(Vector3 at, float shade) =>
                Vertices.Add(new Sample(at * Unit, normal, Tone(dye, shade), Hide, Bone.Head));
            Add(root - across * 0.71f, 0.84f);
            Add(root + across * 0.71f, 0.93f);
            Add(bend - across, 0.94f);
            Add(bend + across, 1.13f);
            Add(tip, 0.82f);
            Quad(start, start + 1, start + 3, start + 2, 1);
            Triangle(start + 2, start + 3, start + 4);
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
            float radius = 76 + 22 * Rules.Unit(id, 0x67);
            uint felt = Mix(Leather, cloth.Linen, Rules.Unit(id, 0x69) * 0.64f);
            uint rim = Tone(felt, 0.66f);
            int first = Vertices.Count;
            const int n = 18;
            Band(n, rim, Cloth, 31, 47, 54, 0, -3, 0.16f);
            Band(n, rim, Cloth, 30, radius, radius + 7, 0, -3, 0.6f);
            Band(n, Tone(felt, 1.13f), Cloth, 32, radius + 1, radius + 8, 0, -3, 0.6f);
            Band(n, felt, Cloth, 34, radius - 5, radius + 1, 0, -3, 0.55f);
            Band(n, rim, Cloth, 36, 55, 65, 0, -4, 0.15f);
            Band(n, Tone(cloth.Sash, 0.76f), Cloth, 38, 56, 65, 0, -4, 0.15f);
            Band(n, cloth.Sash, Cloth, 47, 54, 62, 0, -4, 0.15f, 0.09f);
            Band(n, rim, Cloth, 50, 52, 61, 0, -4, 0.14f);
            Band(n, felt, Cloth, 75, 45, 54, side * 3, -6, 0.21f);
            Band(n, Tone(felt, 1.09f), Cloth, 81, 41, 48, side * 4, -6, 0.29f);
            Band(n, felt, Cloth, 83, 33, 41, side * 4, -5, 0.23f);
            Band(n, Tone(felt, 0.81f), Cloth, 75, 18, 31, side * 3, -5);
            Surface(first, n, 12, true);
            Cap(first + n * 11, n, true);
        }

        void Plait(uint hair, uint tie, int side, float breadth)
        {
            int first = Vertices.Count;
            const int n = 8;
            for (int i = 0; i < 12; ++i)
            {
                float t = i / 11f;
                float x = 55 + 7 * MathF.Sin(t * MathF.PI) - t * t * 23;
                float y = -129 + 156 * t;
                float z = 52 - 82 * Rules.Ease(t * 1.6f);
                float width = 3.6f + 8.6f * Rules.Ease(t * 3);
                // Three intertwined bundles. Vary the ridge depth and tone
                // together to keep the weave visible as it turns.
                for (int k = 0; k < n; ++k)
                {
                    float a = k * (MathF.PI * 2 / n) + side * t * 7.2f;
                    float braid = MathF.Cos(3 * a - side * t * 1.2f);
                    float strand = width * (0.91f + 0.15f * braid);
                    var p = new Vector3(side * (x + (i % 2) * 2) * breadth + MathF.Sin(a) * strand,
                        y + 1.6f * braid, z + MathF.Cos(a) * strand);
                    Vertices.Add(new Sample(p * Unit, default, Tone(hair, 0.89f + 0.29f * braid), Hide, Bone.Head));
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
