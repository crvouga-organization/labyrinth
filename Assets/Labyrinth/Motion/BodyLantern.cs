using System;
using System.Numerics;
using Labyrinth.Contracts;
using static Labyrinth.Contracts.Rules;

namespace Labyrinth.Motion
{
    // A lantern as somebody carries it: by the ring, with all the rest hanging
    // from there. Whoever draws it and whatever it lights take both from here.
    public struct LanternPose
    {
        // From the top of the ring to the flame and to the foot, and half the
        // width of the foot. Fittings.HandLamp is cut to these.
        public const float Flame = .23f, Foot = .33f, Wide = .076f;
        public bool Carried;
        public Vector3 Ring, Down;      // the top of the ring, and the way the foot hangs from it
        public float Yaw;               // the way the bearer faces, with the ring across it
        public float Hold;              // 1 with the left hand closed on the ring

        public Matrix4x4 Place
        {
            get
            {
                var up = -Down;
                var across = BodyMotion.XYZ(Point.Forward(Yaw).Right);
                across -= up * Vector3.Dot(across, up);
                if (across.LengthSquared() < .01f)
                {
                    across = BodyMotion.XYZ(Point.Forward(Yaw));
                    across -= up * Vector3.Dot(across, up);
                }
                across = Vector3.Normalize(across);
                var ahead = Vector3.Cross(across, up);
                return new Matrix4x4(across.X, across.Y, across.Z, 0, up.X, up.Y, up.Z, 0,
                                     ahead.X, ahead.Y, ahead.Z, 0, Ring.X, Ring.Y, Ring.Z, 1);
            }
        }
    }

    public sealed partial class BodyMotion
    {
        // A fist in a ring turns easily, and the air hardly holds a lamp back.
        const float Ringed = 5.2f, Aired = .25f, Weight = 9.81f;

        readonly float girth;           // from the middle of the hips to the side, dressed
        float lantern;                  // 1 with the arm up
        bool hung;
        Vector3 ring, hang, swinging;   // the ring, the way the foot hangs, and the flame's metres a second
        Vector3 steady;                 // where the chest is over the feet, without the last few steps

        // The elbow bent as little as a weight lets it, and the fist beside
        // the hip and a little ahead, where the lamp hangs clear of the thigh. The shoulders turn
        // and lurch with every step, and whoever carries a light lets the arm
        // take up most of that.
        Vector3 Lifted(in BodyPose pose, float pace)
        {
            var ahead = Point.Forward(shoulderYaw);
            return Vector3.Lerp(pose.Chest, XYZ(lastPosition) + steady, .7f) + XYZ(ahead * (.14f + .05f * pace) - ahead.Right * .17f, .003f * breathing - .325f + .03f * pace) * shape.Height;
        }

        // Beside somebody on one knee it stands on the ground.
        Vector3 Stood(in BodyPose pose, Vector3 across, Point ahead)
        {
            var at = XYZ(lastPosition + ahead * (.16f * shape.Height)) + across * (.17f * shape.Height);
            at.Y = pose.LeftFoot.Sole.Y + LanternPose.Foot + .006f;
            return at;
        }

        // Where the ring is, and what hangs from it as the ring is carried,
        // jerked, dropped and laid down.
        void Hang(ref BodyPose pose, in BodyInput input, float dt)
        {
            if (lantern <= 0 || input.Life == Condition.Dead) { hung = false; return; }
            float h = shape.Height, both = Ease(pose.Grip * 2);
            var facing = Point.Forward(pose.HipYaw);
            var outward = -XYZ(facing.Right);
            // With both hands on the Tideglass it hangs at the belt, and leans on the hip.
            var belt = pose.Pelvis + outward * (girth + .035f) + Vector3.UnitY * (.045f * h);
            float most = .06f - .31f * both;
            var top = Vector3.Lerp(pose.LeftArm.Hand, belt, both);
            bool rolls = pose.Tumble.LengthSquared() > 0;
            if (rolls)
            {
                float turn = pose.Tumble.Length();
                top = pose.TumbleAbout + Vector3.Transform(top - pose.TumbleAbout, Quaternion.CreateFromAxisAngle(pose.Tumble / turn, turn));
            }
            if (!hung) { hung = true; ring = top; hang = -Vector3.UnitY; swinging = default; }
            var from = ring;
            ring = top;
            int steps = Math.Max(1, (int)MathF.Ceiling(dt / .01f));
            float slice = dt / steps;
            var pace = dt > 0 ? (top - from) / dt : default;
            for (int i = 1; i <= steps; i++)
            {
                var root = Vector3.Lerp(from, top, i / (float)steps);
                var flame = root - pace * slice + hang * LanternPose.Flame;
                if (slice > 0) swinging += (-Vector3.UnitY * Weight - (swinging - pace) * Ringed - swinging * Aired) * slice;
                hang = Vector3.Normalize(flame + swinging * slice - root);
                // It does not swing in through the leg.
                float inward = -Vector3.Dot(hang, outward);
                if (!rolls && pose.Recline <= 0 && inward > most) hang = Vector3.Normalize(hang + outward * (inward - most));
                bool lies = Laid(root, input, outward, XYZ(facing));
                if (slice > 0) swinging = (root + hang * LanternPose.Flame - flame) / slice * (lies ? .8f : 1);
            }
            pose.Lantern = new LanternPose
            {
                Carried = true, Ring = top, Down = hang, Yaw = pose.HipYaw + Delta(pose.ChestYaw - pose.HipYaw) * (1 - both),
                Hold = Ease(lantern) * (1 - both)
            };
        }

        // A lamp whose ring is nearer the ground than it is tall leans, and in
        // the end lies on its rim, away from whoever dropped it.
        bool Laid(Vector3 root, in BodyInput input, Vector3 outward, Vector3 forward)
        {
            var foot = root + hang * LanternPose.Foot;
            float ground = input.Bottom + Clamp(input.Left.Height(new Point(foot.X, foot.Z)) - input.Bottom, -.2f, .2f);
            float high = root.Y - ground;
            if (high >= LanternPose.Foot) return false;
            const float Long = .3387f, Rim = .2264f; // from the ring to the rim of the foot, and the angle there
            float lean = Rim + MathF.Acos(Clamp(high / Long, 0, 1));
            lean *= Ease((LanternPose.Foot - high) / .06f);
            if (-hang.Y <= MathF.Cos(lean)) return false;
            var flat = new Vector3(hang.X, 0, hang.Z);
            var aside = (outward + forward) * .7071f;
            if (flat.LengthSquared() < 1e-6f || Vector3.Dot(Vector3.Normalize(flat), aside) < .5f) flat += aside * .15f;
            hang = Vector3.Normalize(flat) * MathF.Sin(lean) - Vector3.UnitY * MathF.Cos(lean);
            return true;
        }
    }
}
