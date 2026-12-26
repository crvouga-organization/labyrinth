using System;
using System.Numerics;
using Labyrinth.Contracts;
using static Labyrinth.Contracts.Rules;

namespace Labyrinth.Motion
{
    public sealed partial class BodyMotion
    {
        // Work from the near edge of the actual counter in metres. The
        // hand at the far end keeps its cloth over the wood while the
        // free wrist comes up to answer somebody at the table.
        HandWork counter;
        const float ClothGrip = .062f;
        float serving, answering, asking, wipe, press;

        void Bar(in BodyInput input, float dt, bool cut)
        {
            var task = input.Work;
            bool here = task.AtBar && shape.Crew.Height == 0 && input.Life == Condition.Awake &&
                        input.LoadKg == 0 && input.Velocity.Squared == 0 && !input.Handles.Active;
            if (!here && serving == 0) return;
            serving = cut ? (here ? 1 : 0) : Clamp(serving + dt * (here ? 1.92f : -2.04f), 0, 1);
            if (serving == 0 || input.LoadKg > 0 || input.Handles.Active)
            {
                serving = answering = asking = wipe = press = 0;
                return;
            }
            if (!here) return;
            counter = task;
            answering = cut ? (task.LookingUp ? 1 : 0) :
                Clamp(answering + dt * (task.LookingUp ? 3.1f : -2.4f), 0, 1);
            // The voice lifts the open palm once. It can stay open
            // between syllables while the mouth follows each one.
            float call = Clamp(input.Speaking * 2.45f, 0, 1);
            asking += (call - asking) * (cut ? 1 : Follow(call > asking ? 14 : 3.8f, dt));
            if (!task.LookingUp)
            {
                float speed = cut ? 1 : Follow(17, dt);
                wipe += (task.Across - wipe) * speed;
                press += (task.Forward - press) * speed;
            }
        }

        float AtBoard => Ease(serving);

        float FeetAtBoard(float yaw)
        {
            float turn = Delta(counter.Face.Yaw - yaw);
            return yaw + turn * .66f * AtBoard;
        }

        void LeanOnBar(ref float torso, ref Point bend, ref float extension)
        {
            float speaking = Ease(answering);
            Point normal = counter.Face;
            float lean = .078f + .017f * press - .025f * speaking;
            var across = normal.Right * counter.Leading;
            Point toward = normal * lean + across * (.024f * wipe - .019f * speaking);
            bend += (toward - bend) * AtBoard;
            extension += AtBoard * (.278f - MathF.Sqrt(.278f * .278f - toward.Squared));
            float yaw = normal.Yaw;
            torso += Delta(yaw - torso) * AtBoard * (.42f - .14f * speaking);
        }

        void BarHand(int side, in BodyPose pose, ref Vector3 hand, ref Vector3 pole)
        {
            var up = Vector3.UnitY;
            var forward = XYZ(counter.Face);
            var outwards = XYZ(counter.Face.Right) * side;
            var edge = XYZ(counter.Edge, counter.Surface);
            bool wiping = side == counter.Leading;
            var palm = wiping
                ? edge + outwards * (.148f + .103f * wipe) + forward * (.124f + .052f * press) + up * ClothGrip
                : edge + outwards * .184f + forward * .06f + up * .046f;
            float raised = wiping ? 0 : Ease(answering);
            if (raised > 0)
            {
                // Look up over a guest's cup. Lift first, then open
                // the forearm toward the aisle without crossing the keg.
                var open = pose.Chest + (outwards * (.20f + asking * .084f) + forward * (.125f - .052f * asking)
                         - up * (.063f - asking * .092f)) * shape.Height;
                palm = Vector3.Lerp(palm, open, raised);
                palm.Y += MathF.Sin(MathF.PI * raised) * .061f;
            }
            // Lift to clear the edge before reaching out. Reverse
            // that order when returning to the kitchen.
            float height = hand.Y + (palm.Y - hand.Y) * Ease(serving * 1.54f);
            hand = Vector3.Lerp(hand, palm, AtBoard);
            hand.Y = height + MathF.Sin(MathF.PI * serving) * .056f;
            var guide = outwards * .84f - forward * .36f - up * (.32f + .64f * raised);
            pole = Vector3.Lerp(pole, guide, AtBoard);
        }

        void BarCloth(ref BodyPose pose)
        {
            var arm = counter.Leading < 0 ? pose.LeftArm : pose.RightArm;
            pose.Tool = new BodyTool
            {
                Cloth = Ease(serving * 2.7f), Hand = counter.Leading, At = arm.Hand - Vector3.UnitY * ClothGrip,
                Axis = XYZ(counter.Face), Press = AtBoard, Brace = AtBoard * (1 - Ease(answering))
            };
        }
    }
}
