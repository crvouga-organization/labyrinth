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

        static bool Shoulder(Bone joint) => joint == Bone.Chest || joint == Bone.ArmL || joint == Bone.ArmR;

        // Keep the back of each fastener flush with its supporting cloth
        // or leather, including the tilted part of the jacket opening.
        static void CheckButtons(Tailor cut, Garment garment)
        {
            int sewn = 0;
            foreach (var metal in cut.Vertices)
            {
                if (metal.Joint != Bone.Chest || metal.Kind != 2) continue;
                foreach (var panel in cut.Vertices)
                {
                    if (panel.Joint != metal.Joint || panel.Kind == 2 || panel.At != metal.At) continue;
                    Require(Vector3.Dot(metal.Normal, panel.Normal) < -0.999f, "tilted button base");
                    sewn++;
                    break;
                }
            }
            int expected = garment == Garment.Jacket ? 4 : garment == Garment.Vest ? 3 : 1;
            Require(sewn == expected, "fastener adrift");
        }

        // At the midpoint of a linear blend, an untwisted tube loses only
        // the cosine of half the bend angle in cross-sectional area.
        static void CheckElbowArea(ArmPose arm, Forearm wrist)
        {
            var upper = Vector3.Normalize(arm.Shoulder - arm.Elbow);
            var front = (wrist.UpperForward + wrist.SleeveForward) * 0.5f;
            var right = (Vector3.Cross(upper, wrist.UpperForward) +
                         Vector3.Cross(wrist.Up, wrist.SleeveForward)) * 0.5f;
            float bend = (upper + wrist.Up).Length() * 0.5f;
            float area = Vector3.Cross(right, front).Length();
            Require(MathF.Abs(area - bend) < 0.0001f && area > 0.10f, "elbow twisted shut");
        }

        // Each edge in the shoulder gusset must meet its counterpart in
        // the adjacent panel, with the exact same vertex and reverse winding.
        static void CheckArmholes(Tailor cut, List<(int A, int B, int C)> shoulders)
        {
            var edges = new Dictionary<(int, int), int>();
            int left = 0, right = 0;
            foreach (var (a, b, c) in shoulders)
            {
                Bone arm = cut.Vertices[a].Joint == Bone.Chest ? cut.Vertices[b].Joint : cut.Vertices[a].Joint;
                if (arm == Bone.ArmL) left++;
                if (arm == Bone.ArmR) right++;
                edges[(b, a)] = edges[(c, b)] = edges[(a, c)] = 0;
            }
            Require(left >= 16 && right == left, "missing shoulder opening");
            for (int i = 0; i < cut.Indices.Count; i += 3)
            for (int j = 0; j < 3; ++j)
            {
                var edge = (cut.Indices[i + j], cut.Indices[i + (j + 1) % 3]);
                if (edges.ContainsKey(edge)) ++edges[edge];
            }
            foreach (int n in edges.Values) Require(n == 1, "open or doubled sleeve edge");
        }

        // Exercise both sides of each join through walking, turning and a
        // greeting, using the player's actual local-to-bind-space offsets.
        static float CheckBends(BodyShape shape, Tailor cut, List<(int A, int B, int C)> joins,
                                List<(int A, int B, int C)> shoulders, ref float longestShoulder)
        {
            CheckArmholes(cut, shoulders);
            int coverage = 0;
            var saddle = new Dictionary<Vector3, int>();
            foreach (var v in cut.Vertices)
            {
                if (v.Joint == Bone.Pelvis && v.At.X == 0)
                    saddle[v.At] = saddle.GetValueOrDefault(v.At) + 1;
                float share = SkinBinding.Share(shape, v.Joint, v.At, false, out var other);
                float limit = Shoulder(v.Joint) ? 0.75f : v.Joint == Bone.Mouth ? 1f : 0.5f;
                Require(share >= 0 && share <= limit, "invalid cloth skinning weight");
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
            var seams = new List<(int A, int B, int C)>(joins);
            seams.AddRange(shoulders);
            foreach (var (a, b, c) in seams)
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
            for (int tick = 0; tick < 65; ++tick)
            {
                float yaw = 0.93f * Rules.Ease((tick - 15) / 26f);
                var walk = new Point(0, 1.62f);
                var at = walk * (Math.Clamp(tick - 12, 0, 32) / 30f);
                var velocity = tick < 12 || tick >= 45 ? default : walk;
                var input = new BodyInput(at, 0, yaw, velocity, default, default) { Speaking = tick < 9 ? 1 : 0 };
                if (tick >= 45)
                {
                    var forward = Point.Forward(yaw);
                    input.LoadKg = Harbor.CargoKg;
                    input.Handles = Handholds.Tideglass(at + forward * 0.89f + forward.Right * 0.19f,
                                                        Harbor.GripHeight, yaw);
                }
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
                    CheckElbowArea(hand, sleeve);
                    var hip = BodyMotion.XYZ(Point.Forward(p.HipYaw));
                    Place(arm, hand.Shoulder, hand.Shoulder - hand.Elbow, sleeve.UpperForward);
                    Place(arm + 1, hand.Elbow, sleeve.Up, sleeve.SleeveForward);
                    Place(thigh, foot.Hip, foot.Hip - foot.Knee, hip);
                    Place(thigh + 1, foot.Knee, foot.Knee - foot.Ankle, hip);
                }
                Side(Bone.ArmL, Bone.ThighL, p.LeftArm, p.LeftFoot);
                Side(Bone.ArmR, Bone.ThighR, p.RightArm, p.RightFoot);
                Place(Bone.Chest, p.Chest, p.Chest - p.Pelvis, BodyMotion.XYZ(Point.Forward(p.ChestYaw)));
                Vector3 At(int i, bool yoke)
                {
                    var v = cut.Vertices[i];
                    float weight = SkinBinding.Share(shape, v.Joint, v.At, false, out var other);
                    if (yoke)
                        Require(Shoulder(other), "shoulder attached to the wrong joint");
                    else
                        Require(weight > 0 && Bend(other) == Bend(v.Joint) && other != v.Joint,
                                "elbow or knee attached to the wrong panel");
                    var position = v.At + SkinBinding.Origin(shape, v.Joint) - SkinBinding.Origin(shape, other);
                    return Vector3.Lerp(Vector3.Transform(v.At, joints[(int)v.Joint]),
                                        Vector3.Transform(position, joints[(int)other]), weight);
                }
                foreach (var (a, b, c) in seams)
                {
                    bool yoke = Shoulder(cut.Vertices[a].Joint) && Shoulder(cut.Vertices[b].Joint) &&
                                Shoulder(cut.Vertices[c].Joint);
                    coverage |= Bend(cut.Vertices[a].Joint);
                    var u = At(a, yoke); var v = At(b, yoke); var w = At(c, yoke);
                    Require(Vector3.Cross(v - u, w - u).LengthSquared() > 1e-16f, "collapsed cloth seam");
                    float edge = MathF.Max(Vector3.Distance(u, v), Vector3.Distance(u, w));
                    edge = MathF.Max(edge, Vector3.Distance(v, w));
                    if (yoke) longestShoulder = MathF.Max(longestShoulder, edge);
                    else longest = MathF.Max(longest, edge);
                }
            }
            Require(longestShoulder < 0.10f * shape.Height, "stretched sleeve cap");
            Require(coverage == 15 && longest < 0.070f * shape.Height, "broken or stretched elbow or knee");
            return longest;
        }
    }
}
