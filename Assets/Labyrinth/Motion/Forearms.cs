using System;
using System.Numerics;
using Labyrinth.Contracts;

namespace Labyrinth.Motion
{
    // Unroll the fingers away from the tube as the palm approaches. The
    // closed pose is the original skin. A half-curled shape keeps the tips
    // moving around the rail instead of taking a chord through its centre.
    internal static class Fingers
    {
        // A resting hand hangs below the wrist. Bend the fingers through
        // a smaller arc of the same length, with the thumb opening off-axis.
        // Both grip and relaxation therefore use the same knuckle and nail.
        public static void Relax(in Tailor.Sample p, float height, out Vector3 offset, out Vector3 normal)
        {
            offset = normal = default;
            if (p.Joint != Bone.HandL && p.Joint != Bone.HandR) return;
            float side = p.Joint == Bone.HandL ? -1 : 1;
            float z = p.At.Z, y = p.At.Y + Harbor.RailRadius;
            y = MathF.Sqrt(y * y + z * z) - Harbor.RailRadius;
            float angle = MathF.Atan2(p.At.X * side, y);
            if (angle < -2.2f) angle += MathF.PI * 2;
            const float root = 0.31f;
            float arc = MathF.Abs(angle) - root;
            if (arc <= 0) return;
            bool thumb = angle < 0;
            float span = thumb ? Tailor.Thumb : Tailor.Finger;
            float radius = Harbor.RailThickness + height * span;
            float radial = MathF.Sqrt(y * y + p.At.X * p.At.X) - radius;
            float baseAngle = thumb ? 1.25f : 1.05f;
            float curvature = thumb ? 0.64f : 0.55f - 0.07f * z / (height * 0.02f);
            float bent = baseAngle + curvature * arc * (thumb ? 1 : 0.79f);
            float x = radius * (MathF.Sin(root) + (MathF.Sin(bent) - MathF.Sin(baseAngle)) / curvature);
            y = radius * (MathF.Cos(root) + (MathF.Cos(bent) - MathF.Cos(baseAngle)) / curvature);
            float s = thumb ? -side : side;
            var at = new Vector3(s * (x + radial * MathF.Sin(bent)), y + radial * MathF.Cos(bent),
                z + (thumb ? height * 0.012f : z * 0.06f) * Rules.Ease(arc * 0.69f));
            float amount = Rules.Ease(arc / 0.92f);
            offset = (at - p.At) * amount;
            var rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, (angle * side - bent * s) * amount);
            normal = Vector3.Transform(p.Normal, rotation) - p.Normal;
        }

        public static float Tension(in BodyPose pose) => Rules.Ease(pose.Grip * 4);

        public static float Opening(in BodyPose pose) => pose.RailForward.Squared < 0.5f ? 0 :
            MathF.Min(Rules.Ease(pose.Grip * 2), 3 * MathF.Sqrt(MathF.Max(0, 1 - pose.Grip)));

        public static void Uncurl(in Tailor.Sample p, float height, bool straight,
                                  out Vector3 offset, out Vector3 normal)
        {
            offset = normal = default;
            if (p.Joint != Bone.HandL && p.Joint != Bone.HandR) return;
            float side = p.Joint == Bone.HandL ? -1 : 1;
            float z = p.At.Z;
            float y = p.At.Y + Harbor.RailRadius;
            y = MathF.Sqrt(y * y + z * z) - Harbor.RailRadius;
            float angle = MathF.Atan2(side * p.At.X, y);
            // The longest finger wraps past pi. The thumb ends before the
            // gap on the underside of the tube.
            if (angle < -2.2f) angle += 2 * MathF.PI;
            const float root = 0.35f;
            float arc = MathF.Abs(angle) - root;
            if (arc <= 0) return;

            float sign = side * MathF.Sign(angle);
            float r = Harbor.RailThickness + height * (angle < 0 ? Tailor.Thumb : Tailor.Finger);
            float radius = MathF.Sqrt(p.At.X * p.At.X + y * y);
            float bend = straight ? root : root + arc * 0.5f;
            float x = MathF.Sin(root), up = MathF.Cos(root);
            // Preserve the length of the centreline as its curvature halves,
            // then extend it along the tangent at the first knuckle.
            float dx = straight ? arc * up : 2 * (MathF.Sin(bend) - x);
            float dy = straight ? -arc * x : 2 * (MathF.Cos(bend) - up);
            x = r * (x + dx) + (radius - r) * MathF.Sin(bend);
            y = r * (up + dy) + (radius - r) * MathF.Cos(bend) + Harbor.RailRadius;
            offset = new Vector3(sign * x, MathF.Sqrt(y * y - z * z) - Harbor.RailRadius, z) - p.At;
            float turn = angle * side - bend * sign;
            normal = Vector3.Transform(p.Normal, Quaternion.CreateFromAxisAngle(Vector3.UnitZ, turn)) - p.Normal;
        }
    }

    // The sleeve follows the forearm. The wrist can turn about the solved
    // grip centre so the knuckles follow the tangent of the bronze tube.
    internal readonly struct Forearm
    {
        public readonly Vector3 Up, Forward, PalmUp, PalmForward;
        public readonly Vector3 UpperForward, SleeveForward;
        public Vector3 Right => Vector3.Cross(Up, Forward);

        // Minimal rotation between unit tangents. For a perpendicular
        // direction this is a reflection in their bisecting plane. Keep
        // twists of the gripping hand out of the cloth at the elbow.
        internal static Vector3 Transport(Vector3 from, Vector3 to, Vector3 forward)
        {
            var midway = from + to;
            float length = midway.LengthSquared();
            if (length < 1e-8f) return forward;
            return forward - midway * (2 * Vector3.Dot(forward, midway) / length);
        }

        public Forearm(in BodyPose pose, bool right)
        {
            var arm = right ? pose.RightArm : pose.LeftArm;
            Up = Vector3.Normalize(arm.Elbow - arm.Hand);
            // Facing along an outstretched arm is singular. Start from the
            // chest's lateral axis so the thumb stays up as the elbow opens.
            var across = BodyMotion.XYZ(Point.Forward(pose.ChestYaw).Right);
            var upper = Vector3.Normalize(arm.Shoulder - arm.Elbow);
            var facing = Vector3.Cross(across, upper);
            if (facing.LengthSquared() < 0.0001f) facing = Vector3.Cross(Vector3.UnitY, upper);
            UpperForward = Vector3.Normalize(facing);
            SleeveForward = Transport(upper, Up, UpperForward);
            var free = Vector3.Cross(across, Up);
            if (free.LengthSquared() < 0.0001f) free = Vector3.Cross(Vector3.UnitY, Up);
            PalmUp = Up;
            PalmForward = Forward = Vector3.Normalize(free);
            if (right && pose.SpearAxis.LengthSquared() > 0.5f)
            {
                // The shaft follows the closed hand's thumb axis. A sideways
                // fist keeps the knuckles clear of an extended forearm.
                PalmForward = pose.SpearAxis;
                var outwards = MathF.Abs(Vector3.Dot(across, PalmForward)) < 0.99f ? across : Vector3.UnitY;
                PalmUp = Vector3.Normalize(outwards - PalmForward * Vector3.Dot(outwards, PalmForward));
                return;
            }
            if (pose.Grip <= 0.0001f) return;

            // Local +Z points toward the thumb. The tube runs along that
            // axis, with the palm facing inward and four fingers over it.
            int side = right ? 1 : -1;
            var outward = BodyMotion.XYZ(Harbor.RailOffset(pose.RailForward, side).Unit);
            bool rail = outward.LengthSquared() > 0.5f;
            var span = rail ? Vector3.Cross(Vector3.UnitY, outward) * side :
                (right ? pose.LeftArm.Hand : pose.RightArm.Hand) - arm.Hand;
            float x = Vector3.Dot(span, Vector3.Cross(Up, Forward));
            float z = Vector3.Dot(span, Forward);
            if (x * x + z * z >= 0.000001f)
            {
                float twist = pose.Grip * MathF.Atan2(x, z);
                Forward = Forward * MathF.Cos(twist) + Vector3.Cross(Up, Forward) * MathF.Sin(twist);
            }
            PalmForward = Forward;
            if (!rail) return;
            var palm = Vector3.Lerp(Up, outward, pose.Grip);
            var along = Vector3.Lerp(Forward, span, pose.Grip);
            var knuckles = Vector3.Cross(palm, along);
            if (knuckles.LengthSquared() < 0.00001f) return;
            PalmUp = Vector3.Normalize(palm);
            PalmForward = Vector3.Cross(Vector3.Normalize(knuckles), PalmUp);
        }
    }

    // Build once when a crew skin is bound. Keep the original vertex, material,
    // winding and joint. The upper sleeves join the elbows to the shoulders
    // when the player looks down. Neck, head and torso stay out of the view.
    internal sealed class ArmPanels
    {
        public readonly int[] Source, Indices;
        public readonly float CapRadius;
        readonly bool[] cutEdge;

        public ArmPanels(Outfit cut)
        {
            var map = new int[cut.Count];
            int count = 0;
            for (int i = 0; i < map.Length; ++i)
            {
                var v = cut[i];
                var bone = v.Joint;
                if ((bone == Bone.ArmL || bone == Bone.ArmR) && v.At.Y >= 0)
                    CapRadius = MathF.Max(CapRadius, v.At.Length());
                if (bone == Bone.ArmL || bone == Bone.SleeveL || bone == Bone.HandL ||
                    bone == Bone.ArmR || bone == Bone.SleeveR || bone == Bone.HandR)
                    map[i] = ++count;
            }
            Source = new int[count];
            cutEdge = new bool[count];
            for (int i = 0; i < map.Length; ++i)
                if (map[i] > 0) Source[map[i] - 1] = i;

            var faces = cut.Indices;
            bool Included(int i) => map[faces[i]] > 0 && map[faces[i + 1]] > 0 && map[faces[i + 2]] > 0;
            count = 0;
            for (int i = 0; i < faces.Length; i += 3)
            {
                if (Included(i)) count += 3;
                else
                {
                    // Bound the actual cut edge. The bottom of a set-in
                    // sleeve is lower than the top of the shoulder.
                    for (int j = i; j < i + 3; ++j)
                    {
                        int local = map[faces[j]] - 1;
                        if (local < 0) continue;
                        cutEdge[local] = true;
                        CapRadius = MathF.Max(CapRadius, cut[faces[j]].At.Length());
                    }
                }
            }
            Indices = new int[count];
            int at = 0;
            for (int i = 0; i < faces.Length; i += 3)
            {
                if (!Included(i)) continue;
                for (int k = 0; k < 3; ++k) Indices[at++] = map[faces[i + k]] - 1;
            }
        }

        public static bool Visible(bool firstPerson, Condition life) => firstPerson && life == Condition.Awake;

        // The underarm seam sits below the shoulder pivot. Extending the
        // upper arm towards the bottom of the screen would also scale that
        // inset back into view. Finish just the local cut at the pivot.
        public Vector3 Local(int panel, Vector3 at)
        {
            if (cutEdge[panel]) at.Y = MathF.Max(0, at.Y);
            return at;
        }

        // The eye stays on the player's support as the hips and head pitch
        // forward. Swing only the local upper sleeve around the real elbow
        // until its entire shoulder seam is below the bottom clipping plane.
        public static Vector3 Seam(in ArmPose arm, Vector3 eye, Vector3 inward, float radius)
        {
            float excess = Vector3.Dot(arm.Shoulder - eye, inward) + radius + 0.001f;
            if (excess <= 0) return arm.Shoulder;
            var axis = arm.Shoulder - arm.Elbow;
            float height = Vector3.Dot(axis, inward);
            var tangent = axis - inward * height;
            height -= excess;
            float span2 = axis.LengthSquared() - height * height;
            // A wide, steep downward look can put the elbow more than one
            // sleeve length inside the view. Extend only to the nearest seam.
            var edge = arm.Elbow + inward * height;
            if (span2 <= 0) return edge;
            if (tangent.LengthSquared() < 1e-8f)
                tangent = Vector3.Cross(inward, MathF.Abs(inward.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX);
            return edge + tangent * MathF.Sqrt(span2 / tangent.LengthSquared());
        }
    }
}
