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
                case Bone.EyeL: case Bone.EyeR:
                    var rig = new FaceRig(shape.Identity);
                    return (BodyMotion.HeadRest + rig.Eye(joint == Bone.EyeL ? -1 : 1) * 0.001f) * shape.Height;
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
                // Ease the moving margin into the fixed corners. At the
                // upper edge let the protruding lashes retain thickness.
                case Bone.EyeL: case Bone.EyeR:
                    other = Bone.Head;
                    var eye = new FaceRig(shape.Identity);
                    var p = at * (1000 / h);
                    float span = System.MathF.Abs(p.X) / eye.EyeHalfWidth;
                    float corner = 0.5f * Rules.Ease((span - 0.72f) / 0.28f);
                    if (p.Y < 0) return corner;
                    float depth = p.Z - FaceRig.Cornea(joint == Bone.EyeL ? -1 : 1, p.X, 0);
                    float rim = 0.36f * Rules.Ease((depth - 1.39f) / 0.54f);
                    float arc = 0.31f * Rules.Ease((span - 0.17f) / 0.75f);
                    return corner + (0.5f - corner) * (rim + (1 - rim) * arc);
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
                    if (at.Y < -shape.Arm + h * 0.061f)
                    {
                        other = joint + 1;
                        return 0.5f * Rules.Ease(1 - (at.Y + shape.Arm) / (0.061f * h));
                    }
                    if (local) return 0;
                    other = Bone.Chest;
                    float outside = (joint == Bone.ArmL ? -at.X : at.X) / h;
                    float top = (0.72f - 0.31f * Rules.Ease((outside + 0.007f) / 0.042f)) *
                                Rules.Ease((at.Y / h + 0.105f) / 0.114f);
                    // A reach draws the underside of the sleeve taut against
                    // the ribs, with the fold released above the biceps.
                    float inside = Rules.Ease((-outside - 0.002f) / 0.029f) *
                                   Rules.Ease((at.Y / h + 0.117f) / 0.041f);
                    return top + inside * (0.66f - top);
                case Bone.Chest:
                    // The sleeve pitches forward with a reach. Carry the
                    // armhole and the outer drape of the cape along with it,
                    // leaving the fastenings and centre chest undisturbed.
                    float x = (System.MathF.Abs(at.X) - shape.Shoulders * 0.5f) / h;
                    if (x <= -0.047f || at.Y < -0.121f * h) return 0;
                    other = at.X < 0 ? Bone.ArmL : Bone.ArmR;
                    float shoulder = 0.32f * Rules.Ease((x + 0.047f) / 0.035f);
                    return (shoulder + 0.42f * Rules.Ease((x + 0.004f) / 0.043f)) *
                           Rules.Ease((at.Y / h + 0.121f) / 0.051f);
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
