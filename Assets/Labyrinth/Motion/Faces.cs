using System;
using System.Numerics;
using Labyrinth.Contracts;
using static Labyrinth.Motion.Wardrobe;

namespace Labyrinth.Motion
{
    // The workshop and the player place the eyes and lips from the same anchors.
    // Units in this sculpt are thousandths of standing height, +Z towards the nose.
    internal readonly struct FaceRig
    {
        public readonly float Breadth;
        public FaceRig(ulong identity) => Breadth = 0.94f + 0.12f * Rules.Unit(identity, 0x55);
        public Vector3 Eye(int side) => new Vector3(18.3f * Breadth * side, 4, 48.4f);
        // Pivot near the corners. The middle of the lip moves most.
        public static Vector3 Mouth => new Vector3(0, -32, 45.5f);
        public static float LowerLip(float voice) => voice * 0.272f;

        // A gaze moves on the same shallow dome as the sclera. The moving
        // patch has finite width. A large turn waits for the head to follow.
        public static Vector3 Glance(int side, float yaw, float pitch, float opening)
        {
            float x = Rules.Clamp(6.9f * yaw, -2.5f, 2.5f);
            float y = Rules.Clamp(3.1f * pitch, -0.62f, 0.62f);
            float z = -0.25f * side * x - 0.041f * x * x - 0.024f * y * y;
            return new Vector3(x, y * opening, z);
        }
    }

    internal sealed partial class Tailor
    {
        // Original transverse sections. Concentrate samples at the tear ducts,
        // wings of the nose and vermilion border. The back needs very few.
        // Landmark convention: https://pubmed.ncbi.nlm.nih.gov/31462244/
        // Height, half breadth, rear depth, then facial depth from midline to ear.
        static readonly float[] Stations = { 0, 3.2f, 6.1f, 9.7f, 13.6f, 18.3f, 23, 27.2f, 32.4f, 37.3f, 41, 43 };
        static readonly float[,] Sections = {
            { -60, 12,  26,  38, 37.9f, 37.8f, 37.6f, 37.3f, 36.8f, 36, 35.2f, 34, 32.6f, 31, 29 },
            { -57, 19,   8,  45, 44.9f, 44.7f, 44, 43, 41.5f, 39, 36, 32, 27, 22, 17 },
            { -52, 26,  -6,  49, 48.9f, 48.5f, 47.7f, 46.6f, 44, 40.8f, 36.7f, 31, 24, 16,  5 },
            { -46, 31, -14,  49.6f, 49.5f, 49, 48, 46, 43.8f, 40.3f, 36, 30.5f, 24, 14, -1 },
            { -41, 34, -17,  48, 47.9f, 47.5f, 46.9f, 46, 43.1f, 39.4f, 35, 30, 23, 11, -5 },
            { -37, 35, -20,  50, 49.8f, 49.4f, 48.1f, 46.1f, 43, 39.4f, 35, 30, 22, 10, -7 },
            { -32, 36, -23,  51.6f, 51.5f, 50.8f, 49.3f, 46.5f, 43.6f, 40, 35.6f, 30, 22, 9, -8 },
            { -28, 37, -28,  52.8f, 52.4f, 51.4f, 49.6f, 46.9f, 44.3f, 40.8f, 36, 30, 21.7f, 9, -9 },
            { -24, 38, -34,  52.6f, 53.1f, 51.6f, 49.4f, 46.5f, 45, 41.6f, 37.3f, 31, 22, 9, -9 },
            { -22, 39, -39,  54, 53.3f, 52.8f, 49.2f, 47.8f, 45.8f, 42.5f, 38, 32, 23, 9, -9 },
            { -20, 39, -43,  59.5f, 56.2f, 56.9f, 52.7f, 49, 46, 43, 39, 33, 24, 10, -8 },
            { -18, 40, -47,  64.5f, 62.6f, 58.3f, 53.9f, 49.4f, 46.7f, 43.6f, 40, 34, 25, 11, -8 },
            { -15, 40, -50,  65.2f, 63.6f, 57, 52.7f, 49.6f, 47.4f, 44.6f, 41.5f, 35, 26, 12, -8 },
            { -12, 41, -52,  62.7f, 60, 54, 51, 49.5f, 48, 46.1f, 43, 37, 27, 13, -7 },
            {  -7, 42, -54,  59.9f, 57, 52, 50.1f, 49, 47.8f, 46.6f, 44, 38.7f, 29, 14, -6 },
            {  -3, 43, -55,  57.5f, 54.8f, 50.2f, 48.4f, 47.4f, 46.2f, 45.3f, 43, 38.4f, 29, 14, -5 },
            {   0, 43, -56,  55.8f, 53.2f, 48.4f, 47.45f, 47.49f, 47.25f, 45.7f, 43.1f, 37, 28, 13, -5 },
            {   4, 43, -57,  54.2f, 52.1f, 47, 47.3f, 48.1f, 47.7f, 45.6f, 42.6f, 36, 27, 13, -5 },
            {   8, 43, -58,  53.9f, 52.1f, 48, 46.8f, 47.5f, 47.2f, 45.1f, 42.6f, 37.1f, 27, 13, -5 },
            {  11, 43, -59,  54.1f, 53.4f, 51.1f, 49.6f, 49.1f, 48.3f, 46.4f, 43.7f, 38.4f, 28, 14, -5 },
            {  15, 43, -59,  53.5f, 53.3f, 52.5f, 51.7f, 51, 49.9f, 47.8f, 44.8f, 39, 28, 14, -5 },
            {  20, 43, -59,  52.8f, 52.6f, 52, 51.2f, 50.3f, 49.1f, 47.1f, 44, 38, 28, 14, -5 },
            {  26, 43, -58,  51.7f, 51.5f, 51, 50.4f, 49.6f, 48.3f, 46, 42.6f, 37, 28, 14, -5 },
            {  35, 43, -56,  49.6f, 49.5f, 49.1f, 48.5f, 47.4f, 45.7f, 43, 39.7f, 34, 26, 13, -5 },
            {  44, 41, -52,  44.6f, 44.5f, 44, 43.5f, 42.4f, 40.6f, 38.3f, 35, 30, 22, 11, -5 },
            {  53, 35, -45,  36, 35.9f, 35.6f, 35, 34, 32.4f, 30, 27.3f, 23, 17, 8, -5 },
            {  60, 27, -36,  25, 24.9f, 24.7f, 24, 23.4f, 22, 20.3f, 18, 15, 10, 5, -5 },
            {  65, 15, -22,  11, 10.9f, 10.8f, 10.6f, 10, 9.5f, 8.5f, 7.4f, 5, 3, 0, -5 }
        };

        const int Midline = 11, Around = 2 * Midline + 8;
        int skull;
        float Unit => 0.001f * h;

        void Face(ulong id, Wardrobe cloth)
        {
            var rig = new FaceRig(id);
            float age = Rules.Ease((cloth.Age - 24) / 51f);
            Skull(id, cloth, rig, age);
            Mouth(id, cloth);
            for (int side = -1; side <= 1; side += 2)
            {
                Eye(id, cloth, rig, age, side);
                Ear(cloth.Skin, rig.Breadth, side);
                Nostril(cloth.Skin, side);
                Folds(cloth.Skin, side, age, rig.Breadth);
            }
            Hair(id, cloth, rig.Breadth);
        }

        // A compact, finite influence in one dimension, without a hard edge.
        static float Falloff(float x)
        {
            float t = MathF.Max(0, 1 - x * x);
            return t * t;
        }

        // Vary pigment in sRGB. The hemoglobin tint is strongest on exposed
        // cheeks, ear rims, fingertips and the nose. Shade stays local to the
        // folds so that turning the head cannot turn a cast shadow with it.
        static uint Tone(uint color, float level, float flush = 0)
        {
            static uint C(float c) => (uint)Rules.Clamp(c + 0.5f, 0, 255);
            return C((color >> 16) * (level + flush * 0.32f)) << 16 |
                C((color >> 8 & 255) * (level - flush * 0.66f)) << 8 |
                C((color & 255) * (level - flush * 0.27f));
        }

        void Skull(ulong id, Wardrobe cloth, FaceRig rig, float age)
        {
            bool beard = Whiskers(id, cloth.Age);
            float lineage = Rules.Unit(cloth.People, 0x90) - 0.5f;
            float jaw = (Rules.Unit(id, 0x56) - 0.5f) * 10.6f + 1.5f * age;
            float chin = (Rules.Unit(id, 0x57) - 0.5f) * 8;
            float bridge = (Rules.Unit(id, 0x58) - 0.5f) * 3 + lineage * 2.5f;
            float tip = (Rules.Unit(id, 0x59) - 0.5f) * 5 + age - 1.4f;
            float ala = 4.4f * (Rules.Unit(id, 0x6b) - 0.5f) + lineage;
            float skew = (Rules.Unit(id, 0x60) - 0.5f) * 2;
            float apple = (Rules.Unit(id, 0x61) - 0.5f) * 4;
            float temple = (Rules.Unit(id, 0x62) - 0.5f) * 4;
            int rows = Sections.GetLength(0);
            skull = Vertices.Count;
            for (int r = 0; r < rows; r++)
            {
                float y = Sections[r, 0];
                float lower = Rules.Ease((-y - 9) / 32);
                float w = Sections[r, 1] + lower * jaw + Rules.Ease((y - 16) / 35) * temple;
                float level = y - chin * Rules.Ease((-y - 37) / 23);
                float ridge = Falloff((y + 12) / 28);
                float nose = Falloff((y + 16.5f) / 8);
                float malar = Falloff((y + 11) / 15);
                float corner = Falloff((y + 29) / 14);
                float eye = Falloff((y - 5) / 12);
                for (int i = -Midline; i <= Midline; i++)
                {
                    int j = Math.Abs(i);
                    float across = Stations[j];
                    float center = Falloff(across / 9);
                    float cheek = Falloff((across - 25) / 14);
                    float smile = Falloff((across - (11 + (-y - 16) * 0.45f)) / 5) * corner;
                    float offset = skew * (ridge * center - lower * 0.68f);
                    float flare = Falloff((across - 8.7f) / 8.6f) * nose;
                    float x = (across * w / 43 + flare * ala) * Math.Sign(i) + offset;
                    float z = Sections[r, 3 + j] + center * (bridge * ridge + tip * nose) +
                        cheek * (apple * malar - age * corner * 1.6f) - smile * age + 1.36f * flare;
                    float socket = Falloff((across - 17.8f) / 19) * eye;
                    float wing = Falloff((across - 10) / 4.7f) * nose;
                    float fold = Falloff((y + 40.5f) / 4.7f) * Falloff(across / 14);
                    float philtrum = Falloff((y + 26) / 5) * Falloff(across / 4);
                    float dusk = 0.10f * lower + 0.22f * socket + 0.19f * wing + 0.075f * philtrum +
                        0.19f * fold + 0.091f * smile * age + 0.07f * cheek * corner * age;
                    float flush = 0.11f * cheek * malar + 0.11f * nose * center +
                        0.08f * smile + socket * 0.13f + 0.09f * wing;
                    float grain = Rules.Unit(id, (ulong)(0x280 + r * Around + i)) - 0.5f;
                    uint color = Tone(cloth.Skin, 1 - dusk + grain * 0.031f, flush);
                    if (beard)
                    {
                        float sideburn = Rules.Ease((across - 16) / 23) * Rules.Ease((1 - y) / 25);
                        float whisker = Rules.Ease((-y - 35) / 11);
                        color = Mix(color, Tone(cloth.Hair, 0.91f + grain * 0.39f), MathF.Max(whisker, sideburn));
                    }
                    AddHead(x * rig.Breadth, level, z, color);
                }
                for (int i = 1; i < 8; ++i)
                {
                    float angle = i * (MathF.PI / 8);
                    float z = Sections[r, Midline + 3];
                    AddHead(w * MathF.Cos(angle) * rig.Breadth, level,
                        z + (Sections[r, 2] - z) * MathF.Sin(angle), Tone(cloth.Skin, 0.81f));
                }
            }
            Surface(skull, Around, rows, true);
            for (int end = 0; end < 2; ++end)
            {
                int r = end * (rows - 1);
                int start = skull + r * Around, cap = Vertices.Count;
                float y = Vertices[start].At.Y + (2 * end - 1) * Unit;
                Vertices.Add(new Sample(new Vector3(0, y, end == 0 ? 32 * Unit : -5 * Unit),
                    end == 0 ? -Vector3.UnitY : Vector3.UnitY, Tone(cloth.Skin, 0.72f), Matte, Bone.Head));
                for (int i = 0; i < Around; ++i)
                {
                    int a = start + i, b = start + (i + 1) % Around;
                    if (end == 0) Triangle(cap, b, a);
                    else Triangle(cap, a, b);
                }
            }
        }

        void AddHead(float x, float y, float z, uint color) =>
            Vertices.Add(new Sample(new Vector3(x, y, z) * Unit, default, color, Matte, Bone.Head));

        // Attach features to the fitted mesh. An age change to cheek depth or a
        // broader jaw thus moves the overlying folds and hair with the skin.
        float SkinAt(float x, float y)
        {
            float Depth(int r)
            {
                int c = skull + r * Around + Midline;
                int step = x < Vertices[c].At.X ? -1 : 1;
                for (int i = 1; i < Midline && (x - Vertices[c + step].At.X) * step > 0; ++i)
                    c += step;
                var a = Vertices[c].At;
                var b = Vertices[c + step].At;
                return a.Z + (b.Z - a.Z) * ((x - a.X) / (b.X - a.X));
            }
            int row = 0;
            x *= Unit;
            y *= Unit;
            while (row < Sections.GetLength(0) - 2 && Vertices[skull + (row + 1) * Around].At.Y < y) ++row;
            float from = Vertices[skull + row * Around].At.Y;
            float f = (y - from) / (Vertices[skull + (row + 1) * Around].At.Y - from);
            return (Depth(row) * (1 - f) + Depth(row + 1) * f) / Unit;
        }

        // Shade a grid from both of its tangents. Every row, including each
        // lip and lid, shares its edge vertices with the next.
        void Surface(int first, int width, int rows, bool loop = false, int facing = 1)
        {
            for (int j = 0; j < rows; ++j)
            for (int i = 0; i < width; ++i)
            {
                int a = first + j * width + i;
                int left = i > 0 ? a - 1 : loop ? a + width - 1 : a;
                int right = i + 1 < width ? a + 1 : loop ? a - width + 1 : a;
                var tangent = Vertices[right].At - Vertices[left].At;
                var up = Vertices[j < rows - 1 ? a + width : a].At - Vertices[j == 0 ? a : a - width].At;
                var v = Vertices[a];
                var normal = Vector3.Normalize(Vector3.Cross(tangent, up)) * facing;
                Vertices[a] = new Sample(v.At, normal, v.Dye, v.Kind, v.Joint);
                if (j == 0 || right == a) continue;
                Quad(a - width, right - width, right, a, facing);
            }
        }

        void Quad(int a, int b, int c, int d, int facing)
        {
            if (facing > 0)
            {
                Triangle(a, b, c); Triangle(a, c, d);
            }
            else
            {
                Triangle(a, c, b); Triangle(a, d, c);
            }
        }
    }
}
