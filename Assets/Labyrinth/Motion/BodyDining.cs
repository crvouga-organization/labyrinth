using System;
using System.Numerics;
using Labyrinth.Contracts;
using static Labyrinth.Contracts.Rules;

namespace Labyrinth.Motion
{
    public sealed partial class BodyMotion
    {
        // The cup travels on the room's stroke. The same hand reaches
        // back to the handle after each pause, even after a late join.
        readonly Vector3 lips;
        static float Around(float t, float start, float duration) =>
            Ease((MathF.Min(t, 1 - t) - start) / duration);

        public static void AtTable(ref BodyInput input, in DiningPlace place, Point gaze, float phase)
        {
            input.Dining = place;
            input.Stint = Stint.Sit;
            input.Sip = phase;
            var setting = new TableSetting(place, input.Bottom);
            float carry = Around(phase, .16f, .25f);
            float reach = Around(phase, 0, .12f);
            if (phase > .71f && (gaze - place.Seat).Unit.Dot(place.Facing) < .95f)
                reach *= Ease((.84f - phase) / .13f);
            Point at = setting.Cup - place.Seat;
            input.Gaze = (gaze - place.Seat) * (1 - reach) + at * reach;
            input.Gaze = input.Gaze * (1 - carry) + place.Facing * carry;
            input.Pitch = -.77f * reach + .89f * carry + .14f * Around(phase, .43f, .05f);
        }

        Vector3 Mouth(in BodyPose pose)
        {
            float angle = pose.HeadPitch;
            Vector3 facing = XYZ(Point.Forward(pose.HeadYaw));
            return pose.Head + Vector3.UnitY * (lips.Y * MathF.Cos(angle) + lips.Z * MathF.Sin(angle)) +
                   facing * (lips.Z * MathF.Cos(angle) - lips.Y * MathF.Sin(angle) + .008f);
        }

        BodyTool Beaker(in BodyInput input, in BodyPose pose)
        {
            var place = input.Dining;
            var setting = new TableSetting(place, input.Bottom);
            var up = Vector3.UnitY;
            var front = XYZ(place.Facing);
            float t = input.Sip;
            float carry = Around(t, .17f, .249f);
            float tilt = Around(t, .417f, .068f) * .78f;
            var axis = up * MathF.Cos(tilt) - front * MathF.Sin(tilt);
            var side = front * MathF.Cos(tilt) + up * MathF.Sin(tilt);
            var from = XYZ(setting.Cup, setting.Level + TableSetting.HalfCup);
            var to = Mouth(pose) + side * .039f - axis * TableSetting.HalfCup;
            var centre = Vector3.Lerp(from, to, carry) + front * (.43f * carry * (1 - carry));
            return new BodyTool
            {
                At = centre, Axis = axis, Hand = setting.Hand, Hold = Around(t, .09f, .066f),
                Handle = -XYZ(setting.Inward) * MathF.Cos(MathF.PI * carry) - side * MathF.Sin(MathF.PI * carry), Lift = carry, Reach = Around(t, 0, .135f)
            };
        }

        static void Grasp(in BodyTool cup, ref Vector3 hand)
        {
            var handle = cup.At + cup.Handle * TableSetting.Handle;
            hand = Vector3.Lerp(hand, handle, cup.Reach) + Vector3.UnitY * (.29f * cup.Reach * (1 - cup.Reach));
        }
    }
}
