using System;
using System.Numerics;
using Labyrinth.Contracts;
using Labyrinth.Motion;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        static void CheckBodyMotion()
        {
            CheckTailoring();
            var shape = new BodyShape(61, 1.73f);
            var deck = new Harbor(new Point(74, -420));
            var motion = new BodyMotion(shape);
            Vector3 first = default;
            float drift = 0;
            for (int tick = 0; tick < 2 * Harbor.Journey; ++tick)
            {
                Point boat = deck.Boat(tick);
                var support = FootSupport.Deck(boat);
                var standing = new BodyInput(boat, Harbor.Deck, 0, default, support, support);
                var pose = motion.Step(standing, Rules.Seconds);
                var offset = pose.LeftFoot.Sole - new Vector3(boat.X, Harbor.Deck, boat.Z);
                if (tick == 0) first = offset;
                drift = MathF.Max(drift, Vector3.Distance(offset, first));
                Require(pose.LeftFoot.Planted && pose.RightFoot.Planted && !pose.LeftFoot.Landed &&
                        !pose.RightFoot.Landed, "the boat made a stationary passenger walk");
            }
            Require(drift < 0.0001f, "boat-relative drift");

            var level = new BodyInput(default, 0, 0, default, default, default);
            var solver = new BodyMotion(shape);
            solver.Step(level, Rules.Seconds);
            var turning = level; turning.Gaze = Point.Forward(1);
            var turn = solver.Copy().Step(turning, Rules.Seconds);
            Require(turn.EyeYaw > turn.HeadYaw && turn.HeadYaw > turn.ChestYaw && turn.ChestYaw > 0,
                    "attention order");
            var laden = level; laden.LoadKg = Harbor.CargoKg;
            laden.Handles = Handholds.Tideglass(new Point(0, 0.66f), Harbor.GripHeight, 0);
            var wet = level; wet.Wind = new Point(9, 0); wet.Rain = 1;
            var a = solver.Copy(); var b = solver.Copy(); var c = solver.Copy();
            BodyPose empty = default, full = default, rain = default;
            for (int i = 0; i < 90; ++i)
            {
                empty = a.Step(level, Rules.Seconds);
                full = b.Step(laden, Rules.Seconds);
                rain = c.Step(wet, Rules.Seconds);
            }
            float grip = MathF.Max(Vector3.Distance(full.LeftArm.Hand, laden.Handles.Left),
                                   Vector3.Distance(full.RightArm.Hand, laden.Handles.Right));
            Require(grip < 0.001f && full.Pelvis.Y < empty.Pelvis.Y &&
                    full.LeftFoot.Pressure > empty.LeftFoot.Pressure &&
                    Vector3.Distance(empty.LeftFoot.Sole, full.LeftFoot.Sole) < 0.001f, "loaded balance and grip");
            Require(rain.Chest.X < empty.Chest.X && rain.Blink >= 0.18f &&
                    Vector3.Distance(empty.RightFoot.Sole, rain.RightFoot.Sole) < 0.0001f, "shared wind and rain");
            var far = laden; far.Handles = Handholds.Tideglass(new Point(0, 3), 0, 0);
            var reach = b.Step(far, Rules.Seconds).RightArm;
            Require(reach.GripError > 1.5f &&
                    Vector3.Distance(reach.Shoulder, reach.Hand) <= shape.Arm + shape.Forearm,
                    "unreachable handoff stretched arm");
            var down = laden; down.Life = Condition.Down;
            var fallen = b.Step(down, Rules.Seconds);
            Require(fallen.Head.Y < 0.3f && !fallen.LeftFoot.Landed && fallen.Effort == 0, "fallen carrier");

            float slide = 0, soleError = 0;
            int Walk(int fps, Point velocity, Point gradient, float kg = 0, float water = 0)
            {
                var body = new BodyMotion(shape);
                var checkpoint = body.Copy();
                BodyPose previous = default;
                int strikes = 0;
                for (int i = 0; i < 8 * fps; ++i)
                {
                    Point at = velocity * MathF.Min(6, i / (float)fps);
                    var plane = new FootSupport(at, at.Dot(gradient), gradient);
                    var input = new BodyInput(at, plane.Y, 0, i < 6 * fps ? velocity : default, plane, plane)
                    {
                        LoadKg = kg, Rain = water
                    };
                    if (i == fps * 2) checkpoint = body.Copy();
                    var next = body.Step(input, 1f / fps);
                    if (i >= fps * 2)
                        Require(next.Equals(checkpoint.Step(input, 1f / fps)), "pose replay diverged");
                    Require(next.LeftFoot.Planted || next.RightFoot.Planted, "lost both supports");
                    void Measure(FootPose before, FootPose now)
                    {
                        if (before.Planted && now.Planted)
                            slide = MathF.Max(slide, Vector3.Distance(before.Sole, now.Sole));
                        if (now.Planted)
                            soleError = MathF.Max(soleError, MathF.Abs(now.Sole.Y -
                                plane.Height(new Point(now.Sole.X, now.Sole.Z))));
                        // Count only travelling contacts. A last adjustment to
                        // bring the trailing foot under the hip is not a stride.
                        if (now.Landed && i < 6 * fps) strikes++;
                        Require(MathF.Abs(Vector3.Distance(now.Hip, now.Knee) - shape.Thigh) < 0.00002f &&
                                MathF.Abs(Vector3.Distance(now.Knee, now.Ankle) - shape.Shin) < 0.00002f,
                                "leg length error");
                    }
                    Measure(previous.LeftFoot, next.LeftFoot);
                    Measure(previous.RightFoot, next.RightFoot);
                    previous = next;
                }
                Require(previous.LeftFoot.Planted && previous.RightFoot.Planted &&
                        !previous.LeftFoot.Landed && !previous.RightFoot.Landed, "stop never settled");
                return strikes;
            }
            Point pace = new Point(0, 1.35f), grade = new Point(0.13f, 0.2f);
            int low = Walk(30, pace, grade), normal = Walk(60, pace, grade), high = Walk(120, pace, grade);
            int heavy = Walk(60, pace, grade, Harbor.CargoKg);
            int shower = Walk(60, pace, grade, 0, 1);
            int reverse = Walk(60, -pace, grade);
            int side = Walk(60, new Point(1.1f, 0), grade);
            Console.WriteLine($"Gait 30/60/120 Hz {low}/{normal}/{high} landings in 6 s, " +
                $"loaded {heavy}, wet {shower}, reverse {reverse}, sideways {side}, " +
                $"peak planted drift {slide * 1000:F3} mm, sole {soleError * 1000:F3} mm, " +
                $"deck {drift * 1000:F3} mm, grip {grip * 1000:F3} mm");
            Require(Math.Abs(low - high) <= 1 && Math.Abs(normal - high) <= 1 &&
                    normal >= 11 && heavy > normal && shower > normal && reverse > 10 && side > 8,
                    "cadence did not track travel and load");
            Require(slide < 0.002f && soleError < 0.002f, "planted foot drifted");
            Reject(() => solver.Step(level, float.NaN), "nonfinite pose time");
        }

        static void CheckTailoring()
        {
            int triangles = 0;
            for (ulong id = 0; id < 64; ++id)
            {
                var shape = BodyShape.For(id);
                var cut = new Tailor(shape, Wardrobe.For(id));
                var assigned = new bool[(int)Bone.Count];
                float sole = 0;
                foreach (var v in cut.Vertices)
                {
                    assigned[(int)v.Joint] = true;
                    Require(v.At.Length() < shape.Height * 0.45f &&
                            MathF.Abs(v.Normal.Length() - 1) < 0.0001f &&
                            v.Kind <= 3 && v.Dye <= 0xffffff, "invalid fitted vertex");
                    if (v.Joint == Bone.BootL) sole = MathF.Min(sole, v.At.Y);
                }
                Require(Array.TrueForAll(assigned, bound => bound) &&
                        MathF.Abs(sole + shape.Ankle) < 0.00001f, "missing binding or boot gap");
                for (int i = 0; i < cut.Indices.Count; i += 3)
                {
                    var a = cut.Vertices[cut.Indices[i]];
                    var b = cut.Vertices[cut.Indices[i + 1]];
                    var c = cut.Vertices[cut.Indices[i + 2]];
                    Require(a.Joint == b.Joint && a.Joint == c.Joint &&
                            Vector3.Cross(b.At - a.At, c.At - a.At).LengthSquared() > 1e-20f,
                            "degenerate or disconnected garment");
                }
                triangles = Math.Max(triangles, cut.Indices.Count / 3);
            }
            Require(triangles < 9000, "character triangle budget");
            Console.WriteLine($"64 body recipes, {(int)Bone.Count} bindings, {triangles} triangles each");
        }
    }
}
