using System;
using System.Numerics;
using Labyrinth.Contracts;
using Labyrinth.Motion;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        static bool LidJoint(Bone joint) => joint == Bone.EyeL || joint == Bone.EyeR;

        static void CheckLidSeam(BodyShape shape, Tailor.Sample a, Tailor.Sample b, Tailor.Sample c)
        {
            Bone eye = LidJoint(a.Joint) ? a.Joint : LidJoint(b.Joint) ? b.Joint : c.Joint;
            bool Skin(Tailor.Sample p) => (p.Joint == eye || p.Joint == Bone.Head) &&
                p.Surface == 1 && p.Family == 0;
            Require(LidJoint(eye) && Skin(a) && Skin(b) && Skin(c) &&
                    (a.Joint == Bone.Head || b.Joint == Bone.Head || c.Joint == Bone.Head),
                    "a lid may only join its dry margin to the face");
            var origin = SkinBinding.Origin(shape, eye) - SkinBinding.Origin(shape, Bone.Head);
            Vector3 At(Tailor.Sample v) => v.Joint == eye ? v.At + origin : v.At;
            var u = At(b) - At(a);
            var v = At(c) - At(a);
            Require(Vector3.Cross(u, v).LengthSquared() > 1e-20f &&
                    MathF.Max(u.Length(), MathF.Max(v.Length(), (u - v).Length())) < 0.004f * shape.Height,
                    "split or degenerate eyelid seam");
        }

        // An iris can clear the lash at the centre but still shine through at
        // the corners. Resolve a small frontal depth image of each posed orbit
        // in thousandths of height. The winning material, not its tint, matters.
        static (int Wet, int Iris, float Center) EyeOpening(Outfit cut, int side, float turn, float blink, float pitch = 0)
        {
            const int density = 4, width = 20 * density, height = 12 * density;
            var depth = new float[height * width];
            var front = new Bone[depth.Length];
            Array.Fill(depth, float.NegativeInfinity);
            var shape = cut.Shape;
            var local = new Vector3[cut.Count];
            var eye = side < 0 ? Bone.EyeL : Bone.EyeR;
            var center = new FaceRig(shape.Identity).Eye(side);
            float open = FaceRig.Opening(pitch, blink);
            var shift = FaceRig.Closure(open);
            var glance = FaceRig.Glance(side, turn, pitch, open);
            var rotation = Matrix4x4.CreateRotationY(glance.X * FaceRig.IrisTurn * MathF.PI / 180);
            var offset = new Vector3(width / 2f - 0.5f, height / 2f - 0.5f, 0);
            if (blink == 1)
            {
                // A tip of the pupil can cross the skin between samples
                // during a sharp turn. Put a sample on its exact centre.
                for (int i = 0; i < cut.Count; ++i)
                {
                    var v = cut[i];
                    if (v.Joint != eye + 1 || v.At.X != 0 || v.At.Y != 0) continue;
                    var p = Vector3.Transform(v.At / (shape.Height * 0.001f), rotation) + glance + shift;
                    offset = new Vector3(width / 2f - p.X * density, height / 2f - p.Y * density, 0);
                    break;
                }
            }
            for (int i = 0; i < cut.Count; ++i)
            {
                var v = cut[i];
                var p = v.At / (shape.Height * 0.001f);
                if (v.Joint == Bone.Head) p -= center;
                else if (v.Joint == eye + 1) p = Vector3.Transform(p, rotation) + glance + shift;
                else if (v.Joint == eye)
                {
                    float fixedPart = SkinBinding.Share(shape, eye, v.At, false, out _);
                    p = Vector3.Lerp(new Vector3(p.X, open * p.Y, p.Z) + shift, p, fixedPart);
                }
                else continue;
                local[i] = p * density + offset;
            }
            for (int i = 0; i < cut.Indices.Length; i += 3)
            {
                int j = cut.Indices[i], k = cut.Indices[i + 1], l = cut.Indices[i + 2];
                var v = cut[j];
                if (v.Joint != Bone.Head && v.Joint != eye && v.Joint != eye + 1) continue;
                var a = local[j]; var b = local[k]; var c = local[l];
                if (b == default || c == default) continue;
                var lo = Vector3.Min(a, Vector3.Min(b, c));
                var hi = Vector3.Max(a, Vector3.Max(b, c));
                if (lo.X >= width || hi.X < 0 || lo.Y >= height || hi.Y < 0) continue;
                b -= a; c -= a;
                float area = b.X * c.Y - b.Y * c.X;
                if (area <= 0) continue;
                for (int y = Math.Max(0, (int)MathF.Ceiling(lo.Y)); y <= hi.Y && y < height; y++)
                for (int x = Math.Max(0, (int)MathF.Ceiling(lo.X)); x <= hi.X && x < width; x++)
                {
                    float u = ((x - a.X) * c.Y - (y - a.Y) * c.X) / area;
                    float w = ((y - a.Y) * b.X - (x - a.X) * b.Y) / area;
                    if (u < 0 || w < 0 || u + w > 1) continue;
                    int index = y * width + x;
                    float z = a.Z + u * b.Z + w * c.Z;
                    if (z <= depth[index]) continue;
                    depth[index] = z;
                    front[index] = v.Surface == 2 ? v.Joint : Bone.Head;
                }
            }
            int wet = 0, iris = 0, total = 0;
            for (int i = 0; i < front.Length; ++i)
            {
                if (front[i] == eye || front[i] == eye + 1) ++wet;
                if (front[i] != eye + 1) continue;
                ++iris;
                total += i % width;
            }
            return (wet, iris, iris == 0 ? 0 : total / (float)iris);
        }

        static void CheckHairGrain(Outfit cut)
        {
            // A cylindrical wrap can interpolate a whole turn across a
            // short edge behind the head. Bound the stretch in bind space.
            var uv = new Vector3[cut.Count];
            for (int i = 0; i < cut.Count; ++i)
                if (cut[i].Surface == 3) uv[i] = cut[i].Texture(cut.Shape);
            for (int i = 0; i < cut.Indices.Length; i += 3)
            {
                int a = cut.Indices[i + 2];
                if (cut[a].Surface != 3) continue;
                for (int j = 0; j < 3; ++j)
                {
                    int b = cut.Indices[i + j];
                    float span = Vector3.Distance(cut[a].At, cut[b].At);
                    Require(Vector3.Distance(uv[a], uv[b]) <= 7 * span + 0.001f, "hair grain crossed a seam");
                    a = b;
                }
            }
        }

        static void CheckFaceAnatomy()
        {
            int narrow = int.MaxValue, wide = 0;
            for (ulong id = 0; id < 32; ++id)
            {
                var shape = BodyShape.Resident(id, id % 2 == 0 ? 1.49f : 1.92f);
                var cloth = Wardrobe.For(id, 47, id % 3 == 0 ? 75 : 18, Rules.Unit(id, 3), (Trade)(id % 6));
                var cut = new Outfit(shape, cloth);
                CheckHairGrain(cut);
                for (int side = -1; side <= 1; side += 2)
                {
                    var left = EyeOpening(cut, side, -0.4f, 0);
                    var right = EyeOpening(cut, side, 0.4f, 0);
                    var half = EyeOpening(cut, side, 0, 0.5f);
                    int sealedArea = EyeOpening(cut, side, 0, 1).Wet + EyeOpening(cut, side, 0.4f * side, 1, 0.3f).Wet +
                                     EyeOpening(cut, side, -0.4f * side, 1, -0.3f).Wet;
                    int open = Math.Min(left.Wet, right.Wet);
                    narrow = Math.Min(narrow, open);
                    wide = Math.Max(wide, Math.Max(left.Wet, right.Wet));
                    Require(sealedArea == 0 && half.Wet > 0 && half.Wet < open * 0.8f,
                            $"wet closed lid or stalled blink on {id}/{side}, wet samples {sealedArea}/{half.Wet}/{open}");
                    Require(right.Center - left.Center > 10 && Math.Min(right.Iris, left.Iris) > 160 &&
                            Math.Min(right.Wet - right.Iris, left.Wet - left.Iris) > 80, "gaze lost in the socket");
                }
            }
            Console.WriteLine($"64 moving eyelids, {narrow}–{wide} open corneal samples, zero at full blink");
        }
    }
}
