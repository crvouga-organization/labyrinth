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
        // Observe the drawn surface through the same bones and weights as the
        // shader. Joint centres would miss loose sleeves, a coat hem and the
        // back of each boot.
        sealed class SleepClearance
        {
            public float Width, Foot, Crown, Head, Hand, Elbow, Shoulder, Heel, Low, Nape;
            public float EndMargin = float.PositiveInfinity, SideMargin = float.PositiveInfinity;
            public string Lowest;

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
                var rig = new FigureRig(People, cut.Body);
                rig.Solve(p);
                Span<float> nearest = stackalloc float[Figure.Bones];
                nearest.Fill(10);
                float shoulder = 1;
                float pillowAt = (bed.Pillow - bed.Bed).Dot(bed.Headward);
                float pillowSide = bed.Issued ? 0.312f : Interior.PillowWidth / 2;
                float pillowEnd = bed.Issued ? 0.173f : Interior.PillowLength / 2;
                for (int i = 0; i < cut.Body.Corners.Length; i++)
                {
                    // Brims and loose cloth give way.
                    ref readonly var v = ref cut.Body.Corners[i];
                    var joint = (Joint)(v.Bones & 255);
                    if (cut.Body.Yields(i) || joint == Joint.Cape || joint == Joint.Tail) continue;
                    if (joint >= Joint.FingersR) joint = Joint.HandR; else if (joint >= Joint.FingersL) joint = Joint.HandL;
                    else if (joint >= Joint.Jaw && joint <= Joint.LipR) joint = Joint.Head;
                    Dressed.Skin(rig, v, out var world, out _);
                    Require(rig.Position(v) == world, "contact point disagrees with the dressed mesh");
                    world += rig.Origin;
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
                    if (joint == Joint.Chest || joint == Joint.ClavL || joint == Joint.ClavR || joint == Joint.ArmL || joint == Joint.ArmR || joint == Joint.Neck)
                    {
                        // The nape and the shoulders press the near edge of the pillow flat and rest on the mat.
                        if (pillow) Nape = Max(Nape, -clearance);
                        clearance = world.Y - bed.MatY;
                    }
                    if (joint == Joint.Chest || joint == Joint.ClavL || joint == Joint.ClavR) shoulder = Min(shoulder, clearance);
                    if (joint != Joint.Head || pillow) nearest[(int)joint] = Min(nearest[(int)joint], clearance);
                    if (clearance < Low)
                        Lowest = $"{cut.Shape.Identity} {joint} at {along:F3}/{across:F3}m, {(settled ? "settled" : "turning")}";
                    Low = Min(Low, clearance);
                }
                if (!settled) return;
                static float Nearest(Span<float> of, params Joint[] parts)
                {
                    float least = 10;
                    foreach (var part in parts) least = Min(least, of[(int)part]);
                    return Abs(least);
                }
                Head = Max(Head, Abs(nearest[(int)Joint.Head]));
                Hand = Max(Hand, Max(Abs(nearest[(int)Joint.HandL]), Abs(nearest[(int)Joint.HandR])));
                Shoulder = Max(Shoulder, Abs(shoulder));
                Elbow = Max(Elbow, Max(Nearest(nearest, Joint.ForeL, Joint.TwistL), Nearest(nearest, Joint.ForeR, Joint.TwistR)));
                Heel = Max(Heel, Max(Abs(nearest[(int)Joint.FootL]), Abs(nearest[(int)Joint.FootR])));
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
            var outfit = Outfit.Resident(People, BodyShape.Resident(who.Face, who.Height),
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

        static void ShipSleep()
        {
            var harbor = new Harbor(new Point(3,61));
            var fit = new SleepClearance();
            int cases = 0;
            float headroom = 99;
            string least = "";
            for (int seat = 0; seat < Rules.Crew; ++seat)
            foreach (var armour in new[] { Ware.None, Ware.Jerkin, Ware.Mail })
            {
                var uniform = Outfit.Crew(People, seat);
                var cut = armour == Ware.None ? uniform : Outfit.Crew(People, seat, armour);
                foreach (var (x, z, n) in new[] { (.34f,-7.62f,0), (-.75f,2.86f,1), (-.75f,3.76f,2),
                                                  (.75f,2.86f,3), (.75f,3.76f,4) })
                {
                    var sailor = new Sailor
                    {
                        Position = harbor.Ship + new Point(x,z), Y = n == 0 ? Harbor.Deck : ShipLayout.Floor,
                        Occupied = true, Online = true, Life = Condition.Awake
                    };
                    var floor = FootSupport.Ship(harbor, sailor.Position, sailor.Y);
                    var input = BodyInput.Crew(sailor, default, floor, floor);
                    input.RestAboard(harbor, sailor);
                    Require(!input.Bed.Active, "entered the berth without choosing sleep");
                    var rig = new BodyMotion(uniform);
                    rig.Step(input, Rules.Seconds);
                    sailor.Life = Condition.Asleep;
                    input = BodyInput.Crew(sailor, default, floor, floor);
                    input.RestAboard(harbor, sailor);
                    Require(ShipBerth.Beside(harbor, sailor, out var bunk) && bunk.Number == n &&
                        input.Bed.Active && input.Bed.Bed.Equals(bunk.Center), "wrong berth");
                    rig.FitBed(cut);
                    var restored = new BodyMotion(cut).Step(input, Rules.Seconds);
                    BodyPose settled = default;
                    for (int i = 0; i < 3*Rules.Hz; ++i)
                    {
                        settled = rig.Step(input, Rules.Seconds);
                        if (n == 0) continue;
                        bool under = (n == 1 || n == 3) && Abs(settled.Head.X-bunk.Center.X) < bunk.Half.X+.19f;
                        float clearance = (under ? ShipLayout.Floor + ShipBerth.Frame+ShipBerth.Tier-.071f :
                                           Harbor.Deck-ShipLayout.DeckThickness) - settled.Head.Y-.158f;
                        if (clearance < headroom)
                        {
                            headroom = clearance;
                            least = $"seat {seat} {armour} bed {n} frame {i}";
                        }
                    }
                    Require(settled.Life == Condition.Asleep && settled.Blink == 1 && settled.Recline == 1 &&
                        Vector3.Distance(settled.Head, restored.Head) < .001f &&
                        Vector3.Distance(settled.Pelvis, restored.Pelvis) < .001f, "sleeper changed beds on reload");
                    fit.Observe(rig.Clothing(cut), settled, input.Bed);
                    ++cases;
                }
            }
            var mid = harbor.Ship + new Point(1.845f, -1.02f);
            var stair = FootSupport.Ship(harbor, mid, Harbor.Deck - 1.11f);
            Require(Abs(stair.Height(mid + new Point(0,.30f)) - stair.Y - 2.22f/14) < .001f,
                "a planted foot lost the companionway pitch");
            Console.WriteLine($"Ship sleepers {cases}, end margin {fit.EndMargin*1000:F1} mm, " +
                $"side margin {fit.SideMargin*1000:F1} mm, lowest {fit.Low*1000:F1} mm at {fit.Lowest}");
            Console.WriteLine($"Tightest bunk entry {headroom*1000:F1} mm at {least}");
            Require(headroom > 0, "head passed through another bunk or deck");
            Require(fit.EndMargin > 0 && fit.SideMargin > 0 && fit.Low > -.012f, "crew leaves the bunk");
        }

        // Stand, sit on the roll, look round, lie down and get back up.
        // Include children and adults in ordinary clothes. Measure the
        // drawn skin at the palms and boot heels as well as limb length.
        static void SittingOnBedding()
        {
            float[] heights = { 1.05f, 1.36f, 1.49f, 1.59f, 1.72f, 1.84f, 1.93f };
            var sweep = new SleepClearance();
            var sitting = new SleepClearance();
            float stretch = 0, leap = 0;
            for (int i = 0; i < 42; i++)
            {
                float h = heights[i % heights.Length];
                ulong face = Rules.Stream(2047, (ulong)i);
                var shape = BodyShape.Resident(face, h);
                var clothes = Wardrobe.For(face, 321, h < 1.45f ? 10 : 32, .3f, (Trade)(i / heights.Length));
                var cut = Outfit.Resident(People, shape, clothes);
                var at = new Point(519, -183);
                Point axis = Point.Forward(.23f * i);
                var bed = new BedSupport(at, axis, .07f, at + axis * .78f, .155f);
                var boot = new FootSupport(at, bed.MatY);
                float yaw = i % 3 == 0 ? axis.Yaw : (Rules.Unit(face, 7) - .5f) * PI * 2;
                var input = new BodyInput(at, bed.MatY, yaw, default, boot, boot) { Gaze = -axis };
                int hz = 30 << (i % 3);
                float dt = 1f / hz;
                var motion = new BodyMotion(cut);
                var prior = motion.Step(input, dt);
                for (int n = 1; n < 6 * hz; n++)
                {
                    input.Bed = n < 4 * hz ? bed : default;
                    input.SittingUp = n < 3 * hz;
                    input.Gaze = n < 2 * hz ? -axis : axis.Right;
                    var pose = motion.Step(input, dt);
                    if (n % (hz / 15) == 0) sweep.Observe(motion.Clothing(cut), pose, bed, false);
                    leap = Max(leap, Max(Vector3.Distance(prior.LeftArm.Hand, pose.LeftArm.Hand),
                                         Vector3.Distance(prior.RightArm.Hand, pose.RightArm.Hand)));
                    var leg = pose.LeftFoot;
                    stretch = Max(stretch, Max(Abs(Vector3.Distance(leg.Hip, leg.Knee) - shape.Thigh),
                                               Abs(Vector3.Distance(leg.Knee, leg.Ankle) - shape.Shin)));
                    if (n == 2 * hz)
                    {
                        sitting.Observe(motion.Clothing(cut), pose, bed);
                        var joined = new BodyMotion(cut).Step(input, dt);
                        Require(pose.Recline == 0 && pose.Pelvis.Y < bed.MatY + .12f * h &&
                                Abs(joined.Pelvis.Y - pose.Pelvis.Y) < .001f, "sat above the roll after joining");
                    }
                    if (n == 3 * hz - 1)
                        Require(pose.HeadYaw - pose.HipYaw is < -.52f and > -.84f,
                                "did not follow a passing visitor or turned the whole body");
                    if (n == 4 * hz - 1) Require(pose.Recline == 1, "left the keeper propped up all night");
                    prior = pose;
                }
                Require(prior.Recline == 0 && prior.Head.Y > bed.MatY + .75f * h, "could not get up from the roll");
            }
            Require(sweep.Low > -.010f && sitting.SideMargin > .05f && sitting.Hand < .012f && sitting.Heel < .004f &&
                    leap < .105f && stretch < .0002f,
                    $"Roll contact {sweep.Lowest} min {sweep.Low:F3} m, palm {sitting.Hand:F3}, heel {sitting.Heel:F3}, " +
                    $"step {leap:F3}, stretch {stretch * 1000:F3} mm");
            Console.WriteLine($"Seated at 30/60/120 Hz, palm {sitting.Hand * 1000:F2} mm, heel {sitting.Heel * 1000:F2} mm, " +
                              $"deepest {sweep.Low * 1000:F2} mm");
        }

        static void CheckSleep()
        {
            ShipSleep();
            SittingOnBedding();
            RestingEyes();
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
                var cut = Outfit.Resident(People, shape, Wardrobe.For(face, 321, 20 + id, 0.3f, (Trade)(id / 6))).Night;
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
            // Loose sleeves sink a little into the straw.
            Require(fit.Low > -0.010f, $"overlap {-fit.Low * 1000:F2} mm at {fit.Lowest}");
            Require(fit.Nape < 0.075f, $"shoulders {fit.Nape * 1000:F0} mm into the pillow");
            Require(fit.Head < 0.012f, $"pillow gap {fit.Head * 1000:F2} mm");
            Require(fit.Shoulder < 0.009f, $"shoulder gap {fit.Shoulder * 1000:F2} mm");
            Require(fit.Elbow < 0.012f, $"sleeve gap {fit.Elbow * 1000:F2} mm");
            Require(fit.Hand < 0.003f, $"palm gap {fit.Hand * 1000:F2} mm");
            Require(fit.Heel < 0.008f, $"heel gap {fit.Heel * 1000:F2} mm");
            Require(stretch < 0.0002f, $"sleep changed a limb length by {stretch * 1000:F3} mm");
            Require(down < 4, $"lowering onto the mat peaked at {down:F2} m/s");
            Require(rise < 6, $"rising from the mat peaked at {rise:F2} m/s");
            Require(breath > 0.001f, $"sleeping chest moved only {breath * 1000:F2} mm");
            Require(allocated == 0, $"sleep allocated {allocated} B over {frames} warm steps");
        }
    }
}
