using System;
using System.Numerics;
using Labyrinth.Contracts;
using Labyrinth.Life;
using Labyrinth.Motion;
using Labyrinth.Player;
using static System.MathF;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // Observe the tailored surface in the same joint frames and two-bone
        // weights that BodyView uses. Joint centres would miss loose sleeves,
        // a braid behind the head and the back of each boot.
        sealed class SleepClearance
        {
            readonly Matrix4x4[] joints = new Matrix4x4[(int)Bone.Count];
            public float Width, Foot, Crown, Head, Hand, Elbow, Shoulder, Heel, Low;
            public float EndMargin = float.PositiveInfinity, SideMargin = float.PositiveInfinity;
            public string Lowest;

            void Place(Bone bone, Vector3 at, Vector3 axis, Vector3 forward)
            {
                var y = Vector3.Normalize(axis);
                var x = Vector3.Normalize(Vector3.Cross(y, forward));
                var z = Vector3.Cross(x, y);
                joints[(int)bone] = new Matrix4x4(x.X, x.Y, x.Z, 0, y.X, y.Y, y.Z, 0,
                                                  z.X, z.Y, z.Z, 0, at.X, at.Y, at.Z, 1);
            }

            // Test the actual two triangles per panel on the older pillow.
            // The diagonal joins the second and fourth corners of each
            // square because StreetFronts.Entry winds its surface upwards.
            static float BolsterDrop(float x, float z)
            {
                float i = Min(1, Floor(2 * x)) * 0.5f, j = Min(1, Floor(2 * z)) * 0.5f;
                float u = (x - i) * 2, v = (z - j) * 2;
                float Drop(float a, float b) => 0.091f * (1 - (1 - a * a) * (1 - b * b));
                float right = Drop(i + 0.5f, j), top = Drop(i, j + 0.5f);
                return u + v <= 1
                    ? Drop(i, j) * (1 - u - v) + right * u + top * v
                    : Drop(i + 0.5f, j + 0.5f) * (u + v - 1) + right * (1 - v) + top * (1 - u);
            }

            public void Observe(Outfit cut, BodyPose p, BedSupport bed, bool settled = true)
            {
                var up = Vector3.UnitY;
                var shape = cut.Shape;
                var spine = p.Chest - p.Pelvis;
                var hips = Vector3.Lerp(BodyMotion.XYZ(Point.Forward(p.HipYaw)), up, p.Recline);
                var torso = Vector3.Lerp(BodyMotion.XYZ(Point.Forward(p.ChestYaw)), up, p.Recline);
                Place(Bone.Pelvis, p.Pelvis, spine, hips);
                Place(Bone.Chest, p.Chest, spine, torso);
                Place(Bone.Neck, p.Neck, spine, torso);
                var q = Quaternion.CreateFromYawPitchRoll(p.HeadYaw, -p.HeadPitch, 0);
                var face = Vector3.Transform(Vector3.UnitZ, q);
                var crown = Vector3.Transform(up, q);
                Place(Bone.Head, p.Head, crown, face);
                Place(Bone.Mouth, p.Head + Vector3.Transform(FaceRig.Mouth * (shape.Height * 0.001f), q), crown, face);
                void Side(Bone arm, Bone leg, ArmPose hand, FootPose foot)
                {
                    var wrist = new Forearm(p, arm == Bone.ArmR);
                    Place(arm, hand.Shoulder, hand.Shoulder - hand.Elbow, wrist.UpperForward);
                    Place(arm + 1, hand.Elbow, wrist.Up, wrist.SleeveForward);
                    Place(arm + 2, hand.Hand, wrist.PalmUp, wrist.PalmForward);
                    Place(leg, foot.Hip, foot.Hip - foot.Knee, hips);
                    Place(leg + 1, foot.Knee, foot.Knee - foot.Ankle, hips);
                    Place(leg + 2, foot.Ankle, foot.Normal, foot.Forward);
                }
                Side(Bone.ArmL, Bone.ThighL, p.LeftArm, p.LeftFoot);
                Side(Bone.ArmR, Bone.ThighR, p.RightArm, p.RightFoot);
                Span<float> nearest = stackalloc float[(int)Bone.Count];
                nearest.Fill(10);
                float shoulder = 1;
                float pillowAt = (bed.Pillow - bed.Bed).Dot(bed.Headward);
                float pillowSide = bed.Issued ? 0.312f : Interior.PillowWidth / 2;
                float pillowEnd = bed.Issued ? 0.173f : Interior.PillowLength / 2;
                for (int i = 0; i < cut.Count; i++)
                {
                    var v = cut[i];
                    if (v.Joint >= Bone.EyeL && v.Joint <= Bone.IrisR) continue;
                    float weight = SkinBinding.Share(shape, v.Joint, v.At, false, out var other);
                    Fingers.Relax(v, shape.Height, out var relax, out _);
                    var at = v.At + relax;
                    var world = Vector3.Transform(at, joints[(int)v.Joint]);
                    if (weight > 0)
                    {
                        var b = at + SkinBinding.Origin(shape, v.Joint) - SkinBinding.Origin(shape, other);
                        world = Vector3.Lerp(world, Vector3.Transform(b, joints[(int)other]), weight);
                    }
                    var offset = new Point(world.X, world.Z) - bed.Bed;
                    float along = offset.Dot(bed.Headward);
                    float side = -offset.Dot(bed.Headward.Right);
                    float across = Abs(side);
                    Width = Max(Width, across);
                    Foot = Max(Foot, -along);
                    Crown = Max(Crown, along);
                    if (settled)
                    {
                        EndMargin = Min(EndMargin, bed.HalfLength - Abs(along));
                        SideMargin = Min(SideMargin, bed.HalfWidth - across);
                    }
                    bool pillow = Abs(along - pillowAt) <= pillowEnd && across <= pillowSide;
                    float clearance = world.Y - (pillow ? bed.PillowY : bed.MatY);
                    if (pillow && bed.Issued)
                        clearance += BolsterDrop(side / pillowSide, (pillowAt - along) / pillowEnd);
                    if (v.Joint == Bone.Chest && v.At.Y >= -0.10f * shape.Height)
                        shoulder = Min(shoulder, clearance);
                    if (v.Joint != Bone.Head || pillow)
                        nearest[(int)v.Joint] = Min(nearest[(int)v.Joint], clearance);
                    if (clearance < Low)
                        Lowest = $"{shape.Identity} {v.Joint} at {along:F3}/{across:F3}m";
                    Low = Min(Low, clearance);
                }
                if (!settled) return;
                Head = Max(Head, Abs(nearest[(int)Bone.Head]));
                Hand = Max(Hand, Max(Abs(nearest[(int)Bone.HandL]), Abs(nearest[(int)Bone.HandR])));
                Shoulder = Max(Shoulder, Abs(shoulder));
                Elbow = Max(Elbow, Max(Abs(nearest[(int)Bone.SleeveL]), Abs(nearest[(int)Bone.SleeveR])));
                Heel = Max(Heel, Max(Abs(nearest[(int)Bone.BootL]), Abs(nearest[(int)Bone.BootR])));
            }
        }

        static void CheckRestObservation(ISettlement town, in Resident resident)
        {
            var r = resident;
            ActorPose Pose(Job job, Point at, float kg = 0, float? bottom = null) =>
                new ActorPose(r.Id, ActorKind.Resident, new PropPose(at, bottom ?? r.Y, r.Yaw),
                              r.Velocity, r.Gaze, kg, r.Phase, pose: (byte)job);
            BodyInput At(ActorPose actor)
            {
                var input = new BodyInput(actor.Body.At, actor.Body.Bottom, actor.Body.Yaw, actor.Velocity, default, default);
                WorkObservation.Bedroom(town, actor, ref input);
                return input;
            }
            var sleeping = At(Pose(r.Job, r.Position, r.LoadKg));
            var bed = sleeping.Bed;
            var home = town.Homes[r.Id];
            Require(r.InBed && bed.Active && bed.Bed.Equals(home.Bed),
                    $"lost sleeping resident {town.Seed} #{r.Id} at {r.Y - home.Floor:F4} above floor");
            if (Interior.TryGet(town, r.Id, out var room))
                Require(!bed.Issued && r.Y == room.MatY && bed.Pillow.Equals(room.Pillow) && bed.Headward.Equals(room.Headward) &&
                        bed.MatY == room.MatY && bed.PillowY == room.PillowY &&
                        bed.HalfLength == Interior.MatLength / 2 && bed.HalfWidth == Interior.MatWidth / 2,
                        "sleep missed fitted mat");
            else
                Require(bed.Issued && r.Y == home.Floor && bed.Headward.Equals(-home.Outward) && bed.MatY == home.Floor + 0.054f &&
                        bed.PillowY == home.Floor + 0.153f && bed.HalfLength <= 0.95f && bed.HalfWidth == 0.42f,
                        "changed the issued sleeping place");
            // Use the same dressed proportions as People. A shape alone
            // has no clearance measurements for the head or coat.
            var who = r.Identity;
            var outfit = new Outfit(BodyShape.Resident(who.Face, who.Height),
                Wardrobe.For(who.Face, who.People, who.Age, who.Complexion, r.Occupation));
            var pose = new BodyMotion(outfit).Step(sleeping, 1f / Rules.Hz);
            Require(pose.Life == Condition.Asleep && pose.Recline > 0.99f && pose.Blink == 1 &&
                    pose.Head.Y > bed.PillowY && pose.Head.Y < bed.PillowY + 0.25f,
                    $"upright sleeper {town.Seed} #{r.Id} on mat at {bed.MatY}");
            var standing = At(Pose(Job.Rest, home.Bed));
            Require(standing.Bottom == bed.MatY && standing.Left.Y == bed.MatY && standing.Right.Y == bed.MatY &&
                    At(Pose(Job.Walk, home.Door, bottom: home.Floor)).Bottom == home.Floor, "wrong mat or threshold support");
            foreach (var other in new[] { Pose(Job.Rest, home.Bed), Pose(Job.Startled, home.Bed),
                         Pose(Job.Walk, home.Bed), Pose(Job.Sleep, home.Door), Pose(Job.Sleep, home.Bed, 1),
                         Pose(Job.Sleep, home.Bed, bottom: r.Y + 0.014f) })
                Require(!At(other).Bed.Active, "resident lay down without a confirmed sleep");
        }

        static BodyPose SleepStep(BodyMotion motion, ref BodyInput input, in BedSupport bed, int n, int hz)
        {
            float dt = 1f / hz;
            if (n > 6 * hz)
            {
                var axis = bed.Headward;
                input.Bed = default;
                input.Velocity = axis.Right * Min(2.35f * (n * dt - 6), 1.02f);
                input.Position += input.Velocity * dt;
                input.Yaw = axis.Right.Yaw;
            }
            var supported = input;
            WorkObservation.OnMat(bed, ref supported);
            return motion.Step(supported, dt);
        }

        static void CheckSleep()
        {
            const int residents = 36;
            var fit = new SleepClearance();
            float down = 0, rise = 0, stretch = 0, breath = 1;
            var trials = new (BodyMotion Start, BodyInput Input, int Hz, BodyPose End)[residents];
            var results = new BodyPose[residents];
            int frames = 0;
            for (int id = 0; id < residents; id++)
            {
                int hz = 30 << ((id / 2 + id / 7) % 3);
                float dt = 1f / hz;
                ulong face = Rules.Stream(2047, (ulong)id);
                float h = id % 3 == 0 ? 1.49f : id % 3 == 1 ? 1.92f : 1.72f;
                var shape = BodyShape.Resident(face, h);
                var cut = new Outfit(shape, Wardrobe.For(face, 321, 20 + id, 0.3f, (Trade)(id / 6)));
                var motion = new BodyMotion(cut);
                var at = new Point(517, -387);
                var axis = Point.Forward(id * 0.65f);
                const float y = -3.5f;
                var bed = id % 2 == 0
                    ? new BedSupport(at, axis, y + 0.070f, at + axis * 0.78f, y + 0.155f)
                    : BedSupport.Centred(at, axis, y, 2.5f);
                if ((id & 1) != 0)
                    Require(bed.HalfLength == 0.95f && bed.HalfWidth == 0.42f &&
                            bed.Pillow.Distance(at + axis * 0.738f) < 0.0001f,
                            "centred mat lost its original size or pillow");
                var feet = new FootSupport(at, y);
                float yaw = id % 4 == 0 ? axis.Yaw : (Rules.Unit(face, 7) - 0.5f) * 2 * PI;
                var input = new BodyInput(at, y, yaw, default, feet, feet) { Bed = bed };
                var direct = SleepStep(motion, ref input, bed, 0, hz);
                Require(direct.Life == Condition.Asleep && direct.Blink == 1 && direct.Mouth == 0 &&
                        direct.HeadPitch > 1.4f && direct.Head.Y > bed.PillowY,
                        "a restored resident stood on the pillow");
                fit.Observe(cut, direct, bed);
                motion.Reset();
                input.Bed = default;
                var last = SleepStep(motion, ref input, bed, 0, hz);
                fit.Observe(cut, last, bed, false);
                input.Bed = bed;
                trials[id] = (motion.Copy(), input, hz, default);
                frames += 8 * hz;
                BodyMotion copy = null;
                float low = 10, high = -10;
                for (int n = 1; n <= 8 * hz; n++)
                {
                    if (n == hz)
                    {
                        copy = motion.Copy();
                        var paused = motion.Copy();
                        var wake = input;
                        wake.Bed = default;
                        for (int j = 0; j < hz; j++) paused.Step(wake, dt);
                        Require(paused.Step(wake, dt).Recline == 0 &&
                                paused.Step(input, 0.3f).Life == Condition.Asleep,
                                "interrupted turn or a cut replayed a stale pose");
                    }
                    var p = SleepStep(motion, ref input, bed, n, hz);
                    if (copy != null && n <= hz * 3)
                    {
                        var repeated = SleepStep(copy, ref input, bed, n, hz);
                        if (n % (hz / 3) == 0) Require(p.Equals(repeated), "changed posture on presentation replay");
                    }
                    if (n == 3 * hz || n == 6 * hz) fit.Observe(cut, p, bed);
                    if (n == 1 || n == hz / 4 || n == hz || n == hz * 3 / 2) fit.Observe(cut, p, bed, false);
                    if (n >= hz * 3 && n <= hz * 6)
                    {
                        Require(p.Life == Condition.Asleep && p.Blink == 1 &&
                                Vector3.Distance(p.Head, direct.Head) < 0.0002f &&
                                !p.LeftFoot.Landed && !p.RightFoot.Landed, "sleeping head or feet drifted");
                        low = Min(low, p.Chest.Y);
                        high = Max(high, p.Chest.Y);
                    }
                    void Speed(Vector3 a, Vector3 b)
                    {
                        float speed = Vector3.Distance(a, b) * hz;
                        if (n <= 6 * hz) down = Max(down, speed);
                        else rise = Max(rise, speed);
                    }
                    void Side(ArmPose arm, FootPose leg, ArmPose old, FootPose was)
                    {
                        Speed(arm.Elbow, old.Elbow); Speed(arm.Hand, old.Hand);
                        Speed(leg.Ankle, was.Ankle); Speed(leg.Knee, was.Knee);
                        stretch = Max(stretch, Abs(Vector3.Distance(arm.Shoulder, arm.Elbow) - shape.Arm));
                        stretch = Max(stretch, Abs(Vector3.Distance(arm.Elbow, arm.Hand) - shape.Forearm));
                        stretch = Max(stretch, Abs(Vector3.Distance(leg.Hip, leg.Knee) - shape.Thigh));
                        stretch = Max(stretch, Abs(Vector3.Distance(leg.Knee, leg.Ankle) - shape.Shin));
                    }
                    Side(p.LeftArm, p.LeftFoot, last.LeftArm, last.LeftFoot);
                    Side(p.RightArm, p.RightFoot, last.RightArm, last.RightFoot);
                    Speed(p.Head, last.Head);
                    last = p;
                }
                trials[id].End = last;
                breath = Min(breath, high - low);
                Require(last.Life == Condition.Awake && last.Recline == 0 && last.Head.Y > y + h * 0.75f,
                        "confirmed wake did not rejoin the walk");
            }
            // Replay the warmed turns, rest and first steps together. Keep
            // the fitting, cloning and surface comparisons outside the counter.
            long allocated = MeasuredBytes(() =>
            {
                for (int id = 0; id < trials.Length; id++)
                {
                    var (motion, input, hz, _) = trials[id];
                    var bed = input.Bed;
                    for (int n = 1; n <= 8 * hz; n++)
                        results[id] = SleepStep(motion, ref input, bed, n, hz);
                }
            });
            for (int id = 0; id < trials.Length; id++)
                Require(results[id].Equals(trials[id].End), $"sleep allocation replay diverged for resident {id}");

            Console.WriteLine($"Sleeping {residents} residents at 30/60/120 Hz, extent {fit.Width:F3}m per side, " +
                $"{fit.Foot:F3}m foot, {fit.Crown:F3}m head. Settled margins in mm, " +
                $"ends {fit.EndMargin * 1000:F2}, sides {fit.SideMargin * 1000:F2}. Gaps in mm, " +
                $"pillow {fit.Head * 1000:F2}, shoulder {fit.Shoulder * 1000:F2}, sleeve {fit.Elbow * 1000:F2}, " +
                $"palm {fit.Hand * 1000:F2}, heel {fit.Heel * 1000:F2}, lowest {fit.Low * 1000:F2}, " +
                $"breath {breath * 1000:F2}. " +
                $"Down/up {down:F2}/{rise:F2} m/s, limb error {stretch * 1000:F3} mm, {allocated} B managed over {frames} warm steps");
            Require(fit.EndMargin > 0, $"sleeper over the end by {-fit.EndMargin * 1000:F2} mm");
            Require(fit.SideMargin > 0, $"sleeper over the side by {-fit.SideMargin * 1000:F2} mm");
            Require(fit.Width < Interior.MatWidth * 0.5f && Max(fit.Crown, fit.Foot) < Interior.MatLength * 0.5f,
                    "turn left the space reserved for the mat");
            Require(fit.Low > -0.002f, $"overlap {-fit.Low * 1000:F2} mm at {fit.Lowest}");
            Require(fit.Head < 0.012f, $"pillow gap {fit.Head * 1000:F2} mm");
            Require(fit.Shoulder < 0.009f, $"shoulder gap {fit.Shoulder * 1000:F2} mm");
            Require(fit.Elbow < 0.012f, $"sleeve gap {fit.Elbow * 1000:F2} mm");
            Require(fit.Hand < 0.003f, $"palm gap {fit.Hand * 1000:F2} mm");
            Require(fit.Heel < 0.0002f, $"heel gap {fit.Heel * 1000:F2} mm");
            Require(stretch < 0.0002f, $"sleep changed a limb length by {stretch * 1000:F3} mm");
            Require(down < 4, $"lowering onto the mat peaked at {down:F2} m/s");
            Require(rise < 6, $"rising from the mat peaked at {rise:F2} m/s");
            Require(breath > 0.001f, $"sleeping chest moved only {breath * 1000:F2} mm");
            Require(allocated == 0, $"sleep allocated {allocated} B over {frames} warm steps");
        }
    }
}
