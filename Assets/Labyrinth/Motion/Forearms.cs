using System;
using System.Numerics;
using Labyrinth.Contracts;

namespace Labyrinth.Motion
{
    // The sleeve and hand share a wrist axis. Rolling both about the solved
    // forearm preserves the cuff overlap and the centres of the two grips.
    internal readonly struct Forearm
    {
        public readonly Vector3 Up, Forward;
        public Vector3 Right => Vector3.Cross(Up, Forward);

        public Forearm(in BodyPose pose, bool right)
        {
            var arm = right ? pose.RightArm : pose.LeftArm;
            Up = Vector3.Normalize(arm.Elbow - arm.Hand);
            // Facing along an outstretched arm is singular. Start from the
            // chest's lateral axis so the thumb stays up as the elbow opens.
            var across = BodyMotion.XYZ(Point.Forward(pose.ChestYaw).Right);
            var free = Vector3.Cross(across, Up);
            if (free.LengthSquared() < 0.0001f) free = Vector3.Cross(Vector3.UnitY, Up);
            Forward = Vector3.Normalize(free);
            if (pose.Grip <= 0.0001f) return;

            // Thumb tips are on local +Z on both baked hands. Turn them
            // inwards along the actual span as the fingers close on the rail.
            var other = right ? pose.LeftArm.Hand : pose.RightArm.Hand;
            var span = other - arm.Hand;
            float x = Vector3.Dot(span, Vector3.Cross(Up, Forward));
            float z = Vector3.Dot(span, Forward);
            if (x * x + z * z < 0.000001f) return;
            float twist = pose.Grip * MathF.Atan2(x, z);
            Forward = Forward * MathF.Cos(twist) + Vector3.Cross(Up, Forward) * MathF.Sin(twist);
        }
    }

    // Build once when a crew skin is bound. Keep the original vertex, material,
    // winding and joint. The upper sleeves join the elbows to the shoulders
    // when the player looks down. Neck, head and torso stay out of the view.
    internal sealed class ArmPanels
    {
        public readonly int[] Source, Indices;

        public ArmPanels(Outfit cut)
        {
            var map = new int[cut.Count];
            int count = 0;
            for (int i = 0; i < map.Length; ++i)
            {
                var bone = cut[i].Joint;
                if (bone == Bone.ArmL || bone == Bone.SleeveL || bone == Bone.HandL ||
                    bone == Bone.ArmR || bone == Bone.SleeveR || bone == Bone.HandR)
                    map[i] = ++count;
            }
            Source = new int[count];
            for (int i = 0; i < map.Length; ++i)
                if (map[i] > 0) Source[map[i] - 1] = i;

            var faces = cut.Indices;
            bool Included(int i) => map[faces[i]] > 0 && map[faces[i + 1]] > 0 && map[faces[i + 2]] > 0;
            count = 0;
            for (int i = 0; i < faces.Length; i += 3)
                if (Included(i)) count += 3;
            Indices = new int[count];
            int at = 0;
            for (int i = 0; i < faces.Length; i += 3)
            {
                if (!Included(i)) continue;
                for (int k = 0; k < 3; ++k) Indices[at++] = map[faces[i + k]] - 1;
            }
        }

        public static bool Visible(bool firstPerson, Condition life) => firstPerson && life == Condition.Awake;
    }
}
