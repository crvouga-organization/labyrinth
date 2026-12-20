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
            float aperture = 2.53f + 1.21f * Rules.Unit(id, 0x5c) - 0.43f * age + 0.38f * asymmetry;
            float cant = 2.41f * (Rules.Unit(id, 0x5d) - 0.5f) + 0.56f;
            float foldHeight = 2.26f + 1.23f * Rules.Unit(id, 0x7c) - 0.48f * age;
            float half = rig.EyeHalfWidth;
            uint skin = cloth.Skin;
            uint brow = Mix(cloth.Hair, 0x372322, 0.31f);
            uint lash = Mix(brow, 0x1e1316, 0.69f);
            uint white = Mix(0xccc7c0, skin, 0.24f + 0.12f * age);
            uint duct = Mix(Tone(skin, 0.87f, 0.32f), 0x963d3a, 0.29f);

            // Cut both lids around the very same opening as the sclera.
            // The margin moves. Its outer fold stays sewn to the orbit.
            const int columns = 13, lower = 5, upper = 7, globe = 4;
            int start = Vertices.Count;
            for (int panel = 0; panel < 3; ++panel)
            for (int i = 0; i < columns; ++i)
            {
                float u = i * 2f / (columns - 1) - 1;
                float arc = (1 - 0.97f * u * u) * (1 + 0.29f * u * u);
                float x = u * half * side;
                float z = FaceRig.Cornea(side, x, 0);
                float taper = Rules.Ease((MathF.Abs(u) - 0.66f) / 0.34f);
                z -= 1.11f * taper;
                float line = cant * u - 0.35f + 0.23f * arc;
                float top = line + arc * aperture * (0.94f - 0.18f * u);
                float bottom = line - arc * aperture * (0.75f + 0.19f * u);
                float span = arc * 0.67f + 0.33f;
                float px = x + origin.X;
                float tear = Falloff((u + 0.95f) / 0.49f);
                void Margin(float y, float depth, uint dye) => AddHead(px, origin.Y + y, origin.Z + z + depth, dye);
                void Fold(float y, float depth, uint dye, float limit = 3.6f)
                {
                    float join = SkinAt(px, y + origin.Y);
                    float lift = Rules.Clamp(origin.Z + z + depth - join, 0.11f, limit);
                    AddHead(px, y + origin.Y, join + lift * (1 - u * u * u * u), dye);
                }
                void Blend(float y) => AddHead(px, y + origin.Y, SkinAt(px, y + origin.Y) - 0.21f, skin);
                if (panel == 0)
                {
                    Blend(bottom - 7.2f * span);
                    Fold(bottom - 3.57f * span, -0.89f, Tone(skin, 0.81f - age * 0.08f, 0.14f));
                    Fold(bottom - 1.62f * span, 0.51f + age * 0.37f, Tone(skin, 0.91f, 0.09f));
                    Margin(bottom - 0.42f * span, 1.29f, Mix(Tone(skin, 0.88f, 0.18f), duct, tear));
                    Margin(bottom + 0.06f * arc, 1.38f, Mix(Tone(skin, 0.56f, 0.24f), duct, tear));
                }
                else if (panel == 1)
                {
                    Margin(top - 0.18f * arc, 1.41f, Mix(lash, duct, tear));
                    Margin(top + 0.19f * span, 1.77f, Mix(Tone(lash, 1.08f), duct, tear));
                    Margin(top + 0.53f * span, 1.94f, Mix(Tone(skin, 0.74f, 0.10f), duct, tear));
                    Fold(top + 1.57f * span, 1.23f, Tone(skin, 0.86f, 0.08f));
                    float crease = (1.57f + (foldHeight - 1.57f) * (1 - 0.41f * u)) * span;
                    float ridge = top + crease + 1.36f * span;
                    Fold(top + crease, 0.27f, Tone(skin, 0.61f - 0.17f * age, 0.12f), 1.31f);
                    Fold(ridge, 1.1f + age * 0.71f, Tone(skin, 0.87f, 0.08f), 0.74f);
                    Blend(ridge + 1.31f * span);
                }
                else
                {
                    uint sclera = Mix(Tone(white, 0.48f + 0.52f * arc), duct, tear);
                    void Globe(float y, float shade)
                    {
                        // Sink the wet edge under both fixed corners. At
                        // closure even this last strip must be behind skin.
                        var n = FaceRig.CorneaNormal(side, x, y);
                        var p = new Vector3(x, y, FaceRig.Cornea(side, x, y) + 0.43f - 1.37f * taper);
                        Vertices.Add(new Sample(p * Unit, n, Tone(sclera, shade), Matte, eye));
                    }
                    Globe(bottom - 0.67f * span, 0.64f);
                    Globe(bottom + (top - bottom) * 0.29f, 0.91f);
                    Globe(bottom + (top - bottom) * 0.74f, 0.68f);
                    Globe(top + 0.57f * span, 0.44f);
                }
            }

            // Shape normals in head space, then return only the moving
            // rows to eye-local metres. Both sides keep the same skin UV.
            void Sew(int first, int rows, bool above)
            {
                Surface(first, rows, columns, false, -side);
                for (int i = 0; i < columns; ++i)
                for (int j = 0; j < rows; ++j)
                {
                    int index = first + i * rows + j;
                    int r = above ? rows - j - 1 : j;
                    float end = MathF.Abs(i * 2f / (columns - 1) - 1);
                    float rim = r == 0 ? 1 : r == 1 ? 0.76f : r == 2 ? 0.57f : 0.28f;
                    float blend = MathF.Max(rim, end * end * end * end);
                    Feather(index, blend, blend * blend);
                    // Both corners are head vertices. Only the interior
                    // of the lash line and waterline sweeps across the eye.
                    if (i == 0 || i == columns - 1 || (above ? j > 2 : j < 3)) continue;
                    var p = Vertices[index];
                    Vertices[index] = new Sample(p.At - origin * Unit, p.Normal, p.Dye, Hide, eye);
                }
            }
            Sew(start, lower, false);
            int lid = start + columns * lower;
            Sew(lid, upper, true);
            int wet = lid + columns * upper;
            for (int i = wet; i < Vertices.Count - globe; ++i)
                if ((i - wet) % globe != globe - 1) Quad(i, i + globe, i + globe + 1, i + 1, side);

            // The lash roots share the moving edge, not the wet globe.
            for (int i = 4; i < columns - 3; ++i)
            {
                int edge = lid + i * upper + 1;
                var rim = Vertices[edge];
                var next = Vertices[edge + upper];
                float t = (i - 4f) / (columns - 8);
                float seed = Rules.Unit(id, (ulong)(0x410 + side * 12 + i));
                var curl = new Vector3(side * (0.23f + 1.03f * t), 0.21f + 0.34f * seed, 1.04f + 0.39f * t);
                var baseAt = Vector3.Lerp(rim.At, next.At, 0.48f);
                int root = Vertices.Count;
                Vertices.Add(new Sample(baseAt, rim.Normal, lash, Hide, eye));
                Vertices.Add(new Sample(baseAt + curl * Unit, rim.Normal, Tone(lash, 1.12f), Hide, eye));
                if (side > 0) Triangle(edge, root, root + 1);
                else Triangle(edge, root + 1, root);
            }
            Iris(id, eye + 1, side);
            float lift = 10.41f + 5.89f * Rules.Unit(id, 0x5e) + 2.31f * asymmetry;
            Brow(id, side, rig.Breadth, lift, cant, brow, lid + upper - 2, upper, columns);
        }

        // Pupil, stroma and limbus follow one rotating dome. The reflected
        // sky and sun come from the corneal finish in LabyrinthDistrict.
        // https://cgl.ethz.ch/publications/papers/paperPas14a.php
        void Iris(ulong id, Bone joint, int side)
        {
            float pigment = Rules.Unit(id, 0x5a);
            uint baseColor = Mix(0x855136, 0x416f69, pigment * pigment);
            const uint pupil = 0x120e10;
            const int sides = 16;
            void Spot(float x, float y, float z, uint dye)
            {
                var normal = Vector3.Normalize(new Vector3(x * 0.17f, y * 0.17f, 1));
                var at = new Vector3(x, y, z + FaceRig.Cornea(side, x, y));
                Vertices.Add(new Sample(at * Unit, normal, dye, Matte, joint));
            }
            int start = Vertices.Count;
            Spot(0, 0, 0.76f, pupil);
            for (int ring = 0; ring < 3; ++ring)
            for (int i = 0; i < sides; ++i)
            {
                float angle = 2 * MathF.PI * i / sides;
                float x = MathF.Cos(angle), y = MathF.Sin(angle);
                float r = ring == 0 ? 0.41f : ring == 1 ? 0.76f : 1;
                uint tint = ring == 0 ? pupil : ring == 2 ? 0x231e21 :
                    Tone(baseColor, 1.12f - y * 0.42f + 0.19f * MathF.Sin(7 * angle));
                Spot(x * 3.48f * r, y * 3.48f * r, 0.76f - 0.10f * r * r, tint);
                int a = start + 1 + ring * sides + i, b = a + 1 - (i == sides - 1 ? sides : 0);
                if (ring == 0) Triangle(start, a, b);
                else Quad(a - sides, a, b, b - sides, 1);
            }
        }

        void Brow(ulong id, int side, float breadth, float lift, float cant, uint hair,
                  int ridgeStart, int stride, int count)
        {
            // Thick at the bridge before thinning towards the temple.
            // Follow the bone here. A separate flat patch catches a hard
            // highlight when the face turns back towards the sun.
            const int n = 13;
            int start = Vertices.Count;
            float arch = 0.91f + Rules.Unit(id, 0x6d) * 4.26f;
            float slope = cant - 1.38f + 3.14f * (Rules.Unit(id, 0x7d) - 0.5f);
            float weight = 0.75f + 0.91f * Rules.Unit(id, 0x6c);
            const float root = 6.39f, length = 26.2f;
            float Raise(float t, float arc) => arch * arc * (0.39f + 1.08f * t) + slope * t;
            float Width(float t, float arc) => (0.67f + 1.18f * arc) * (1.12f - 0.94f * t) * weight;

            // Fit even a low arch above the ridge of this particular eyelid.
            for (int i = 0; i < count; ++i)
            {
                var crest = Vertices[ridgeStart + stride * i].At / Unit;
                float t = (side * crest.X / breadth - root) / length;
                float arc = MathF.Sin(MathF.PI * t);
                lift = MathF.Max(lift, crest.Y + 0.64f + 0.83f * Width(t, arc) - Raise(t, arc));
            }
            for (int row = -1; row <= 1; ++row)
            for (int i = 0; i < n; ++i)
            {
                float t = i / (n - 1f);
                float arc = MathF.Sin(MathF.PI * t);
                float wisp = Rules.Unit(id, (ulong)(0x450 + side * 13 + i)) - 0.5f;
                float x = side * (root + t * length + row * (1 + wisp)) * breadth;
                float y = lift + Raise(t, arc) + 0.36f * wisp;
                y += Width(t, arc) * row * (1 + 0.21f * wisp);
                var ridge = FaceAt(x, y);
                float z = ridge.Depth + (row == 0 ? 0.77f : 0.42f);
                var normal = Vector3.Normalize(ridge.Normal + Vector3.UnitY * (0.11f * row));
                uint dye = Tone(hair, 0.86f + 0.11f * row + 0.22f * wisp);
                int v = Vertices.Count;
                Vertices.Add(new Sample(new Vector3(x, y, z) * Unit, normal, dye, Hide, Bone.Head));
                if (row > -1 && i > 0) Quad(v - n - 1, v - n, v, v - 1, side);
            }
            for (int i = 1; i < n - 2; i += 2)
            {
                int k = start + 2 * n + i;
                var hairRoot = Vertices[k];
                var next = Vertices[k + 1];
                float curve = Rules.Unit(id, (ulong)(0x470 + side * 8 + i));
                var up = new Vector3(side * (0.86f + 0.22f * i), 0.27f + 0.46f * curve, 0);
                var at = Vector3.Lerp(hairRoot.At, next.At, 0.36f) + up * Unit;
                at.Z = (SkinAt(at.X / Unit, at.Y / Unit) + 0.69f) * Unit;
                int tip = Vertices.Count;
                Vertices.Add(new Sample(at, hairRoot.Normal, Tone(hair, 0.99f), Hide, Bone.Head));
                if (side > 0) Triangle(k - n, tip, k);
                else Triangle(k - n, k, tip);
            }
        }

        void Folds(ulong id, uint skin, int side, float age, float breadth, float descent, float wing)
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
            // The cheek fold runs from the fitted nasal wing to the corner
            // of this mouth. The lower lid settles closer to it with age.
            float corner = FaceRig.LipWidth(id) / breadth + 2.43f;
            Fold(new Vector2(10.5f + 0.74f * wing, -18.8f - descent), new Vector2(corner, -26.7f),
                 new Vector2(corner + 0.27f, FaceRig.Mouth.Y - 3 * age), 0.47f + 0.43f * age);
            Fold(new Vector2(12.8f, -1.1f), new Vector2(18, -5.3f - 1.6f * age), new Vector2(26, -0.7f), 0.59f);
            if (age < 0.44f) return;
            Fold(new Vector2(26.4f, 4.8f), new Vector2(29, 5.6f), new Vector2(33, 4.8f), 0.53f);
            Fold(new Vector2(27.3f, 3.7f), new Vector2(30, 3.2f), new Vector2(32, 1.3f), 0.39f);
        }

        void Nostril(uint skin, float breadth, float descent, float wing, int side)
        {
            // A dark recess curls round the columella under the alar rim.
            int start = Vertices.Count;
            const int count = 7;
            for (int row = 0; row < 4; ++row)
            for (int i = 0; i < count; ++i)
            {
                float t = i / (count - 1f);
                float arc = 0.11f + MathF.Sin(MathF.PI * t);
                float x = (2.3f + t * (6.64f + 0.74f * wing) + (row - 1) * (t - 0.5f) * 0.6f) * breadth * side;
                float y = -21.39f - descent * 0.76f + 0.97f * arc + 0.11f * t + (row - 1) * 1.16f * arc;
                float rise = row switch { 0 => -0.07f, 1 => 0.42f, 2 => 0.71f, _ => -0.14f };
                float shade = row switch { 0 => 0.68f, 1 => 0.13f, 2 => 0.73f, _ => 0.97f };
                AddHead(x, y, SkinAt(x, y) + rise, Tone(skin, shade, 0.19f));
            }
            Surface(start, count, 4, false, side);
            for (int i = 0; i < count; ++i)
            {
                Feather(start + i, 0.93f, 0.78f);
                Feather(start + 3 * count + i, 0.92f, 0.79f);
            }
        }

        void Mouth(ulong id, Wardrobe cloth, float age)
        {
            uint skin = cloth.Skin;
            uint lip = Mix(Tone(skin, 0.96f, 0.19f), 0x803d3b, 0.21f);
            uint inner = Mix(lip, 0x230f13, 0.88f);
            float width = FaceRig.LipWidth(id);
            float curl = 3.36f * (Rules.Unit(id, 0x5f) - 0.5f);
            float asymmetry = 1.91f * (Rules.Unit(id, 0x60) - 0.5f);
            float volume = 0.74f + 0.54f * Rules.Unit(id, 0x6a) - 0.12f * age;
            float balance = 0.34f * (Rules.Unit(id, 0x80) - 0.5f);
            // Each half rolls into the same dark line. Corner height and
            // Cupid's bow move the line, not the edge of the teeth behind it.
            const int columns = 15, rows = 6;
            int first = Vertices.Count;
            for (int half = 0; half < 2; ++half)
            {
                int start = Vertices.Count;
                for (int i = 0; i < columns; ++i)
                {
                    float u = 2f * i / (columns - 1) - 1;
                    float x = width * u;
                    float belly = 1.06f - u * u;
                    float bow = Falloff((MathF.Abs(u) - 0.24f) * 3.8f);
                    float seam = FaceRig.Mouth.Y + curl * u * u + asymmetry * u + 0.34f * bow - 0.18f * belly;
                    float edge = volume * belly * (half == 0 ? 1 - balance : 1 + balance);
                    float end = Rules.Ease((MathF.Abs(u) - 0.69f) / 0.31f);
                    float baseZ = SkinAt(x, seam) - 0.81f * end;
                    float rim = baseZ + 0.68f + 0.83f * edge;
                    if (half == 0)
                    {
                        void Row(float y, float z, uint dye)
                        {
                            var p = new Vector3(x, seam + y, z) - FaceRig.Mouth;
                            Vertices.Add(new Sample(p * Unit, default, dye, Matte, Bone.Mouth));
                        }
                        // The lower return passes into the hollow above
                        // the chin even when the jaw rotates away from it.
                        float root = -5.94f * edge;
                        float rest = SkinAt(x, seam + root);
                        float down = SkinAt(x, seam + root - 3.8f * belly);
                        Row(root, MathF.Min(rest, down) - 0.38f, Tone(skin, 0.77f));
                        Row(-4.11f * edge, SkinAt(x, seam - 4.11f * edge) + 0.21f * edge, Tone(skin, 0.86f));
                        Row(-3.01f * edge, baseZ + 1.49f * edge + 0.47f, Tone(lip, 0.94f));
                        Row(-1.37f * edge, baseZ + 1.89f * edge + 0.58f, Tone(lip, 1.09f));
                        Row(-0.33f * belly, rim, Tone(lip, 0.67f));
                        Row(-0.08f * belly, baseZ + 0.71f, inner);
                    }
                    else
                    {
                        float peak = (2.61f + 0.72f * bow) * edge;
                        float blend = seam + peak + 0.92f * edge;
                        AddHead(x, seam + 0.06f * belly, baseZ + 0.51f, inner);
                        AddHead(x, seam + 0.32f * belly, rim, Tone(lip, 0.51f));
                        AddHead(x, seam + 1.31f * edge, baseZ + 2.01f * edge + 0.64f, Tone(lip, 0.79f));
                        AddHead(x, seam + peak, baseZ + 1.72f * edge + 0.32f, Tone(lip, 0.88f));
                        AddHead(x, blend, SkinAt(x, blend) + 0.32f * edge, skin);
                        float root = blend + 1.31f * edge;
                        AddHead(x, root, SkinAt(x, root) - 0.37f, skin);
                    }
                }
                Surface(start, rows, columns, false, -1);
                for (int i = 0; i < columns; ++i)
                {
                    float corner = MathF.Abs(i * 2f / (columns - 1) - 1);
                    corner = 0.57f * corner * corner * corner;
                    int from = start + i * rows;
                    int rim = half == 0 ? from : from + rows - 1;
                    int step = half == 0 ? 1 : -1;
                    Feather(rim, 1, 1);
                    Feather(rim + step, 0.78f, 0.71f);
                    Feather(rim + 2 * step, 0.32f + corner, 0.13f + corner);
                    Feather(rim + 3 * step, 0.21f + corner, corner);
                    if (half == 0 || i == 0) continue;
                    int below = first + i * rows + rows - 1;
                    Quad(below - rows, below, from, from - rows, 1);
                }
            }

            // Fixed maxillary arch. Shade into the mouth at the sides and
            // leave a dark interval below the incisors during each accent.
            for (int i = 3; i <= 11; ++i)
            {
                var at = Vertices[first + (columns + i) * rows].At / Unit;
                float arch = Falloff((i - 7) / 4.5f);
                float edge = FaceRig.Mouth.Y - 1.21f + 0.24f * (at.Y - FaceRig.Mouth.Y);
                edge = MathF.Min(at.Y - 0.49f, edge + (i % 2) * 0.09f);
                uint enamel = Mix(inner, 0xd9c7b3, (i % 2 == 0 ? 0.76f : 0.68f) * arch);
                var normal = Vector3.Normalize(new Vector3(at.X * 0.056f, -0.14f, 1));
                int k = Vertices.Count;
                void Tooth(float y, float z, uint color) => Vertices.Add(new Sample(
                    new Vector3(at.X, y, at.Z + z) * Unit, normal, color, Matte, Bone.Head));
                float recess = 0.98f * (1 - arch) * (1 - arch) * (1 - arch);
                Tooth(edge, 0.31f - recess, enamel);
                // Tuck the gum line just behind the upper inner edge.
                Tooth(at.Y + 0.08f, -0.072f, Tone(enamel, 0.51f));
                if (i > 3) Quad(k - 2, k, k + 1, k - 1, 1);
            }
            if (Whiskers(id, cloth.Age))
                Moustache(id, cloth.Hair, first + (columns + columns / 2) * rows + 2, rows, columns / 2);
        }

        void Ear(ulong id, uint skin, float breadth, float age, int side)
        {
            float length = 15.7f + 3.12f * Rules.Unit(id, 0xface0020) + 1.44f * age;
            float tilt = 0.97f + 2.57f * Rules.Unit(id, 0xface0021);
            float flare = 0.71f + 0.42f * Rules.Unit(id, 0xface0022);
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
                float s = (x * (6.63f + 1.18f * y) + y * tilt) * r;
                float rim = 43.7f + y * 0.78f + 0.49f * MathF.Sin(angle * 3);
                AddHead((rim * breadth + (s * 0.76f + depth) * flare) * side,
                    -4.2f + length * y * r, 1.3f - s * 1.34f - y * r * 1.83f + depth,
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
