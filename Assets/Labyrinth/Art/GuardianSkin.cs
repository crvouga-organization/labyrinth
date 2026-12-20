using System;
using System.Collections.Generic;
using Labyrinth.Contracts;
using M = System.Numerics.Matrix4x4;
using V = System.Numerics.Vector3;
using static System.MathF;

namespace Labyrinth.Art
{
    // A single, opaque, two-stream skin. Bind in local metres, facing +Z.
    // Root vertices are surveyed only at mount and never rotate with the neck.
    public sealed partial class GuardianSkin
    {
        const int Root = 0, Chest = 1, Neck = 2, Head = 3, Jaw = 4;
        const int Eye = 5, Lid = 7, Ear = 9, Mantle = 11, Arm = 13, Elbow = 15, Hand = 17, Digit = 19;
        const int Breast = 21, Brow = 22;
        const int Hide = 0, Wet = 1, Fibre = 3, Weave = 4;
        const float Tau = 2 * PI;
        static readonly V X = V.UnitX, Y = V.UnitY, Z = V.UnitZ;
        static readonly int[] Sides = { -1, 1 };

        public readonly AnimalSkin.Frame[] Frames;
        public readonly AnimalSkin.Coating[] Coat;
        public readonly int[] Indices;
        public readonly float FootRadius, Bottom;
        // Consecutive vertices of each section usually share both weights.
        // Keep one binding per span and discard the construction records.
        readonly struct Influence
        {
            public readonly int Begin, End, Joint, Other;
            public readonly float Weight;

            public Influence(int begin, int end, in Binding b)
            {
                Begin = begin; End = end; Joint = b.Joint; Other = b.Other; Weight = b.Weight;
            }
        }

        readonly AnimalSkin.Frame[] rest;
        readonly Influence[] spans;
        readonly M[] bone = new M[Brow + 2];
        readonly bool vey, fine;
        readonly M root;
        readonly AnimalForm mesh;

        public static void Bind(IIsland island, GuardianHome home, IReadOnlyList<Chunk> district,
                                out GuardianSkin near, out GuardianSkin far)
        {
            var bearing = Workshop.GuardianSupport(island, home, district);
            near = new GuardianSkin(island, home, true, bearing);
            far = new GuardianSkin(island, home, false, bearing);
        }

        internal GuardianSkin(IIsland island, GuardianHome home, bool detailed, Func<Point, float> bearing = null)
        {
            if (home.Kind != GuardianKind.Vey && home.Kind != GuardianKind.Orro)
                throw new ArgumentException("Unknown guardian", nameof(home));
            fine = detailed;
            vey = home.Kind == GuardianKind.Vey;
            mesh = new AnimalForm();
            root = M.CreateRotationY(home.Forward.Yaw) * M.CreateTranslation(home.At.X, home.Y, home.At.Z);
            if (vey) BuildVey();
            else BuildOrro();

            var skin = mesh.Bindings();
            Indices = mesh.Indices();
            mesh = null;
            rest = new AnimalSkin.Frame[skin.Length];
            Frames = new AnimalSkin.Frame[skin.Length];
            Coat = new AnimalSkin.Coating[skin.Length];

            float Grade(Point axis) => (island.Sample(home.At + axis).Y - island.Sample(home.At - axis).Y) /
                                       (2 * home.Radius);
            var slope = new V(Grade(home.Forward.Right * home.Radius), 0, Grade(home.Forward * home.Radius));
            float foot = 0;
            int samples = 0;
            Bottom = home.Y;
            for (int i = 0; i < skin.Length; ++i)
            {
                ref var b = ref skin[i];
                V p = b.At;
                if (b.Joint == Root && p.Y < .42f)
                {
                    Point at = home.At + home.Forward.Right * p.X + home.Forward * p.Z;
                    float weight = Rules.Ease((.42f - p.Y) / .37f);
                    float y = bearing == null ? island.Sample(at).Y : bearing(at);
                    b.At.Y += weight * (y - home.Y);
                    b.Normal = V.Normalize(b.Normal - slope * (weight * b.Normal.Y));
                    Bottom = Min(Bottom, home.Y + b.At.Y);
                    if (p.Y <= .032f)
                    {
                        foot += p.X * p.X + p.Z * p.Z;
                        ++samples;
                    }
                }
                // Bind the grain before bending. Bias the nap up the body
                // and use a finer pitch than the woven reeds.
                V uv = new V(p.X + .61f * p.Z, p.Y - .23f * p.Z, 0);
                if (b.Material == Fibre) uv *= 2.3f;
                if (b.Material != Wet)
                    b.Color = Workshop.Tint(b.Color, .94f + .09f * b.Normal.Y);
                Coat[i] = new AnimalSkin.Coating(b, uv);
            }
            var runs = new List<Influence>();
            for (int i = 0; i < skin.Length;)
            {
                ref readonly var v = ref skin[i];
                if (v.Joint == Root)
                {
                    Frames[i++] = new AnimalSkin.Frame
                    {
                        At = V.Transform(v.At, root), Normal = V.TransformNormal(v.Normal, root)
                    };
                    continue;
                }
                int start = i;
                do
                {
                    rest[i] = new AnimalSkin.Frame { At = skin[i].At, Normal = skin[i].Normal };
                    ++i;
                }
                while (i < skin.Length && v.Joint == skin[i].Joint && v.Other == skin[i].Other &&
                       v.Weight == skin[i].Weight);
                runs.Add(new Influence(start, i, v));
            }
            spans = runs.ToArray();
            // A circular contact shadow of the same mean squared reach as
            // the skirt or the bearing ends of the woody toes, in metres.
            FootRadius = Sqrt(foot / samples);
        }

        static int Side(int s) => (s + 1) / 2;
        static V P(int s, float x, float y, float z) => new V(s * x, y, z);
        static Section Waist(int bone, float y, float z, float w, float d, int back, int front = -1,
                             int other = 0, float weight = 0) =>
            new Section(bone, new V(0, y, z), X * w, -Z * d, back, front, other, default, weight);

        static Section Face(int bone, float z, float y, float w, float h, int dye, int chin = -1) =>
            new Section(bone, new V(0, y, z), X * w, Y * h, dye, chin);

        static V Cubic(V a, V b, V c, V d, float t)
        {
            float u = 1 - t;
            return u * u * u * a + 3 * u * u * t * b + 3 * u * t * t * c + t * t * t * d;
        }

        // Parallel transport keeps a curved, tapered strand from twisting at
        // a change of axis. Both control points belong to the rest shape.
        void Strand(int joint, int material, V a, V b, V c, V d, float wide, float tip, int start, int end,
                    int steps = 6, int sides = 6, int other = 0)
        {
            int n = fine ? steps : Math.Max(3, steps / 2);
            var rings = new Section[n];
            V tangent = V.Normalize(b - a);
            V across = V.Normalize(V.Cross(Abs(tangent.Y) > .9f ? X : Y, tangent));
            for (int i = 0; i < n; ++i)
            {
                float t = .025f + .95f * i / (n - 1), u = 1 - t;
                V p = Cubic(a, b, c, d, t);
                tangent = V.Normalize(u * u * (b - a) + 2 * u * t * (c - b) + t * t * (d - c));
                V up = V.Normalize(V.Cross(tangent, across));
                across = V.Cross(up, tangent);
                float radius = wide * u + tip * t;
                float weight = other == 0 ? 0 : Rules.Ease((t - .23f) * 1.65f);
                rings[i] = new Section(joint, p, across * radius, up * radius, t < .61f ? start : end,
                                       other: other, weight: weight);
            }
            mesh.Loft(fine ? sides : 4, material, a, d, rings);
        }

        // Each lamina has a thick root, an arched blade and a fine,
        // drooping tip. The second joint starts halfway along the midrib.
        void Blade(int joint, V a, V middle, V tip, V across, float depth, int baseDye, int dye, int edge,
                   int material = Fibre, int other = 0)
        {
            V up = V.Normalize(V.Cross(tip - a, across)) * depth;
            float w = other == 0 ? 0 : 1;
            Section Fold(V center, float width, float height, int color, float blend) =>
                new Section(joint, center, across * width, up * height, color, Workshop.Tint(color, .77f),
                            other, default, blend * w);
            mesh.Loft(fine ? 7 : 4, material, a, tip,
                Fold(V.Lerp(a, middle, .24f), .48f, .74f, baseDye, 0),
                Fold(V.Lerp(a, middle, .75f), .94f, 1, dye, .09f),
                Fold(V.Lerp(middle, tip, .17f), 1, .85f, dye, .44f),
                Fold(V.Lerp(middle, tip, .72f), .46f, .39f, edge, 1));
        }
    }
}
