using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;

namespace Labyrinth.Motion
{
    // One corner as the graphics card reads it. 40 bytes.
    [StructLayout(LayoutKind.Sequential)]
    public struct FigureCorner
    {
        public Vector3 At;          // metres, standing
        public uint Normal;         // three signed bytes
        public uint Colour;         // red first, alpha is ambient light
        public Vector2 Weave;       // metres of cloth
        public uint Bones, Weights; // four of each
        public uint Kind;           // row of the bone sheet, Stuff, blood, free
    }

    // A person's own copy of the figure: built and dressed once, on loading.
    public sealed class Dressed
    {
        public FigureCorner[] Corners { get; private set; }
        public readonly ushort[][] Faces = new ushort[Figure.Levels][];
        // Bare hands, sleeves and forearms alone, for the owner's own eyes.
        internal ushort[] Arms { get; private set; }
        internal readonly Vector3[] Marks;
        // Hair, a wide brim, a cloak, a hood and a skirt give way under somebody.
        // Corners of these pieces are left out of what a sleeper lies on.
        readonly List<(int First, int End)> soft = new List<(int First, int End)>();
        // Bottom of the left and the right boot, standing.
        internal readonly float LeftSole = 1, RightSole = 1;
        // From the middle to the side, with the clothes on, where a belt goes round.
        internal readonly float Girth;
        public readonly float Height;

        public Dressed(Figure figure, BodyShape shape, Look look)
        {
            Height = shape.Height;
            Marks = figure.Marks(look.Build);
            for (int i = 0; i < Marks.Length; i++) Marks[i] *= Height;
            int corners = 0;
            var faces = new int[Figure.Levels];
            var worn = new Figure.Piece[look.Wears.Count];
            for (int i = 0; i < worn.Length; i++)
            {
                worn[i] = figure[look.Wears[i]];
                corners += worn[i].Count;
                for (int l = 0; l < faces.Length; l++) faces[l] += worn[i].Faces[l].Length;
            }
            if (corners > ushort.MaxValue) throw new InvalidOperationException("Too many clothes.");
            Corners = new FigureCorner[corners];
            for (int l = 0; l < faces.Length; l++) Faces[l] = new ushort[faces[l]];
            var arms = new List<ushort>();
            var next = new int[Figure.Levels];
            int first = 0;
            float age = look.Build[figure.Morph("old")];
            bool skirted = look.Wears.Exists(w => w.EndsWith("skirt", StringComparison.Ordinal) && w != "undershirt");
            bool gown = look.Wears.Contains("longskirt");
            bool Legs(string name) => name is "trousers" or "tucked" or "breeches" || gown && name == "stockings";
            // Nobody sees the seat and the waistband of the trousers under a skirt, and they
            // would come through whenever somebody sits down. The slit of a coat still shows some.
            // Mail and jerkins end higher up than a smock or a coat, a long skirt at the ankles.
            float under = gown ? .150f : look.Wears.Contains("jerkinskirt") ? .490f : look.Wears.Contains("mailskirt") ? .460f : .450f;
            bool slit = look.Wears.Contains("coatskirt") || look.Wears.Contains("jerkinskirt");
            bool Hidden(int corner)
            {
                var at = Corners[corner].At / Height;
                return at.Y > under && !(slit && at.Y < .590f && at.Z > 0 && MathF.Abs(at.X) < .016f);
            }
            foreach (var piece in worn)
            {
                Fit(piece, look, age, first);
                if (piece.Name == "hat.felt" || piece.Name == "hat.straw" || piece.Name == "mantle" || piece.Name == "hooddown" ||
                    piece.Name == "apron" || piece.Name.EndsWith("skirt", StringComparison.Ordinal))
                    soft.Add((first, first + piece.Count));
                for (int l = 0; l < faces.Length; l++)
                {
                    var from = piece.Faces[l];
                    for (int i = 0; i < from.Length; i += 3)
                    {
                        if (skirted && Legs(piece.Name) && Hidden(first + from[i]) && Hidden(first + from[i + 1]) && Hidden(first + from[i + 2])) continue;
                        for (int k = 0; k < 3; k++) Faces[l][next[l]++] = (ushort)(first + from[i + k]);
                    }
                }
                var near = piece.Faces[0];
                for (int i = 0; i < near.Length; i += 3)
                    if (OnArm(piece, near[i]) && OnArm(piece, near[i + 1]) && OnArm(piece, near[i + 2]))
                        for (int k = 0; k < 3; k++) arms.Add((ushort)(first + near[i + k]));
                first += piece.Count;
            }
            if (skirted) Hang(worn);
            Spread(worn);
            Arms = arms.ToArray();
            for (int l = 0; l < faces.Length; l++) Array.Resize(ref Faces[l], next[l]);
            float hips = Marks[(int)Joint.ThighL].Y;
            foreach (ref readonly var v in Corners.AsSpan())
            {
                var bone = (Joint)(v.Bones & 255);
                if (bone is Joint.Pelvis or Joint.Waist && v.At.Y > hips && v.At.Y < hips + .06f * Height) Girth = Math.Max(Girth, Math.Abs(v.At.X));
                if (bone == Joint.FootL || bone == Joint.ToeL) LeftSole = Math.Min(LeftSole, v.At.Y);
                if (bone == Joint.FootR || bone == Joint.ToeR) RightSole = Math.Min(RightSole, v.At.Y);
            }
        }

        // A skirt hangs from the belt. The hips alone would carry its upper edge away from there
        // behind somebody who sits and leans forward, and one would look down into it.
        void Hang(Figure.Piece[] worn)
        {
            (int First, int End) belt = default, skirt = default;
            int next = 0;
            foreach (var piece in worn)
            {
                var range = (next, next += piece.Count);
                if (piece.Name.StartsWith("belt", StringComparison.Ordinal) || piece.Name.StartsWith("sash", StringComparison.Ordinal)) belt = range;
                else if (piece.Name != "undershirt" && piece.Name.EndsWith("skirt", StringComparison.Ordinal)) skirt = range;
            }
            if (belt.End == 0) return;
            for (int i = skirt.First; i < skirt.End; i++)
            {
                if (Corners[i].At.Y < .606f * Height) continue;
                int over = belt.First;
                float near = float.MaxValue;
                for (int k = belt.First; k < belt.End; k++)
                {
                    float far = Vector3.DistanceSquared(Corners[k].At, Corners[i].At);
                    if (far < near) { near = far; over = k; }
                }
                Corners[i].Bones = Corners[over].Bones;
                Corners[i].Weights = Corners[over].Weights;
            }
        }

        // An apron goes where the legs or a long skirt under it go, or a knee tears through it at
        // every step. Standing it hangs well in front of them. The nearer to the hip and the
        // further from the leg, the more of it stays with the hips, so that it sinks onto the
        // lap when the thighs come up. Between the legs it hangs from both.
        void Spread(Figure.Piece[] worn)
        {
            (int First, int End) apron = default, under = default;
            int next = 0;
            foreach (var piece in worn)
            {
                var range = (next, next += piece.Count);
                if (piece.Name == "apron") apron = range;
                else if (piece.Name is "longskirt" or "trousers" or "tucked" or "breeches") under = range;
            }
            if (under.End == 0) return;
            var hip = Marks[(int)Joint.ThighL];
            for (int i = apron.First; i < apron.End; i++)
            {
                ref var corner = ref Corners[i];
                if (corner.At.Y > .600f * Height) continue;
                int over = under.First;
                float near = float.MaxValue;
                for (int k = under.First; k < under.End; k++)
                {
                    float far = Vector3.DistanceSquared(Corners[k].At, corner.At);
                    if (far < near) { near = far; over = k; }
                }
                float legs = 0;
                for (int k = 0; k < 32; k += 8)
                    if ((Joint)(Corners[over].Bones >> k & 255) is Joint.ThighL or Joint.ThighR or Joint.ShinL or Joint.ShinR) legs += (Corners[over].Weights >> k & 255) / 255f;
                float off = MathF.Sqrt(near), down = Math.Max(0, hip.Y - corner.At.Y), ahead = Math.Max(.03f * Height, corner.At.Z - hip.Z);
                legs = Math.Min(legs, 1 - Math.Max(0, off - .014f * Height) / (down + ahead));
                float left = Labyrinth.Contracts.Rules.Ease(.5f + corner.At.X * Math.Sign(hip.X) / (.12f * Height));
                uint thighL = (uint)(255 * legs * left), thighR = (uint)(255 * legs * (1 - left));
                // The bone that carries most comes first.
                (Joint Bone, uint Share) first = (Joint.Pelvis, 255 - thighL - thighR), second = (Joint.ThighL, thighL), third = (Joint.ThighR, thighR);
                if (second.Share > first.Share) (first, second) = (second, first);
                if (third.Share > first.Share) (first, third) = (third, first);
                corner.Bones = (uint)first.Bone | (uint)second.Bone << 8 | (uint)third.Bone << 16;
                corner.Weights = first.Share | second.Share << 8 | third.Share << 16;
            }
        }

        // What the levels were cut from. The bones ask only for the marks.
        internal void LetGo()
        {
            Corners = Array.Empty<FigureCorner>();
            Arms = Array.Empty<ushort>();
            for (int l = 0; l < Faces.Length; l++) Faces[l] = Arms;
        }

        internal static bool Limb(uint bone) =>
            bone >= (uint)Joint.FingersL || bone >= (uint)Joint.ArmL && bone <= (uint)Joint.HandL ||
            bone >= (uint)Joint.ArmR && bone <= (uint)Joint.HandR;

        static bool OnArm(Figure.Piece piece, int i)
        {
            uint share = 0;
            for (int k = 0; k < 4; k++)
                if (Limb((piece.Bones[i] >> (8 * k)) & 255)) share += (piece.Weights[i] >> (8 * k)) & 255;
            return share > 140;
        }

        void Fit(Figure.Piece piece, Look look, float age, int first)
        {
            int n = piece.Count;
            var at = (Vector3[])piece.At.Clone();
            foreach (var (morph, unit, move) in piece.Morphs)
            {
                float amount = look.Build[morph] * unit;
                if (amount == 0) continue;
                for (int i = 0, k = 0; i < n; i++, k += 3)
                    at[i] += new Vector3(move[k], move[k + 1], move[k + 2]) * amount;
            }
            var normals = new Vector3[n];
            var faces = piece.Faces[0];
            for (int i = 0; i < faces.Length; i += 3)
            {
                int a = faces[i], b = faces[i + 1], c = faces[i + 2];
                var across = Vector3.Cross(at[b] - at[a], at[c] - at[a]);
                normals[a] += across; normals[b] += across; normals[c] += across;
            }
            float wrinkled = Math.Max(0, Math.Min(1, age));
            bool shaded = look.Wears.Contains("hat.felt") || look.Wears.Contains("hat.straw");
            for (int i = 0; i < n; i++)
            {
                var normal = Unit(Unit(normals[i]) + Vector3.Lerp(piece.Detail[i], piece.Worn[i], wrinkled));
                Corners[first + i] = new FigureCorner
                {
                    At = at[i] * Height, Normal = Pack(normal),
                    Colour = look.Tint(piece.Slot[i], at[i], normal, piece.Shade[i] * (1.6f / 255), piece.Blood[i] / 255f, piece.Beard[i] / 255f),
                    Weave = piece.Weave[i] * (piece.Kind[i] == Stuff.Eye ? 1 : Height), Bones = piece.Bones[i], Weights = piece.Weights[i],
                    Kind = (uint)piece.Kind[i] << 8 | (uint)piece.Blood[i] << 16
                };
                // A wide brim keeps the sky off the face below it, the brow most and the chin least.
                if (shaded && (Joint)(piece.Bones[i] & 255) is >= Joint.Head and <= Joint.LipR && !piece.Name.StartsWith("hat.", StringComparison.Ordinal))
                {
                    ref uint colour = ref Corners[first + i].Colour;
                    float left = 1 - .24f * Labyrinth.Contracts.Rules.Ease((at[i].Y - .872f) / .075f);
                    colour = colour & 0xffffff | (uint)((colour >> 24) * left) << 24;
                }
            }
        }

        static Vector3 Unit(Vector3 v)
        {
            float d = v.LengthSquared();
            return d > 1e-14f ? v / MathF.Sqrt(d) : Vector3.UnitY;
        }

        static uint Pack(Vector3 n)
        {
            uint Byte(float v) => (byte)(sbyte)MathF.Round(Math.Max(-1, Math.Min(1, v)) * 127);
            return Byte(n.X) | Byte(n.Y) << 8 | Byte(n.Z) << 16;
        }

        internal static Vector3 Unpack(uint n) =>
            new Vector3(unchecked((sbyte)n), unchecked((sbyte)(n >> 8)), unchecked((sbyte)(n >> 16))) / 127;

        internal bool Yields(int corner)
        {
            foreach (var (from, end) in soft) if (corner >= from && corner < end) return true;
            return (Corners[corner].Kind >> 8 & 255) == (uint)Stuff.Hair;
        }

        // The shader's own sum, for the offline studio, the bed and the tests.
        public static void Skin(FigureRig rig, in FigureCorner v, out Vector3 at, out Vector3 normal)
        {
            var turned = Unpack(v.Normal);
            at = normal = default;
            for (int k = 0; k < 4; k++)
            {
                float w = ((v.Weights >> (8 * k)) & 255) / 255f;
                if (w == 0) continue;
                rig.Move((int)((v.Bones >> (8 * k)) & 255), v.At, turned, out var p, out var n);
                at += p * w;
                normal += n * w;
            }
            normal = Unit(normal);
        }
    }
}
