using System;
using System.Collections.Generic;
using System.Numerics;
using Labyrinth.Contracts;
using Labyrinth.Motion;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        static int Bend(Bone joint) => joint switch
        {
            Bone.ArmL or Bone.SleeveL => 1, Bone.ArmR or Bone.SleeveR => 2,
            Bone.ThighL or Bone.ShinL => 4, Bone.ThighR or Bone.ShinR => 8, _ => 0
        };

        // Exercise both sides of each join through walking, turning and a
        // greeting, using the player's actual local-to-bind-space offsets.
        static float CheckBends(BodyShape shape, Tailor cut, List<(int A, int B, int C)> joins)
        {
            int coverage = 0;
            var saddle = new Dictionary<Vector3, int>();
            foreach (var v in cut.Vertices)
            {
                if (v.Joint == Bone.Pelvis && v.At.X == 0)
                    saddle[v.At] = saddle.GetValueOrDefault(v.At) + 1;
                float share = SkinBinding.Share(shape, v.Joint, v.At, false, out var other);
                Require(share >= 0 && share <= (v.Joint == Bone.Mouth ? 1f : 0.5f), "invalid cloth skinning weight");
                if (v.Joint == Bone.HandL || v.Joint == Bone.HandR ||
                    v.Joint == Bone.BootL || v.Joint == Bone.BootR)
                    Require(share == 0 && SkinBinding.Origin(shape, v.Joint) == Vector3.Zero,
                            "cloth fitting pulled a contact away from its joint");
                if ((v.Joint == Bone.ArmL || v.Joint == Bone.ArmR) && v.At.Y > 0)
                    Require(share > 0 && other == Bone.Chest &&
                            SkinBinding.Share(shape, v.Joint, v.At, true, out _) == 0,
                            "the fitted shoulder defeated the local camera seam");
            }
            Require(saddle.Count >= 8, "missing centre seam");
            foreach (int copies in saddle.Values) Require(copies == 2, "trouser panels split at centre");
            foreach (var (a, b, c) in joins)
            {
                void Seam(int i, int j)
                {
                    var u = cut.Vertices[i]; var v = cut.Vertices[j];
                    var p = u.At + SkinBinding.Origin(shape, u.Joint);
                    var q = v.At + SkinBinding.Origin(shape, v.Joint);
                    // An oblique cloth projection can stretch an edge but
                    // cannot restart the weave at a change of bone.
                    Require(Vector3.Distance(u.Texture(shape), v.Texture(shape)) <=
                            1.25f * Vector3.Distance(p, q), "elbow or knee weave discontinuity");
                }
                Seam(a, b); Seam(b, c); Seam(c, a);
            }
            var motion = new BodyMotion(shape);
            var joints = new Matrix4x4[(int)Bone.Count];
            float longest = 0;
            for (int tick = 0; tick < 45; ++tick)
            {
                float yaw = 0.93f * Rules.Ease((tick - 15) / 26f);
                var velocity = tick < 12 ? default : new Point(0, 1.62f);
                var input = new BodyInput(velocity * (Math.Max(0, tick - 12) / 30f), 0, yaw,
                                          velocity, default, default) { Speaking = tick < 9 ? 1 : 0 };
                var p = motion.Step(input, 1f / 30);
                void Place(Bone joint, Vector3 at, Vector3 axis, Vector3 forward)
                {
                    var y = Vector3.Normalize(axis);
                    var x = Vector3.Normalize(Vector3.Cross(y, forward));
                    var z = Vector3.Cross(x, y);
                    joints[(int)joint] = new Matrix4x4(x.X, x.Y, x.Z, 0, y.X, y.Y, y.Z, 0,
                                                        z.X, z.Y, z.Z, 0, at.X, at.Y, at.Z, 1);
                }
                void Side(Bone arm, Bone thigh, ArmPose hand, FootPose foot)
                {
                    var sleeve = new Forearm(p, arm == Bone.ArmR);
                    var hip = BodyMotion.XYZ(Point.Forward(p.HipYaw));
                    Place(arm, hand.Shoulder, hand.Shoulder - hand.Elbow, BodyMotion.XYZ(Point.Forward(p.ChestYaw)));
                    Place(arm + 1, hand.Elbow, sleeve.Up, sleeve.Forward);
                    Place(thigh, foot.Hip, foot.Hip - foot.Knee, hip);
                    Place(thigh + 1, foot.Knee, foot.Knee - foot.Ankle, hip);
                }
                Side(Bone.ArmL, Bone.ThighL, p.LeftArm, p.LeftFoot);
                Side(Bone.ArmR, Bone.ThighR, p.RightArm, p.RightFoot);
                Vector3 At(int i)
                {
                    var v = cut.Vertices[i];
                    float weight = SkinBinding.Share(shape, v.Joint, v.At, false, out var other);
                    Require(weight > 0 && Bend(other) == Bend(v.Joint) && other != v.Joint,
                            "elbow or knee attached to the wrong panel");
                    var position = v.At + SkinBinding.Origin(shape, v.Joint) - SkinBinding.Origin(shape, other);
                    return Vector3.Lerp(Vector3.Transform(v.At, joints[(int)v.Joint]),
                                        Vector3.Transform(position, joints[(int)other]), weight);
                }
                foreach (var (a, b, c) in joins)
                {
                    coverage |= Bend(cut.Vertices[a].Joint);
                    var u = At(a); var v = At(b); var w = At(c);
                    Require(Vector3.Cross(v - u, w - u).LengthSquared() > 1e-16f, "collapsed elbow or knee");
                    float edge = MathF.Max(Vector3.Distance(u, v), Vector3.Distance(u, w));
                    longest = MathF.Max(longest, MathF.Max(edge, Vector3.Distance(v, w)));
                }
            }
            Require(coverage == 15 && longest < 0.070f * shape.Height, "broken or stretched elbow or knee");
            return longest;
        }
    }
}
