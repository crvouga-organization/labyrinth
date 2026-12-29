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
        internal bool ClosedGrip { get; private set; }

        Vector3 chestRight;
        readonly Curled leftFist = new Curled(Held), rightFist = new Curled(Held), hook = new Curled(0);
        Curled lineFist;
        readonly Curled toolFist = new Curled(WeaponFit.HandleRadius);
        Vector3 leftElbow, rightElbow, leftShoulder, rightShoulder;
        readonly Vector3 hips, shoulders, skull, eyes;
        readonly Side left, right;
        readonly int crown;

        // What never changes about one side of the body.
        readonly struct Side
        {
            public readonly Vector3 Handle;
            public readonly int Clav, Arm, Fore, Twist, Hand, Thigh, Shin, Foot, Toe, Fingers, Tip;
            public readonly float Upper, Lower, Sole, ThighLength, ShinLength;
            public readonly Quaternion ArmFrame, ForeFrame, HandFrame, ThighFrame, ShinFrame;
            public readonly Vector3 Grip, Curl, ArmAxis, ForeAxis, ThighAxis, ShinAxis, Out, Palm;
            public readonly float Little;

            public Side(Vector3[] p, bool right, float h, Figure figure, float sole)
            {
                Sole = sole;
                Clav = (int)(right ? Joint.ClavR : Joint.ClavL);
                Arm = Clav + 1; Fore = Clav + 2; Twist = Clav + 3; Hand = Clav + 4;
                Thigh = (int)(right ? Joint.ThighR : Joint.ThighL);
                Shin = Thigh + 1; Foot = Thigh + 2; Toe = Thigh + 3;
                Fingers = (int)(right ? Joint.FingersR : Joint.FingersL);
                Tip = figure.Mark(right ? "tip1.R" : "tip1.L");
                Upper = Vector3.Distance(p[Arm], p[Fore]);
                Lower = Vector3.Distance(p[Fore], p[Hand]);
                ArmAxis = Vector3.Normalize(p[Arm] - p[Fore]);
                ForeAxis = Vector3.Normalize(p[Fore] - p[Hand]);
                var forward = Vector3.Normalize(Vector3.Cross(Vector3.UnitX, ArmAxis));
                ArmFrame = Frame(forward, ArmAxis);
                ForeFrame = Frame(Forearm.Transport(ArmAxis, ForeAxis, forward), ForeAxis);
                Vector3 index = p[Fingers + 3], little = p[Fingers + 12], middle = (p[Fingers + 6] + p[Fingers + 9]) * .5f;
                var knuckles = Vector3.Normalize(index - little);
                var wrist = p[Hand] - middle;
                wrist = Vector3.Normalize(wrist - knuckles * Vector3.Dot(wrist, knuckles));
                HandFrame = Frame(knuckles, wrist);
                // Out through the palm. X of the frame is the back of the right hand.
                var palm = Vector3.Cross(wrist, knuckles) * (right ? -1 : 1);
                Out = -wrist;
                Little = Vector3.Dot(Vector3.Cross(-wrist, palm), knuckles) > 0 ? -1 : 1;
                Palm = palm;
                Grip = middle + wrist * (.010f * h) + palm * (Held + .0112f * h);
                // A narrower shaft seats against the pads just ahead of the
                // palm crease. The fingers can close further than on a rail.
                Handle = middle + wrist * (.009f * h) + palm * (WeaponFit.HandleRadius + .0127f * h);
                // Fingers close about the line of the knuckles.
                Curl = right ? -knuckles : knuckles;
                Curl = Vector3.Dot(Vector3.Cross(Curl, -wrist), palm) > 0 ? Curl : -Curl;
                var thigh = p[Thigh] - p[Shin];
                var shin = p[Shin] - p[Foot];
                ThighLength = thigh.Length();
                ShinLength = shin.Length();
                ThighAxis = thigh / ThighLength;
                ShinAxis = shin / ShinLength;
                ThighFrame = Frame(Vector3.Cross(Vector3.UnitX, thigh), thigh);
                ShinFrame = Frame(Vector3.Cross(Vector3.UnitX, shin), shin);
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
            eyes = (rest[(int)Joint.EyeL] + rest[(int)Joint.EyeR]) * .5f - skull;
            left = new Side(rest, false, h, figure, person.LeftSole);
            right = new Side(rest, true, h, figure, person.RightSole);
        }

        static Quaternion Head(in BodyPose pose) =>
            Then(About(Vector3.UnitX, -pose.HeadPitch), About(Vector3.UnitY, pose.HeadYaw));

        // Midpoint of the two eye joints, in metres. Available before
        // visibility, sleeve projection or a second solve of the whole rig.
        public Vector3 Eyes(in BodyPose pose) => pose.Head + Vector3.Transform(eyes, Head(pose));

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

        // Build the rotated axes together. They are the three rows of
        // the System.Numerics rotation and the columns of a skin matrix.
        internal static void Axes(Quaternion rotation, out Vector3 x, out Vector3 y, out Vector3 z)
        {
            float x2 = rotation.X + rotation.X, y2 = rotation.Y + rotation.Y, z2 = rotation.Z + rotation.Z;
            float xx = rotation.X * x2, yy = rotation.Y * y2, zz = rotation.Z * z2;
            float xy = rotation.X * y2, xz = rotation.X * z2, yz = rotation.Y * z2;
            float wx = rotation.W * x2, wy = rotation.W * y2, wz = rotation.W * z2;
            x = new Vector3(1 - yy - zz, xy + wz, xz - wy);
            y = new Vector3(xy - wz, 1 - xx - zz, yz + wx);
            z = new Vector3(xz + wy, yz - wx, 1 - xx - yy);
        }

        // Rotates the figure about a resting pivot, lands the pivot on `at`
        // and stretches along one resting direction.
        void Put(int bone, Quaternion rotation, Vector3 pivot, Vector3 at, Vector3 axis, float stretch)
        {
            Axes(rotation, out var x, out var y, out var z);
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

        // One bone after another, both 3 by 4 matrices by rows.
        static void Compose(float[] a, int i, float[] b, int j, float[] into, int k)
        {
            for (int row = 0; row < 3; row++, i += 4, k += 4)
            {
                float x = a[i], y = a[i + 1], z = a[i + 2];
                into[k] = x * b[j] + y * b[j + 4] + z * b[j + 8];
                into[k + 1] = x * b[j + 1] + y * b[j + 5] + z * b[j + 9];
                into[k + 2] = x * b[j + 2] + y * b[j + 6] + z * b[j + 10];
                into[k + 3] = x * b[j + 3] + y * b[j + 7] + z * b[j + 11] + a[i + 3];
            }
        }

        internal Vector3 Resting(int mark) => rest[mark];

        // World position of a resting point carried by a bone.
        internal Vector3 Carry(int bone, Vector3 p) => Position(Bones, bone * Stride, p) + Origin;

        // Mat contacts use the same packed weights as the visible figure.
        // Stay relative to the pelvis until after the last contribution.
        internal Vector3 Position(in FigureCorner corner)
        {
            var at = Vector3.Zero;
            uint bones = corner.Bones;
            for (uint weights = corner.Weights; weights != 0; weights >>= 8, bones >>= 8)
            {
                uint amount = weights & 255;
                if (amount != 0)
                    at += Position(Bones, (int)(bones & 255) * Stride, corner.At) * (amount / 255f);
            }
            return at;
        }

        static Vector3 Position(float[] a, int i, Vector3 p) =>
            new Vector3(a[i] * p.X + a[i + 1] * p.Y + a[i + 2] * p.Z + a[i + 3],
                        a[i + 4] * p.X + a[i + 5] * p.Y + a[i + 6] * p.Z + a[i + 7],
                        a[i + 8] * p.X + a[i + 9] * p.Y + a[i + 10] * p.Z + a[i + 11]);

        internal void Move(int bone, Vector3 p, Vector3 n, out Vector3 at, out Vector3 normal)
        {
            int i = bone * Stride;
            at = Position(Bones, i, p);
            normal = new Vector3(Bones[i] * n.X + Bones[i + 1] * n.Y + Bones[i + 2] * n.Z,
                                 Bones[i + 4] * n.X + Bones[i + 5] * n.Y + Bones[i + 6] * n.Z,
                                 Bones[i + 8] * n.X + Bones[i + 9] * n.Y + Bones[i + 10] * n.Z);
        }

        // `far` leaves out what nobody can see from there: fingers, eyes, lips.
        public void Solve(in BodyPose pose, bool far = false)
        {
            Origin = pose.Pelvis;
            var spine = pose.Chest - pose.Pelvis;
            var hipForward = Vector3.Lerp(Flat(pose.HipYaw), Vector3.UnitY, pose.Recline);
            var chestForward = Vector3.Lerp(Flat(pose.ChestYaw), Vector3.UnitY, pose.Recline);
            var torso = Frame(chestForward, spine);
            // The hips lead a lean by less than the ribs do, so the back curves.
            var upright = Vector3.Normalize(spine);
            if (pose.Recline == 0) upright = Vector3.Normalize(upright + Vector3.UnitY * .55f);
            var basin = Frame(hipForward, upright);
            if (pose.List != 0) basin = Then(About(Vector3.UnitZ, pose.List), basin);
            Put((int)Joint.Pelvis, basin, hips, pose.Pelvis);
            Put((int)Joint.Chest, torso, shoulders, pose.Chest);
            var middle = rest[(int)Joint.Waist];
            Put((int)Joint.Waist, Quaternion.Slerp(basin, torso, .5f), middle,
                Vector3.Lerp(Carry((int)Joint.Pelvis, middle), Carry((int)Joint.Chest, middle), .45f));

            var head = Head(pose);
            var nape = rest[(int)Joint.Neck];
            Put((int)Joint.Neck, Quaternion.Slerp(torso, head, .42f), nape, Carry((int)Joint.Chest, nape));
            Put((int)Joint.Head, head, skull, pose.Head);
            Face(pose, head, far);
            Cloth(pose, torso, head);

            chestRight = Vector3.Transform(Vector3.UnitX, torso);
            Arm(left, pose, false, torso, far);
            Arm(right, pose, true, torso, far);
            var across = Vector3.Transform(Vector3.UnitX, basin);
            Leg(left, pose.LeftFoot, across);
            Leg(right, pose.RightFoot, across);
            if (pose.Tumble != default) Roll(pose.Tumble, pose.TumbleAbout - Origin);
        }

        // Turns everything at once, for a body that goes over.
        void Roll(Vector3 axis, Vector3 about)
        {
            float angle = axis.Length();
            var q = About(axis / angle, angle);
            Axes(q, out var x, out var y, out var z);
            var move = about - Vector3.Transform(about, q);
            whole[0] = x.X; whole[1] = y.X; whole[2] = z.X; whole[3] = move.X;
            whole[4] = x.Y; whole[5] = y.Y; whole[6] = z.Y; whole[7] = move.Y;
            whole[8] = x.Z; whole[9] = y.Z; whole[10] = z.Z; whole[11] = move.Z;
            for (int i = 0; i < Figure.Bones; i++)
            {
                Array.Copy(Bones, i * Stride, part, 0, Stride);
                Compose(whole, 0, part, 0, Bones, i * Stride);
            }
        }

        readonly float[] whole = new float[Stride], part = new float[Stride];

        void Face(in BodyPose pose, Quaternion head, bool far)
        {
            if (far)
            {
                return;
            }
            var hinge = rest[(int)Joint.Head] - new Vector3(0, .004f * h, 0);
            // The central lower lip shares its weight with the cheeks and
            // chin. At full voice its arc is about 14 mm in an adult.
            Put((int)Joint.Jaw, Then(About(Vector3.UnitX, .18f * pose.Mouth), head), hinge, Carry((int)Joint.Head, hinge));
            float aside = BodyMotion.Delta(pose.EyeYaw - pose.HeadYaw), up = pose.EyePitch - pose.HeadPitch;
            aside = Math.Max(-.6f, Math.Min(.6f, aside));
            up = Math.Max(-.42f, Math.Min(.36f, up));
            // The upper lid rides on the eye and closes over it.
            // At rest it covers the top of the iris. Only fright shows the whole of it.
            float lid = .09f - .55f * up + (.53f + .55f * up) * pose.Blink;
            lid += .17f * pose.Face.Heavy * (1 - pose.Blink);
            var gaze = Then(Then(About(Vector3.UnitX, -up), About(Vector3.UnitY, aside)), head);
            var blink = Then(About(Vector3.UnitX, lid), head);
            for (int k = 0; k < 2; k++)
            {
                int eye = (int)Joint.EyeL + k, cover = (int)Joint.LidL + k;
                var at = Carry((int)Joint.Head, rest[eye]);
                Put(eye, gaze, rest[eye], at);
                Put(cover, blink, rest[eye], at);
                float side = Math.Sign(rest[eye].X), smile = pose.Face.Smile, wide = Math.Max(0, smile);
                Shift((int)Joint.BrowL + k, new Vector3(-.0016f * side * pose.Face.Knit, .0055f * pose.Face.Brow - .0026f * pose.Face.Knit, 0), side * .26f * pose.Face.Knit);
                Shift((int)Joint.LipL + k, new Vector3(.0036f * side * wide, (smile > 0 ? .0036f : .0034f) * smile + .0006f * pose.Mouth, -.0030f * wide), 0);
            }
            void Shift(int bone, Vector3 by, float roll) =>
                Put(bone, Then(About(Vector3.UnitZ, roll), head), rest[bone], Carry((int)Joint.Head, rest[bone] + by * h));
        }

        // A cape and a plait hang, whatever the back they lie on does.
        void Cloth(in BodyPose pose, Quaternion torso, Quaternion head)
        {
            var hang = Then(About(Vector3.UnitX, pose.Trail.Z), About(Vector3.UnitZ, -pose.Trail.X));
            float loose = 1 - pose.Recline;
            var plumb = Then(hang, Frame(Vector3.Transform(Vector3.UnitZ, torso), Vector3.UnitY));
            var nape = rest[(int)Joint.Cape];
            Put((int)Joint.Cape, Quaternion.Slerp(torso, plumb, .7f * loose), nape, Carry((int)Joint.Chest, nape));
            var knot = rest[(int)Joint.Tail];
            var follow = Quaternion.Slerp(Quaternion.Slerp(head, torso, .75f), plumb, .35f * loose);
            Put((int)Joint.Tail, follow, knot, Carry((int)Joint.Head, knot));
        }

        // Arms are solved again on the person's own bones. The grip stays put.
        void Arm(in Side side, in BodyPose pose, bool isRight, Quaternion torso, bool far)
        {
            var arm = isRight ? pose.RightArm : pose.LeftArm;
            var wrist = new Forearm(pose, isRight);
            var hand = From(side.HandFrame, Frame(wrist.PalmForward, wrist.PalmUp));
            // Unloaded hands hang a little in front of the sleeve, thumbs inward.
            bool armed = isRight && pose.SpearAxis.LengthSquared() > .5f;
            float hold = armed ? 1 : pose.Grip;
            if (pose.Line.Active) hold = pose.Line.Hold;
            if (pose.Tool.Hold > 0 && (pose.Tool.Hand != 0 ? (pose.Tool.Hand > 0) == isRight :
                    isRight || pose.Doing != Stint.Drink)) hold = Math.Max(hold, pose.Tool.Hold);
            bool lamp = !isRight && pose.Lantern.Hold > pose.Grip;
            if (lamp) hold = Math.Max(hold, pose.Lantern.Hold);
            if (hold < 1)
            {
                var loose = From(side.HandFrame, Frame(wrist.Forward, wrist.Up));
                loose = Then(loose, About(wrist.Up, (isRight ? -1 : 1) * .42f));
                hand = Quaternion.Slerp(loose, hand, hold);
            }
            // A rod lies in the palm, a ring in the crook of the fingers.
            bool shaft = armed || pose.Line.Active && isRight;
            bool cord = pose.Line.Active && !isRight;
            var grip = shaft ? side.Handle : cord ? FitCord(side) : lamp ?
                Vector3.Lerp(side.Grip, hook.Crook(side, rest, h), pose.Lantern.Hold - pose.Grip) : side.Grip;
            var knuckle = arm.Hand + Vector3.Transform(rest[side.Hand] - grip, hand);
            float open = Motion.Fingers.Opening(pose);
            if (pose.Tool.Cloth > 0)
            {
                bool pressing = (pose.Tool.Hand > 0) == isRight;
                float weight = pressing ? pose.Tool.Press : pose.Tool.Brace;
                open = weight;
                var boardAxis = pose.Tool.Axis;
                var knuckles = Vector3.Cross(Vector3.UnitY, boardAxis) * (isRight ? -1 : 1);
                var level = From(side.HandFrame, Frame(knuckles, -boardAxis));
                hand = Quaternion.Slerp(hand, level, weight);
                // Only the four fingers press the folded cloth. The
                // thumb lies clear beside it. Keep the whole free
                // hand over the wood until a call lifts that elbow.
                var pad = (isRight ? rightFist : leftFist).Pad(side, rest, h, pressing);
                var support = pressing ? pose.Tool.At.Y + TableSetting.Fold : pose.Tool.At.Y;
                var target = new Vector3(arm.Hand.X, support, arm.Hand.Z);
                var flat = target + Vector3.Transform(rest[side.Hand] - pad, level);
                knuckle = Vector3.Lerp(knuckle, flat, weight);
            }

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
            var forward = Vector3.Cross(chestRight, up);
            forward = forward.LengthSquared() < 1e-4f ? wrist.UpperForward : Vector3.Normalize(forward);
            var along = Vector3.Normalize(elbow - knuckle);
            Put(side.Arm, From(side.ArmFrame, Frame(forward, up)), rest[side.Arm], shoulder, side.ArmAxis, stretch);
            var fore = From(side.ForeFrame, Frame(Forearm.Transport(up, along, forward), along));
            // Half the turn of the wrist happens below the elbow.
            var turned = Quaternion.Conjugate(fore) * hand;
            float twist = 2 * Atan2(Vector3.Dot(new Vector3(turned.X, turned.Y, turned.Z), side.ForeAxis), turned.W);
            twist = BodyMotion.Delta(twist);
            Put(side.Fore, Then(About(side.ForeAxis, twist * .22f), fore), rest[side.Fore], elbow, side.ForeAxis, stretch);
            Put(side.Twist, Then(About(side.ForeAxis, twist * .66f), fore), rest[side.Fore], elbow, side.ForeAxis, stretch);
            Put(side.Hand, hand, rest[side.Hand], knuckle);
            if (isRight) { rightElbow = elbow; rightShoulder = shoulder; }
            else { leftElbow = elbow; leftShoulder = shoulder; }
            if (isRight) ClosedGrip = false;
            if (far) return;
            if (cord && lineFist == null) lineFist = new Curled(LiftNet.Cord);
            var fist = shaft ? toolFist : isRight ? rightFist : cord ? lineFist : lamp ? hook : leftFist;
            fist.Close(side, rest, h, hold, open);
            if (armed) ClosedGrip = fist.Closed && pose.Tumble == default && !pose.Line.Active && pose.Tool.Cloth <= 0;
            for (int i = 0; i < 15; i++)
                Compose(Bones, side.Hand * Stride, fist.Bones, i * Stride, Bones, (side.Fingers + i) * Stride);
        }

        const float Held = Harbor.RailThickness;
        static Vector3 FitCord(in Side side) => side.Grip + side.Palm * (LiftNet.Cord - Held);

        // Fingers against their own hand. They seldom change, so keep them.
        sealed class Curled
        {
            public readonly float[] Bones = new float[15 * Stride];
            readonly float[] bone = new float[Stride], closed = new float[15];
            readonly float thick;       // of what they close on, or nothing for a ring that hangs from them
            float hold = -1, open;
            public bool Closed => hold == 1 && open == 0;
            Vector3 thumb, crook, pads, whole;
            bool fitted;

            public Curled(float thick) => this.thick = thick;

            // Where a ring lies in the closed hand: on the middle bones of the
            // four fingers, against the inside of them.
            public Vector3 Crook(in Side side, Vector3[] rest, float h)
            {
                if (!fitted) Fit(side, rest, h);
                return crook;
            }

            // Fingers that carry a weight bend at the middle joint and hardly
            // at the knuckles. The thumb lies over the first of them.
            void Hook(in Side side, Vector3[] rest, float h)
            {
                for (int f = 1; f < 5; f++) { closed[3 * f] = .35f; closed[3 * f + 1] = 1.65f; closed[3 * f + 2] = .75f; }
                closed[0] = .25f; closed[1] = .35f; closed[2] = .30f;
                var along = Vector3.Normalize(rest[side.Fingers + 2] - rest[side.Fingers + 1]);
                var toward = side.Palm * Cos(.5f) + Vector3.Cross(side.Out, side.Palm) * (side.Little * Sin(.5f));
                thumb = Vector3.Normalize(Vector3.Cross(along, toward));
                Close(side, rest, h, 1, 0);
                crook = default;
                for (int f = 1; f < 5; f++)
                {
                    int i = 3 * f + 1;
                    Vector3 a = At(i, rest[side.Fingers + i]), b = At(i, rest[side.Fingers + i + 1]);
                    var inside = Vector3.Normalize(Vector3.Cross(side.Curl, b - a));
                    crook += (Vector3.Lerp(a, b, .45f) + inside * (.0076f * h + .004f)) * .25f;
                }
            }

            // Fit once in the open pose. Work in the hand's local
            // frame from the outer tip marks and a soft fingertip pad.
            public Vector3 Pad(in Side side, Vector3[] rest, float h, bool pressing)
            {
                if (pads == default)
                {
                    Close(side, rest, h, 0, 1);
                    var middle = (rest[side.Fingers + 6] + rest[side.Fingers + 9]) * .5f;
                    float extent = 0, depth = 0;
                    for (int i = 1; i < 5; i++)
                    {
                        var tip = At(3 * i + 2, rest[side.Tip + i]) - middle;
                        extent = Max(extent, Vector3.Dot(tip, side.Out));
                        depth = Max(depth, Vector3.Dot(tip, side.Palm));
                    }
                    pads = middle + side.Palm * (depth + .001f * h) + side.Out * (.68f * extent);
                    var thumbPad = At(2, rest[side.Tip]) - middle;
                    depth = Max(depth, Vector3.Dot(thumbPad, side.Palm));
                    whole = middle + side.Palm * (depth + .003f * h) + side.Out * (.32f * extent);
                }
                return pressing ? pads : whole;
            }

            Vector3 At(int bone, Vector3 p) => Position(Bones, bone * Stride, p);

            // Lay each part of a finger along the round thing in the palm.
            void Fit(in Side side, Vector3[] rest, float h)
            {
                fitted = true;
                if (thick <= 0) { Hook(side, rest, h); return; }
                bool handle = thick == WeaponFit.HandleRadius;
                var center = handle ? side.Handle : thick == LiftNet.Cord ? FitCord(side) : side.Grip;
                float around = thick + .0076f * h;
                for (int f = 1; f < 5; f++)
                {
                    var from = rest[side.Fingers + 3 * f] - center;
                    float x = Vector3.Dot(from, side.Out), y = Vector3.Dot(from, side.Palm), before = 0;
                    for (int k = 0; k < 3; k++)
                    {
                        int i = 3 * f + k;
                        var bone = (k < 2 ? rest[side.Fingers + i + 1] : rest[side.Tip + f]) - rest[side.Fingers + i];
                        float ahead = Vector3.Dot(bone, side.Out), down = Vector3.Dot(bone, side.Palm);
                        float length = Sqrt(ahead * ahead + down * down), was = Atan2(down, ahead);
                        float away = Sqrt(x * x + y * y), clear = f == 1 ? around + (handle ? .0008f : .0012f) * h : around;
                        float turn = Atan2(-y, -x) - Asin(Math.Min(1, clear / away)) - was - before;
                        turn = Math.Max(0, Math.Min(1.75f, BodyMotion.Delta(turn)));
                        closed[i] = turn;
                        before += turn;
                        x += length * Cos(was + before);
                        y += length * Sin(was + before);
                    }
                    if (handle)
                    {
                        // The tangents fit the bones. Bring the pads round
                        // them together. The index starts furthest spread,
                        // the shorter little finger needs more at its base.
                        closed[3 * f + 1] += f == 1 ? .28f : f == 4 ? .18f : .12f;
                        closed[3 * f + 2] += f == 1 ? .24f : .14f;
                    }
                }
                // The thumb comes round the other way until it touches. Try
                // the directions it can swing in and keep the best fit.
                Span<Vector3> at = stackalloc Vector3[4], next = stackalloc Vector3[4];
                Span<float> angles = stackalloc float[3];
                var axis = Vector3.Cross(side.Out, side.Palm);
                var along = Vector3.Normalize(rest[side.Fingers + 2] - rest[side.Fingers + 1]);
                around = thick + (handle ? .008f : .0066f) * h;
                float best = 9;
                int ways = handle ? 24 : 12;
                for (int way = 0; way < ways; way++)
                {
                    float bearing = way * (2.4f / ways) - .6f;
                    var toward = side.Palm * Cos(bearing) + axis * (side.Little * Sin(bearing));
                    var hinge = Vector3.Normalize(Vector3.Cross(along, toward));
                    var swing = About(hinge, .05f);
                    float miss = 0;
                    for (int k = 0; k < 4; k++) at[k] = (k < 3 ? rest[side.Fingers + k] : rest[side.Tip]) - center;
                    for (int k = 0; k < 3; k++)
                    {
                        float angle = 0, most = k == 0 ? .7f : 1.2f, near = Clearance(at[k], at[k + 1]);
                        while (near > around && angle < most)
                        {
                            for (int j = k + 1; j < 4; j++) next[j] = at[k] + Vector3.Transform(at[j] - at[k], swing);
                            float closer = Clearance(at[k], next[k + 1]);
                            if (closer < around) break;
                            near = closer;
                            angle += .05f;
                            for (int j = k + 1; j < 4; j++) at[j] = next[j];
                        }
                        angles[k] = angle;
                        if (k > 0) miss += Abs(near - around);
                    }
                    if (miss >= best) continue;
                    best = miss;
                    thumb = hinge;
                    for (int k = 0; k < 3; k++) closed[k] = angles[k];
                }

                float Clearance(Vector3 a, Vector3 b)
                {
                    float near = 1;
                    for (int s = 1; s <= 4; s++)
                    {
                        var p = Vector3.Lerp(a, b, s * .25f);
                        near = Math.Min(near, (p - axis * Vector3.Dot(p, axis)).Length());
                    }
                    return near;
                }
            }

            public void Close(in Side side, Vector3[] rest, float h, float hold, float open)
            {
                if (Abs(hold - this.hold) < .004f && Abs(open - this.open) < .004f) return;
                if (!fitted) Fit(side, rest, h);
                this.hold = hold;
                this.open = open;
                hold = hold * hold * (3 - 2 * hold);
                for (int f = 0; f < 5; f++)
                    for (int k = 0; k < 3; k++)
                    {
                        int i = 3 * f + k;
                        // Let go, a hand half closes, and the little finger the most.
                        float relaxed = f == 0 ? (k == 0 ? .16f : .30f) : (k == 0 ? .24f : k == 1 ? .42f : .24f) + .055f * f;
                        float angle = relaxed + (closed[i] - relaxed) * hold;
                        angle += ((f == 0 ? -.10f : .05f) - angle) * open;
                        var pivot = rest[side.Fingers + i];
                        var q = About(f == 0 ? thumb : side.Curl, angle);
                        // Loose fingers lie together. Those of the model are spread.
                        if (k == 0)
                        {
                            var finger = rest[side.Fingers + i + 1] - pivot;
                            float apart = Atan2(Vector3.Dot(finger, Vector3.Cross(side.Palm, side.Out)), Vector3.Dot(finger, side.Out));
                            q = Then(About(side.Palm, (f == 0 ? -.50f * (1 - hold) : -1.04f) * apart * (1 - .6f * open)), q);
                        }
                        Axes(q, out var x, out var y, out var z);
                        var move = pivot - (x * pivot.X + y * pivot.Y + z * pivot.Z);
                        bone[0] = x.X; bone[1] = y.X; bone[2] = z.X; bone[3] = move.X;
                        bone[4] = x.Y; bone[5] = y.Y; bone[6] = z.Y; bone[7] = move.Y;
                        bone[8] = x.Z; bone[9] = y.Z; bone[10] = z.Z; bone[11] = move.Z;
                        if (k == 0) Array.Copy(bone, 0, Bones, i * Stride, Stride);
                        else Compose(Bones, (i - 1) * Stride, bone, 0, Bones, i * Stride);
                    }
            }
        }

        // The owner's own arms, with each upper sleeve swung about the real
        // elbow until its shoulder seam is below the bottom of the picture.
        internal void Sleeves(float[] into, Vector3 eye, Vector3 inward, float cap)
        {
            Array.Copy(Bones, into, into.Length);
            Sleeve(left, leftShoulder, leftElbow);
            Sleeve(right, rightShoulder, rightElbow);
            void Sleeve(in Side side, Vector3 shoulder, Vector3 elbow)
            {
                var seam = inward == default ? shoulder : Seam(shoulder, elbow, eye, inward, cap);
                var axis = seam - elbow;
                var forward = Vector3.Cross(chestRight, axis);
                int at = side.Arm * Stride;
                Put(side.Arm, From(side.ArmFrame, Frame(forward, axis)), rest[side.Arm], seam,
                    side.ArmAxis, axis.Length() / side.Upper);
                for (int i = 0; i < Stride; i++) (into[at + i], Bones[at + i]) = (Bones[at + i], into[at + i]);
            }
        }

        // The eye stays on the player's support as the hips and head pitch
        // forward. Find where the sleeve has to end to leave the picture.
        internal static Vector3 Seam(Vector3 shoulder, Vector3 elbow, Vector3 eye, Vector3 inward, float radius)
        {
            float excess = Vector3.Dot(shoulder - eye, inward) + radius + 0.001f;
            if (excess <= 0) return shoulder;
            var axis = shoulder - elbow;
            float height = Vector3.Dot(axis, inward);
            var tangent = axis - inward * height;
            height -= excess;
            float span2 = axis.LengthSquared() - height * height;
            // A wide, steep downward look can put the elbow more than one
            // sleeve length inside the view. Extend only to the nearest seam.
            var edge = elbow + inward * height;
            if (span2 <= 0) return edge;
            if (tangent.LengthSquared() < 1e-8f)
                tangent = Vector3.Cross(inward, Abs(inward.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX);
            return edge + tangent * Sqrt(span2 / tangent.LengthSquared());
        }

        void Leg(in Side side, in FootPose foot, Vector3 across)
        {
            var hip = Carry((int)Joint.Pelvis, rest[side.Thigh]);
            // Bent legs settle where the pose put the knee. Straight ones never lock.
            var thigh = hip - foot.Knee;
            var shin = foot.Knee - foot.Ankle;
            Put(side.Thigh, From(side.ThighFrame, Frame(Vector3.Cross(across, thigh), thigh)), rest[side.Thigh], hip,
                side.ThighAxis, thigh.Length() / side.ThighLength);
            var toes = Vector3.Cross(Vector3.Cross(foot.Normal, foot.Forward), shin);
            var ahead = Vector3.Lerp(Vector3.Normalize(Vector3.Cross(across, shin)), toes, .4f);
            Put(side.Shin, From(side.ShinFrame, Frame(ahead, shin)), rest[side.Shin], foot.Knee,
                side.ShinAxis, shin.Length() / side.ShinLength);
            var sole = Frame(foot.Forward, foot.Normal);
            // Whatever the build or the boot, its sole meets the ground.
            var ankle = rest[side.Foot];
            ankle.Y = side.Sole + .048f * h;
            Put(side.Foot, sole, ankle, foot.Ankle);
            // A rolling foot leaves its toes on the ground.
            float dip = Math.Max(0, Math.Min(1.15f, foot.Roll));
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
