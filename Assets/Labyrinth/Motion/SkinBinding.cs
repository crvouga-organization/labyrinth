using System.Numerics;
using Labyrinth.Contracts;

namespace Labyrinth.Motion
{
    // Each fitted vertex and its authored primary joint remain in local
    // metres. During binding, put adjacent panels into a common straight
    // rest pose so an elbow or knee can carry a continuous piece of cloth.
    // Standard linear blend skinning, https://www.skinning.org/
    internal static class SkinBinding
    {
        public static Vector3 Origin(in BodyShape shape, Bone joint)
        {
            int side = joint == Bone.ArmL || joint == Bone.SleeveL ||
                       joint == Bone.ThighL || joint == Bone.ShinL ? -1 : 1;
            switch (joint)
            {
                case Bone.Head:
                    return BodyMotion.HeadRest * shape.Height;
                case Bone.Mouth:
                    return (BodyMotion.HeadRest + FaceRig.Mouth * 0.001f) * shape.Height;
                case Bone.ArmL: case Bone.ArmR:
                    return new Vector3(side * shape.Shoulders * 0.5f, 0, 0);
                case Bone.SleeveL: case Bone.SleeveR:
                    return new Vector3(side * shape.Shoulders * 0.5f, -shape.Arm, 0);
                case Bone.ThighL: case Bone.ThighR:
                    return new Vector3(side * shape.Hips * 0.5f, 0, 0);
                case Bone.ShinL: case Bone.ShinR:
                    return new Vector3(side * shape.Hips * 0.5f, -shape.Thigh, 0);
                default:
                    return default;
            }
        }

        // Use the fitted distances and the same proportions for a resident
        // or a baked crew member. The local shoulder cap is projected below
        // the eye and must never be pulled back up by the world torso.
        public static float Share(in BodyShape shape, Bone joint, Vector3 at, bool local, out Bone other)
        {
            other = joint;
            float h = shape.Height;
            switch (joint)
            {
                // Keep the corners against the cheeks and let the jaw
                // carry the chin, including any beard, on the same arc.
                case Bone.Mouth:
                    other = Bone.Head;
                    float across = System.MathF.Abs(at.X) / (h * 0.001f * FaceRig.LipWidth(shape.Identity));
                    return 0.97f * Rules.Ease((across - 0.37f) / 0.63f);
                case Bone.Head:
                    if (at.Y >= -0.037f * h) return 0;
                    // A long plait rests on the shoulder. The roots turn
                    // with the skull, the tie stays with the collar, and
                    // neither follows the jaw during a call.
                    if (System.MathF.Abs(at.X) > 0.034f * h || at.Y < -0.077f * h)
                    {
                        other = Bone.Neck;
                        return 0.49f * Rules.Ease((-at.Y / h - 0.037f) / 0.079f);
                    }
                    if (at.Z < 0.011f * h) return 0;
                    other = Bone.Mouth;
                    return 0.5f * Rules.Ease((-at.Y / h - 0.037f) / 0.012f) *
                           Rules.Ease((at.Z / h - 0.011f) / 0.021f);
                case Bone.ArmL: case Bone.ArmR:
                    if (at.Y < -shape.Arm * 0.5f)
                    {
                        other = joint + 1;
                        return 0.5f * Rules.Ease(1 - (at.Y + shape.Arm) / (0.061f * h));
                    }
                    if (local) return 0;
                    other = Bone.Chest;
                    return 0.49f * Rules.Ease((at.Y / h + 0.072f) / 0.094f);
                case Bone.SleeveL: case Bone.SleeveR:
                    other = joint - 1;
                    return 0.5f * Rules.Ease(1 + at.Y / (0.061f * h));
                case Bone.ThighL: case Bone.ThighR:
                    // Keep the transfer inside the bend and clear of the longer apron.
                    if (at.Y < -shape.Thigh * 0.5f)
                    {
                        other = joint + 1;
                        return 0.5f * Rules.Ease(1 - (at.Y + shape.Thigh) / (0.058f * h));
                    }
                    other = Bone.Pelvis;
                    return 0.44f * Rules.Ease((at.Y / h + 0.072f) / 0.092f);
                case Bone.ShinL: case Bone.ShinR:
                    other = joint - 1;
                    return 0.5f * Rules.Ease(1 + at.Y / (0.058f * h));
                default:
                    return 0;
            }
        }
    }
}
