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
            float aperture = 2.57f + 0.91f * Rules.Unit(id, 0x5c) - 0.34f * age;
            float cant = 1.57f * (Rules.Unit(id, 0x5d) - 0.5f) + 0.36f;
            float half = 8.7f * rig.Breadth;
            uint skin = cloth.Skin;
            uint brow = Mix(cloth.Hair, 0x372322, 0.38f);
            uint lash = Mix(brow, 0x1d1316, 0.73f);
            uint white = Mix(0xd9d5c9, skin, 0.14f);
            // The lid rolls over the globe. The closed skin and orbital folds
            // stay with the skull as the area between the lashes shrinks.
            const int columns = 11;
            int start = Vertices.Count;
            for (int i = 0; i < columns; ++i)
            {
                float u = i * 2f / (columns - 1) - 1;
                float arc = MathF.Sqrt(1.03f - u * u);
                float x = u * half * side;
                float z = -2.18f * u - 3.08f * u * u;
                float top = cant * u + arc * aperture * (1 - 0.26f * u);
                float bottom = cant * u - arc * aperture * (0.81f + 0.12f * u);
                float span = arc * 0.86f + 0.14f;
                float px = x + origin.X;
                void Lid(float y, float depth, uint dye) =>
                    AddHead(px, y + origin.Y, origin.Z + z + depth, dye);
                void Blend(float y, uint dye) =>
                    AddHead(px, y + origin.Y, SkinAt(px, y + origin.Y) - 0.37f, dye);
                Blend(bottom - 4.6f * span, Tone(skin, 0.92f, 0.05f));
                Lid(bottom - 2.68f * span, -1.39f, Tone(skin, 0.90f, 0.08f));
                Lid(bottom - 1.01f * span, -0.25f, Tone(skin, 0.96f, 0.09f));
                Lid(bottom - 0.16f, -0.39f, Tone(skin, 0.78f, 0.14f));
                Lid(0, -0.23f, Tone(skin, 0.93f, 0.05f));
                Lid(top + 0.24f, -0.46f, Tone(skin, 0.75f, 0.10f));
                Lid(top + 1.44f * span, -0.32f, Tone(skin, 0.97f, 0.07f));
                Lid(top + 2.41f * span, -1.23f, Tone(skin, 0.58f, 0.10f));
                Blend(top + 4.9f * span, Tone(skin, 0.82f));
            }
            Surface(start, 9, columns, false, -side);
            start = Vertices.Count;
            for (int i = 0; i < columns; ++i)
            {
                float u = i * 2f / (columns - 1) - 1;
                float arc = MathF.Sqrt(1.03f - u * u);
                float x = u * half * side;
                float z = -2.18f * u - 3.08f * u * u;
                float top = cant * u + arc * aperture * (1 - 0.26f * u);
                float bottom = cant * u - arc * aperture * (0.81f + 0.12f * u);
                uint sclera = Mix(Tone(white, 0.76f + 0.24f * arc), 0xba7771, Falloff((u + 1) / 0.36f));
                void Rim(float y, float depth, uint color)
                {
                    var normal = Vector3.Normalize(new Vector3((2.18f + 6.16f * u) / half * side, y * 0.076f, 1));
                    Vertices.Add(new Sample(new Vector3(x, y, z + depth) * Unit, normal, color, Matte, eye));
                }
                Rim(bottom - 0.64f, -0.06f, Mix(lash, skin, 0.37f));
                Rim(bottom, 0, Tone(sclera, 0.78f));
                Rim((top + bottom) * 0.5f, 0.23f, sclera);
                Rim(top - 0.54f * arc, 0.09f, Tone(sclera, 0.46f));
                Rim(top - 0.19f * arc, 0.78f, lash);
                Rim(top + 0.81f * arc, 0.32f, Tone(lash, 1.17f));
            }
            for (int i = start; i < Vertices.Count - 6; ++i)
                if ((i - start) % 6 != 5) Quad(i, i + 6, i + 7, i + 1, side);
            Iris(id, eye + 1, side, aperture);
            float asymmetry = (Rules.Unit(id, 0x60) - 0.5f) * side;
            float lift = 11.24f + 3.91f * Rules.Unit(id, 0x5e) + 1.2f * asymmetry;
            Brow(side, rig.Breadth, lift, cant, brow, 0.76f + 0.51f * Rules.Unit(id, 0x6c));
        }

        // Sclera, iris and a corneal reflection have different depth and
        // shading. Background: https://cgl.ethz.ch/publications/papers/paperPas14a.php
        void Iris(ulong id, Bone joint, int side, float aperture)
        {
            float pigment = Rules.Unit(id, 0x5a);
            uint baseColor = Mix(0x73402a, 0x448584, pigment * pigment);
            uint pupil = 0x151115;
            const int sides = 10;
            void Spot(float x, float y, float z, uint dye)
            {
                float tilt = 0.25f * side;
                var normal = Vector3.Normalize(new Vector3(tilt + x * 0.138f, y * 0.12f, 1));
                var at = new Vector3(x, y, z - tilt * x - 0.041f * x * x - 0.024f * y * y);
                Vertices.Add(new Sample(at * Unit, normal, dye, Matte, joint));
            }
            int start = Vertices.Count;
            Spot(0, 0, 0.9f, pupil);
            for (int ring = 0; ring < 3; ++ring)
            for (int i = 0; i < sides; ++i)
            {
                float angle = 2 * MathF.PI * i / sides;
                float x = MathF.Cos(angle), y = MathF.Sin(angle);
                float r = ring == 0 ? 0.54f : ring == 1 ? 0.79f : 1;
                uint tint = ring == 0 ? pupil : ring == 2 ? 0x282124 :
                    Tone(baseColor, 0.91f - y * 0.36f + 0.12f * MathF.Sin(7 * angle));
                Spot(x * 3.66f * r, y * aperture * 1.02f * r + 0.24f, 0.85f - 0.1f * r, tint);
                int a = start + 1 + ring * sides + i, b = a + 1 - (i == sides - 1 ? sides : 0);
                if (ring == 0) Triangle(start, a, b);
                else Quad(a - sides, a, b, b - sides, 1);
            }
            start = Vertices.Count;
            Spot(-1.76f, 0.77f, 1.15f, 0xe8d9bf);
            Spot(-0.45f, 0.94f, 1.23f, 0xfcf5da);
            Spot(-0.67f, 1.89f, 1.18f, 0xfffff4);
            Spot(-1.72f, 1.77f, 1.15f, 0xcde4ee);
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
                float x = side * (7.4f + t * 25) * breadth;
                float y = lift + (0.9f + 2.2f * t) * arc + (cant - 0.98f) * t;
                float radius = (0.32f + arc) * (1.37f - 0.84f * t) * weight;
                float ridge = j == 1 || j == 2 ? 1 : 0;
                y += radius * (j - 1.5f);
                float z = SkinAt(x, y) + 0.29f + 0.53f * ridge;
                uint dye = Tone(hair, (0.72f + 0.28f * j) * (0.85f + 0.19f * (i % 2)));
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
            for (int j = 0; j < 3; ++j)
            for (int i = 0; i < 6; ++i)
            {
                float t = i / 5f;
                float arc = 0.14f + MathF.Sin(MathF.PI * t);
                float x = side * (2 + 6.2f * t);
                float y = -21.32f + 0.94f * arc + 0.55f * t + (j - 1) * 0.84f * arc;
                AddHead(x, y, SkinAt(x, y) + 0.51f, j == 1 ? Tone(skin, 0.22f) : Tone(skin, 0.61f, 0.16f));
            }
            Surface(start, 6, 3, false, side);
        }

        void Mouth(ulong id, Wardrobe cloth)
        {
            uint skin = cloth.Skin;
            uint lip = Mix(Tone(skin, 0.96f, 0.19f), 0x863e40, 0.2f);
            uint inner = Mix(lip, 0x2e1318, 0.78f);
            float width = 12.8f + 3.4f * Rules.Unit(id, 0x5b);
            float curl = 2.7f * Rules.Unit(id, 0x5f) - 1.07f;
            float asymmetry = 1.4f * (Rules.Unit(id, 0x60) - 0.5f);
            float volume = 0.64f + 0.34f * Rules.Unit(id, 0x6a);
            // The upper lip is attached to the maxilla. As the lower lip
            // drops, it uncovers the dark inner edge of this fixed sheet.
            const int columns = 15, rows = 5;
            for (int half = 0; half < 2; ++half)
            {
                int start = Vertices.Count;
                for (int i = 0; i < columns; ++i)
                {
                    float u = 2f * i / (columns - 1) - 1;
                    float x = width * u;
                    float belly = 1.063f - u * u;
                    float bow = Falloff((MathF.Abs(u) - 0.24f) * 3.8f);
                    float seam = FaceRig.Mouth.Y + curl * u * u + asymmetry * u + 0.32f * bow;
                    float edge = volume * belly;
                    float baseZ = SkinAt(x, seam);
                    if (half == 0)
                    {
                        void Row(float y, float reach, uint dye)
                        {
                            var p = new Vector3(x, seam + y, baseZ + reach) - FaceRig.Mouth;
                            Vertices.Add(new Sample(p * Unit, default, dye, Matte, Bone.Mouth));
                        }
                        Row(-4.6f * edge, -1.81f, Tone(skin, 0.74f));
                        Row(-3.4f * edge, 1.35f * edge, Tone(lip, 0.94f));
                        Row(-1.81f * edge, 2.71f * edge, Tone(lip, 1.07f));
                        Row(-0.27f * belly, 1.68f * edge + 0.49f, inner);
                        Row(0.14f * belly, 0.4f, inner);
                    }
                    else
                    {
                        AddHead(x, seam - 3.33f * belly, baseZ + 0.41f, inner);
                        AddHead(x, seam + 0.34f * belly, baseZ + 1.52f * edge + 0.32f, inner);
                        AddHead(x, seam + 1.3f * edge, baseZ + 2.71f * edge, Tone(lip, 0.88f));
                        AddHead(x, seam + (2.94f + bow * 0.65f) * edge, baseZ + 1.52f * edge, Tone(lip, 0.93f));
                        AddHead(x, seam + (3.77f + bow) * edge, baseZ - 0.62f, skin);
                    }
                }
                Surface(start, rows, columns, false, -1);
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
                float s = (x * 5.31f + y * 2.12f) * r;
                AddHead((41.1f * breadth + s + depth * 0.7f) * side,
                    -4.2f + 17.9f * y * r, -5.1f - s - y * r * 2.48f + depth,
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
