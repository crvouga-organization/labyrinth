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
            CheckGreeting();
            CheckQuietAttention();
            CheckObservedTurn();
            CheckAnimalSkins();
            CheckFastTravel();
            CheckBankFooting();
            CheckSideStep();
            CheckPivotRise();
            CheckHuntBody();
            CheckLantern();
            CheckRestingPosture();
            CheckResolvedFootfalls();
            var shape = new BodyShape(61, 1.73f);
            var deck = new Harbor(new Point(74, -420));
            var motion = new BodyMotion(shape);
            Vector3 first = default;
            float drift = 0;
            for (int tick = 0; tick < 2 * deck.Crossing; ++tick)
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
            var cutter = new Harbor(deck.Landing, davits:true);
            var passenger = new BodyMotion(shape);
            for (int tick = 0; tick < 2*cutter.Crossing; ++tick)
            {
                var boat = cutter.Passage(tick);
                Point aboard = boat.World(new Point(-.37f,.72f));
                var floor = new FootSupport(aboard,boat.Sole,default,1,boat.Center,boat.Yaw);
                var standing = new BodyInput(aboard,boat.Sole,boat.Yaw,default,floor,floor);
                var pose = passenger.Step(standing,Rules.Seconds);
                var sole = pose.LeftFoot.Sole;
                Point local = boat.Local(new Point(sole.X,sole.Z));
                var q = new Vector3(local.X,sole.Y-boat.Sole,local.Z);
                if (tick == 0) first = q;
                Require(Vector3.Distance(q,first) < .0002f && !pose.LeftFoot.Landed &&
                    !pose.RightFoot.Landed,"feet drifted on moving cutter at "+tick);
            }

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
            var release = b.Copy();
            var letGo = release.Step(level, 1f / 120);
            Require(Vector3.Distance(letGo.LeftArm.Hand, full.LeftArm.Hand) < 0.14f &&
                    letGo.LeftArm.GripError == 0, "hand snapped or retained a released load");
            for (int i = 0; i < 120; ++i) letGo = release.Step(level, 1f / 120);
            Require(Vector3.Distance(letGo.LeftArm.Hand, empty.LeftArm.Hand) < 0.012f, "hand never recovered");
            var far = laden; far.Handles = Handholds.Tideglass(new Point(0, 3), 0, 0);
            var reach = b.Step(far, Rules.Seconds).RightArm;
            Require(reach.GripError > 1.5f &&
                    Vector3.Distance(reach.Shoulder, reach.Hand) <= shape.Arm + shape.Forearm,
                    "unreachable handoff stretched arm");
            var down = laden; down.Life = Condition.Down;
            // It takes half a second to fall, and nothing jumps on the way.
            var fallen = b.Step(down, Rules.Seconds);
            float jolt = 0;
            for (int i = 0; i < 30; ++i)
            {
                var next = b.Step(down, Rules.Seconds);
                jolt = MathF.Max(jolt, MathF.Max(Vector3.Distance(next.Head, fallen.Head), Vector3.Distance(next.Pelvis, fallen.Pelvis)));
                fallen = next;
            }
            Require(jolt > .02f && jolt < .3f, $"fell {jolt:F2} m in a thirtieth of a second");
            var restored = new BodyMotion(shape).Step(down, Rules.Seconds);
            Require(Vector3.Distance(restored.Head - restored.Pelvis, fallen.Head - fallen.Pelvis) < .001f, "a fallen body came back in another place");
            float rose = 0;
            BodyPose risen = fallen;
            for (int i = 0; i < 45; ++i)
            {
                var next = b.Step(level, Rules.Seconds);
                rose = MathF.Max(rose, Vector3.Distance(next.Head, risen.Head));
                risen = next;
            }
            Require(rose < .3f && risen.Head.Y > 1.5f && risen.Recline == 0, $"got up {rose:F2} m in a thirtieth of a second");
            Require(fallen.Head.Y < 0.3f && !fallen.LeftFoot.Landed && fallen.Effort == 0, "fallen carrier");

            float slide = 0, soleError = 0, elbow = 0;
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
                    if (kg == 0 && i < 6 * fps)
                    {
                        Vector3 across = BodyMotion.XYZ(Point.Forward(next.ChestYaw).Right);
                        float Flare(ArmPose arm) => MathF.Abs(Vector3.Dot(arm.Elbow - arm.Shoulder, across));
                        elbow = MathF.Max(elbow, MathF.Max(Flare(next.LeftArm), Flare(next.RightArm)));
                    }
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
                $"deck {drift * 1000:F3} mm, grip {grip * 1000:F3} mm, lateral elbow travel {elbow * 100:F1} cm");
            Require(Math.Abs(low - high) <= 1 && Math.Abs(normal - high) <= 1 &&
                    normal >= 11 && heavy > normal && shower > normal && reverse > 10 && side > 8,
                    "cadence did not track travel and load");
            Require(slide < 0.002f && soleError < 0.002f, "planted foot drifted");
            Require(elbow < shape.Height * 0.06f, "elbow flared on backswing");
            Reject(() => solver.Step(level, float.NaN), "nonfinite pose time");
        }

        static void CheckRestingPosture()
        {
            float high = 0, across = 0, pressure = 0, gestures = 0, maxBend = 0;
            static float Flexion(FootPose leg)
            {
                float cosine = Vector3.Dot(Vector3.Normalize(leg.Hip - leg.Knee),
                                           Vector3.Normalize(leg.Knee - leg.Ankle));
                return MathF.Acos(Rules.Clamp(cosine, -1, 1)) * 180 / MathF.PI;
            }
            int relaxed = 0;
            for (ulong id = 0; id < 24; ++id)
            {
                var shape = BodyShape.Resident(id, 1.7f);
                var pose = new BodyMotion(shape);
                var idle = new BodyInput(default, 0, 0, default, default, default);
                var initial = pose.Step(idle, 0);
                float bottom = initial.Pelvis.Y, top = bottom, lo = 1, hi = 0;
                float x0 = initial.Pelvis.X, x1 = x0;
                if (MathF.Abs(initial.LeftArm.Hand.Y - initial.RightArm.Hand.Y) > 0.1f) ++relaxed;
                for (int i = 0; i < 640; ++i)
                {
                    var state = pose.Step(idle, Rules.Seconds);
                    float weight = state.RightFoot.Pressure;
                    Require(!state.LeftFoot.Landed && !state.RightFoot.Landed &&
                            Vector3.Distance(initial.LeftFoot.Sole, state.LeftFoot.Sole) < 0.0001f &&
                            Vector3.Distance(initial.RightFoot.Sole, state.RightFoot.Sole) < 0.0001f &&
                            MathF.Abs(state.LeftFoot.Pressure + weight - 1) < 0.00001f,
                            "rest posture lost its anchor or invented a landing");
                    bottom = MathF.Min(bottom, state.Pelvis.Y); top = MathF.Max(top, state.Pelvis.Y);
                    maxBend = MathF.Max(maxBend, MathF.Max(Flexion(state.LeftFoot), Flexion(state.RightFoot)));
                    Require(MathF.Abs(state.Head.Y / shape.Height - 0.926f) < 0.009f, "idle eye line moved");
                    x0 = MathF.Min(x0, state.Pelvis.X); x1 = MathF.Max(x1, state.Pelvis.X);
                    lo = MathF.Min(lo, weight); hi = MathF.Max(hi, weight);
                }
                high = MathF.Max(high, top - bottom);
                across = MathF.Max(across, x1 - x0); pressure += hi - lo;
                var voice = idle; voice.Speaking = 0.84f;
                var reply = pose.Copy();
                BodyPose quiet = default, talking = default;
                for (int i = 0; i < 15; ++i)
                {
                    quiet = pose.Step(idle, Rules.Seconds);
                    talking = reply.Step(voice, Rules.Seconds);
                }
                Require(Vector3.Distance(quiet.LeftFoot.Sole, talking.LeftFoot.Sole) < 0.0001f &&
                        talking.Mouth > quiet.Mouth, "speaking changed its support");
                gestures += MathF.Max(Vector3.Distance(quiet.LeftArm.Hand, talking.LeftArm.Hand),
                                      Vector3.Distance(quiet.RightArm.Hand, talking.RightArm.Hand));
            }
            Console.WriteLine($"24 resting bodies, {relaxed} asymmetric hand rests, max pelvis range " +
                              $"{high * 1000:F1} mm up, {across * 1000:F1} mm across, " +
                              $"peak knee bend {maxBend:F1} degrees, mean stance transfer {pressure / 24:P1}, " +
                              $"hand gesture {gestures / 24:F3} m");
            Require(relaxed >= 9 && maxBend <= 24 && high <= 0.009f && across > 0.03f && across < 0.067f &&
                    pressure / 24 > 0.2f && gestures / 24 > 0.1f, "rigid or bouncing idle");
        }

        // The last boot to settle below a bend can hold the hips down.
        // Measure the first change in height relative to that ground
        // on stopping and again as the other boot takes the weight.
        static void CheckPivotRise()
        {
            float peak = 0, dip = 0, sole = 0, bone = 0;
            int trials = 0;
            foreach (var id in new ulong[] { 3, 8, 24, 61 })
            foreach (int sign in new[] { -1, 1 })
            foreach (float pitch in new[] { -.26f, -.12f, .12f, .26f })
            foreach (int approach in new[] { 24, 28, 35, 42, 51, 65 })
            foreach (int pause in new[] { 2, 4, 6, 10 })
            {
                var shape = BodyShape.For(id);
                var motion = new BodyMotion(shape);
                var slope = new Point(.14f * sign, pitch);
                var diagonal = Point.Forward(MathF.PI / 4 * sign);
                Point at = default;
                byte phase = 0;
                float height = 0;
                for (int tick = -approach - pause; tick <= 0; ++tick)
                {
                    float yaw = diagonal.Yaw * Rules.Clamp((-tick - 1) / (float)pause, 0, 1);
                    var walk = tick == 0 ? Point.Forward(0) : diagonal;
                    float speed = tick == 0 ? 1.64f : tick >= -pause ? 0 : MathF.Min(1.64f, .14f - .067f * (tick + pause));
                    float step = Walking.StepLength(shape.Height, speed, 0, 0, slope.Dot(walk));
                    float start = phase == 0 ? .25f : Walking.Unpack(phase);
                    phase = speed == 0 ? (byte)0 : Walking.Pack((start + speed * Rules.Seconds / (2 * step)) % 1);
                    for (int half = 1; half <= 2; ++half)
                    {
                        at += walk * (speed / 60);
                        var ground = new FootSupport(at, slope.Dot(at), slope);
                        var input = new BodyInput(at, ground.Y, yaw, walk * speed, ground, ground);
                        if (speed > 0) input.WalkCycle = Walking.Blend(start, Walking.Unpack(phase), half * .5f);
                        var pose = motion.Step(input, 1f / 60);
                        float next = pose.Pelvis.Y - ground.Y;
                        if (tick == -pause && half == 1)
                        {
                            dip = MathF.Max(dip, height - next);
                            foreach (var leg in new[] { pose.LeftFoot, pose.RightFoot })
                            {
                                if (leg.Planted) sole = MathF.Max(sole,
                                    MathF.Abs(leg.Sole.Y - ground.Height(new Point(leg.Sole.X, leg.Sole.Z))));
                                bone = MathF.Max(bone, MathF.Abs(Vector3.Distance(leg.Hip, leg.Knee) - shape.Thigh));
                                bone = MathF.Max(bone, MathF.Abs(Vector3.Distance(leg.Knee, leg.Ankle) - shape.Shin));
                            }
                        }
                        if (tick == 0 && half == 1)
                        {
                            float rise = next - height;
                            Require(rise <= shape.Height / 60 + .0001f,
                                $"Instant rise {rise:F4} m starting body {id} on {slope}, {approach} ticks, {pause} still");
                            peak = MathF.Max(peak, rise);
                            ++trials;
                        }
                        height = next;
                    }
                }
            }
            Console.WriteLine($"Across {trials} turns on a bank at 60 Hz, peak rise {peak * 1000:F1} mm, " +
                              $"dip {dip * 1000:F1} mm, sole error {sole * 1000:F2} mm, leg error {bone * 1000:F2} mm");
            Require(dip < .02f && sole < .002f && bone < .0001f, "A stop lost footing or bent the supporting leg out of reach");
        }

        // A buyer comes to a stop, steps across the door, then reverses.
        // Keep the authority's 30 Hz displacement fixed at each draw rate.
        static void CheckSideStep()
        {
            float span = 0, rate = 0, drift = 0, reach = 1, brake = 1;
            float high = 0, maxFree = 0, fall = 0;
            for (ulong id = 0; id < 8; id++)
            foreach (int sign in new[] { -1, 1 })
            foreach (int fps in new[] { 30, 60, 120 })
            {
                var body = BodyShape.For(id);
                var gait = new BodyMotion(body);
                var grade = new Point(-.035f * sign, .004f);
                var along = new Point(sign, 0);
                Point at = default;
                Vector3 back = default;
                BodyPose prior = default;
                float cycle = .25f, free = 0;
                for (int i = 0; i < 3 * fps; i++)
                {
                    int tick = i * Rules.Hz / fps;
                    float last = cycle;
                    Point speed = tick < 15 ? new Point(0, .9f) : tick < 19 ? default :
                                  tick == 19 ? new Point(sign * 2.1f, .82f) :
                                  tick < 32 ? along * 4 : tick < 42 ? default :
                                  tick < 57 ? along * -4 : tick < 68 ? along * 4 : default;
                    at += speed * (1f / fps);
                    var bank = new FootSupport(at, at.Dot(grade), grade);
                    var input = new BodyInput(at, bank.Y, 0, speed, bank, bank);
                    if (speed.Squared == 0) cycle = .25f;
                    else
                    {
                        float step = Walking.StepLength(body.Height, speed.Length, 0, 0, grade.Dot(speed.Unit));
                        cycle = (cycle + speed.Length / (2 * step * fps)) % 1;
                        input.WalkCycle = Walking.Unpack(Walking.Pack(cycle));
                    }
                    var pose = gait.Step(input, 1f / fps);
                    bool strike = speed.Squared > 0 && (last < .5f) != (cycle < .5f);
                    if (speed.Squared > 0)
                        Require(strike == (pose.LeftFoot.Landed || pose.RightFoot.Landed), "changed the side step contact clock");
                    if (!pose.LeftFoot.Planted && !pose.RightFoot.Planted)
                    {
                        Require(pose.LeftFoot.Pressure == 0 && pose.RightFoot.Pressure == 0, "weighted a boot in flight");
                        float Gap(FootPose foot) => foot.Sole.Y - bank.Height(new Point(foot.Sole.X, foot.Sole.Z));
                        high = MathF.Max(high, MathF.Min(Gap(pose.LeftFoot), Gap(pose.RightFoot)));
                        free += 1f / fps;
                        maxFree = MathF.Max(maxFree, free);
                    }
                    else free = 0;
                    Vector3 spine = pose.Chest - pose.Pelvis;
                    span = MathF.Max(span, spine.Length() / body.Height);
                    if (i > 0)
                    {
                        fall = MathF.Max(fall, MathF.Abs(pose.Pelvis.Y - prior.Pelvis.Y) * fps);
                        float angle = MathF.Atan2(Vector3.Cross(back, spine).Length(), Vector3.Dot(back, spine));
                        rate = MathF.Max(rate, angle * fps);
                        void Plant(FootPose a, FootPose b)
                        {
                            if (a.Planted && b.Planted) drift = MathF.Max(drift, Vector3.Distance(a.Sole, b.Sole));
                        }
                        Plant(prior.LeftFoot, pose.LeftFoot); Plant(prior.RightFoot, pose.RightFoot);
                    }
                    if (tick == 31) reach = MathF.Min(reach, spine.X * sign / body.Height);
                    if (tick == 39) brake = MathF.Min(brake, -spine.X * sign / body.Height);
                    back = spine;
                    prior = pose;
                }
            }
            Console.WriteLine($"Side step, hip to chest {span:F4} of height, peak {rate:F2} rad/s, " +
                              $"lean {reach:F4}, brake {brake:F4}, planted drift {drift * 1000:F2} mm, " +
                              $"free {maxFree:F4} s up to {high:F3} m, hip speed {fall:F3} m/s");
            Require(span < .285f && rate < 6 && reach > .02f && brake > 0 && drift < .002f &&
                    maxFree > 0 && maxFree <= .15f && high < .15f && fall < 4,
                    "sideways step stretched the ribs or lost its support");
        }

        // A planted boot can be across the lip while the other is on
        // approach. The room's cadence is identical in both solvers.
        static void CheckBankFooting()
        {
            var bank = new TrailIsland(GuideForm(Creature.Deer), sill: true);
            var shape = new BodyShape(61, 1.73f);
            float sunk = 0, floating = 0, missed = 0;
            int contacts = 0;
            foreach (int fps in new[] { 30, 60, 120 })
            foreach (int sign in new[] { 1, -1 })
            foreach (float load in new[] { 0f, Harbor.CargoKg })
            {
                var body = new BodyMotion(shape);
                var tangent = new BodyMotion(shape);
                var ahead = new Point(sign, 0);
                float speed = load > 0 ? 2.35f : 4f;
                float cycle = .19f;
                for (int i = 0; i < fps * 2; i++)
                {
                    var at = new Point(3, 0) + ahead * ((i / (float)fps - 1) * speed);
                    var a = FootSupport.Ground(bank, at - ahead.Right * .105f);
                    var b = FootSupport.Ground(bank, at + ahead.Right * .105f);
                    float length = Walking.StepLength(shape.Height, speed, load / Harbor.CargoKg, 0,
                        (a.Gradient + b.Gradient).Dot(ahead) * .5f);
                    cycle = (cycle + speed / (2 * length * fps)) % 1;
                    var input = new BodyInput(at, bank.Sample(at).Y, ahead.Yaw, ahead * speed, a, b)
                    {
                        LoadKg = load,
                        WalkCycle = Walking.Unpack(Walking.Pack(cycle))
                    };
                    if (load > 0)
                        input.Handles = Handholds.Tideglass(at + ahead * .89f, input.Bottom + Harbor.GripHeight, ahead.Yaw);
                    var fitted = body.Step(input, 1f / fps);
                    // Remove only the measured ground beyond the hips.
                    input.Left = new FootSupport(a.At, a.Y, a.Gradient);
                    input.Right = new FootSupport(b.At, b.Y, b.Gradient);
                    var flat = tangent.Step(input, 1f / fps);
                    float Below(FootPose foot) => bank.Sample(new Point(foot.Sole.X, foot.Sole.Z)).Y - foot.Sole.Y;
                    void Compare(FootPose foot, FootPose other)
                    {
                        Require(foot.Landed == other.Landed, "the hill added or delayed a step");
                        if (foot.Landed) contacts++;
                        if (other.Planted) missed = MathF.Max(missed, Below(other));
                        if (!foot.Planted) return;
                        float depth = Below(foot);
                        sunk = MathF.Max(sunk, depth);
                        floating = MathF.Max(floating, -depth);
                    }
                    Compare(fitted.LeftFoot, flat.LeftFoot);
                    Compare(fitted.RightFoot, flat.RightFoot);
                }
            }
            Console.WriteLine($"Bank crossing at {contacts} strikes: deepest {sunk:F5}, highest {floating:F5}, plane {missed:F5} m");
            Require(contacts > 0 && missed > .04f && sunk < .001f && floating < .001f,
                "a boot lost its purchase on the bank");
        }

        static void CheckFastTravel()
        {
            float worst = 0, penetration = 0, hand = 0, floating = 0;
            string trace = "";
            for (ulong id = 0; id < 16; ++id)
            foreach (int fps in new[] { 30, 60, 120 })
            foreach (float kg in new[] { 0, Harbor.CargoKg })
            foreach (bool paced in new[] { false, true })
            {
                var shape = BodyShape.For(id);
                var gait = new BodyMotion(shape);
                var grade = new Point(0.08f, 0.18f);
                Point at = default;
                float cycle = 0.25f;
                BodyPose old = default;
                for (int i = 0; i < 5 * fps; i++)
                {
                    float t = i / (float)fps;
                    float yaw = t < 2.5f ? 0 : MathF.PI * Rules.Ease((t - 2.5f) / 0.34f);
                    Point forward = Point.Forward(yaw);
                    Point velocity = t < 2 || t >= 3 && t < 4.4f ? forward * (kg == 0 ? 4 : 3.88f) : default;
                    at += velocity * (1f / fps);
                    var floor = new FootSupport(at, at.Dot(grade), grade);
                    var input = new BodyInput(at, floor.Y, yaw, velocity, floor, floor) { LoadKg = kg };
                    if (velocity.Squared == 0) cycle = 0.25f;
                    else if (paced)
                    {
                        float length = Walking.StepLength(shape.Height, velocity.Length, kg / Harbor.CargoKg, 0,
                            grade.Dot(velocity.Unit));
                        cycle = (cycle + velocity.Length / (2 * length * fps)) % 1;
                        input.WalkCycle = Walking.Unpack(Walking.Pack(cycle));
                    }
                    if (kg > 0)
                        input.Handles = Handholds.Tideglass(at + forward * 0.89f + forward.Right * 0.19f,
                                                          floor.Y + Harbor.GripHeight, yaw);
                    var current = gait.Step(input, 1f / fps);
                    void Landing(FootPose before, FootPose now)
                    {
                        float clearance = now.Sole.Y - floor.Height(new Point(now.Sole.X, now.Sole.Z));
                        penetration = MathF.Max(penetration, -clearance);
                        if (now.Planted) floating = MathF.Max(floating, clearance);
                        if (!before.Planted || !now.Planted) return;
                        float change = Vector3.Distance(before.Sole, now.Sole);
                        if (change <= worst) return;
                        worst = change; trace = $"id {id} {fps} Hz {kg} kg t={t:F3} paced={paced}";
                    }
                    Landing(old.LeftFoot, current.LeftFoot); Landing(old.RightFoot, current.RightFoot);
                    if (kg > 0 && t > 0.75f && t < 1.9f)
                        hand = MathF.Max(hand, MathF.Max(current.LeftArm.GripError, current.RightArm.GripError));
                    old = current;
                }
            }
            Console.WriteLine($"Full speed and turn, peak slip {worst * 1000:F2} mm ({trace}), " +
                $"penetration {penetration * 1000:F2}, float {floating * 1000:F2}, hand {hand * 1000:F2} mm");
            Require(worst < 0.002f && penetration < 0.002f && floating < 0.002f && hand < 0.005f,
                    "crew foot or carry slipped in travel");
        }
    }
}
