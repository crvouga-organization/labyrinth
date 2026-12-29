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
        public readonly bool Issued, Stacked;
        public readonly float HalfWidth;
        public bool Active => Headward.Squared > 0.5f;

        public BedSupport(Point bed, Point headward, float matY, Point pillow, float pillowY)
            : this(bed, headward, matY, pillow, pillowY, Interior.MatLength, false) { }

        BedSupport(Point bed, Point headward, float matY, Point pillow, float pillowY, float length, bool issued,
                   float halfWidth = 0, bool stacked = false)
        {
            if (!bed.Finite || !pillow.Finite || !headward.Finite || Abs(headward.Squared - 1) > 0.001f ||
                !Finite(matY) || !Finite(pillowY) || pillowY <= matY || !Finite(length) || length <= 0)
                throw new ArgumentException("Invalid bed support");
            Bed = bed; Headward = headward; Pillow = pillow;
            MatY = matY; PillowY = pillowY;
            HalfLength = length * 0.5f; Issued = issued; Stacked = stacked;
            HalfWidth = halfWidth > 0 ? halfWidth : issued ? .42f : Interior.MatWidth * .5f;
        }

        public static BedSupport AtHut(WoodlandHut home) => new BedSupport(
            home.Bed, home.Front, home.Deck + WoodlandHut.Quilt, home.Roll, home.Deck + WoodlandHut.HeadY,
            1.864f, false, .492f);

        public static BedSupport Aboard(in ShipBerth berth) => new BedSupport(
            berth.Center, new Point(0,-1), berth.MatY, berth.Pillow, berth.PillowY, 2 * berth.Half.Z, false, berth.Half.X, berth.Number > 0);

        // StreetFronts.Entry gives issued beds a shorter, narrower roll.
        // The curved bolster sits 212 mm in from the end even in a shallow room.
        public static BedSupport Centred(Point at, Point axis, float floor, float halfDepth)
        {
            float length = Min(1.90f, 2 * halfDepth - 0.67f);
            Point bolster = at + axis * (0.5f * length - 0.212f);
            return new BedSupport(at, axis, floor + 0.054f, bolster, floor + 0.153f, length, true);
        }
    }

    // How thick somebody is where they lie, in metres from each joint of the
    // pose down to the mat. Measured by laying the dressed person down: a
    // braid, a coat hem and a boot heel are not in the skeleton.
    internal readonly struct SleepFit
    {
        public readonly float Skull, Bolster, Collar, Back, Seat, Elbow, Palm, Heel;
        public const float Tilt = 0.095f, Splay = 0.19f;

        internal static float HeadOffset(float h) => 0.091f * h - 0.202f;

        // The old pillow has four strips in each direction. Interpolate
        // the sampled parabola through its centre, half-radius and edge.
        static float Loft(float distance, float radius)
        {
            float t = Min(Abs(distance) / radius, 1);
            return 1 - Max(0.5f * t, 1.5f * t - 0.5f);
        }

        SleepFit(float skull, float bolster, float collar, float back, float seat, float elbow, float palm, float heel)
        {
            Skull = skull; Bolster = bolster; Collar = collar; Back = back; Seat = seat; Elbow = elbow; Palm = palm; Heel = heel;
        }

        internal SleepFit(Outfit cut)
        {
            float h = cut.Shape.Height;
            // Start from an ordinary build, then lower each part onto the mat.
            var fit = new SleepFit(.062f * h, .055f * h, .04f * h, .07f * h, .075f * h, .035f * h, .03f * h, .05f * h);
            var bed = new BedSupport(default, new Point(0, 1), 0, new Point(0, .738f), .099f);
            var input = new BodyInput(default, 0, 0, default, default, default) { Bed = bed };
            var rig = new FigureRig(cut.Figure, cut.Body);
            var corners = cut.Body.Corners;
            var lies = new ushort[corners.Length];
            int count = 0;
            var known = new bool[corners.Length];
            // Start with the middle mesh. Only rolled sleeves need extra
            // points from the fine mesh. A soft corner passes through the
            // bedding at either level, so ask once even if several faces use it.
            for (int level = 1; level >= 0; level--)
                foreach (ushort f in cut.Body.Faces[level])
                {
                    if (known[f]) continue;
                    known[f] = true;
                    var on = (Joint)(corners[f].Bones & 255);
                    if (level == 0 && !(on is Joint.ForeL or Joint.TwistL or Joint.ForeR or Joint.TwistR)) continue;
                    if (!cut.Body.Yields(f)) lies[count++] = f;
                }
            for (int pass = 0; pass < 3; pass++)
            {
                var pose = new BodyMotion(cut.Shape, fit).Step(input, 0);
                rig.Solve(pose);
                float skull = 1, bolster = 1, collar = 1, back = 1, seat = 1, elbow = 1, palm = 1, heel = 1;
                for (int j = 0; j < count; j++)
                {
                    ref readonly var v = ref corners[lies[j]];
                    var at = rig.Position(v) + rig.Origin;
                    float y = at.Y;
                    var joint = (Joint)(v.Bones & 255);
                    if (joint >= Joint.FingersL) joint = Joint.HandL;
                    switch (joint)
                    {
                        case Joint.Head: case Joint.Jaw:
                            skull = Min(skull, y - bed.PillowY);
                            float drop = 0.091f * (1 - Loft(at.X, 0.312f) * Loft(at.Z - bed.Pillow.Z, 0.173f));
                            bolster = Min(bolster, y - bed.PillowY + drop);
                            break;
                        case Joint.Neck: collar = Min(collar, y - bed.PillowY); break;
                        case Joint.Chest: case Joint.ClavL: case Joint.ClavR: case Joint.ArmL: case Joint.ArmR: back = Min(back, y); break;
                        case Joint.Waist: case Joint.Pelvis: case Joint.ThighL: case Joint.ThighR: seat = Min(seat, y); break;
                        case Joint.ForeL: case Joint.ForeR: case Joint.TwistL: case Joint.TwistR: elbow = Min(elbow, y); break;
                        case Joint.HandL: case Joint.HandR: palm = Min(palm, y); break;
                        case Joint.FootL: case Joint.FootR: case Joint.ToeL: case Joint.ToeR: heel = Min(heel, y); break;
                    }
                }
                const float clear = .001f;
                fit = new SleepFit(fit.Skull - skull + clear, fit.Skull - bolster + clear, Max(0, fit.Collar - collar + clear), fit.Back - back + clear,
                    fit.Seat - seat + clear, fit.Elbow - elbow + clear, fit.Palm - palm + clear, fit.Heel - heel + clear);
            }
            this = fit;
        }
    }

    public sealed partial class BodyMotion
    {
        SleepFit padding;
        Point aisle;
        BedSupport bed;
        float settling, turnAngle, listeningYaw;
        bool onRoll;
        const float SeatedOnRoll = .64f;

        // Share only a supported rest with the camera. A fall also
        // reclines the body, but has its own spectator and recovery rules.
        public float Resting => ready && down == 0 ? Ease(2 * Max(seated, settling)) : 0;

        // Keep the shoulders free until the body has risen. A bench, a
        // fall and a late hour alone are no reason to set down a load.
        public Outfit Clothing(Outfit day) => settling > 0 ? day.Night : day;

        // Armour can change after a sailor boards. Take the support
        // heights of the current coat without starting the pose again.
        public void FitBed(Outfit day) => padding = day.Night.Bedding;

        public BodyMotion(Outfit outfit) : this(outfit.Shape, outfit.Night.Bedding)
        {
            girth = outfit.Body.Girth;
            var marks = outfit.Body.Marks;
            var skull = new Vector3(0, marks[outfit.Figure.Mark("crown")].Y - .074f * shape.Height,
                (marks[(int)Joint.ThighL].Z + marks[(int)Joint.ThighR].Z) * .5f + HeadRest.Z * shape.Height);
            lips = (marks[(int)Joint.LipL] + marks[(int)Joint.LipR]) * .5f - skull;
        }

        internal BodyMotion(BodyShape shape, SleepFit padding) : this(shape)
        {
            this.padding = padding;
        }

        // Lower the hips first and draw the heels out along the mat. Only
        // then roll the spine down to the bolster. A new observation after
        // a cut starts at the confirmed endpoint. A wake reverses the arc.
        void Settle(ref BodyPose pose, in BodyInput input, float dt, bool cut)
        {
            if (padding.Skull == 0 || input.LoadKg != 0 || input.Handles.Active)
            {
                settling = 0;
                return;
            }
            bool asleep = input.Bed.Active && input.Velocity.Squared == 0;
            if (asleep)
            {
                bed = input.Bed;
                aisle = input.Position;
            }
            bool upright = asleep && input.SittingUp && !bed.Stacked;
            if (cut || settling == 0 || settling == 1)
            {
                onRoll = upright;
                listeningYaw = 0;
            }
            else if (upright) onRoll = true;
            float goal = upright ? SeatedOnRoll : asleep ? 1 : 0;
            bool turning = settling > 0 && settling < 0.42f;
            settling = input.BedPhase ?? (cut ? goal : Clamp(goal, settling - .65f * dt, settling + .46f * dt));
            if (settling == 0) return;

            float turn = Ease(settling / 0.42f);
            float sit = Ease((settling - 0.09f) / 0.54f);
            float lie = onRoll ? Ease((settling - SeatedOnRoll) / (1 - SeatedOnRoll)) :
                Ease((settling - 0.41f) / 0.59f);
            if (bed.Stacked)
            {
                // A box berth is too low for an upright entry. Roll
                // lengthwise in the aisle, then slide in under the board.
                lie = Ease((settling - .20f) / .59f);
                sit = Ease((settling - .55f) / .45f);
            }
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
            if (onRoll)
            {
                float aim = upright && input.Gaze.Squared > .01f ? Delta(input.Gaze.Yaw - face) : 0;
                aim = Clamp(aim, -.85f, .85f);
                listeningYaw = cut ? aim : listeningYaw + (aim - listeningYaw) * Follow(6, dt);
                float interest = sit * (1 - lie) * listeningYaw;
                pose.HeadYaw += .78f * interest;
                pose.EyeYaw += interest;
            }
            pose.Recline = lie;
            if (asleep && settling == 1) pose.Life = Condition.Asleep;
            pose.HeadPitch += (PI * 0.5f - SleepFit.Tilt - pose.HeadPitch) * lie;
            pose.EyePitch += (pose.HeadPitch - pose.EyePitch) * sit;
            pose.Blink += (1 - pose.Blink) * (onRoll ? lie : Ease((settling - 0.54f) / 0.46f));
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
            // On waking the sailor can already be walking. Start the
            // roll at the actual ladder and add the movement separately
            // so the body never has to catch up in one final lurch.
            var walk = bed.Stacked ? XYZ(input.Position - aisle) : default;
            pose.Pelvis = Vector3.Lerp(pose.Pelvis - walk, pelvis, sit);
            float pass = 0;
            if (bed.Stacked)
            {
                pose.Pelvis.X += walk.X * (1 - settling * settling);
                float liftTo = start.Y + (pelvis.Y - start.Y) * lie;
                float overhead = Harbor.Deck - ShipLayout.DeckThickness - .18f;
                pose.Pelvis.Y = Min(liftTo, overhead - shoulders.Y - collar.Y - skull.Y);

                // Gather at the opening before rolling in. From the end
                // of the aisle a diagonal move to the pillow would take
                // the head through the headboard or the curtain stays.
                pass = Ease((settling - .12f) / .51f) * (1 - Ease((settling - .76f) / .24f));
                var crown = pose.Pelvis + shoulders + collar + skull;
                var entry = XYZ(bed.Bed) + along * (.2f * bed.HalfLength);
                float through = Ease((settling - .32f) / .24f);
                float roll = OverRail(pose.Pelvis) * through;
                pose.Pelvis.Y += roll;
                pose.Pelvis += along * (Vector3.Dot(entry - crown, along) * pass);
                // Raise the hips over the guard while keeping the head
                // below the curtain rod. Leave the settled pose untouched.
                float duck = bed.MatY > ShipLayout.Floor + ShipBerth.Tier
                    ? Max(0, crown.Y - bed.MatY - padding.Skull) * through * (1 - Ease((settling - .83f) / .17f)) : 0;
                if (duck + roll > 0)
                {
                    float y = Max(-shoulders.Length(), shoulders.Y - duck - roll);
                    var flat = shoulders - shoulders.Y * up;
                    float reach = Sqrt(Max(0, shoulders.LengthSquared() - y * y));
                    shoulders = up * y + (flat.LengthSquared() < 1e-8f ? along : Vector3.Normalize(flat)) * reach;
                }
            }
            // Give the head the first quarter of the rise to clear the
            // end board. Spread the distance walked along the aisle at
            // a constant pace over the remaining three quarters.
            float released = 1 - settling;
            float travel = released > .25f ? walk.Z * ((released - .25f) / (.75f * released)) : 0;
            pose.Pelvis.Z += travel;
            pose.Chest = pose.Pelvis + shoulders;
            pose.Neck = pose.Chest + collar;
            pose.Head = pose.Neck + skull;
            var forward = XYZ(Point.Forward(pose.HipYaw));
            var across = Vector3.Cross(up, forward);
            var pole = Vector3.Normalize(Vector3.Lerp(forward, up, onRoll ? sit : lie));
            float legroom = bed.HalfLength + Vector3.Dot(pelvis - XYZ(bed.Bed), along);
            if (bed.Stacked)
            {
                // Keep the bent knees toward the aisle while the feet
                // pass the end board, then roll them up under the deck.
                var side = XYZ(bed.Headward.Right);
                float outward = Sign(Vector3.Dot(start - walk - XYZ(bed.Bed), side));
                pole += side * (outward * pass * (1 + 2 * Ease((settling - .42f) / .24f)));
                legroom = Min(legroom, bed.HalfLength + Vector3.Dot(pose.Pelvis - XYZ(bed.Bed), along) + travel);
            }
            pose.LeftFoot = FoldLeg(pose.LeftFoot, start, pose.Pelvis, -across, pole, forward, -1, rotate, legroom);
            pose.RightFoot = FoldLeg(pose.RightFoot, start, pose.Pelvis, across, pole, forward, 1, rotate, legroom);
            var arm = XYZ(Point.Forward(pose.ChestYaw).Right);
            pose.LeftArm = FoldArm(pose.LeftArm, pose.Chest, -arm, forward, -1, sit, lie, rotate, chest.Y);
            pose.RightArm = FoldArm(pose.RightArm, pose.Chest, arm, forward, 1, sit, lie, rotate, chest.Y);
        }

        float OverRail(Vector3 limb)
        {
            float outside = Abs(Vector3.Dot(limb - XYZ(bed.Bed), XYZ(bed.Headward.Right)));
            // A 118 mm guard stands just outside the mattress.
            // Lift a boot width before it and ease down once inside.
            return .16f * Ease((.29f - Abs(outside - bed.HalfWidth - .018f)) / .20f);
        }

        static float Run(float length, float dy, float across) =>
            Sqrt(Max(0, length * length - dy * dy - across * across));

        FootPose FoldLeg(in FootPose foot, Vector3 start, Vector3 pelvis, Vector3 side, Vector3 pole,
                         Vector3 forward, int sign, Quaternion turn, float legroom)
        {
            var up = Vector3.UnitY;
            float h = shape.Height;
            float tuck = sign == leadingHand ? .14f : .21f;
            float slide = Ease((settling - tuck) / (onRoll ? SeatedOnRoll - tuck : .68f));
            var offset = Vector3.Transform(foot.Hip - start, turn);
            var hip = pelvis + Vector3.Lerp(offset, side * (shape.Hips * 0.5f), slide);
            float apart = h * 0.023f;
            float dy = bed.MatY + padding.Heel - hip.Y;
            if (bed.Stacked) dy = Min(0, dy);
            // A tall sleeper draws the knees up to fit the remaining
            // distance from the hips to the footboard.
            float edge = legroom - shape.Ankle - 0.022f;
            float reach = shape.Thigh + shape.Shin - 0.006f * h;
            float run = Min(edge, Run(reach, dy, apart)) - (sign == leadingHand ? 0.013f * h : 0);
            if (onRoll) run -= .09f * h * (1 - Ease((settling - SeatedOnRoll) / (1 - SeatedOnRoll)));
            var heel = hip + up * dy + side * apart + forward * run;
            Vector3 ankle;
            if (bed.Stacked)
            {
                // Swing around the moving hip. Lifting a foot anchored
                // to the floor here can reverse a knee halfway through.
                float rise = Ease((settling - (sign == leadingHand ? .12f : .19f)) / .46f);
                ankle = Vector3.Lerp(hip + Vector3.Transform(foot.Ankle - foot.Hip, turn), heel, rise);
                ankle.Y += OverRail(ankle) * rise * (1 - Ease((settling - .90f) / .10f));
            }
            else
            {
                ankle = Vector3.Lerp(start + Vector3.Transform(foot.Ankle - start, turn), heel, slide);
                ankle.Y += (bed.MatY - foot.Sole.Y) * Ease(settling / .105f) * (1 - slide)
                           + 0.19f * slide * (1 - slide);
            }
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
            // Brace on the palms once the hips take weight. Release
            // that contact gradually as the forearms settle on the roll.
            float brace = onRoll ? sit * (1 - lie) : 0;
            float palmY = bed.MatY + padding.Palm + .001f + (1 - lie) * .009f * h * (1 - .9f * brace);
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
