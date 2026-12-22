using System;
using System.Numerics;
using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.Motion
{
    // Puts a person's bones where the solved pose wants them. The pose knows
    // the contacts: pelvis, shoulders, knees, boots and the centre of each
    // grip. This works out everything between them on the person's own bones.
    public sealed class FigureRig
    {
        const int Stride = 12;
        readonly Vector3[] rest;
        readonly float h;
        // Twelve floats a bone, a 3 by 4 matrix by rows, from the standing
        // figure to metres round the pelvis.
        public readonly float[] Bones = new float[Figure.Bones * Stride];
        public Vector3 Origin { get; private set; }

        readonly Quaternion[] turn = new Quaternion[Figure.Bones];
        readonly Vector3 hips, shoulders, skull;
        readonly Side left, right;
        readonly int crown;

        // What never changes about one side of the body.
        readonly struct Side
        {
            public readonly int Clav, Arm, Fore, Twist, Hand, Thigh, Shin, Foot, Toe, Fingers, Tip;
            public readonly float Upper, Lower;
            public readonly Quaternion ArmFrame, ForeFrame, HandFrame, ThighFrame, ShinFrame;
            public readonly Vector3 Grip, Curl, ThumbCurl, ForeAxis;

            public Side(Vector3[] p, bool right, float h, Figure figure)
            {
                Clav = (int)(right ? Joint.ClavR : Joint.ClavL);
                Arm = Clav + 1; Fore = Clav + 2; Twist = Clav + 3; Hand = Clav + 4;
                Thigh = (int)(right ? Joint.ThighR : Joint.ThighL);
                Shin = Thigh + 1; Foot = Thigh + 2; Toe = Thigh + 3;
                Fingers = (int)(right ? Joint.FingersR : Joint.FingersL);
                Tip = figure.Mark(right ? "tip1.R" : "tip1.L");
                Upper = Vector3.Distance(p[Arm], p[Fore]);
                Lower = Vector3.Distance(p[Fore], p[Hand]);
                var up = Vector3.Normalize(p[Arm] - p[Fore]);
                var along = Vector3.Normalize(p[Fore] - p[Hand]);
                var forward = Vector3.Normalize(Vector3.Cross(Vector3.UnitX, up));
                ArmFrame = Frame(forward, up);
                ForeFrame = Frame(Forearm.Transport(up, along, forward), along);
                ForeAxis = along;
                Vector3 index = p[Fingers + 3], little = p[Fingers + 12], middle = (p[Fingers + 6] + p[Fingers + 9]) * .5f;
                var knuckles = Vector3.Normalize(index - little);
                var wrist = p[Hand] - middle;
                wrist = Vector3.Normalize(wrist - knuckles * Vector3.Dot(wrist, knuckles));
                HandFrame = Frame(knuckles, wrist);
                // Out through the palm. X of the frame is the back of the right hand.
                var palm = Vector3.Cross(wrist, knuckles) * (right ? -1 : 1);
                Grip = middle + wrist * (.012f * h) + palm * (.0165f * h);
                // Fingers close about the line of the knuckles.
                Curl = right ? -knuckles : knuckles;
                Curl = Vector3.Dot(Vector3.Cross(Curl, -wrist), palm) > 0 ? Curl : -Curl;
                var thumb = Vector3.Normalize(p[Fingers + 2] - p[Fingers + 1]);
                ThumbCurl = Vector3.Normalize(Vector3.Cross(thumb, palm * .8f - knuckles * .7f));
                ThighFrame = Frame(Vector3.Cross(Vector3.UnitX, p[Thigh] - p[Shin]), p[Thigh] - p[Shin]);
                ShinFrame = Frame(Vector3.Cross(Vector3.UnitX, p[Shin] - p[Foot]), p[Shin] - p[Foot]);
            }
        }

        public FigureRig(Figure figure, Dressed person)
        {
            rest = person.Marks;
            h = person.Height;
            crown = figure.Mark("crown");
            hips = (rest[(int)Joint.ThighL] + rest[(int)Joint.ThighR]) * .5f;
            shoulders = (rest[(int)Joint.ArmL] + rest[(int)Joint.ArmR]) * .5f;
            hips.X = shoulders.X = 0;
            shoulders.Z = hips.Z + .004f * h;
            skull = new Vector3(0, rest[crown].Y - .074f * h, hips.Z + BodyMotion.HeadRest.Z * h);
            left = new Side(rest, false, h, figure);
            right = new Side(rest, true, h, figure);
        }

        // Facing exactly `forward` squared up to `up`, both in the game's left-handed world.
        internal static Quaternion Frame(Vector3 forward, Vector3 up)
        {
            up = Vector3.Normalize(up);
            var right = Vector3.Cross(up, forward);
            float d = right.Length();
            right = d > 1e-5f ? right / d : Vector3.Normalize(Vector3.Cross(up, Abs(up.X) < .9f ? Vector3.UnitX : Vector3.UnitZ));
            var ahead = Vector3.Cross(right, up);
            return Quaternion.CreateFromRotationMatrix(new Matrix4x4(
                right.X, right.Y, right.Z, 0, up.X, up.Y, up.Z, 0, ahead.X, ahead.Y, ahead.Z, 0, 0, 0, 0, 1));
        }

        static Vector3 Flat(float yaw) => new Vector3(Sin(yaw), 0, Cos(yaw));
        static Quaternion About(Vector3 axis, float angle) => Quaternion.CreateFromAxisAngle(axis, angle);
        // a, then b.
        static Quaternion Then(Quaternion a, Quaternion b) => Quaternion.Normalize(b * a);
        static Quaternion From(Quaternion rest, Quaternion now) => Quaternion.Normalize(now * Quaternion.Conjugate(rest));

        void Put(int bone, Quaternion rotation, Vector3 pivot, Vector3 at) =>
            Put(bone, rotation, pivot, at, Vector3.UnitY, 1);

        // Rotates the figure about a resting pivot, lands the pivot on `at`
        // and stretches along one resting direction.
        void Put(int bone, Quaternion rotation, Vector3 pivot, Vector3 at, Vector3 axis, float stretch)
        {
            turn[bone] = rotation;
            var x = Vector3.Transform(Vector3.UnitX, rotation);
            var y = Vector3.Transform(Vector3.UnitY, rotation);
            var z = Vector3.Transform(Vector3.UnitZ, rotation);
            if (stretch != 1)
            {
                var along = Vector3.Transform(axis, rotation) * (stretch - 1);
                x += along * axis.X; y += along * axis.Y; z += along * axis.Z;
            }
            var move = at - Origin - (x * pivot.X + y * pivot.Y + z * pivot.Z);
            int i = bone * Stride;
            Bones[i] = x.X; Bones[i + 1] = y.X; Bones[i + 2] = z.X; Bones[i + 3] = move.X;
            Bones[i + 4] = x.Y; Bones[i + 5] = y.Y; Bones[i + 6] = z.Y; Bones[i + 7] = move.Y;
            Bones[i + 8] = x.Z; Bones[i + 9] = y.Z; Bones[i + 10] = z.Z; Bones[i + 11] = move.Z;
        }

        void Same(int bone, int as_)
        {
            turn[bone] = turn[as_];
            Array.Copy(Bones, as_ * Stride, Bones, bone * Stride, Stride);
        }

        // World position of a resting point carried by a bone.
        internal Vector3 Carry(int bone, Vector3 p)
        {
            Move(bone, p, default, out var at, out _);
            return at + Origin;
        }

        internal void Move(int bone, Vector3 p, Vector3 n, out Vector3 at, out Vector3 normal)
        {
            int i = bone * Stride;
            at = new Vector3(Bones[i] * p.X + Bones[i + 1] * p.Y + Bones[i + 2] * p.Z + Bones[i + 3],
                             Bones[i + 4] * p.X + Bones[i + 5] * p.Y + Bones[i + 6] * p.Z + Bones[i + 7],
                             Bones[i + 8] * p.X + Bones[i + 9] * p.Y + Bones[i + 10] * p.Z + Bones[i + 11]);
            normal = new Vector3(Bones[i] * n.X + Bones[i + 1] * n.Y + Bones[i + 2] * n.Z,
                                 Bones[i + 4] * n.X + Bones[i + 5] * n.Y + Bones[i + 6] * n.Z,
                                 Bones[i + 8] * n.X + Bones[i + 9] * n.Y + Bones[i + 10] * n.Z);
        }

        // `far` leaves out what nobody can see from there: fingers, eyes, lips.
        public void Solve(in BodyPose pose, bool far = false)
        {
            Origin = pose.Pelvis;
            var spine = pose.Chest - pose.Pelvis;
            bool lying = pose.Life != Condition.Awake;
            var hipForward = lying ? Vector3.UnitY : Vector3.Lerp(Flat(pose.HipYaw), Vector3.UnitY, pose.Recline);
            var chestForward = lying ? Vector3.UnitY : Vector3.Lerp(Flat(pose.ChestYaw), Vector3.UnitY, pose.Recline);
            var torso = Frame(chestForward, spine);
            // The hips lead a lean by less than the ribs do, so the back curves.
            var upright = Vector3.Normalize(spine);
            if (!lying && pose.Recline == 0) upright = Vector3.Normalize(upright + Vector3.UnitY * .55f);
            var basin = Frame(hipForward, upright);
            Put((int)Joint.Pelvis, basin, hips, pose.Pelvis);
            Put((int)Joint.Chest, torso, shoulders, pose.Chest);
            var middle = rest[(int)Joint.Waist];
            Put((int)Joint.Waist, Quaternion.Slerp(basin, torso, .5f), middle,
                Vector3.Lerp(Carry((int)Joint.Pelvis, middle), Carry((int)Joint.Chest, middle), .45f));

            var head = Then(About(Vector3.UnitX, -pose.HeadPitch), About(Vector3.UnitY, pose.HeadYaw));
            var nape = rest[(int)Joint.Neck];
            Put((int)Joint.Neck, Quaternion.Slerp(torso, head, .42f), nape, Carry((int)Joint.Chest, nape));
            Put((int)Joint.Head, head, skull, pose.Head);
            Face(pose, head, far);
            Cloth(pose, torso, head);

            Arm(left, pose, false, torso, far);
            Arm(right, pose, true, torso, far);
            var across = Vector3.Transform(Vector3.UnitX, basin);
            Leg(left, pose.LeftFoot, across);
            Leg(right, pose.RightFoot, across);
        }

        void Face(in BodyPose pose, Quaternion head, bool far)
        {
            if (far)
            {
                for (int i = (int)Joint.Jaw; i <= (int)Joint.LidR; i++) Same(i, (int)Joint.Head);
                return;
            }
            var hinge = rest[(int)Joint.Head] - new Vector3(0, .004f * h, 0);
            Put((int)Joint.Jaw, Then(About(Vector3.UnitX, .30f * pose.Mouth), head), hinge, Carry((int)Joint.Head, hinge));
            float aside = BodyMotion.Delta(pose.EyeYaw - pose.HeadYaw), up = pose.EyePitch - pose.HeadPitch;
            aside = Math.Max(-.6f, Math.Min(.6f, aside));
            up = Math.Max(-.42f, Math.Min(.36f, up));
            // The upper lid rides on the eye and closes over it.
            float lid = -.55f * up + (.62f + .55f * up) * pose.Blink;
            for (int k = 0; k < 2; k++)
            {
                int eye = (int)Joint.EyeL + k, cover = (int)Joint.LidL + k;
                var at = Carry((int)Joint.Head, rest[eye]);
                Put(eye, Then(Then(About(Vector3.UnitX, -up), About(Vector3.UnitY, aside)), head), rest[eye], at);
                Put(cover, Then(About(Vector3.UnitX, lid), head), rest[eye], at);
            }
        }

        // A cape and a plait hang, whatever the back they lie on does.
        void Cloth(in BodyPose pose, Quaternion torso, Quaternion head)
        {
            var hang = Then(About(Vector3.UnitX, pose.Trail.Z), About(Vector3.UnitZ, -pose.Trail.X));
            bool loose = pose.Recline == 0 && pose.Life == Condition.Awake;
            var plumb = Then(hang, Frame(Vector3.Transform(Vector3.UnitZ, torso), Vector3.UnitY));
            var nape = rest[(int)Joint.Cape];
            Put((int)Joint.Cape, loose ? Quaternion.Slerp(torso, plumb, .7f) : torso, nape, Carry((int)Joint.Chest, nape));
            var knot = rest[(int)Joint.Tail];
            var follow = Quaternion.Slerp(Quaternion.Slerp(head, torso, .75f), plumb, loose ? .35f : 0);
            Put((int)Joint.Tail, follow, knot, Carry((int)Joint.Head, knot));
        }

        // Arms are solved again on the person's own bones. The grip stays put.
        void Arm(in Side side, in BodyPose pose, bool isRight, Quaternion torso, bool far)
        {
            var arm = isRight ? pose.RightArm : pose.LeftArm;
            var wrist = new Forearm(pose, isRight);
            var hand = From(side.HandFrame, Frame(wrist.PalmForward, wrist.PalmUp));
            // Unloaded hands hang a little in front of the sleeve, thumbs inward.
            float hold = Math.Max(pose.Grip, isRight && pose.SpearAxis.LengthSquared() > .5f ? 1 : 0);
            if (hold < 1)
            {
                var loose = From(side.HandFrame, Frame(wrist.Forward, wrist.Up));
                loose = Then(loose, About(wrist.Up, (isRight ? -1 : 1) * .42f));
                hand = Quaternion.Slerp(loose, hand, hold);
            }
            var knuckle = arm.Hand + Vector3.Transform(rest[side.Hand] - side.Grip, hand);

            // The collar bone follows a reach. At ease the shoulders keep their own width.
            var collar = rest[side.Clav];
            var root = Carry((int)Joint.Chest, collar);
            var shoulder = Vector3.Lerp(Carry((int)Joint.Chest, rest[side.Arm]), arm.Shoulder, .25f + .75f * hold);
            var was = Vector3.Normalize(Vector3.Transform(rest[side.Arm] - collar, torso));
            var now = Vector3.Normalize(shoulder - root);
            Put(side.Clav, Then(torso, Between(was, now)), collar, root);

            var axis = knuckle - shoulder;
            float d = Math.Max(axis.Length(), .001f), whole = side.Upper + side.Lower;
            axis /= d;
            float stretch = Math.Max(1, d / (whole * .996f));
            float a = side.Upper * stretch, b = side.Lower * stretch;
            d = Math.Max(d, Abs(a - b) + .001f);
            float t = Math.Max(-a, Math.Min(a, (a * a - b * b + d * d) / (2 * d)));
            var pole = arm.Elbow - shoulder;
            pole -= axis * Vector3.Dot(pole, axis);
            if (pole.LengthSquared() < 1e-6f) pole = Vector3.Transform(-Vector3.UnitZ, torso);
            var elbow = shoulder + axis * t + Vector3.Normalize(pole) * Sqrt(Math.Max(0, a * a - t * t));

            var up = Vector3.Normalize(shoulder - elbow);
            var side_ = Vector3.Transform(Vector3.UnitX, torso);
            var forward = Vector3.Cross(side_, up);
            forward = forward.LengthSquared() < 1e-4f ? wrist.UpperForward : Vector3.Normalize(forward);
            var along = Vector3.Normalize(elbow - knuckle);
            var bone = Vector3.Normalize(rest[side.Arm] - rest[side.Fore]);
            Put(side.Arm, From(side.ArmFrame, Frame(forward, up)), rest[side.Arm], shoulder, bone, stretch);
            var fore = From(side.ForeFrame, Frame(Forearm.Transport(up, along, forward), along));
            // Half the turn of the wrist happens below the elbow.
            var turned = Quaternion.Conjugate(fore) * hand;
            float twist = 2 * Atan2(Vector3.Dot(new Vector3(turned.X, turned.Y, turned.Z), side.ForeAxis), turned.W);
            twist = BodyMotion.Delta(twist);
            Put(side.Fore, Then(About(side.ForeAxis, twist * .22f), fore), rest[side.Fore], elbow, side.ForeAxis, stretch);
            Put(side.Twist, Then(About(side.ForeAxis, twist * .66f), fore), rest[side.Fore], elbow, side.ForeAxis, stretch);
            Put(side.Hand, hand, rest[side.Hand], knuckle);
            if (far)
            {
                for (int i = 0; i < 15; i++) Same(side.Fingers + i, side.Hand);
                return;
            }
            Fingers(side, pose, hold, isRight);
        }

        void Fingers(in Side side, in BodyPose pose, float hold, bool isRight)
        {
            float open = Motion.Fingers.Opening(pose);
            hold = hold * hold * (3 - 2 * hold);
            for (int f = 0; f < 5; f++)
            {
                int parent = side.Hand;
                for (int k = 0; k < 3; k++)
                {
                    int bone = side.Fingers + 3 * f + k;
                    float relaxed = f == 0 ? .10f : (k == 0 ? .22f : k == 1 ? .34f : .20f) + .05f * f;
                    float closed = f == 0 ? (k == 0 ? .28f : k == 1 ? .55f : .70f) : k == 0 ? 1.02f : k == 1 ? 1.45f : .72f;
                    float angle = relaxed + (closed - relaxed) * hold;
                    angle += ((f == 0 ? -.10f : .05f) - angle) * open;
                    var pivot = rest[bone];
                    Put(bone, Then(About(f == 0 ? side.ThumbCurl : side.Curl, angle), turn[parent]), pivot, Carry(parent, pivot));
                    parent = bone;
                }
            }
        }

        void Leg(in Side side, in FootPose foot, Vector3 across)
        {
            var hip = Carry((int)Joint.Pelvis, rest[side.Thigh]);
            // Bent legs settle where the pose put the knee. Straight ones never lock.
            var thigh = hip - foot.Knee;
            var shin = foot.Knee - foot.Ankle;
            var a = rest[side.Thigh] - rest[side.Shin];
            var b = rest[side.Shin] - rest[side.Foot];
            Put(side.Thigh, From(side.ThighFrame, Frame(Vector3.Cross(across, thigh), thigh)), rest[side.Thigh], hip,
                Vector3.Normalize(a), thigh.Length() / a.Length());
            var toes = Vector3.Cross(Vector3.Cross(foot.Normal, foot.Forward), shin);
            var ahead = Vector3.Lerp(Vector3.Normalize(Vector3.Cross(across, shin)), toes, .4f);
            Put(side.Shin, From(side.ShinFrame, Frame(ahead, shin)), rest[side.Shin], foot.Knee,
                Vector3.Normalize(b), shin.Length() / b.Length());
            var sole = Frame(foot.Forward, foot.Normal);
            Put(side.Foot, sole, rest[side.Foot], foot.Ankle);
            // A rolling foot leaves its toes on the ground.
            float dip = foot.Planted ? 0 : Math.Max(0, Math.Min(.7f, -Asin(Math.Max(-1, Math.Min(1, foot.Forward.Y)))));
            var ball = rest[side.Toe];
            Put(side.Toe, Then(About(Vector3.UnitX, -dip), sole), ball, Carry(side.Foot, ball));
        }

        static Quaternion Between(Vector3 a, Vector3 b)
        {
            float d = Vector3.Dot(a, b);
            if (d < -.99f) return Quaternion.Identity;
            var c = Vector3.Cross(a, b);
            return Quaternion.Normalize(new Quaternion(c, 1 + d));
        }
    }
}
