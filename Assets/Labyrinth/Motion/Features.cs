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
            float aperture = 2.77f + 0.81f * Rules.Unit(id, 0x5c) - 0.37f * age + 0.41f * asymmetry;
            float cant = 1.49f * (Rules.Unit(id, 0x5d) - 0.5f) + 0.53f;
            float half = 8.1f * rig.Breadth;
            uint skin = cloth.Skin;
            uint brow = Mix(cloth.Hair, 0x372322, 0.31f);
            uint lash = Mix(brow, 0x1e1316, 0.69f);
            uint white = Mix(0xbcb8b4, skin, 0.31f);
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
                float line = cant * u - 0.36f + 0.17f * arc;
                float top = line + arc * aperture * (0.90f - 0.26f * u);
                float bottom = line - arc * aperture * (0.71f + 0.34f * u);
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
                    Lid(bottom - 3.26f * span, -1.12f, Tone(skin, 0.73f - age * 0.09f, 0.18f));
                    Lid(bottom - 1.57f * span, 0.61f, Tone(skin, 0.91f, 0.12f));
                    Lid(bottom - 0.16f, 0.71f, Mix(Tone(skin, 0.72f, 0.27f), duct, tear));
                    float close = line * 0.38f - arc * 0.72f;
                    Lid(close - 0.47f * arc, -0.16f, Tone(skin, 0.69f, 0.14f));
                    Lid(close + 0.14f * arc, -0.41f, Mix(skin, lash, 0.81f * arc));
                    // A rounded pretarsal fold above the lashes turns into
                    // a deeper crease and the overhang of the orbital rim.
                    Lid(top + 0.17f, 0.39f, Tone(skin, 0.74f, 0.15f));
                    Lid(top + 1.42f * span, 1.46f, Tone(skin, 0.88f, 0.12f));
                    Lid(top + (2.56f - 0.44f * age) * span, -0.48f, Tone(skin, 0.39f, 0.16f));
                    Lid(top + 3.71f * span, 0.54f + age * 0.76f, Tone(skin, 0.77f, 0.14f));
                    Blend(top + 7.4f * span, Tone(skin, 0.75f, 0.11f));
                    continue;
                }
                uint sclera = Mix(Tone(white, 0.61f + 0.39f * arc), duct, tear);
                void Rim(float y, float depth, uint color)
                {
                    float ny = depth > 1.5f ? -0.21f : y * 0.061f;
                    var normal = Vector3.Normalize(new Vector3((2.1f + 5.56f * u) / half * side, ny, 1));
                    Vertices.Add(new Sample(new Vector3(x, y, z + depth) * Unit, normal, color, Matte, eye));
                }
                Rim(bottom - 0.44f * span, 1.16f, Mix(Mix(lash, skin, 0.54f), duct, tear));
                Rim(bottom, 0.48f, Tone(sclera, 0.74f));
                Rim((top + bottom) * 0.5f, 0.22f + 0.65f * tear, sclera);
                Rim(top - 1.16f * arc, 0.48f, Tone(sclera, 0.51f));
                Rim(top - 0.33f * arc, 1.54f, Mix(lash, duct, tear));
                Rim(top + 0.58f * span, 1.89f, Mix(Tone(lash, 1.12f), duct, tear));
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
            // The roots of the outer lashes share the actual lid vertices
            // so a blink sweeps the fringe with it and covers the iris.
            for (int i = 4; i < columns - 3; ++i)
            {
                int edge = start + i * 6 + 5;
                var rim = Vertices[edge];
                var next = Vertices[edge + 6];
                float t = (i - 4f) / (columns - 8);
                float seed = Rules.Unit(id, (ulong)(0x410 + side * 12 + i));
                var curl = new Vector3(side * (0.29f + 0.96f * t), 0.35f + 0.42f * seed, 0.84f + 0.33f * t);
                var baseAt = Vector3.Lerp(rim.At, next.At, 0.54f);
                int root = Vertices.Count;
                Vertices.Add(new Sample(baseAt, rim.Normal, lash, Matte, eye));
                Vertices.Add(new Sample(baseAt + curl * Unit, rim.Normal, Tone(lash, 1.23f), Matte, eye));
                if (side > 0) Triangle(edge, root, root + 1);
                else Triangle(edge, root + 1, root);
            }
            Iris(id, eye + 1, side, aperture);
            float lift = 11.49f + 3.31f * Rules.Unit(id, 0x5e) + 1.38f * asymmetry;
            Brow(id, side, rig.Breadth, lift, cant, brow, 0.87f + 0.57f * Rules.Unit(id, 0x6c));
        }

        // Sclera, iris and a corneal reflection have different depth and
        // shading. Background: https://cgl.ethz.ch/publications/papers/paperPas14a.php
        void Iris(ulong id, Bone joint, int side, float aperture)
        {
            float pigment = Rules.Unit(id, 0x5a);
            uint baseColor = Mix(0x77452f, 0x376260, pigment * pigment);
            uint pupil = 0x151115;
            const int sides = 12;
            void Spot(float x, float y, float z, uint dye)
            {
                float tilt = 0.25f * side;
                var normal = Vector3.Normalize(new Vector3(tilt + x * 0.138f, y * 0.12f, 1));
                var at = new Vector3(x, y, z + FaceRig.Cornea(side, x, y));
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
                    Tone(baseColor, 0.99f - y * 0.36f + 0.16f * MathF.Sin(7 * angle));
                float height = (y > 0 ? 1.13f : 1.06f) * aperture;
                Spot(x * 3.56f * r, y * height * r + 0.14f, 0.92f - 0.13f * r, tint);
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

        void Brow(ulong id, int side, float breadth, float lift, float cant, uint hair, float weight)
        {
            // Thick at the bridge before thinning towards the temple.
            // Follow the bone here. A separate flat patch catches a hard
            // highlight when the face turns back towards the sun.
            const int n = 9;
            int start = Vertices.Count;
            float arch = 1.67f + Rules.Unit(id, 0x6d) * 1.76f;
            for (int row = -1; row <= 1; ++row)
            for (int i = 0; i < n; ++i)
            {
                float t = i / (n - 1f);
                float arc = MathF.Sin(MathF.PI * t);
                float wisp = Rules.Unit(id, (ulong)(0x450 + side * 13 + i)) - 0.5f;
                float x = side * (6.39f + t * 26.2f + row * (1 + wisp)) * breadth;
                float y = lift + arch * arc * (0.39f + 1.08f * t) + (cant - 1.98f) * t + 0.41f * wisp;
                float width = (0.71f + 1.09f * arc) * (1.12f - 0.94f * t) * weight;
                y += width * row * (1 + 0.21f * wisp);
                float z = SkinAt(x, y, out int closest) + (row == 0 ? 0.98f : 0.62f);
                var normal = Vector3.Normalize(Vertices[closest].Normal + Vector3.UnitY * (0.11f * row));
                uint dye = Tone(hair, 0.82f + 0.11f * row + 0.14f * wisp);
                int v = Vertices.Count;
                Vertices.Add(new Sample(new Vector3(x, y, z) * Unit, normal, dye, Hide, Bone.Head));
                if (row > -1 && i > 0) Quad(v - n - 1, v - n, v, v - 1, side);
            }
            for (int i = 1; i <= 5; ++i)
            {
                int k = start + 2 * n + i;
                var hairRoot = Vertices[k];
                var next = Vertices[k + 1];
                float curve = Rules.Unit(id, (ulong)(0x470 + side * 8 + i));
                var up = new Vector3(side * (0.86f + 0.36f * i), 0.27f + 0.46f * curve, 0);
                var at = Vector3.Lerp(hairRoot.At, next.At, 0.36f) + up * Unit;
                at.Z = (SkinAt(at.X / Unit, at.Y / Unit) + 0.69f) * Unit;
                int tip = Vertices.Count;
                Vertices.Add(new Sample(at, hairRoot.Normal, Tone(hair, 0.99f), Hide, Bone.Head));
                if (side > 0) Triangle(k - n, tip, k);
                else Triangle(k - n, k, tip);
            }
        }

        void Folds(uint skin, int side, float age, float breadth)
        {
            if (age < 0.08f) return;
            void Fold(Vector2 a, Vector2 b, Vector2 c, float depth)
            {
                int start = Vertices.Count;
                const int count = 5;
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
                        float crease = j == 0 ? (0.18f + 0.15f * age) * arc : 0;
                        AddHead(x, y, z, Tone(skin, 0.94f - crease, 0.078f));
                    }
                }
                Surface(start, 3, count, false, -side);
                for (int i = start; i < Vertices.Count; ++i)
                    Feather(i, 0.84f, (i - start) % 3 == 1 ? 0.23f : 0.88f);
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
            uint lip = Mix(Tone(skin, 0.93f, 0.18f), 0x833f3d, 0.24f);
            uint inner = Mix(lip, 0x2d1617, 0.81f);
            float width = FaceRig.LipWidth(id);
            float curl = 2.03f * Rules.Unit(id, 0x5f) - 1.01f;
            float asymmetry = 1.73f * (Rules.Unit(id, 0x60) - 0.5f);
            float volume = 0.76f + 0.52f * Rules.Unit(id, 0x6a);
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
                    float seam = FaceRig.Mouth.Y + curl * u * u + asymmetry * u + 0.57f * bow - 0.24f * belly;
                    float edge = volume * belly;
                    float baseZ = SkinAt(x, seam);
                    if (half == 0)
                    {
                        void Row(float y, float reach, uint dye)
                        {
                            var p = new Vector3(x, seam + y, baseZ + reach) - FaceRig.Mouth;
                            Vertices.Add(new Sample(p * Unit, default, dye, Matte, Bone.Mouth));
                        }
                        Row(-5.79f * edge, -0.47f, Tone(skin, 0.72f));
                        Row(-3.88f * edge, 1.63f * edge + 0.23f, Tone(lip, 0.89f));
                        Row(-1.77f * edge, 2.53f * edge + 0.49f, Tone(lip, 1.17f));
                        Row(-0.31f * belly, MathF.Max(1.24f, 1.78f * edge + 0.55f), Tone(lip, 0.68f));
                        Row(-0.08f * belly, 1.18f, inner);
                    }
                    else
                    {
                        uint enamel = Mix(inner, 0xb99b80, 0.77f * Falloff(x / 11));
                        AddHead(x, seam + 0.07f * belly, baseZ + 1.13f, enamel);
                        AddHead(x, seam + 0.38f * belly, baseZ + MathF.Max(1.22f, 1.78f * edge + 0.51f), inner);
                        AddHead(x, seam + 1.47f * edge, baseZ + 2.81f * edge + 0.37f, Tone(lip, 0.78f));
                        AddHead(x, seam + (2.78f + bow * 0.79f) * edge, baseZ + 2.14f * edge, Tone(lip, 0.87f));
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
                    Feather(body, 0.33f + corner, 0.14f + corner);
                    Feather(from + 2, 0.18f + corner, corner);
                    if (half == 0 || i == 0) continue;
                    int below = first + i * rows + rows - 1;
                    Quad(below - rows, below, from, from - rows, 1);
                }
                if (half == 0) continue;
                // The edge of the upper teeth remains behind the lip. The
                // jaw exposes it briefly at the stronger part of a call.
                for (int i = 3; i <= 11; ++i)
                {
                    int upper = start + rows * i;
                    var anchor = Vertices[upper];
                    float arch = Falloff((i - 7) / 5f);
                    var edge = anchor.At + new Vector3(0, -0.26f - arch * 0.97f, 0.27f) * Unit;
                    uint shade = Mix(inner, 0xdac5ad, (i % 2 == 0 ? 0.73f : 0.69f) * arch);
                    int k = Vertices.Count;
                    Vertices.Add(new Sample(edge, Vector3.UnitZ, shade, Matte, Bone.Head));
                    if (i > 3) Quad(k - 1, k, upper, upper - rows, 1);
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
