using System;
using System.Numerics;
using Labyrinth.Contracts;

namespace Labyrinth.Motion
{
    internal static class Fingers
    {
        // How far each hand has closed, and how far it has opened to reach a rail.
        public static float Tension(in BodyPose pose) => Rules.Ease(pose.Grip * 4);

        public static float Opening(in BodyPose pose) => pose.RailForward.Squared < 0.5f ? 0 :
            MathF.Min(Rules.Ease(pose.Grip * 2), 3 * MathF.Sqrt(MathF.Max(0, 1 - pose.Grip)));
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
            if (pose.Line.Active)
            {
                var axis = pose.Line.Eye(pose) - arm.Hand;
                if (axis.LengthSquared() > .0001f)
                {
                    PalmForward = Vector3.Normalize(axis);
                    var normal = MathF.Abs(PalmForward.Y) < .95f ? Vector3.UnitY : across;
                    PalmUp = Vector3.Normalize(Vector3.Cross(PalmForward, normal)) * (right ? 1 : -1);
                }
                return;
            }
            if (right && pose.SpearAxis.LengthSquared() > 0.5f)
            {
                // The shaft follows the closed hand's thumb axis. A sideways
                // fist keeps the knuckles clear of an extended forearm.
                PalmForward = pose.SpearAxis;
                var outwards = MathF.Abs(Vector3.Dot(across, PalmForward)) < 0.99f ? across : Vector3.UnitY;
                PalmUp = Vector3.Normalize(outwards - PalmForward * Vector3.Dot(outwards, PalmForward));
                return;
            }
            if (!right && pose.Lantern.Hold > pose.Grip)
            {
                // The ring lies across the fingers, palm down and thumb inward.
                var inward = across - Up * Vector3.Dot(across, Up);
                if (inward.LengthSquared() > 0.0001f) PalmForward = Vector3.Normalize(inward);
                return;
            }
            if (pose.Grip <= 0.0001f) return;
            var rung = right ? pose.RightRung : pose.LeftRung;
            if (rung.LengthSquared() > .5f)
            {
                PalmForward = rung;
                var wrist = Up - rung * Vector3.Dot(Up, rung);
                if (wrist.LengthSquared() > .0001f) PalmUp = Vector3.Normalize(wrist);
                return;
            }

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
}
