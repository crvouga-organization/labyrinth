using System;
using System.Collections.Generic;
using System.Numerics;
using Labyrinth.Contracts;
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
        public Vector2 Weave;       // material coordinates in the resting pose
        public uint Bones, Weights; // four of each
        public uint Kind;           // row of the bone sheet, Stuff, blood, free

        // The skin pattern belongs to the open hand, even when the
        // sleeve mesh is bound in its closed pose.
        internal void MapSkin()
        {
            if ((Kind >> 8 & 255) == (uint)Stuff.Skin)
                Weave = new Vector2(At.X + .71f * At.Z, At.Y + .43f * At.Z);
        }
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

        public Dressed(Figure figure, BodyShape shape, Look look) : this(figure, shape, look, true) { }

        internal Dressed(Figure figure, BodyShape shape, Look look, bool sleeves)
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
            var arms = sleeves ? new List<ushort>() : null;
            var next = new int[Figure.Levels];
            int first = 0, sling = -1, apron = -1;
            float age = look.Build[figure.Morph("old")];
            bool skirted = look.Wears.Exists(w => w.EndsWith("skirt", StringComparison.Ordinal) && w != "undershirt");
            static bool Legs(string name) => name is "trousers" or "tucked" or "breeches";
            // Nobody sees the seat of the trousers under a skirt, and it would come
            // through whenever they sit down. The slit of a coat still shows some.
            bool Hidden(int corner)
            {
                var at = Corners[corner].At / Height;
                return at.Y > .490f && at.Y < .603f && !(at.Z > 0 && MathF.Abs(at.X) < .016f);
            }
            foreach (var piece in worn)
            {
                Fit(piece, look, age, first);
                if (piece.Name == "apron") apron = first;
                if (piece.Name == "longskirt" && apron >= 0)
                    Apron(apron, figure["apron"].Count, first, piece);
                if (piece.Name == "strap") sling = first;
                if (piece.Name == "satchel" && sling >= 0) Satchel(figure["strap"], sling, first, first + piece.Count);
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
                if (arms != null)
                {
                    var near = piece.Faces[0];
                    for (int i = 0; i < near.Length; i += 3)
                        if (OnArm(piece, near[i]) && OnArm(piece, near[i + 1]) && OnArm(piece, near[i + 2]))
                            for (int k = 0; k < 3; k++) arms.Add((ushort)(first + near[i + k]));
                }
                first += piece.Count;
            }
            Arms = arms?.ToArray() ?? Array.Empty<ushort>();
            for (int l = 0; l < faces.Length; l++) Array.Resize(ref Faces[l], next[l]);
            float hips = Marks[(int)Joint.ThighL].Y;
            foreach (ref var v in Corners.AsSpan())
            {
                v.MapSkin();
                var bone = (Joint)(v.Bones & 255);
                if (bone is Joint.Pelvis or Joint.Waist && v.At.Y > hips && v.At.Y < hips + .06f * Height) Girth = Math.Max(Girth, Math.Abs(v.At.X));
                if (bone == Joint.FootL || bone == Joint.ToeL) LeftSole = Math.Min(LeftSole, v.At.Y);
                if (bone == Joint.FootR || bone == Joint.ToeR) RightSole = Math.Min(RightSole, v.At.Y);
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
            // A strap made to clear a coat stands proud of a thin
            // smock. Taper the allowance away from the bag at the hip.
            if (piece.Name == "strap" && look.Wears.Contains("smock") && !look.Wears.Contains("scarf"))
            {
                for (int i = 0; i < n; ++i)
                {
                    float rise = Labyrinth.Contracts.Rules.Ease((at[i].Y - .62f) / .13f);
                    at[i] -= Unit(normals[i]) * (.007f * rise);
                }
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

        // An apron worn over a long skirt follows the folds beneath
        // it. Use the front of the dressed skirt while fitting the
        // clothes so both pieces bend around the same knees.
        void Apron(int first, int count, int skirt, Figure.Piece cloth)
        {
            var faces = cloth.Faces[0];
            Span<float> share = stackalloc float[Figure.Bones];
            for (int i = first; i < first + count; i++)
            {
                ref var c = ref Corners[i];
                if (c.At.Y > Height * .56f || c.At.Z < 0) continue;
                float front = 0, u = 0, v = 0;
                int below = -1;
                for (int j = 0; j < faces.Length; j += 3)
                {
                    var a = Corners[skirt + faces[j]].At;
                    var b = Corners[skirt + faces[j + 1]].At - a;
                    var d = Corners[skirt + faces[j + 2]].At - a;
                    float area = b.X * d.Y - b.Y * d.X;
                    if (MathF.Abs(area) < .000001f) continue;
                    var p = c.At - a;
                    float x = (p.X * d.Y - p.Y * d.X) / area;
                    float y = (b.X * p.Y - b.Y * p.X) / area;
                    if (x < 0 || y < 0 || x + y > 1) continue;
                    float z = a.Z + x * b.Z + y * d.Z;
                    if (z <= front) continue;
                    front = z; u = x; v = y; below = j;
                }
                if (below < 0) continue;
                // Retain the tension of the ties at the waist. Over
                // the knees the apron rides entirely on the skirt.
                // Leave 4 mm for the two layers in a tight bend.
                float drape = .66f + .34f * Rules.Ease((.49f - c.At.Y / Height) / .11f);
                c.At.Z += .004f * drape;
                share.Clear();
                for (int j = 0; j < 4; j++)
                {
                    var sample = j == 3 ? c : Corners[skirt + faces[below + j]];
                    float part = j == 3 ? 1 - drape : (j == 0 ? 1 - u - v : j == 1 ? u : v) * drape;
                    for (int bit = 0; bit < 32; bit += 8)
                        share[(int)(sample.Bones >> bit & 255)] += (sample.Weights >> bit & 255) * part;
                }
                // Fit the four channels of the normal bone sheet.
                c.Bones = c.Weights = 0;
                uint left = 255;
                for (int bit = 0; bit < 32 && left > 0; bit += 8)
                {
                    int bone = 0;
                    for (int k = 1; k < share.Length; k++)
                        if (share[k] > share[bone]) bone = k;
                    if (share[bone] < .5f)
                    {
                        c.Weights += left;
                        break;
                    }
                    uint take = bit == 24 ? left : Math.Min(left, (uint)MathF.Round(share[bone]));
                    c.Bones |= (uint)bone << bit;
                    c.Weights |= take << bit;
                    share[bone] = 0;
                    left -= take;
                }
            }
        }

        // The free hand swings beside the hip, through a bag slung
        // straight down from the shoulder. Hang the long edge across
        // the small of the back. The low point of the loop sets the
        // height, and the wearer's coat or skirt sets the stand-off.
        void Satchel(Figure.Piece loop, int sling, int bag, int end)
        {
            Vector3 root = Corners[sling].At;
            for (int i = sling + 1; i < sling + loop.Count; i++)
                if (Corners[i].At.Y < root.Y) root = Corners[i].At;
            Vector3 lo = Corners[bag].At, hi = lo;
            for (int i = bag + 1; i < end; i++)
            {
                lo = Vector3.Min(lo, Corners[i].At);
                hi = Vector3.Max(hi, Corners[i].At);
            }
            Vector3 original = (lo + hi) * .5f;
            Vector3 half = (hi - lo) * .5f;
            // Allow the bottom of the sling to drop under the load.
            // Clear the first flare of the coat and leave 8 mm for gait.
            float drop = half.Y * .61f;
            float high = root.Y - drop - half.Y * .72f, back = 0;
            for (int i = 0; i < sling; i++)
            {
                Vector3 p = Corners[i].At;
                if (MathF.Abs(p.X) < half.Z && MathF.Abs(p.Y - high) < half.Y * 1.38f &&
                    !Limb(Corners[i].Bones & 255)) back = MathF.Min(back, p.Z);
            }
            var centre = new Vector3(0, high, back - half.X - .008f);
            static Vector3 Turn(Vector3 v) => new Vector3(-v.Z, v.Y, v.X);
            for (int i = bag; i < end; i++)
            {
                ref var c = ref Corners[i];
                c.At = centre + Turn(c.At - original);
                c.Normal = Pack(Turn(Unpack(c.Normal)));
            }

            // Feed the existing loop around the waist ellipse. The
            // shoulder doesn't move. Bind the low fold to the same
            // pelvis as the bag so it cannot pull free when twisting.
            float depth = (root.Z - centre.Z) / -root.X;
            for (int i = sling; i < sling + loop.Count; i++)
            {
                ref var c = ref Corners[i];
                Vector3 v = c.At;
                float rise = (v.Y - root.Y) / Height;
                if (rise >= .12f) continue;
                float arc = 1.23f * Rules.Ease(1 - rise / .12f);
                float s = MathF.Sin(arc), k = MathF.Cos(arc);
                // Wrap close to the belt, opening out over the satchel.
                float oval = .58f + (depth - .58f) * Rules.Ease((.03f - rise) / .025f);
                float x = v.X, z = v.Z - root.Z;
                c.At = new Vector3(k * x - s * z, v.Y - drop * Rules.Ease((.10f - rise) / .075f),
                                   root.Z + s * x * oval + k * z);
                if (rise < .056f)
                {
                    uint seat = (uint)MathF.Round(255 * Rules.Ease((.056f - rise) / .034f));
                    uint waist = 255 - seat;
                    c.Bones = seat > waist ? (uint)Joint.Pelvis | (uint)Joint.Waist << 8 :
                                             (uint)Joint.Waist | (uint)Joint.Pelvis << 8;
                    c.Weights = seat > waist ? seat | waist << 8 : waist | seat << 8;
                }
            }

            // The turned edge catches the light along its new curvature.
            var normals = new Vector3[loop.Count];
            var faces = loop.Faces[0];
            for (int i = 0; i < faces.Length; i += 3)
            {
                int a = faces[i], b = faces[i + 1], c = faces[i + 2];
                var p = Corners[sling + a].At;
                var across = Vector3.Cross(Corners[sling + b].At - p, Corners[sling + c].At - p);
                normals[a] += across; normals[b] += across; normals[c] += across;
            }
            for (int i = 0; i < normals.Length; i++)
                Corners[sling + i].Normal = Pack(Unit(normals[i]));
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

        // The closed fist and the shaft move together. Bake the light the
        // shaft takes out of the palm once, on the local gripping mesh.
        // All the weapons share this radius through the grasp.
        internal static void CloseGrip(FigureCorner[] corners, FigureRig rig, Vector3 hand, Vector3 axis)
        {
            const float radius = WeaponFit.HandleRadius;
            Vector3 centre = hand - rig.Origin;
            const int palm = (int)Joint.HandR;
            rig.Move(palm, default, Vector3.UnitX, out var origin, out var x);
            rig.Move(palm, default, Vector3.UnitY, out _, out var y);
            rig.Move(palm, default, Vector3.UnitZ, out _, out var z);
            Vector3 Local(Vector3 d) => new Vector3(Vector3.Dot(x, d), Vector3.Dot(y, d), Vector3.Dot(z, d));
            for (int i = 0; i < corners.Length; i++)
            {
                ref var v = ref corners[i];
                uint joint = v.Bones & 255;
                if (joint != (uint)Joint.HandR && joint < (uint)Joint.FingersR) continue;
                if ((v.Kind >> 8 & 255) != (uint)Stuff.Skin) continue;
                Skin(rig, v, out var at, out var normal);

                // All fifteen curled joints move rigidly with this palm.
                // Bind these corners to it once. Where the forearm also
                // has a share, keep the original wrist twist.
                if (OnPalm(v))
                {
                    v.At = Local(at - origin);
                    v.Normal = Pack(Local(normal));
                    v.Bones = (uint)Joint.HandR;
                    v.Weights = 255;
                }

                var toGrip = centre - at;
                float along = Vector3.Dot(axis, toGrip);
                if (MathF.Abs(along) > 3 * radius) continue;
                toGrip -= axis * along;
                float distance = toGrip.Length();
                if (distance >= 2 * radius) continue;
                float facing = Vector3.Dot(normal, toGrip) / MathF.Max(.001f, distance);
                float cover = Rules.Ease(2 - distance / radius) * Rules.Ease(.65f + .5f * facing);
                uint light = (uint)MathF.Round((v.Colour >> 24) * (1 - .76f * cover));
                v.Colour = (v.Colour & 0xffffff) | light << 24;
            }
        }

        static bool OnPalm(in FigureCorner v)
        {
            for (int k = 8; k < 32; k += 8)
            {
                if ((v.Weights >> k & 255) == 0) continue;
                uint joint = v.Bones >> k & 255;
                if (joint != (uint)Joint.HandR && joint < (uint)Joint.FingersR) return false;
            }
            return true;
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
