using System;
using System.Numerics;
using Labyrinth.Contracts;
using static Labyrinth.Contracts.Rules;
using static System.MathF;

namespace Labyrinth.Motion
{
    // Fitted world supports from the resident's own address. Sleeping is
    // an observed posture, independent of a crew member's life condition.
    public readonly struct BedSupport
    {
        public readonly Point Bed, Headward, Pillow;
        public readonly float MatY, PillowY, HalfLength;
        public readonly bool Issued;
        public float HalfWidth => Issued ? 0.42f : Interior.MatWidth * 0.5f;
        public bool Active => Headward.Squared > 0.5f;

        public BedSupport(Point bed, Point headward, float matY, Point pillow, float pillowY)
            : this(bed, headward, matY, pillow, pillowY, Interior.MatLength, false) { }

        BedSupport(Point bed, Point headward, float matY, Point pillow, float pillowY, float length, bool issued)
        {
            if (!bed.Finite || !pillow.Finite || !headward.Finite || Abs(headward.Squared - 1) > 0.001f ||
                !Finite(matY) || !Finite(pillowY) || pillowY <= matY || !Finite(length) || length <= 0)
                throw new ArgumentException("Invalid bed support");
            Bed = bed; Headward = headward; Pillow = pillow;
            MatY = matY; PillowY = pillowY;
            HalfLength = length * 0.5f; Issued = issued;
        }

        // StreetFronts.Entry gives issued beds a shorter, narrower roll.
        // The curved bolster sits 212 mm in from the end even in a shallow room.
        public static BedSupport Centred(Point at, Point axis, float floor, float halfDepth)
        {
            float length = Min(1.90f, 2 * halfDepth - 0.67f);
            Point bolster = at + axis * (0.5f * length - 0.212f);
            return new BedSupport(at, axis, floor + 0.054f, bolster, floor + 0.153f, length, true);
        }
    }

    // Measure the dressed person once, in joint-local metres. A braid,
    // a folded cuff and a leather heel all need their own support.
    internal readonly struct SleepFit
    {
        public readonly float Skull, Bolster, Collar, Back, Seat, Elbow, Palm, Heel;
        public const float Tilt = 0.095f, Splay = 0.19f;

        internal static float HeadOffset(float h) => 0.091f * h - 0.202f;

        // The old pillow has four strips in each direction. Interpolate
        // the sampled parabola through its centre, half-radius and edge
        // while fitting the outfit. The settled pose needs only the lift.
        static float Loft(float distance, float radius)
        {
            float t = Min(Abs(distance) / radius, 1);
            return 1 - Max(0.5f * t, 1.5f * t - 0.5f);
        }

        public SleepFit(Tailor.Sample[] panels, float h)
        {
            this = default;
            float c = Cos(Tilt), s = Sin(Tilt), foot = Cos(Splay), toe = Sin(Splay);
            foreach (var p in panels)
            {
                var at = p.At;
                switch (p.Joint)
                {
                    case Bone.Head:
                        if (at.Y >= -0.095f * h)
                        {
                            float depth = -at.Z * c - at.Y * s;
                            float along = HeadOffset(h) + at.Y * c - at.Z * s;
                            float drop = 0.091f * (1 - Loft(at.X, 0.312f) * Loft(along, 0.173f));
                            Skull = Max(Skull, depth);
                            Bolster = Max(Bolster, depth - drop);
                        }
                        break;
                    case Bone.Neck:
                        if (at.Y > -0.018f * h) Collar = Max(Collar, -at.Z);
                        break;
                    case Bone.Chest when at.Y >= -0.10f * h:
                        Back = Max(Back, -at.Z);
                        break;
                    case Bone.Pelvis: case Bone.ThighL: case Bone.ThighR:
                        Seat = Max(Seat, -at.Z);
                        break;
                    case Bone.SleeveL: case Bone.SleeveR:
                        Elbow = Max(Elbow, -at.Z - at.Y * 0.09f);
                        break;
                    case Bone.HandL: case Bone.HandR:
                        Fingers.Relax(p, h, out var offset, out _);
                        Palm = Max(Palm, -at.Z - offset.Z);
                        break;
                    case Bone.BootL: case Bone.BootR:
                        Heel = Max(Heel, -at.Z * foot + at.X * toe * (p.Joint == Bone.BootR ? 1 : -1));
                        break;
                }
            }
            // The waist tie may be thicker than the shoulder. With the
            // shoulder supported, tip the pelvis up just enough for
            // the coat hem. Distances are local to the chest.
            for (int pass = 0; pass < 2; pass++)
            {
                float shoulder = 0;
                foreach (var p in panels)
                {
                    if (p.Joint != Bone.Chest) continue;
                    float fraction = -p.At.Y / (h * 0.278f);
                    if (p.At.Y < -0.10f * h) Seat = Max(Seat, Back + (-p.At.Z - Back) / fraction);
                    else shoulder = Max(shoulder, Seat + (-p.At.Z - Seat) / (1 - fraction));
                }
                Back = shoulder;
            }
            // Small allowance for the rotated seam and the two-bone
            // weights of a plait over the edge of the bolster.
            Seat += 0.0018f;
            Back += 0.0012f;
            Skull += 0.0023f;
            Bolster += 0.0023f;
        }
    }

    public sealed partial class BodyMotion
    {
        readonly SleepFit padding;
        BedSupport bed;
        float settling, turnAngle;

        public BodyMotion(Outfit outfit) : this(outfit.Shape)
        {
            padding = outfit.Bedding;
        }

        // Lower the hips first and draw the heels out along the mat. Only
        // then roll the spine down to the bolster. A new observation after
        // a cut starts at the confirmed endpoint. A wake reverses the arc.
        void Settle(ref BodyPose pose, in BodyInput input, float dt, bool cut)
        {
            if (shape.Crew.Height > 0 || padding.Skull == 0 || input.LoadKg != 0 || input.Handles.Active)
            {
                settling = 0;
                return;
            }
            bool asleep = input.Bed.Active && input.Velocity.Squared == 0;
            if (asleep) bed = input.Bed;
            bool turning = settling > 0 && settling < 0.42f;
            settling = cut ? (asleep ? 1 : 0) : Clamp(settling + dt * (asleep ? 0.46f : -0.65f), 0, 1);
            if (settling == 0) return;

            float turn = Ease(settling / 0.42f);
            float sit = Ease((settling - 0.09f) / 0.54f);
            float lie = Ease((settling - 0.41f) / 0.59f);
            float h = shape.Height;
            float face = (-bed.Headward).Yaw;
            // Keep one turn across the +/- pi seam. A breathing shoulder
            // cannot change the direction of the rest of the skeleton.
            float angle = Delta(face - pose.HipYaw);
            turnAngle = turning ? turnAngle + Delta(angle - turnAngle) : angle;
            float yaw = turnAngle * turn;
            var rotate = Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw);
            pose.ChestYaw = pose.HipYaw + yaw + Delta(pose.ChestYaw - pose.HipYaw) * (1 - turn);
            pose.HeadYaw = pose.HipYaw + yaw + Delta(pose.HeadYaw - pose.HipYaw) * (1 - turn);
            pose.EyeYaw = pose.HipYaw + yaw + Delta(pose.EyeYaw - pose.HipYaw) * (1 - turn);
            pose.HipYaw += yaw;
            pose.Recline = lie;
            if (asleep && settling == 1) pose.Life = Condition.Asleep;
            pose.HeadPitch += (PI * 0.5f - SleepFit.Tilt - pose.HeadPitch) * lie;
            pose.EyePitch += (pose.HeadPitch - pose.EyePitch) * sit;
            pose.Blink += (1 - pose.Blink) * Ease((settling - 0.54f) / 0.46f);
            pose.Mouth *= 1 - sit;

            // Leave the shoulder seam and the bottom of the collar clear
            // of the raised edge. Both hips and back rest on the long coat.
            var up = Vector3.UnitY;
            var along = XYZ(bed.Headward);
            float lift = bed.Issued ? padding.Bolster : padding.Skull;
            var head = XYZ(bed.Pillow, bed.PillowY + lift) + along * SleepFit.HeadOffset(h);
            var chest = head - along * (0.134f * h);
            var pelvis = chest - along * (0.278f * h);
            pelvis.Y = bed.MatY + padding.Seat;
            chest.Y = bed.MatY + padding.Back + 0.0017f * (1 + breathing);
            var neck = chest + along * (0.065f * h);
            neck.Y = Max(chest.Y + (head.Y - chest.Y) * 0.49f, bed.PillowY + padding.Collar);
            Vector3 Bend(Vector3 a, Vector3 b) =>
                Vector3.Normalize(Vector3.Lerp(a, b, lie)) * (a.Length() * (1 - lie) + b.Length() * lie);
            var shoulders = Bend(pose.Chest - pose.Pelvis, chest - pelvis);
            var collar = Bend(pose.Neck - pose.Chest, neck - chest);
            var skull = Bend(pose.Head - pose.Neck, head - neck);
            var start = pose.Pelvis;
            pose.Pelvis = Vector3.Lerp(pose.Pelvis, pelvis, sit);
            pose.Chest = pose.Pelvis + shoulders;
            pose.Neck = pose.Chest + collar;
            pose.Head = pose.Neck + skull;
            var forward = XYZ(Point.Forward(pose.HipYaw));
            var across = Vector3.Cross(up, forward);
            var pole = Vector3.Normalize(Vector3.Lerp(forward, up, lie));
            float legroom = bed.HalfLength + Vector3.Dot(pelvis - XYZ(bed.Bed), along);
            pose.LeftFoot = FoldLeg(pose.LeftFoot, start, pose.Pelvis, -across, pole, forward, -1, rotate, legroom);
            pose.RightFoot = FoldLeg(pose.RightFoot, start, pose.Pelvis, across, pole, forward, 1, rotate, legroom);
            var arm = XYZ(Point.Forward(pose.ChestYaw).Right);
            pose.LeftArm = FoldArm(pose.LeftArm, pose.Chest, -arm, forward, -1, sit, lie, rotate, chest.Y);
            pose.RightArm = FoldArm(pose.RightArm, pose.Chest, arm, forward, 1, sit, lie, rotate, chest.Y);
        }

        static float Run(float length, float dy, float across) =>
            Sqrt(Max(0, length * length - dy * dy - across * across));

        FootPose FoldLeg(in FootPose foot, Vector3 start, Vector3 pelvis, Vector3 side, Vector3 pole,
                         Vector3 forward, int sign, Quaternion turn, float legroom)
        {
            var up = Vector3.UnitY;
            float h = shape.Height;
            float slide = Ease((settling - (sign == leadingHand ? 0.14f : 0.21f)) / 0.68f);
            var offset = Vector3.Transform(foot.Hip - start, turn);
            var hip = pelvis + Vector3.Lerp(offset, side * (shape.Hips * 0.5f), slide);
            float apart = h * 0.023f;
            float dy = bed.MatY + padding.Heel - hip.Y;
            // The along-mat limit is measured from this person's final
            // pelvis. A tall sleeper draws the knees up to make room.
            float edge = legroom - shape.Ankle - 0.022f;
            float reach = shape.Thigh + shape.Shin - 0.006f * h;
            float run = Min(edge, Run(reach, dy, apart)) - (sign == leadingHand ? 0.013f * h : 0);
            var heel = hip + up * dy + side * apart + forward * run;
            var ankle = Vector3.Lerp(start + Vector3.Transform(foot.Ankle - start, turn), heel, slide);
            ankle.Y += (bed.MatY - foot.Sole.Y) * Ease(settling / 0.105f) * (1 - slide)
                       + 0.19f * slide * (1 - slide);
            var knee = Solve(hip, ref ankle, pole, shape.Thigh, shape.Shin);
            var normal = Vector3.Normalize(Vector3.Lerp(foot.Normal, -forward, slide));
            var spread = up * Cos(SleepFit.Splay) + side * Sin(SleepFit.Splay);
            var toe = Vector3.Lerp(Vector3.Transform(foot.Forward, turn), spread, slide);
            toe = Vector3.Normalize(toe - normal * Vector3.Dot(normal, toe));
            return new FootPose(hip, knee, ankle, ankle - normal * shape.Ankle, normal, toe,
                                foot.Pressure * (1 - slide), foot.Planted && slide == 0, false);
        }

        static Vector3 SupportLimb(Vector3 root, Vector3 direction, float length, float height)
        {
            var end = root + Vector3.Normalize(direction) * length;
            if (end.Y >= height) return end;
            float rise = height - root.Y;
            return root + Vector3.UnitY * rise + Vector3.Normalize(new Vector3(direction.X, 0, direction.Z))
                * Sqrt(Max(0, length * length - rise * rise));
        }

        ArmPose FoldArm(in ArmPose arm, Vector3 chest, Vector3 side, Vector3 forward,
                        int sign, float sit, float lie, Quaternion rotate, float backY)
        {
            float h = shape.Height;
            var up = Vector3.UnitY;
            var shoulder = chest + side * (shape.Shoulders * 0.5f);
            float spread = (sign == leadingHand ? 0.044f : 0.032f) * h;
            float elbowY = bed.MatY + padding.Elbow + 0.0013f * h;
            float palmY = bed.MatY + padding.Palm + 0.001f + (1 - lie) * 0.009f * h;
            float drop = elbowY - backY;
            var upper = side * spread + up * drop + forward * Run(shape.Arm, drop, spread);
            float inward = (sign == leadingHand ? 0.032f : 0.008f) * h;
            float fall = palmY - elbowY;
            var lower = -side * inward + up * fall + forward * Run(shape.Forearm, fall, inward);
            if (lie < 1)
            {
                // Brace behind the hips before sliding the hands forward.
                var back = (side * 0.135f - up * 0.74f - forward * 0.62f) * shape.Arm;
                var reach = (forward * 0.63f - up * 0.78f) * shape.Forearm;
                var start = Vector3.Transform(arm.Elbow - arm.Shoulder, rotate);
                var wrist = Vector3.Transform(arm.Hand - arm.Elbow, rotate);
                upper = Vector3.Lerp(Vector3.Lerp(start, back, sit), upper, lie);
                lower = Vector3.Lerp(Vector3.Lerp(wrist, reach, sit), lower, lie);
                // Roll from the brace to the resting sleeve in the plane
                // of the flank. Normalising all three components together
                // would swing a wide elbow through the wall on the turn.
                float outwards = Vector3.Dot(upper, side);
                var swing = upper - side * outwards;
                upper = side * outwards + Vector3.Normalize(swing) * Run(shape.Arm, 0, outwards);
            }
            var elbow = SupportLimb(shoulder, upper, shape.Arm, elbowY);
            var hand = SupportLimb(elbow, lower, shape.Forearm, palmY);
            return new ArmPose(shoulder, elbow, hand, 0);
        }
    }
}
