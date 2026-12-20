using System;
using System.Collections.Generic;
using System.Numerics;
using Labyrinth.Contracts;

namespace Labyrinth.Motion
{
    internal enum Bone
    {
        Pelvis, Chest, Neck, Head, Mouth,
        EyeL, IrisL, EyeR, IrisR,
        ArmL, SleeveL, HandL, ArmR, SleeveR, HandR,
        ThighL, ShinL, BootL, ThighR, ShinR, BootR,
        Count
    }

    // In bind space each panel is sewn around its bone origin. The overlapping
    // cuff, boot and collar rolls cover articulation without a second renderer.
    internal sealed partial class Tailor
    {
        internal readonly struct Sample
        {
            public readonly Vector3 At, Normal;
            public readonly uint Dye;
            public readonly byte Kind;
            public readonly Bone Joint;

            // The baked four-material palette groups keratin with hide. Only
            // hair uses it on the head. Split the two for the district shader.
            public int Surface => Joint >= Bone.EyeL && Joint <= Bone.IrisR ? 2 :
                Joint == Bone.Head && Kind == Hide ? 3 : Kind == Matte ? 1 : 4;
            public byte Family => Surface == 3 ? Matte : Kind;
            // Project the skin symmetrically from the front. An oblique
            // projection stretches one cheek and collapses the other.
            public Vector3 Texture(in BodyShape shape)
            {
                var p = At + SkinBinding.Origin(shape, Joint);
                if ((Joint == Bone.Head || Joint == Bone.Mouth) && Kind == Matte)
                {
                    p -= BodyMotion.HeadRest * shape.Height;
                    return new Vector3(p.X - MathF.Sign(p.X) * MathF.Min(0, p.Z - 0.068f), p.Y, -Surface);
                }
                // Continuous weave in the same straight bind space as the mesh.
                return new Vector3(p.X + p.Z * 0.61f, p.Y + p.Z * 0.27f, -Surface);
            }
            public Sample(Vector3 at, Vector3 normal, uint dye, byte kind, Bone joint)
            {
                At = at; Normal = normal; Dye = dye; Kind = kind; Joint = joint;
            }
        }

        readonly struct Ring
        {
            public readonly float Y, W, D, X, Z;
            public Ring(float y, float w, float d, float x = 0, float z = 0)
            {
                Y = y; W = w; D = d; X = x; Z = z;
            }
        }

        public readonly List<Sample> Vertices = new List<Sample>(5180);
        public readonly List<int> Indices = new List<int>(27000);
        readonly float h, fold;

        public Tailor(BodyShape shape, Wardrobe cloth)
        {
            h = shape.Height;
            fold = Rules.Unit(shape.Identity, 0xad) * (2 * MathF.PI);
            Dress(shape, cloth);
            Face(shape.Identity, cloth);
        }

        void Oval(Bone bone, uint dye, byte kind, int n, float x, float y, float z, float w, float r, float d)
            => Panel(bone, dye, kind, n, new Ring(y - r, w * 0.14f, d * 0.14f, x, z),
                new Ring(y - r * 0.58f, w * 0.83f, d * 0.83f, x, z), new Ring(y, w, d, x, z),
                new Ring(y + r * 0.58f, w * 0.83f, d * 0.83f, x, z), new Ring(y + r, w * 0.14f, d * 0.14f, x, z));

        // Cut a single continuous panel about the bend. Compute tangents
        // before returning each row to its supporting joint's local frame.
        void Limb(Bone upper, uint dye, int n, float length, params Ring[] rows)
        {
            int start = Vertices.Count;
            Panel(upper, dye, Cloth, n, rows);
            for (int i = start; i < Vertices.Count; ++i)
            {
                var source = Vertices[i];
                bool lower = rows[(i - start) / n].Y < 0;
                var at = source.At;
                if (!lower) at.Y -= length * h;
                Vertices[i] = new Sample(at, source.Normal, source.Dye, Cloth, lower ? upper + 1 : upper);
            }
        }

        void Panel(Bone bone, uint dye, byte kind, int n, params Ring[] rows) =>
            CutPanel(bone, dye, kind, n, rows, false);

        void Coat(uint dye, params Ring[] rows) => CutPanel(Bone.Chest, dye, Cloth, 20, rows, true);

        void CutPanel(Bone bone, uint dye, byte kind, int n, Ring[] rows, bool coat)
        {
            int start = Vertices.Count;
            bool sleeve = bone == Bone.ArmL || bone == Bone.ArmR;
            bool limb = sleeve || bone == Bone.ThighL || bone == Bone.ThighR;
            for (int r = 0; r < rows.Length; ++r)
            {
                Ring row = rows[r];
                for (int i = 0; i < n; ++i)
                {
                    float angle = 2 * MathF.PI * i / n;
                    float x = MathF.Sin(angle), z = MathF.Cos(angle);
                    float scale = 1, y = row.Y;
                    uint color = dye;
                    if (kind == Cloth && rows.Length >= 3)
                    {
                        // The edge is held by its seam. The fabric gathers
                        // where a sleeve compresses or a waistband draws in.
                        float turn = angle + fold + (int)bone * 0.86f;
                        float phase = 0.78f * r;
                        float ridge = MathF.Sin(4 * turn + phase) + 0.47f * MathF.Sin(3 * turn - phase);
                        float lift = MathF.Sin(turn * 2 + 0.27f * phase);
                        bool hem = r == 0 || r == rows.Length - 1;
                        float slack = hem ? 0.013f : 0.039f;
                        float flex = limb ? Falloff(row.Y / 0.082f) : 0;
                        float wrinkle = 0.72f * MathF.Sin(angle * 2 - r * 1.9f) +
                                        0.39f * MathF.Cos(angle * 3 + r * 1.4f);
                        scale += slack * ridge + flex * wrinkle * 0.061f;
                        y += lift * (hem ? 0.0022f : 0.0051f) +
                             flex * 0.009f * MathF.Sin(turn + r * 0.38f);
                        float gathered = (hem ? 0.86f : 0.97f) + ridge * 0.065f + flex * wrinkle * 0.11f;
                        if (!hem && row.W < MathF.Min(rows[r - 1].W, rows[r + 1].W)) gathered *= 0.83f;
                        if (limb && i == n / 4) gathered *= 0.87f;
                        if (sleeve && r >= rows.Length - 6)
                        {
                            // Ease the sleeve head into the armhole. Tuck the
                            // seam in and catch the light on its folded edge.
                            float side = bone == Bone.ArmR ? 1 : -1;
                            float tension = MathF.Max(0, 1 - MathF.Abs(r - (rows.Length - 4)) * 0.39f);
                            y += 0.012f * side * x * tension;
                            if (r == rows.Length - 4) gathered *= 0.91f;
                            if (r == rows.Length - 5) gathered *= 1.07f;
                        }
                        if (coat)
                        {
                            // Across the collarbone the cloth is broader and
                            // flatter than a circular tube. A long diagonal
                            // wrinkle travels in from each armhole.
                            float upper = Rules.Ease((y + 0.13f) / 0.12f);
                            float angleFromChest = MathF.Abs(x);
                            float pleat = MathF.Sin(10 * angleFromChest + 51 * y + 0.5f * fold);
                            float dart = Falloff((angleFromChest - 0.66f) / 0.42f) *
                                         Falloff((y + 0.092f) / 0.091f);
                            float ridgeAtWaist = Falloff((y + 0.16f) / 0.043f);
                            float gather = MathF.Cos(6 * angle + 63 * y + fold);
                            float fall = y > -0.04f ? 0.013f * angleFromChest * angleFromChest : 0;
                            y += (0.5f - angleFromChest) * upper * 0.008f - fall;
                            float fullness = 1 + 0.051f * dart * pleat + 0.056f * ridgeAtWaist * gather;
                            z *= fullness * (1 + 0.29f * upper * x * x);
                            x *= 1 + 0.068f * upper * z * z;
                            gathered *= 1 + 0.18f * dart * pleat + 0.11f * ridgeAtWaist * gather -
                                        0.21f * angleFromChest * angleFromChest * (1 - upper);
                        }
                        color = Tone(dye, gathered);
                    }
                    else if (kind == Hide)
                        color = Tone(dye, (r == 0 ? 0.78f : 0.96f) + 0.07f * MathF.Sin(angle * 3 + r));
                    else if (kind == Matte)
                        color = Tone(dye, bone == Bone.Neck ? 0.77f : r == 0 ? 0.84f : 0.94f, 0.042f);
                    var at = new Vector3(row.X + row.W * x * scale, y, row.Z + row.D * z * scale);
                    Vertices.Add(new Sample(at * h, default, color, kind, bone));
                }
            }
            Surface(start, n, rows.Length, true);
            // The lower ends of the long panels tuck into the boot or
            // cuff. Keep shoulder caps for the local first-person sleeves.
            if (!limb) Cap(start, n, false);
            if (!limb || sleeve) Cap(start + (rows.Length - 1) * n, n, true);
        }

        static float WaistScale(float build) => 0.87f + 0.22f * build;

        // Open the last ring of each trouser leg along the inside. The
        // four inside vertices meet their mirror images along the same
        // centre seam. The remaining eight rise to a common waistband.
        void Waist(int side, uint dye, float hip, float build, bool covered)
        {
            const int n = 10;
            int start = Vertices.Count - n;
            int Index(int i) => start + ((i - 1) * side + n) % n;
            for (int i = 0; i < n; ++i)
            {
                bool inner = i >= 8;
                float angle = MathF.PI * i / 7;
                float x = inner || i == 7 ? 0 : MathF.Sin(angle);
                float z = inner ? (i == 8 ? -0.42f : 0.42f) : MathF.Cos(angle);
                float y = inner ? -0.044f : -0.031f + 0.015f * x;
                var p = new Vector3(side * hip * x * (covered ? 0.94f : 1), y, z * 0.061f * (1 + 0.43f * x * x));
                var normal = Vector3.Normalize(new Vector3(side * x * 0.87f, inner ? -1 : -0.22f, z));
                uint tint = Tone(dye, inner ? 0.6f : 0.88f + x * 0.13f);
                Vertices[Index(i)] = new Sample(p * h, normal, tint, Cloth, Bone.Pelvis);
            }
            int upper = Vertices.Count;
            for (int row = 0; row < 3; ++row)
            for (int i = 0; i < 8; ++i)
            {
                float angle = MathF.PI * i / 7;
                float x = i == 7 ? 0 : MathF.Sin(angle), z = MathF.Cos(angle);
                float waist = WaistScale(build);
                float ease = row == 0 ? 1.005f : row == 1 ? 0.52f + 0.43f * waist : 0.77f * waist;
                if (covered) ease *= 0.89f;
                float depth = row == 0 ? 0.071f : row == 1 ? 0.068f : 0.057f;
                var p = new Vector3(hip * x * side * ease, 0.003f + row * 0.042f,
                                    z * depth * (1 + 0.24f * x * x));
                var normal = Vector3.Normalize(new Vector3(side * x * 0.82f, row * 0.12f, z));
                float pleat = MathF.Sin(angle * 7.4f + 1.9f * row);
                uint tint = Tone(dye, 0.97f + 0.083f * pleat - 0.09f * row);
                int next = Vertices.Count;
                Vertices.Add(new Sample(p * h, normal, tint, Cloth, Bone.Pelvis));
                if (i == 0) continue;
                int below = upper + (row - 1) * 8 + i;
                Quad(row == 0 ? Index(i - 1) : below - 1, row == 0 ? Index(i) : below, next, next - 1, side);
            }
        }

        void Triangle(int a, int b, int c)
        {
            Indices.Add(a); Indices.Add(b); Indices.Add(c);
        }
    }
}
