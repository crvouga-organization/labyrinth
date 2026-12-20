using System;
using System.Collections.Generic;
using System.Numerics;
using Labyrinth.Contracts;
using Labyrinth.Motion;
using Labyrinth.Player;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        static void CheckHands(Outfit[] loaded = null)
        {
            CheckSpear();
            var party = new Sailor[Rules.Crew];
            party[0] = new Sailor { Online = true, Life = Condition.Dead };
            party[1] = new Sailor { Online = true, Life = Condition.Down };
            party[3] = new Sailor { Online = true };
            var view = new PlaySnapshot { Seat = 0, Crew = party };
            int eye = ViewFrame.Watching(view);
            Require(eye == 3 && ArmPanels.Visible(eye == 3, party[3].Life) &&
                    !ArmPanels.Visible(false, Condition.Awake) &&
                    !ArmPanels.Visible(true, Condition.Down) &&
                    !ArmPanels.Visible(true, Condition.Asleep), "wrong first-person skin on crew change");
            view.Cargo = new PropPose(default, 0, 0);
            view.Offers = new[] { new PlayOffer(OfferKind.Lift) };
            Require(ViewFrame.ReachProgress(view, view, 1, eye) == 0, "offer anticipated a survivor's action");
            view.ReachingSeat = eye;
            view.ReachTicks = 3;
            Require(ViewFrame.ReachProgress(view, view, 1, eye) > 0 &&
                    ViewFrame.ReachProgress(view, view, 1, 0) == 0, "spectator took a survivor's reach");
            party[3].Online = false;
            Require(!ArmPanels.Visible(true, party[ViewFrame.Watching(view)].Life) &&
                    ViewFrame.ReachProgress(view, view, 1, eye) == 0,
                    "showed a grip with no surviving crew");
            CheckReachClock();

            int triangles = 0;
            float error = 0, peak = 0;
            var harbor = new Harbor(new Point(22, 75));
            for (int seat = 0; seat < Rules.Crew; ++seat)
            {
                var shape = BodyShape.For((ulong)seat);
                CheckLowGrip(shape, false);
                CheckLowGrip(shape, true);
                var cut = loaded?[seat] ?? new Outfit(shape, Wardrobe.For(shape.Identity));
                var subset = new ArmPanels(cut);
                var leftEdge = new HashSet<Vector3>();
                var rightEdge = new HashSet<Vector3>();
                Require(cut.IsCrew == (loaded != null), "skin origin");
                int index = 0, parts = 0;
                int Part(int i) => cut[cut.Indices[i]].Joint switch
                {
                    Bone.HandL => 1, Bone.SleeveL => 2, Bone.ArmL => 4,
                    Bone.HandR => 8, Bone.SleeveR => 16, Bone.ArmR => 32, _ => 0
                };
                for (int i = 0; i < cut.Indices.Length; i += 3)
                {
                    bool complete = Part(i) != 0 && Part(i + 1) != 0 && Part(i + 2) != 0;
                    for (int j = i; j < i + 3; ++j)
                    {
                        int original = cut.Indices[j];
                        int part = Part(j);
                        if (part == 0) continue;
                        if (!complete)
                        {
                            int local = Array.IndexOf(subset.Source, original);
                            Require((part == 4 || part == 32) && local >= 0 &&
                                    cut[original].At.Length() <= subset.CapRadius, "invalid local sleeve opening");
                            (part == 4 ? leftEdge : rightEdge).Add(subset.Local(local, cut[original].At));
                            continue;
                        }
                        parts |= part;
                        Require(index < subset.Indices.Length && subset.Source[subset.Indices[index++]] == original,
                                "first-person panel changed binding, dye or winding");
                    }
                }
                Require(index == subset.Indices.Length && index % 3 == 0 && parts == 63,
                        "missing wrist, palm or sleeve");
                Require(leftEdge.Count >= 8 && rightEdge.Count == leftEdge.Count, "missing shoulder seam");
                foreach (bool low in new[] { true, false })
                    foreach (int frames in new[] { 1, 2, 4 })
                        peak = MathF.Max(peak, CheckApproach(cut, subset.CapRadius, low, frames, leftEdge, rightEdge));
                triangles = Math.Max(triangles, index / 3);
                foreach (bool deck in new[] { false, true })
                {
                    var motion = new BodyMotion(shape);
                    BodyInput input = default;
                    BodyPose pose = default;
                    float yaw = seat * 1.56f;
                    var forward = Point.Forward(yaw);
                    for (int tick = 0; tick < 100; ++tick)
                    {
                        Point at = deck ? harbor.Boat(tick) : new Point(8, 12);
                        var support = deck ? FootSupport.Deck(at) : new FootSupport(at, 3, new Point(0.08f, -0.04f));
                        input = new BodyInput(at, support.Y, yaw, default, support, support)
                        {
                            LoadKg = Harbor.CargoKg,
                            // The crew carry to the right of centre in Cargo.HandTarget.
                            Handles = Handholds.Tideglass(at + forward * 0.89f + forward.Right * 0.19f,
                                                         support.Y + Harbor.GripHeight, yaw)
                        };
                        pose = motion.Step(input, Rules.Seconds);
                        for (int i = 0; i < 2; ++i)
                        {
                            bool right = i == 1;
                            var wrist = new Forearm(pose, right);
                            var arm = right ? pose.RightArm : pose.LeftArm;
                            var contact = right ? input.Handles.Right : input.Handles.Left;
                            var inward = right ? input.Handles.Left - contact : input.Handles.Right - contact;
                            var fromElbow = arm.Elbow - shape.Forearm * wrist.Up;
                            error = MathF.Max(error, Vector3.Distance(fromElbow, contact));
                            Require(Vector3.Distance(fromElbow, arm.Hand) < 0.00003f &&
                                    Vector3.Dot(inward, wrist.Forward) > 0 &&
                                    MathF.Abs(wrist.Right.LengthSquared() - 1) < 0.00001f &&
                                    MathF.Abs(Vector3.Dot(wrist.Up, wrist.Forward)) < 0.00001f,
                                    "twisted wrist, reversed thumb or stretched sleeve");
                        }
                    }

                    var center = BodyMotion.XYZ(input.Position + forward * 0.89f + forward.Right * 0.19f,
                                               input.Bottom + Harbor.GripHeight + Harbor.CargoHalfHeight);
                    CheckPalm(cut, pose, center, false);
                    CheckPalm(cut, pose, center, true);
                    var changed = input;
                    var rise = Vector3.UnitY * 0.025f;
                    changed.Handles = new Handholds(input.Handles.Left + rise, input.Handles.Right);
                    var one = motion.Copy().Step(changed, Rules.Seconds);
                    var both = motion.Copy().Step(input, Rules.Seconds);
                    Require(Vector3.Distance(one.LeftArm.Hand, both.LeftArm.Hand + rise) < 0.0001f &&
                            one.RightArm.Hand == both.RightArm.Hand && one.Chest == both.Chest &&
                            one.LeftFoot.Sole == both.LeftFoot.Sole, "a single moved handle changed the support");
                    var lag = input;
                    lag.Handles = Handholds.Tideglass(new Point(center.X, center.Z) + forward * 0.20f,
                                                      input.Bottom + Harbor.GripHeight, yaw);
                    var lean = motion.Copy().Step(lag, Rules.Seconds);
                    Require(Vector3.Dot(lean.Chest - both.Chest, BodyMotion.XYZ(forward)) > 0.05f &&
                            MathF.Abs((lean.Chest - lean.Pelvis).Length() - (both.Chest - both.Pelvis).Length()) < 0.00001f &&
                            Vector3.Distance(lean.RightFoot.Sole, both.RightFoot.Sole) < 0.00005f &&
                            MathF.Abs(Vector3.Distance(lean.LeftArm.Hand, lean.LeftArm.Elbow) - shape.Forearm) < 0.00002f,
                            "a retreating carrier broke reach or moved a planted foot");
                    var release = input;
                    release.Handles = default; release.LoadKg = 0;
                    var free = motion.Step(release, Rules.Seconds);
                    Require(free.Grip < pose.Grip && free.Grip > 0 && free.LeftArm.GripError == 0,
                            "grip did not relax on release");
                    release.Life = Condition.Down;
                    Require(motion.Step(release, Rules.Seconds).Grip == 0, "fallen crew kept the grip blend");
                }
            }
            Require(error < 0.001f, "settled wrist missed the rail");
            Console.WriteLine($"Four {(loaded == null ? "fitted" : "baked")} crew rigs, up to {triangles} " +
                              $"first-person triangles, ground and deck grip error {error * 1000:F3} mm, " +
                              $"peak palm speed during stationary reach {peak:F2} m/s");
        }

        static void CheckReachClock()
        {
            var crew = new Sailor[Rules.Crew];
            for (int i = 0; i < crew.Length; ++i) crew[i].Online = true;
            var before = new PlaySnapshot { Tick = 12, Crew = crew };
            var now = new PlaySnapshot { Tick = 13, Crew = crew, Cargo = new PropPose(default, 0, 0) };
            foreach (var offer in new[] { OfferKind.Lift, OfferKind.Reclaim })
            {
                now.Offers = new[] { new PlayOffer(offer) };
                now.Grip = offer == OfferKind.Lift ? Grip.Free : Grip.Resident;
                Require(ViewFrame.ReachProgress(before, now, 1, 0) == 0, "a private offer moved a hand");
            }
            for (int receiver = 0; receiver < Rules.Crew; ++receiver)
            {
                now.ReachingSeat = receiver;
                now.Holder = (receiver + 1) % Rules.Crew;
                foreach (var source in new[] { Grip.Free, Grip.Resident, Grip.Player })
                {
                    now.Grip = source;
                    for (int viewer = 0; viewer < Rules.Crew; ++viewer)
                    {
                        now.Seat = viewer;
                        for (int t = 1; t < Harbor.ReachDuration; ++t)
                        {
                            before.ReachingSeat = t == 1 ? -1 : receiver;
                            before.ReachTicks = t - 1;
                            now.ReachTicks = t;
                            float target = (t - 0.5f) / Harbor.ReachDuration;
                            Require(ViewFrame.ReachProgress(before, now, 0.5f, receiver) == target &&
                                    ViewFrame.ReachProgress(before, now, 1, now.Holder) == 0 &&
                                    ViewFrame.ReachProgress(now, now, 0, receiver) == t / (float)Harbor.ReachDuration,
                                    "receiver clock changed across views or restore");
                        }
                    }
                }
            }
            now.Cargo = default;
            Require(ViewFrame.ReachProgress(before, now, 1, now.ReachingSeat) == 0, "reached for hidden cargo");
        }

        static float CheckApproach(Outfit cut, float capRadius, bool low, int frames,
                                   HashSet<Vector3> left, HashSet<Vector3> right)
        {
            var shape = cut.Shape;
            float dt = Rules.Seconds / frames, yaw = shape.Identity * 1.55f;
            var at = new Point(11, -4);
            var support = low ? new FootSupport(at, 3) : FootSupport.Deck(at);
            var empty = new BodyInput(at, support.Y, yaw, default, support, support);
            var axis = at + Point.Forward(yaw) * (low ? 0.85f : 0.66f);
            float y = support.Y + (low ? 0.013f : Harbor.GripHeight);
            var motion = new BodyMotion(shape);
            BodyPose previous = motion.Step(empty, dt);
            float peak = 0;
            int end = Harbor.ReachDuration * frames;
            for (int step = 1; step <= end; step++)
            {
                var input = empty;
                input.Handles = Handholds.Tideglass(axis, y, yaw, step / (float)end);
                if (step == end) input.LoadKg = Harbor.CargoKg;
                var pose = motion.Step(input, dt);
                float opening = Fingers.Opening(pose);
                var leftWrist = new Forearm(pose, false);
                var rightWrist = new Forearm(pose, true);
                CheckElbowArea(pose.LeftArm, leftWrist);
                CheckElbowArea(pose.RightArm, rightWrist);
                Require(step == end ? opening == 0 : opening > 0, "incorrect finger opening");
                var center = BodyMotion.XYZ(axis, y + Harbor.CargoHalfHeight);
                CheckClearance(cut, pose, center, false);
                CheckClearance(cut, pose, center, true);
                var eye = BodyMotion.XYZ(at, support.Y + 1.6f);
                CheckSeam(pose.LeftArm, leftWrist, eye, yaw, capRadius, left);
                CheckSeam(pose.RightArm, rightWrist, eye, yaw, capRadius, right);
                float speed = MathF.Max(Vector3.Distance(previous.LeftArm.Hand, pose.LeftArm.Hand),
                                        Vector3.Distance(previous.RightArm.Hand, pose.RightArm.Hand)) / dt;
                peak = MathF.Max(peak, speed);
                Require(speed < 4.5f && Vector3.Distance(previous.Chest, pose.Chest) / dt < 3.1f &&
                        pose.Grip > previous.Grip && (step == end ? pose.Grip == 1 && pose.Effort > 0 :
                        pose.Grip < 1 && pose.Effort == 0 && !input.Handles.Active),
                        $"abrupt or loaded reach at step {step}/{end}, {speed:F3} m/s");
                if (step == end)
                    Require(Vector3.Distance(pose.LeftArm.Hand, input.Handles.Left) < 0.0001f &&
                            Vector3.Distance(pose.RightArm.Hand, input.Handles.Right) < 0.0001f,
                            "both hands must meet the rail on the transfer tick");
                if (step == end - frames || step == end / 2)
                {
                    var aborted = motion.Copy();
                    var prior = pose;
                    for (int i = 0; i <= end; ++i)
                    {
                        var next = aborted.Step(empty, dt);
                        float retreat = MathF.Max(Vector3.Distance(prior.LeftArm.Hand, next.LeftArm.Hand),
                                                  Vector3.Distance(prior.RightArm.Hand, next.RightArm.Hand)) / dt;
                        Require(next.Effort == 0 && next.Grip <= prior.Grip && retreat < 4.5f,
                                $"abrupt or loaded cancellation, crew {shape.Identity}, low {low}, " +
                                $"step {step}/{end} + {i}, {retreat:F3} m/s");
                        prior = next;
                    }
                    Require(prior.Grip < 0.001f, "cancelled hands did not relax");
                }
                previous = pose;
            }
            return peak;
        }

        static void CheckSeam(ArmPose arm, Forearm wrist, Vector3 eye, float yaw, float radius,
                              HashSet<Vector3> edge)
        {
            var forward = BodyMotion.XYZ(Point.Forward(yaw));
            float length = Vector3.Distance(arm.Shoulder, arm.Elbow);
            foreach (float pitch in new[] { -1.48f, -0.64f, -0.24f, 0, 1.48f })
                foreach (float half in new[] { 25 * MathF.PI / 180, 0.585f, MathF.PI / 4 })
                {
                    float angle = pitch - half;
                    var inward = Vector3.UnitY * MathF.Cos(angle) - forward * MathF.Sin(angle);
                    var seam = ArmPanels.Seam(arm, eye, inward, radius);
                    float toEdge = Vector3.Dot(arm.Elbow - eye, inward) + radius + 0.001f;
                    float fitted = Vector3.Distance(arm.Elbow, seam);
                    Require(radius > 0 && Vector3.Dot(seam - eye, inward) < -radius &&
                            MathF.Abs(fitted - MathF.Max(length, toEdge)) < 0.00005f &&
                            fitted < length * 4, "disconnected or overextended local seam");
                    if (Vector3.Dot(arm.Shoulder - eye, inward) < -radius - 0.001f)
                        Require(seam == arm.Shoulder, "a hidden shoulder moved");
                    var up = Vector3.Normalize(seam - arm.Elbow);
                    var front = Forearm.Transport(wrist.Up, up, wrist.SleeveForward);
                    var side = Vector3.Cross(up, front);
                    foreach (var p in edge)
                    {
                        var scaled = seam + p.Y * (fitted / length) * up + side * p.X + front * p.Z;
                        Require(Vector3.Dot(scaled - eye, inward) < 0, "exposed sleeve cut in first person");
                    }
                }
        }

        // Sample the actual skin, including triangle interiors. A correctly
        // seated wrist alone does not guarantee clearance for a curled finger.
        static void CheckClearance(Outfit cut, BodyPose pose, Vector3 center, bool right)
        {
            var wrist = new Forearm(pose, right);
            var hand = right ? Bone.HandR : Bone.HandL;
            var origin = (right ? pose.RightArm.Hand : pose.LeftArm.Hand) - center;
            var across = Vector3.Cross(wrist.PalmUp, wrist.PalmForward);
            float bend = 2 * Fingers.Opening(pose);
            Vector3 PointAt(int index)
            {
                var v = cut[index];
                Fingers.Relax(v, cut.Shape.Height, out var rest, out var relaxed);
                Fingers.Uncurl(v, cut.Shape.Height, false, out var half, out var normal);
                Fingers.Uncurl(v, cut.Shape.Height, true, out var full, out var straight);
                var at = v.At + rest * (1 - Fingers.Tension(pose)) +
                         (bend < 1 ? half * bend : Vector3.Lerp(half, full, bend - 1));
                Require(Rules.Finite(relaxed.LengthSquared() + normal.LengthSquared() + straight.LengthSquared()),
                    "invalid finger normal");
                return origin + across * at.X + wrist.PalmUp * at.Y + wrist.PalmForward * at.Z;
            }
            float minimum = float.MaxValue;
            void Measure(Vector3 p)
            {
                float radius = MathF.Sqrt(p.X * p.X + p.Z * p.Z) - Harbor.RailRadius;
                minimum = MathF.Min(minimum, MathF.Sqrt(radius * radius + p.Y * p.Y) - Harbor.RailThickness);
            }
            for (int i = 0; i < cut.Indices.Length; i += 3)
            {
                if (cut[cut.Indices[i]].Joint != hand) continue;
                var a = PointAt(cut.Indices[i]);
                var b = PointAt(cut.Indices[i + 1]);
                var c = PointAt(cut.Indices[i + 2]);
                Measure(a); Measure(b); Measure(c);
                Measure((a + b) / 2); Measure((b + c) / 2); Measure((a + c) / 2);
                Measure((a + b + c) / 3);
            }
            Require(minimum >= -0.0001f && minimum < float.MaxValue,
                    $"crew {cut.Shape.Identity}, right {right}, grip {pose.Grip}, rail gap {minimum * 1000:F3} mm");
        }

        static void CheckLowGrip(BodyShape shape, bool wet)
        {
            var reach = new CrewReach(shape.Identity);
            Require(shape.Height == reach.Height && shape.Shoulders == 2 * reach.HalfShoulders &&
                    MathF.Abs(shape.Arm + shape.Forearm - 0.001f - reach.ArmReach) < 0.000001f,
                    "authority and crew proportions differ");
            var at = new Point(5, 9);
            var floor = new FootSupport(at, 3);
            float yaw = (float)shape.Identity * 1.57f;
            var forward = Point.Forward(yaw);
            var input = new BodyInput(at, floor.Y, yaw, default, floor, floor)
            {
                Rain = wet ? 1 : 0, Wind = wet ? new Point(-10, 7) : default
            };
            var motion = new BodyMotion(shape);
            var resting = motion.Step(input, Rules.Seconds);
            var axis = at + forward * 0.85f;
            var low = Handholds.Tideglass(axis, floor.Y + 0.013f, yaw);
            var foot = reach.LowShoulder(at, floor.Y, forward, -1, out float y);
            Require(Vector3.Distance(BodyMotion.XYZ(foot, y), low.Left) <= reach.ArmReach,
                    "fixture outside a bent reach");
            var remote = motion.Copy();
            BodyPose ready = default;
            for (int t = 1; t < Harbor.ReachDuration; ++t)
            {
                input.Handles = Handholds.Tideglass(axis, floor.Y + 0.013f, yaw, t / (float)Harbor.ReachDuration);
                ready = motion.Step(input, Rules.Seconds);
            }
            Require(ready.Effort == 0 && !input.Handles.Active &&
                    Vector3.Distance(ready.LeftArm.Hand, low.Left) < Vector3.Distance(resting.LeftArm.Hand, low.Left) &&
                    ready.Grip < 1, "pending reach took the weight or failed to prepare");
            input.LoadKg = Harbor.CargoKg;
            for (int i = 0; i <= 20; ++i)
            {
                // Both shoulders must support each lift, including the first
                // stationary contact and the change to an off-centre hold.
                float moved = MathF.Max(0, (i - 10) * 0.1f);
                Point carried = axis + (forward * 0.04f + forward.Right * 0.19f) * moved;
                input.Handles = Handholds.Tideglass(carried, floor.Y + 0.013f +
                                                    (Harbor.GripHeight - 0.013f) * (i * 0.05f), yaw);
                var local = motion.Step(input, Rules.Seconds);
                var watched = remote.Step(input, Rules.Seconds);
                Require(MathF.Max(local.LeftArm.GripError, local.RightArm.GripError) < 0.0001f &&
                        MathF.Max(watched.LeftArm.GripError, watched.RightArm.GripError) < 0.0001f &&
                        Vector3.Distance(local.LeftFoot.Sole, resting.LeftFoot.Sole) < 0.0001f &&
                        Vector3.Distance(local.RightFoot.Sole, resting.RightFoot.Sole) < 0.0001f,
                        "missed a confirmed lift or moved planted feet");
            }
            long before = GC.GetAllocatedBytesForCurrentThread();
            float witness = 0;
            for (int i = 0; i < 80; ++i)
            {
                var pose = motion.Step(input, Rules.Seconds);
                witness += new Forearm(pose, false).PalmUp.X + new Forearm(pose, true).PalmUp.Z;
            }
            Require(GC.GetAllocatedBytesForCurrentThread() == before && float.IsFinite(witness),
                    "warm wrist updates allocated or produced an invalid transform");
        }

        static void CheckPalm(Outfit cut, in BodyPose pose, Vector3 center, bool right)
        {
            var arm = right ? pose.RightArm : pose.LeftArm;
            var hand = right ? Bone.HandR : Bone.HandL;
            var wrist = new Forearm(pose, right);
            var outward = arm.Hand - center;
            var knuckles = Vector3.Cross(wrist.PalmUp, wrist.PalmForward);
            Require(MathF.Abs(outward.Length() - Harbor.RailRadius) < 0.00002f &&
                    Vector3.Dot(wrist.PalmUp, Vector3.Normalize(outward)) > 0.9999f &&
                    knuckles.Y * (right ? 1 : -1) > 0.9999f, "palm faced away from its rail");
            float nearest = float.MaxValue, top = 0, underside = 0;
            for (int i = 0; i < cut.Count; ++i)
            {
                var v = cut[i];
                if (v.Joint != hand) continue;
                Vector3 p = outward + knuckles * v.At.X + wrist.PalmUp * v.At.Y + wrist.PalmForward * v.At.Z;
                float radius = MathF.Sqrt(p.X * p.X + p.Z * p.Z) - Harbor.RailRadius;
                float gap = MathF.Sqrt(radius * radius + p.Y * p.Y) - Harbor.RailThickness;
                nearest = MathF.Min(nearest, gap);
                top = MathF.Max(top, p.Y);
                underside = MathF.Min(underside, p.Y);
            }
            Require(MathF.Abs(nearest) < 0.002f && top > Harbor.RailThickness + 0.01f &&
                    underside < -Harbor.RailThickness, "hand missed or penetrated the rail");
        }
    }
}
