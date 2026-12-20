using System;
using System.Numerics;
using Labyrinth.Contracts;
using static Labyrinth.Motion.Wardrobe;

namespace Labyrinth.Motion
{
    internal sealed partial class Tailor
    {
        void Eye(ulong id, Wardrobe cloth, FaceRig rig, float age, int side)
        {
            Bone eye = side < 0 ? Bone.EyeL : Bone.EyeR;
            Vector3 origin = rig.Eye(side);
            float asymmetry = (Rules.Unit(id, 0x60) - 0.5f) * side;
            float aperture = 2.61f + 0.81f * Rules.Unit(id, 0x5c) - 0.47f * age + 0.3f * asymmetry;
            float cant = 1.49f * (Rules.Unit(id, 0x5d) - 0.5f) + 0.53f;
            float half = 8.1f * rig.Breadth;
            uint skin = cloth.Skin;
            uint brow = Mix(cloth.Hair, 0x372322, 0.31f);
            uint lash = Mix(brow, 0x1e1316, 0.69f);
            uint white = Mix(0xc9c4bb, skin, 0.24f);
            // A slightly hooded upper lid and a shallower lower lid share a
            // single outline. Both taper into the inner and outer canthi.
            // Only the aperture and lash line move when the eye closes.
            const int columns = 13, rows = 11;
            int start = Vertices.Count;
            for (int panel = 0; panel < 2; ++panel)
            for (int i = 0; i < columns; ++i)
            {
                float u = i * 2f / (columns - 1) - 1;
                float arc = (1 - 0.968f * u * u) * (1 + 0.33f * u * u);
                float x = u * half * side;
                float z = -2.1f * u - 2.78f * u * u;
                float line = cant * u - 0.24f;
                float top = line + arc * aperture * (0.95f - 0.21f * u);
                float bottom = line - arc * aperture * (0.74f + 0.31f * u);
                float span = arc * 0.61f + 0.39f;
                float px = x + origin.X;
                float tear = Falloff((u + 0.95f) / 0.46f);
                uint duct = Mix(Tone(skin, 0.91f, 0.39f), 0x963d3a, 0.49f);
                if (panel == 0)
                {
                    void Lid(float y, float depth, uint dye)
                    {
                        float outer = origin.Z + z + depth;
                        float join = SkinAt(px, y + origin.Y);
                        float reach = 1 - u * u * u * u * u * u;
                        float surface = MathF.Max(join + 0.14f, outer);
                        AddHead(px, y + origin.Y, join + reach * (surface - join) - 0.13f * (1 - reach), dye);
                    }
                    void Blend(float y, uint dye) =>
                        AddHead(px, y + origin.Y, SkinAt(px, y + origin.Y) - 0.28f, dye);
                    Blend(bottom - 6.2f * span, Tone(skin, 0.87f, 0.12f));
                    Lid(bottom - 3.12f * span, -0.84f, Tone(skin, 0.76f, 0.17f));
                    Lid(bottom - 1.48f * span, 0.61f, Tone(skin, 0.97f, 0.11f));
                    Lid(bottom - 0.32f, 0.96f, Mix(Tone(skin, 0.72f, 0.27f), duct, tear));
                    float close = line * 0.17f;
                    Lid(close - 0.56f * arc, -0.92f, Tone(skin, 0.84f, 0.12f));
                    Lid(close + 0.23f * arc, -0.73f, Mix(skin, lash, 0.35f * arc));
                    // A rounded pretarsal fold above the lashes turns into
                    // a deeper crease and the overhang of the orbital rim.
                    Lid(top + 0.17f, 1.22f, Tone(skin, 0.57f, 0.21f));
                    Lid(top + 1.47f * span, 1.19f, Tone(skin, 0.96f, 0.09f));
                    Lid(top + 2.29f * span, -0.21f, Tone(skin, 0.43f, 0.13f));
                    Lid(top + 3.47f * span, 0.38f + age * 0.52f, Tone(skin, 0.87f, 0.15f));
                    Blend(top + 7.4f * span, Tone(skin, 0.75f, 0.11f));
                    continue;
                }
                uint sclera = Mix(Tone(white, 0.61f + 0.39f * arc), duct, tear);
                void Rim(float y, float depth, uint color)
                {
                    var normal = Vector3.Normalize(new Vector3((2.1f + 5.56f * u) / half * side, y * 0.076f, 1));
                    Vertices.Add(new Sample(new Vector3(x, y, z + depth) * Unit, normal, color, Matte, eye));
                }
                Rim(bottom - 0.44f * span, 1.16f, Mix(Mix(lash, skin, 0.54f), duct, tear));
                Rim(bottom, 0.87f, Tone(sclera, 0.78f));
                Rim((top + bottom) * 0.5f, 0.22f + 0.65f * tear, sclera);
                Rim(top - 1.17f * arc, 0.32f, Tone(sclera, 0.47f));
                Rim(top - 0.23f * arc, 1.32f, Mix(lash, duct, tear));
                Rim(top + 0.65f * span, 1.82f, Mix(Tone(lash, 1.27f), duct, tear));
            }
            Surface(start, rows, columns, false, -side);
            for (int i = 0; i < columns; ++i)
            for (int j = 0; j < rows; ++j)
            {
                float end = MathF.Abs(i * 2f / (columns - 1) - 1);
                float rim = j == 0 || j == rows - 1 ? 1 : j == 1 || j == rows - 2 ? 0.44f : 0.23f;
                float blend = MathF.Max(end * end, rim);
                Feather(start + i * rows + j, blend, blend * blend);
            }
            start += columns * rows;
            for (int i = start; i < Vertices.Count - 6; ++i)
                if ((i - start) % 6 != 5) Quad(i, i + 6, i + 7, i + 1, side);
            Iris(id, eye + 1, side, aperture);
            float lift = 11.68f + 3.52f * Rules.Unit(id, 0x5e) + 1.2f * asymmetry;
            Brow(side, rig.Breadth, lift, cant, brow, 0.84f + 0.51f * Rules.Unit(id, 0x6c));
        }

        // Sclera, iris and a corneal reflection have different depth and
        // shading. Background: https://cgl.ethz.ch/publications/papers/paperPas14a.php
        void Iris(ulong id, Bone joint, int side, float aperture)
        {
            float pigment = Rules.Unit(id, 0x5a);
            uint baseColor = Mix(0x77452f, 0x427879, pigment * pigment);
            uint pupil = 0x151115;
            const int sides = 12;
            void Spot(float x, float y, float z, uint dye)
            {
                float tilt = 0.25f * side;
                var normal = Vector3.Normalize(new Vector3(tilt + x * 0.138f, y * 0.12f, 1));
                var at = new Vector3(x, y, z - tilt * x - 0.041f * x * x - 0.024f * y * y);
                Vertices.Add(new Sample(at * Unit, normal, dye, Matte, joint));
            }
            int start = Vertices.Count;
            Spot(0, 0, 0.81f, pupil);
            for (int ring = 0; ring < 3; ++ring)
            for (int i = 0; i < sides; ++i)
            {
                float angle = 2 * MathF.PI * i / sides;
                float x = MathF.Cos(angle), y = MathF.Sin(angle);
                float r = ring == 0 ? 0.49f : ring == 1 ? 0.78f : 1;
                uint tint = ring == 0 ? pupil : ring == 2 ? 0x282124 :
                    Tone(baseColor, 0.93f - y * 0.56f + 0.12f * MathF.Sin(7 * angle));
                float height = (y > 0 ? 1.08f : 0.93f) * aperture;
                Spot(x * 3.56f * r, y * height * r + 0.08f, 0.86f - 0.17f * r, tint);
                int a = start + 1 + ring * sides + i, b = a + 1 - (i == sides - 1 ? sides : 0);
                if (ring == 0) Triangle(start, a, b);
                else Quad(a - sides, a, b, b - sides, 1);
            }
            start = Vertices.Count;
            Spot(-1.39f, 0.87f, 0.96f, 0xb5a893);
            Spot(-0.46f, 0.79f, 1.04f, 0xe5dbc5);
            Spot(-0.53f, 1.48f, 0.99f, 0xede9d9);
            Spot(-1.33f, 1.61f, 0.96f, 0xaeb8c4);
            Quad(start, start + 1, start + 2, start + 3, 1);
        }

        void Brow(int side, float breadth, float lift, float cant, uint hair, float weight)
        {
            const int n = 9;
            int start = Vertices.Count;
            for (int j = 0; j < 4; ++j)
            for (int i = 0; i < n; ++i)
            {
                float t = i / (n - 1f);
                float arc = MathF.Sin(MathF.PI * t);
                float tuft = (0.74f + 0.51f * MathF.Sin(i * 7.1f + side * j * 1.9f)) * (j - 1.5f);
                float x = side * (6.9f + t * 25.9f + tuft) * breadth;
                float y = lift + (0.37f + 2.8f * t) * arc + (cant - 1.59f) * t + tuft * 0.37f;
                float radius = (0.32f + 0.71f * arc) * (1.15f - 0.87f * t) * weight;
                float ridge = j == 1 || j == 2 ? 1 : 0;
                y += radius * (j - 1.5f);
                float z = SkinAt(x, y) - 0.05f + 0.58f * ridge;
                uint dye = Tone(hair, (0.81f + 0.21f * j) * (0.86f + 0.23f * (i % 2)));
                Vertices.Add(new Sample(new Vector3(x, y, z) * Unit, default, dye, Hide, Bone.Head));
            }
            Surface(start, n, 4, false, side);
        }

        void Folds(uint skin, int side, float age, float breadth)
        {
            if (age < 0.08f) return;
            void Fold(Vector2 a, Vector2 b, Vector2 c, float depth)
            {
                int start = Vertices.Count;
                const int count = 6;
                for (int i = 0; i < count; ++i)
                {
                    float t = i / (count - 1f);
                    var from = Vector2.Lerp(a, b, t);
                    var to = Vector2.Lerp(b, c, t);
                    var point = Vector2.Lerp(from, to, t);
                    float arc = 0.136f + 0.86f * MathF.Sin(MathF.PI * t);
                    var up = Vector2.Normalize(new Vector2(from.Y - to.Y, to.X - from.X));
                    for (int j = -1; j <= 1; j++)
                    {
                        var p = point + up * (j * depth * arc);
                        float x = p.X * breadth * side;
                        float y = p.Y;
                        float z = SkinAt(x, y) + 0.26f;
                        float crease = j == 0 ? 0.20f * age * arc : 0;
                        AddHead(x, y, z, Tone(skin, 0.94f - crease, 0.078f));
                    }
                }
                Surface(start, 3, count, false, -side);
            }
            Fold(new Vector2(10.5f, -18.8f), new Vector2(18, -27), new Vector2(17.7f, -34), 0.71f);
            Fold(new Vector2(12.8f, -1.1f), new Vector2(18, -5.6f), new Vector2(26, -0.7f), 0.59f);
            if (age < 0.44f) return;
            Fold(new Vector2(26.4f, 4.8f), new Vector2(29, 5.6f), new Vector2(33, 4.8f), 0.53f);
            Fold(new Vector2(27.3f, 3.7f), new Vector2(30, 3.2f), new Vector2(32, 1.3f), 0.39f);
        }

        void Nostril(uint skin, int side)
        {
            int start = Vertices.Count;
            for (int j = 0; j < 4; ++j)
            for (int i = 0; i < 6; ++i)
            {
                float t = i / 5f;
                float arc = 0.14f + MathF.Sin(MathF.PI * t);
                float x = side * (2.6f + 6.06f * t);
                float y = -21.73f + 0.94f * arc + 0.7f * t + (j - 1) * 1.03f * arc;
                float rise = j switch { 0 => 0.41f, 1 => 0.49f, 2 => 0.89f, _ => -0.04f };
                float shade = j switch { 0 => 0.73f, 1 => 0.14f, 2 => 0.72f, _ => 0.97f };
                AddHead(x, y, SkinAt(x, y) + rise, Tone(skin, shade, 0.23f));
            }
            Surface(start, 6, 4, false, side);
            for (int i = 0; i < 6; ++i) Feather(start + 18 + i, 0.82f, 0.66f);
        }

        void Mouth(ulong id, Wardrobe cloth)
        {
            uint skin = cloth.Skin;
            uint lip = Mix(Tone(skin, 0.95f, 0.14f), 0x863e40, 0.16f);
            uint inner = Mix(lip, 0x2d1617, 0.81f);
            float width = FaceRig.LipWidth(id);
            float curl = 2.03f * Rules.Unit(id, 0x5f) - 1.01f;
            float asymmetry = 1.4f * (Rules.Unit(id, 0x60) - 0.5f);
            float volume = 0.64f + 0.48f * Rules.Unit(id, 0x6a);
            // The upper lip is attached to the maxilla. Stitch the inside
            // of the mouth between those fixed edges and the lower lip.
            const int columns = 15, rows = 5;
            int first = Vertices.Count;
            for (int half = 0; half < 2; ++half)
            {
                int start = Vertices.Count;
                for (int i = 0; i < columns; ++i)
                {
                    float u = 2f * i / (columns - 1) - 1;
                    float x = width * u;
                    float belly = 1.063f - u * u;
                    float bow = Falloff((MathF.Abs(u) - 0.24f) * 3.8f);
                    float seam = FaceRig.Mouth.Y + curl * u * u + asymmetry * u + 0.49f * bow;
                    float edge = volume * belly;
                    float baseZ = SkinAt(x, seam);
                    if (half == 0)
                    {
                        void Row(float y, float reach, uint dye)
                        {
                            var p = new Vector3(x, seam + y, baseZ + reach) - FaceRig.Mouth;
                            Vertices.Add(new Sample(p * Unit, default, dye, Matte, Bone.Mouth));
                        }
                        Row(-5.26f * edge, -0.33f, Tone(skin, 0.83f));
                        Row(-3.29f * edge, 1.46f * edge + 0.28f, Tone(lip, 0.94f));
                        Row(-1.57f * edge, 2.23f * edge + 0.49f, Tone(lip, 1.09f));
                        Row(-0.23f * belly, MathF.Max(1.24f, 1.78f * edge + 0.55f), Tone(lip, 0.68f));
                        Row(-0.08f * belly, 1.18f, inner);
                    }
                    else
                    {
                        uint enamel = Mix(inner, 0xb2957c, 0.65f * Falloff(x / 9));
                        AddHead(x, seam + 0.07f * belly, baseZ + 1.13f, enamel);
                        AddHead(x, seam + 0.31f * belly, baseZ + MathF.Max(1.22f, 1.78f * edge + 0.51f), inner);
                        AddHead(x, seam + 1.29f * edge, baseZ + 2.73f * edge + 0.37f, Tone(lip, 0.85f));
                        AddHead(x, seam + (2.66f + bow * 0.72f) * edge, baseZ + 2.31f * edge, Tone(lip, 0.94f));
                        AddHead(x, seam + (3.9f + bow) * edge, baseZ + 0.23f * edge, skin);
                    }
                }
                Surface(start, rows, columns, false, -1);
                for (int i = 0; i < columns; ++i)
                {
                    float corner = MathF.Abs(i * 2f / (columns - 1) - 1);
                    corner = 0.61f * corner * corner * corner;
                    int from = start + i * rows;
                    int rim = half == 0 ? from : from + rows - 1;
                    int body = half == 0 ? from + 1 : from + rows - 2;
                    Feather(rim, 0.84f, 0.66f);
                    Feather(body, 0.37f + corner, 0.24f + corner);
                    Feather(from + 2, 0.18f + corner, corner);
                    if (half == 0 || i == 0) continue;
                    int below = first + i * rows + rows - 1;
                    Quad(below - rows, below, from, from - rows, 1);
                }
            }
        }

        void Ear(uint skin, float breadth, int side)
        {
            // Concave concha inside the higher outer helix. Tilt the upper
            // part back and tuck the lobe against the jaw.
            int start = Vertices.Count;
            const int n = 10;
            for (int j = 0; j < 5; ++j)
            for (int i = 0; i < n; ++i)
            {
                float angle = MathF.PI * 2 * i / n;
                float x = MathF.Cos(angle);
                float y = MathF.Sin(angle);
                float r = j switch { 0 => 0.21f, 1 => 0.52f, 2 => 0.74f, 3 => 1, _ => 0.86f };
                float depth = j switch { 0 => -0.37f, 1 => 2.6f, 2 => 1.6f, 3 => 3.2f, _ => -3.9f };
                float shade = j switch { 0 => 0.39f, 1 => 0.92f, 2 => 0.6f, 3 => 0.98f, _ => 0.69f };
                float s = (x * 6.51f + y * 2.81f) * r;
                float rim = 43.7f + y * 0.78f + 0.49f * MathF.Sin(angle * 3);
                AddHead((rim * breadth + s * 0.76f + depth) * side,
                    -4.2f + 17.9f * y * r, 1.3f - s * 1.34f - y * r * 1.83f + depth,
                    Tone(skin, shade, 0.13f));
            }
            Surface(start, n, 5, true, -side);
            for (int i = 1; i < n - 1; i++)
            {
                int end = start + 4 * n;
                if (side > 0)
                {
                    Triangle(start, start + i, start + i + 1);
                    Triangle(end, end + i + 1, end + i);
                }
                else
                {
                    Triangle(start, start + i + 1, start + i);
                    Triangle(end, end + i, end + i + 1);
                }
            }
        }
    }
}
