using System;
using System.IO;
using Labyrinth.Contracts;
using Labyrinth.Life;
using Labyrinth.Motion;
using V = System.Numerics.Vector3;
using M = System.Numerics.Matrix4x4;

namespace Labyrinth.Checks
{
    // Serialize the same Tailor panels and BodyMotion joint poses consumed by
    // BodyView. Vertex data is written once, only the bone matrices change.
    internal sealed class Traveler
    {
        readonly BodyShape shape;
        readonly BodyMotion motion;
        readonly M[] joints = new M[(int)Bone.Count];

        public Traveler(BinaryWriter writer, Resident resident)
        {
            var who = resident.Identity;
            shape = BodyShape.Resident(who.Face, who.Height);
            motion = new BodyMotion(shape);
            var cloth = Wardrobe.For(who.Face, who.People, who.Age, who.Complexion, resident.Occupation);
            var cut = new Tailor(shape, cloth);
            writer.Write(joints.Length);
            writer.Write(cut.Vertices.Count);
            writer.Write(cut.Indices.Count);
            foreach (var p in cut.Vertices)
            {
                writer.Write(p.At.X); writer.Write(p.At.Y); writer.Write(p.At.Z);
                writer.Write(p.Normal.X); writer.Write(p.Normal.Y); writer.Write(p.Normal.Z);
                writer.Write((p.Dye >> 16 & 255) / 255f);
                writer.Write((p.Dye >> 8 & 255) / 255f);
                writer.Write((p.Dye & 255) / 255f);
                writer.Write((float)p.Kind);
                writer.Write((float)p.Joint);
            }
            foreach (int index in cut.Indices) writer.Write(index);
        }

        static V Forward(float yaw) => new V(MathF.Sin(yaw), 0, MathF.Cos(yaw));

        // BodyView.Align projects the requested forward direction onto the
        // tangent plane, using a stable fallback for a vertical gaze.
        static M Align(V up, V forward)
        {
            up = V.Normalize(up);
            V right = V.Cross(up, forward);
            if (right.LengthSquared() < .0001f)
                right = V.Cross(up, MathF.Abs(up.Y) < .9f ? V.UnitY : V.UnitX);
            right = V.Normalize(right);
            V front = V.Cross(right, up);
            return new M(right.X, right.Y, right.Z, 0, up.X, up.Y, up.Z, 0,
                         front.X, front.Y, front.Z, 0, 0, 0, 0, 1);
        }

        void Place(Bone bone, V position, M rotation, float verticalScale = 1)
        {
            rotation.M21 *= verticalScale; rotation.M22 *= verticalScale; rotation.M23 *= verticalScale;
            rotation.Translation = position;
            joints[(int)bone] = rotation;
        }

        void Leg(Bone thigh, FootPose foot, V forward)
        {
            Place(thigh, foot.Hip, Align(foot.Hip - foot.Knee, forward));
            Place(thigh + 1, foot.Knee, Align(foot.Knee - foot.Ankle, forward));
            Place(thigh + 2, foot.Ankle, Align(foot.Normal, foot.Forward));
        }

        void Arm(Bone arm, ArmPose pose, V forward)
        {
            Place(arm, pose.Shoulder, Align(pose.Shoulder - pose.Elbow, forward));
            M sleeve = Align(pose.Elbow - pose.Hand, forward);
            Place(arm + 1, pose.Elbow, sleeve);
            Place(arm + 2, pose.Hand, sleeve);
        }

        void Show(BodyPose pose)
        {
            V up = pose.Chest - pose.Pelvis;
            V hip = pose.Life == Condition.Awake ? Forward(pose.HipYaw) : V.UnitY;
            V chest = pose.Life == Condition.Awake ? Forward(pose.ChestYaw) : V.UnitY;
            M torso = Align(up, chest);
            Place(Bone.Pelvis, pose.Pelvis, Align(up, hip));
            Place(Bone.Chest, pose.Chest, torso);
            Place(Bone.Neck, pose.Neck, torso);
            M head = M.CreateFromYawPitchRoll(pose.HeadYaw, -pose.HeadPitch, 0);
            V Face(V local) => pose.Head + V.TransformNormal(local * shape.Height, head);
            Place(Bone.Head, pose.Head, head);
            Place(Bone.Mouth, Face(new V(0, -.034f, .055f)), head, .49f + 1.6f * pose.Mouth);
            void Eye(Bone eye, int side)
            {
                V socket = new V(.022f * side, .005f, .052f);
                V iris = new V(.008f * MathF.Sin(pose.EyeYaw - pose.HeadYaw),
                    .0045f * MathF.Sin(pose.EyePitch - pose.HeadPitch), .0044f);
                float aperture = MathF.Max(.025f, 1 - pose.Blink);
                Place(eye, Face(socket), head, aperture);
                Place(eye + 1, Face(socket + iris), head, aperture);
            }
            Eye(Bone.EyeL, -1); Eye(Bone.EyeR, 1);
            Leg(Bone.ThighL, pose.LeftFoot, hip); Leg(Bone.ThighR, pose.RightFoot, hip);
            Arm(Bone.ArmL, pose.LeftArm, chest); Arm(Bone.ArmR, pose.RightArm, chest);
        }

        public void Record(BinaryWriter writer, IIsland island, Resident r, Conditions air, float dt)
        {
            bool floor = r.Motion.Surface == Footing.Indoors || r.Motion.Surface == Footing.Threshold ||
                         r.Motion.Surface == Footing.Planks;
            var gradient = floor ? default : FootSupport.Ground(island, r.Position).Gradient;
            var contact = new FootSupport(r.Position, r.Y, gradient);
            var input = new BodyInput(r.Position, r.Y, r.Yaw, r.Velocity, contact, contact)
            {
                Gaze = r.Gaze - r.Position, Wind = air.WindAt(r.Position), Rain = air.Rain,
                LoadKg = r.LoadKg, Fatigue = r.Fatigue,
                Speaking = r.Job == Job.Greet ? 1 : 0,
                Life = r.Job == Job.Sleep ? Condition.Asleep : Condition.Awake
            };
            Show(motion.Step(input, dt));
            foreach (M m in joints)
            {
                float determinant = m.GetDeterminant();
                if (!float.IsFinite(determinant) || determinant <= 0)
                    throw new InvalidDataException($"Invalid body joint on resident {r.Id}");
                writer.Write(m.M11); writer.Write(m.M12); writer.Write(m.M13); writer.Write(m.M14);
                writer.Write(m.M21); writer.Write(m.M22); writer.Write(m.M23); writer.Write(m.M24);
                writer.Write(m.M31); writer.Write(m.M32); writer.Write(m.M33); writer.Write(m.M34);
                writer.Write(m.M41); writer.Write(m.M42); writer.Write(m.M43); writer.Write(m.M44);
            }
        }
    }
}
