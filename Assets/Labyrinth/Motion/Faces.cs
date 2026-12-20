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
        public Vector3 Eye(int side) => new Vector3(18.3f * Breadth * side, 4, 50.2f);
        public float EyeHalfWidth => 8.47f * Breadth;
        // Tilt from the change in slope of the same corneal section,
        // in degrees per thousandth of height travelled across it.
        const float Tilt = 0.20f, Curvature = 0.052f, Vertical = 0.035f;
        public const float IrisTurn = 2 * Curvature * (180 / MathF.PI);

        // Small jaw arc behind the lips. Keep the lower lip and chin on
        // the same hinge while the upper lip remains on the maxilla.
        public static Vector3 Mouth => new Vector3(0, -32, 13.5f);
        public static float LipWidth(ulong identity) => 12.4f + 4.7f * Rules.Unit(identity, 0x5b);
        public static float LowerLip(float voice) => voice * 0.091f;

        // The upper lid follows the eye down. A blink takes priority.
        public static float Opening(float vertical, float blink) =>
            MathF.Max(0.025f, (1 - blink) * Rules.Clamp(0.98f + 0.49f * vertical, 0.77f, 1.035f));

        // A closing upper lid travels farther than the lower one. As they
        // meet, recess the iris just under the lids and keep the lashes out.
        public static Vector3 Closure(float opening)
        {
            float shut = MathF.Max(0, 1 - opening);
            float close = shut * shut;
            return new Vector3(0, -0.81f * shut, -1.15f * close * close);
        }

        // A gaze moves on the same shallow dome as the sclera. The moving
        // patch has finite width. A large turn waits for the head to follow.
        public static float Cornea(int side, float x, float y) =>
            -Tilt * side * x - Curvature * x * x - Vertical * y * y;

        public static Vector3 CorneaNormal(int side, float x, float y) =>
            Vector3.Normalize(new Vector3(Tilt * side + 2 * Curvature * x, 2 * Vertical * y, 1));

        public static Vector3 Glance(int side, float yaw, float pitch, float opening)
        {
            float x = Rules.Clamp(7.38f * yaw, -2.34f, 2.34f);
            float y = Rules.Clamp(4.16f * pitch, -0.73f, 0.73f) * opening;
            return new Vector3(x, y, Cornea(side, x, y));
        }
    }

    internal sealed partial class Tailor
    {
        // Neutral facial depths measured from MakeHuman 1.2.0 base.obj (CC0).
        // See tools/ingredients/References/fit_faces.py for the study, licence
        // and fitted dimensions. Each row gives height, half breadth, rear
        // depth and then the profile from the midline towards the temple.
        static readonly float[] Stations = { 0, 3.2f, 6.1f, 9.7f, 13.6f, 18.3f, 23, 27.2f, 32.4f, 37.3f, 41, 43 };
        static readonly float[,] Sections = {
            { -60, 10, 28, 49.7f, 49.4f, 49.2f, 48.9f, 48.6f, 48.1f, 47.2f, 46.4f, 44.9f, 42.4f, 38.6f, 33 },
            { -57, 17, 10, 52.5f, 52.2f, 52, 51.6f, 51.1f, 50.1f, 49.1f, 47.1f, 44.4f, 39.9f, 33.1f, 23 },
            { -52, 22, -3, 54.4f, 54, 53.8f, 53.3f, 52.5f, 51.4f, 49.2f, 47.1f, 43, 36.5f, 26.6f, 12 },
            { -46, 27, -14, 54.8f, 54.4f, 54, 53.3f, 52.3f, 50.4f, 48.1f, 45.8f, 41.5f, 34, 22.7f, 6 },
            { -41, 31, -18, 55.3f, 55.2f, 54.7f, 53.9f, 52.3f, 50.2f, 47.9f, 45.1f, 40.1f, 32.1f, 19.9f, 2 },
            { -37, 33, -22, 58.6f, 58.1f, 57.2f, 55.9f, 53.7f, 50.6f, 48.2f, 45.6f, 40.4f, 31.9f, 19, 0 },
            { -32, 35, -25, 58.7f, 58.2f, 57.8f, 57, 54.2f, 51.1f, 48.6f, 46, 41, 32, 18.2f, -2 },
            { -28, 37, -28, 60.4f, 60.6f, 60, 57.8f, 54.6f, 51.7f, 48.7f, 46.3f, 41.4f, 32.1f, 17.9f, -3 },
            { -24, 38, -34, 58.6f, 58.1f, 57, 55.4f, 53.5f, 51.3f, 49.2f, 47, 42.7f, 32.9f, 17.9f, -4 },
            { -22, 39, -39, 61, 59.3f, 56.5f, 54.5f, 52.8f, 51.2f, 49.4f, 47.1f, 42.9f, 33.1f, 18, -4 },
            { -20, 39, -43, 64.2f, 63, 57.8f, 57.7f, 52.7f, 51.4f, 49.5f, 47.5f, 43.2f, 33.5f, 18.7f, -3 },
            { -18, 40, -47, 65.7f, 64.7f, 62.6f, 58.3f, 52.6f, 51.4f, 49.7f, 47.3f, 42.7f, 33.1f, 18.5f, -3 },
            { -15, 40.7f, -50, 65, 64.1f, 62, 56.3f, 52.5f, 51.5f, 49.7f, 47.1f, 43.1f, 33.6f, 19.2f, -2 },
            { -12, 41.4f, -52, 63.4f, 62.2f, 59.5f, 53.7f, 52.2f, 51.6f, 49.5f, 47.1f, 43.2f, 33.7f, 19.2f, -2 },
            { -7, 42.3f, -54, 60, 58.2f, 55.4f, 52.1f, 51.1f, 50.2f, 48.4f, 46.1f, 41.9f, 32.9f, 19.2f, -1 },
            { -3, 42.8f, -55, 58, 56.1f, 52.9f, 50.3f, 49.3f, 48.6f, 47.3f, 44.9f, 40.8f, 32.2f, 19.2f, 0 },
            { 0, 43, -56, 56.6f, 54.8f, 51.8f, 48.5f, 48.4f, 48.8f, 47.9f, 44.8f, 40.4f, 31.9f, 19, 0 },
            { 4, 43, -57, 55.4f, 54.2f, 51.5f, 49, 48.9f, 49.2f, 48.3f, 45.6f, 41, 32.6f, 19.8f, 1 },
            { 8, 43, -58, 55.3f, 54.7f, 53.2f, 51.1f, 49.6f, 49.5f, 48.6f, 45.8f, 41.1f, 32.7f, 19.8f, 1 },
            { 11, 43, -59, 55.6f, 55.2f, 54.4f, 52.9f, 51.5f, 49.9f, 48.4f, 45.9f, 41, 32.6f, 19.8f, 1 },
            { 15, 43, -59, 56.3f, 55.9f, 55.3f, 54.3f, 52.9f, 51, 48.7f, 45.8f, 40.4f, 32.1f, 19.5f, 1 },
            { 20, 43.5f, -59, 56.9f, 56.5f, 55.9f, 55, 53.5f, 51.2f, 48.4f, 45.1f, 39.2f, 31.4f, 19.5f, 2 },
            { 26, 43, -58, 56.2f, 55.9f, 55.4f, 54.7f, 53.2f, 50.7f, 47.6f, 44.5f, 38.7f, 31, 19.2f, 2 },
            { 35, 43, -56, 53.2f, 53, 52.5f, 51.8f, 50.2f, 47.7f, 44.4f, 40.8f, 35.9f, 28.6f, 17.4f, 1 },
            { 44, 39, -52, 47.8f, 47.5f, 47.1f, 46.5f, 45.2f, 43.4f, 40.7f, 37.7f, 32.6f, 25.5f, 14.8f, -1 },
            { 53, 32, -45, 38.7f, 38.2f, 37.8f, 37.1f, 36.2f, 34.8f, 33, 31.5f, 27.3f, 21.1f, 11.8f, -2 },
            { 60, 24, -36, 27.4f, 27, 26.6f, 26.2f, 25.7f, 24.9f, 24, 22.9f, 19.6f, 14.9f, 7.6f, -3 },
            { 65, 13, -22, 12.3f, 12, 11.6f, 11.3f, 10.9f, 10.4f, 9.9f, 9.4f, 8.6f, 5.7f, 1.4f, -5 },
        };

        const int Midline = 11, Occiput = 6, Around = 2 * Midline + Occiput;
        int skull, skullRows;
        float Unit => 0.001f * h;

        void Face(ulong id, Wardrobe cloth)
        {
            var rig = new FaceRig(id);
            float age = Rules.Ease((cloth.Age - 24) / 51f);
            float descent = 2.14f * (Rules.Unit(id, 0x7b) - 0.5f) + 0.84f * age;
            float wing = 4.4f * (Rules.Unit(id, 0x6b) - 0.5f) + Rules.Unit(cloth.People, 0x90) - 0.5f;
            Skull(id, cloth, rig, age, descent, wing);
            Mouth(id, cloth, age);
            for (int side = -1; side <= 1; side += 2)
            {
                Eye(id, cloth, rig, age, side);
                Ear(id, cloth.Skin, rig.Breadth, age, side);
                Nostril(cloth.Skin, rig.Breadth, descent, wing, side);
                Folds(id, cloth.Skin, side, age, rig.Breadth, descent, wing);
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

        void Skull(ulong id, Wardrobe cloth, FaceRig rig, float age, float descent, float ala)
        {
            int beard = Whiskers(id, cloth.Age) ? BeardEdge(id) : 0;
            var eyeCenter = rig.Eye(1);
            float lineage = Rules.Unit(cloth.People, 0x90) - 0.5f;
            float jaw = (Rules.Unit(id, 0x56) - 0.5f) * 13.4f + 1.7f * age;
            float chinWidth = 1.3f + 6.8f * (Rules.Unit(id, 0x78) - 0.5f);
            float chin = (Rules.Unit(id, 0x57) - 0.5f) * 9.3f;
            float projection = 6.6f * (Rules.Unit(id, 0x7e) - 0.5f);
            float cleft = Rules.Ease((Rules.Unit(id, 0xface0001) - 0.49f) / 0.51f);
            float ridgeDepth = 1.21f + 1.74f * Rules.Unit(id, 0xface0002);
            float fullness = 4.1f * (Rules.Unit(id, 0x7f) - 0.5f);
            float bridge = (Rules.Unit(id, 0x58) - 0.5f) * 3 + lineage * 2.5f;
            float tip = (Rules.Unit(id, 0x59) - 0.5f) * 5 + age - 0.4f;
            float skew = (Rules.Unit(id, 0x60) - 0.5f) * 2;
            float apple = (Rules.Unit(id, 0x61) - 0.5f) * 6.8f;
            float bite = 4.7f * (Rules.Unit(id, 0x79) - 0.5f);
            float nasal = 4.1f * (Rules.Unit(id, 0x7a) - 0.5f);
            float temple = (Rules.Unit(id, 0x62) - 0.5f) * 4;
            // The crown is enclosed by the rooted hair or hat. End the
            // dense facial stations at the forehead and close the dome.
            int rows = skullRows = Sections.GetLength(0) - (UnderHat(Haircut(id)) ? 4 : 2);
            skull = Vertices.Count;
            for (int r = 0; r < rows; r++)
            {
                float y = Sections[r, 0];
                float lower = Rules.Ease((-y - 9) / 32);
                // The jaw's widest point lies below the ear. Narrow the
                // last sections towards the tip, independently of that angle.
                float point = Rules.Ease((-y - 42) / 18);
                float w = Sections[r, 1] + lower * jaw * (1 - 0.78f * point) +
                    Rules.Ease((y - 16) / 35) * temple + point * chinWidth +
                    fullness * Falloff((y + 30) / 21);
                float level = y - chin * Rules.Ease((-y - 37) / 23);
                float ridge = Falloff((y + 12) / 28);
                float nose = Falloff((y + 16.5f + descent) / 8);
                float malar = Falloff((y + 9 + 3.8f * age) / 17);
                float pad = Falloff((y + 50) / 13);
                float corner = Falloff((y + 29) / 14);
                float lips = Falloff((y + 31) / 11);
                float eye = Falloff((y - 5) / 11);
                float brow = Falloff((y - 13) / 8);
                float eyeBag = age * Falloff((y + 1) / 5);
                float shade = Rules.Ease((y - 21) / 22);
                float underJaw = Rules.Ease((-y - 43) / 19);
                float beardLine = Falloff((y + 45) / 19);
                float upperOrbit = Falloff((y - 9) / 7.6f);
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
                    // Slide only the nasal profile along the measured
                    // sections. Its lower rim and both nostrils travel with it.
                    float z = Sections[r, 3 + j];
                    if (y > -27 && y < -7 && across < 13.6f)
                    {
                        int next = descent > 0 ? r + 1 : r - 1;
                        float slope = (Sections[next, 3 + j] - z) / (Sections[next, 0] - y);
                        z += descent * slope * Falloff(across / 16) * Falloff((y + 19) / 10);
                    }
                    z += center * (bridge * ridge + tip * nose) + 1.14f * flare;
                    z += cheek * ((apple + 1.37f) * malar + (fullness - age * 2.89f) * corner) -
                        smile * (0.45f + 1.18f * age);
                    z += pad * (projection * Falloff(across / 25) - 1.53f * cheek);
                    z -= 1.06f * cleft * Falloff(across / 5) * Falloff((y + 52) / 8.4f);
                    float socket = Falloff((across - 17.8f) / 16) * eye;
                    // Recess the sockets and lip bed to make space for the
                    // articulated lids and vermilion over the neutral surface.
                    z -= 1.67f * socket + 1.87f * lips * Falloff(across / 17);
                    z += bite * lower * Falloff(across / 27);
                    float orbit = Falloff((across - 17.8f) / 15);
                    float wing = Falloff((across - 10) / 4.7f) * nose;
                    z += orbit * ((ridgeDepth + 0.94f * age) * brow - 1.08f * eyeBag);
                    z += nasal * center * Falloff((y + 7) / 11);
                    float fold = Falloff((y + 40.5f) / 4.7f) * Falloff(across / 14);
                    z -= (1.08f + 0.13f * projection) * fold;
                    z -= Falloff((y + 25.6f) / 4.4f) * Falloff(across / 3.9f) * 0.76f;
                    // Raise the orbital floor to the back of the globe.
                    // The lids slide across this tissue as the eye closes.
                    float dx = MathF.Abs(x) * rig.Breadth - eyeCenter.X;
                    float dy = level - eyeCenter.Y;
                    float bed = eyeCenter.Z + FaceRig.Cornea(1, dx, dy) + 0.24f;
                    float orbitFit = Rules.Ease((13.6f - MathF.Abs(dx)) / 4.1f) *
                                     Rules.Ease((10 - MathF.Abs(dy)) / 6);
                    z += orbitFit * (bed - z);
                    float philtrum = Falloff((y + 26) / 5) * Falloff(across / 4);
                    float furrow = Falloff((y + 22) / 4) * Falloff(across / 12);
                    float depression = Falloff((y + 32) / 5) * Falloff((across - 17) / 7);
                    float beardShadow = beardLine * (0.26f + 0.74f * Rules.Ease((across - 3) / 19));
                    float dusk = 0.04f * lower + 0.31f * socket + 0.22f * wing + 0.11f * philtrum +
                        0.21f * furrow + 0.13f * depression + 0.18f * eyeBag * orbit + 0.15f * shade +
                        0.14f * fold + 0.091f * smile * age + 0.083f * cheek * corner * age +
                        0.19f * underJaw + 0.16f * orbit * upperOrbit + 0.07f * beardShadow;
                    float flush = 0.13f * cheek * malar + 0.18f * nose * center +
                        0.09f * smile + socket * 0.17f + 0.18f * wing;
                    float grain = Rules.Unit(id, (ulong)(0x280 + r * Around + i)) - 0.5f;
                    float spot = Rules.Ease((grain - 0.21f) / 0.28f) * (cheek * malar + 0.63f * beardShadow);
                    uint color = Tone(cloth.Skin, 1 - dusk + grain * 0.054f - (0.071f + 0.12f * age) * spot, flush);
                    if (beard > 0 && j < beard)
                    {
                        float sideburn = Rules.Ease((across - 16) / 23) * Rules.Ease((1 - y) / 25);
                        float whisker = Rules.Ease((-y - 35) / 11);
                        float density = MathF.Max(whisker, sideburn) * Rules.Ease((beard - j) * 0.62f);
                        color = Mix(color, Tone(cloth.Hair, 0.78f + grain * 0.35f), density);
                    }
                    AddHead(x * rig.Breadth, level, z, color);
                }
                for (int i = 1; i < Occiput; ++i)
                {
                    float angle = i * (MathF.PI / Occiput);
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
                float y = end == 0 ? Vertices[start].At.Y - Unit : 66 * Unit;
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
        float SkinAt(float x, float y) => FaceAt(x, y, shade: false).Depth;

        // Intersect the actual diagonal of the fitted quad. A bilinear
        // patch cuts through the cheek where the nose turns or the lips bow.
        // Rows are level and their stations run from left to right.
        (float Depth, Vector3 Normal, uint Color) FaceAt(float x, float y, bool shade = true)
        {
            x *= Unit;
            y *= Unit;
            int row = 0;
            while (row < skullRows - 2 && Vertices[skull + (row + 1) * Around].At.Y < y) ++row;
            int left = skull + row * Around;
            int last = left + 2 * Midline - 1;
            float from = Vertices[left].At.Y;
            float f = (y - from) / (Vertices[left + Around].At.Y - from);
            while (left < last && x > (1 - f) * Vertices[left + 1].At.X + f * Vertices[left + Around + 1].At.X)
                ++left;
            var a = Vertices[left];
            var c = Vertices[left + Around + 1];
            float distance = x - ((1 - f) * a.At.X + f * c.At.X);
            bool upper = distance < 0;
            var b = Vertices[left + (upper ? Around : 1)];
            float v = upper ? -distance / (c.At.X - b.At.X) : distance / (b.At.X - a.At.X);
            float w = upper ? f - v : f, u = 1 - v - w;
            float z = a.At.Z * u + b.At.Z * v + c.At.Z * w;
            if (!shade) return (z / Unit, default, 0);
            var normal = a.Normal * u + b.Normal * v + c.Normal * w;
            uint color = Mix(Mix(a.Dye, b.Dye, v / MathF.Max(1e-6f, u + v)), c.Dye, w);
            return (z / Unit, normal, color);
        }

        // Match the shading of the supporting triangle at a skin crease.
        void Feather(int index, float weight, float pigment)
        {
            var p = Vertices[index];
            float y = p.At.Y / Unit + (p.Joint == Bone.Mouth ? FaceRig.Mouth.Y : 0);
            var skin = FaceAt(p.At.X / Unit, y);
            var normal = Vector3.Normalize(Vector3.Lerp(p.Normal, skin.Normal, weight));
            Vertices[index] = new Sample(p.At, normal, Mix(p.Dye, skin.Color, pigment), p.Kind, p.Joint);
        }

        // Shade a grid from both of its tangents. Every row, including each
        // lip and lid, shares its edge vertices with the next.
        void Surface(int first, int width, int rows, bool loop = false, int facing = 1, bool coat = false)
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
                if (j == 0 || right == a || coat && Armhole(j, i)) continue;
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
