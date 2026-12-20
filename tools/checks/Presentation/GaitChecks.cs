using System;
using System.Collections.Generic;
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
            CheckPortraits();
            CheckFaceAnatomy();
            CheckAnimalSkins();
            CheckFastTravel();
            CheckRestingPosture();
            CheckResolvedFootfalls();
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
            var fallen = b.Step(down, Rules.Seconds);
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

        static void CheckTailoring()
        {
            int triangles = 0, draped = 0;
            float longestSeam = 0, longestBend = 0, longestShoulder = 0;
            var faceProfiles = new HashSet<(int, int, int)>();
            var cuts = new HashSet<(int, int, int)>();
            double shoulders = 0;
            for (ulong id = 0; id < 64; ++id)
            {
                const float height = 1.7f;
                var shape = BodyShape.Resident(id, height);
                var cloth = Wardrobe.For(id);
                var cut = new Tailor(shape, cloth);
                CheckButtons(cut, cloth.Cut);
                float brim = 0, crown = 0, jaw = 0, hem = 0, mantle = 0, cuff = 0;
                shoulders += shape.Shoulders / shape.Height;
                var assigned = new bool[(int)Bone.Count];
                float sole = 0;
                foreach (var v in cut.Vertices)
                {
                    assigned[(int)v.Joint] = true;
                    Require(v.At.Length() < shape.Height * 0.45f &&
                            MathF.Abs(v.Normal.Length() - 1) < 0.0001f &&
                            v.Kind <= 3 && v.Dye <= 0xffffff, "invalid fitted vertex");
                    if (v.Joint == Bone.BootL) sole = MathF.Min(sole, v.At.Y);
                    if (v.Joint == Bone.Head)
                    {
                        brim = MathF.Max(brim, MathF.Abs(v.At.X));
                        crown = MathF.Max(crown, v.At.Y);
                        if (v.At.Y < -0.04f * height) jaw = MathF.Max(jaw, MathF.Abs(v.At.X));
                    }
                    if (v.Joint == Bone.Chest)
                    {
                        hem = MathF.Min(hem, v.At.Y);
                        mantle = MathF.Max(mantle, MathF.Abs(v.At.X));
                    }
                    if (v.Joint == Bone.ThighL && v.At.Z > height * 0.078f)
                        hem = MathF.Min(hem, v.At.Y - 0.278f * height);
                    if (v.Joint == Bone.ShinL && v.Kind == 1) cuff = MathF.Max(cuff, v.At.Y + shape.Shin);
                }
                Require(Array.TrueForAll(assigned, bound => bound) &&
                        MathF.Abs(sole + shape.Ankle) < 0.00001f, "missing binding or boot gap");
                bool skirt = cloth.Cut == Garment.Smock || cloth.Cut == Garment.Jacket || cloth.Cut == Garment.Apron;
                var seams = new List<(int, int, int)>();
                var waistband = new List<(int, int, int)>();
                var joins = new List<(int, int, int)>();
                var shouldersAtChest = new List<(int, int, int)>();
                for (int i = 0; i < cut.Indices.Count; i += 3)
                {
                    var a = cut.Vertices[cut.Indices[i]];
                    var b = cut.Vertices[cut.Indices[i + 1]];
                    var c = cut.Vertices[cut.Indices[i + 2]];
                    if (a.Joint != b.Joint || a.Joint != c.Joint)
                    {
                        if (LidJoint(a.Joint) || LidJoint(b.Joint) || LidJoint(c.Joint))
                        {
                            CheckLidSeam(shape, a, b, c);
                            continue;
                        }
                        if (a.Joint == Bone.Mouth)
                        {
                            Require(a.Surface == 1 && b.Surface == 1 && c.Surface == 1 &&
                                    (b.Joint == Bone.Mouth || b.Joint == Bone.Head) && c.Joint == Bone.Head,
                                    "invalid mouth seam");
                            continue;
                        }
                        Require(a.Kind == 3 && b.Kind == 3 && c.Kind == 3, "unrelated parts sewn together");
                        int limb = Bend(a.Joint);
                        bool seat = a.Joint == Bone.Pelvis || b.Joint == Bone.Pelvis || c.Joint == Bone.Pelvis;
                        bool sleeve = Shoulder(a.Joint) && Shoulder(b.Joint) && Shoulder(c.Joint);
                        var parts = limb != 0 && limb == Bend(b.Joint) && limb == Bend(c.Joint)
                                  ? joins : seat ? waistband : sleeve ? shouldersAtChest : seams;
                        parts.Add((cut.Indices[i], cut.Indices[i + 1], cut.Indices[i + 2]));
                    }
                    else
                        Require(Vector3.Cross(b.At - a.At, c.At - a.At).LengthSquared() > 1e-20f,
                                "degenerate fitted panel");
                }
                longestBend = MathF.Max(longestBend, CheckBends(shape, cut, joins, shouldersAtChest,
                                                                 ref longestShoulder));
                Require(CheckSeams(shape, cut, waistband) < 0.11f * height, "split trouser seat");
                Require(skirt == (seams.Count > 0), "hem lost its waist binding");
                if (skirt)
                {
                    draped++;
                    longestSeam = MathF.Max(longestSeam, CheckSeams(shape, cut, seams));
                }
                triangles = Math.Max(triangles, cut.Indices.Count / 3);
                int Cm(float v) => (int)MathF.Round(v * 100);
                faceProfiles.Add((Cm(brim), Cm(crown), Cm(jaw)));
                cuts.Add((Cm(hem), Cm(mantle), Cm(cuff)));
                var dark = Wardrobe.For(id, 51, 63, 0.89f, Trade.Mill);
                var light = Wardrobe.For(id, 51, 63, 0.15f, Trade.Mill);
                var young = Wardrobe.For(id, 51, 23, 0.89f, Trade.Mill);
                Require(dark.Skin != light.Skin && dark.Coat == light.Coat && dark.Cut == light.Cut &&
                        dark.Hair == light.Hair && dark.Sash == light.Sash && dark.Hair != young.Hair &&
                        dark.Skin == Wardrobe.For(id, 51, 63, 0.89f, Trade.Market).Skin, "appearance leaked into work");
            }
            Require(triangles < 9000 && Math.Abs(shoulders / 64 - 0.224) < 0.007, "body scale or triangle budget");
            Require(faceProfiles.Count >= 12 && cuts.Count >= 9, "identical silhouettes");
            Console.WriteLine($"64 bodies at fixed height, {faceProfiles.Count} head and {cuts.Count} garment profiles " +
                              $"at 1 cm, {(int)Bone.Count} bindings, up to {triangles} triangles, " +
                              $"{draped} articulated hems, longest travelling seam {longestSeam * 100:F1} cm, " +
                              $"elbow or knee edge {longestBend * 100:F1} cm, shoulder {longestShoulder * 100:F1} cm");
        }

        static float CheckSeams(BodyShape shape, Tailor cut, List<(int A, int B, int C)> seams)
        {
            var motion = new BodyMotion(shape);
            float longest = 0;
            bool left = false, right = false;
            for (int tick = 0; tick < 70; ++tick)
            {
                float yaw = 0.98f * Rules.Ease((tick - 18) / 29f);
                Point pace = tick < 8 ? default : new Point(0, 1.55f);
                var observation = new BodyInput(pace * (Math.Max(0, tick - 8) / 30f), 0, yaw, pace, default, default);
                var p = motion.Step(observation, 1f / 30);
                Vector3 Vertex(int index)
                {
                    var v = cut.Vertices[index];
                    Vector3 Place(Vector3 at, Vector3 axis, float angle, Vector3 point)
                    {
                        var up = Vector3.Normalize(axis);
                        var side = Vector3.Normalize(Vector3.Cross(up, BodyMotion.XYZ(Point.Forward(angle))));
                        return at + side * point.X + up * point.Y + Vector3.Cross(side, up) * point.Z;
                    }
                    if (v.Joint == Bone.Chest) return Place(p.Chest, p.Chest - p.Pelvis, p.ChestYaw, v.At);
                    if (v.Joint == Bone.Pelvis) return Place(p.Pelvis, p.Chest - p.Pelvis, p.HipYaw, v.At);
                    left |= v.Joint == Bone.ThighL;
                    right |= v.Joint == Bone.ThighR;
                    Require(v.Joint == Bone.ThighL || v.Joint == Bone.ThighR, "skirt attached to wrong joint");
                    var foot = v.Joint == Bone.ThighL ? p.LeftFoot : p.RightFoot;
                    var point = Place(foot.Hip, foot.Hip - foot.Knee, p.HipYaw, v.At);
                    float weight = SkinBinding.Share(shape, v.Joint, v.At, false, out var other);
                    if (weight == 0) return point;
                    Require(other == Bone.Pelvis, "skirt pulled by lower leg");
                    var local = v.At + SkinBinding.Origin(shape, v.Joint);
                    return Vector3.Lerp(point, Place(p.Pelvis, p.Chest - p.Pelvis, p.HipYaw, local), weight);
                }
                foreach (var (i, j, k) in seams)
                {
                    var a = Vertex(i); var b = Vertex(j); var c = Vertex(k);
                    Require(Vector3.Cross(b - a, c - a).LengthSquared() > 1e-16f, "collapsed waist seam");
                    longest = MathF.Max(longest, MathF.Max(Vector3.Distance(a, b),
                                         MathF.Max(Vector3.Distance(a, c), Vector3.Distance(b, c))));
                }
            }
            Require(left && right && longest < 0.26f * shape.Height, "torn or stretched hem");
            return longest;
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
