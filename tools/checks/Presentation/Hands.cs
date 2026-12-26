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
        static void CheckHands()
        {
            CheckSpear();
            var party = new Sailor[Rules.Crew];
            party[0] = new Sailor { Online = true, Life = Condition.Dead };
            party[1] = new Sailor { Online = true, Life = Condition.Down };
            party[3] = new Sailor { Online = true };
            var view = new PlaySnapshot { Seat = 0, Crew = party };
            int eye = ViewFrame.Watching(view);
            Require(eye == 3 && Outfit.OwnArms(eye == 3, party[3].Life) &&
                    !Outfit.OwnArms(false, Condition.Awake) &&
                    !Outfit.OwnArms(true, Condition.Down) &&
                    !Outfit.OwnArms(true, Condition.Asleep), "wrong first-person skin on crew change");
            view.Cargo = new PropPose(default, 0, 0);
            view.Offers = new[] { new PlayOffer(OfferKind.Lift) };
            Require(ViewFrame.ReachProgress(view, view, 1, eye) == 0, "offer anticipated a survivor's action");
            view.ReachingSeat = eye;
            view.ReachTicks = 3;
            Require(ViewFrame.ReachProgress(view, view, 1, eye) > 0 &&
                    ViewFrame.ReachProgress(view, view, 1, 0) == 0, "spectator took a survivor's reach");
            party[3].Online = false;
            Require(!Outfit.OwnArms(true, party[ViewFrame.Watching(view)].Life) &&
                    ViewFrame.ReachProgress(view, view, 1, eye) == 0,
                    "showed a grip with no surviving crew");
            CheckReachClock();

            int triangles = 0;
            float error = 0, peak = 0, palms = 0;
            var harbor = new Harbor(new Point(22, 75));
            for (int seat = 0; seat < Rules.Crew; ++seat)
            {
                var shape = BodyShape.For((ulong)seat);
                CheckLowGrip(shape, false);
                CheckLowGrip(shape, true);
                CheckLowGrip(shape, false, below: true);
                CheckLowGrip(shape, true, below: true);
                var cut = Outfit.Crew(People, seat);
                var rim = ShoulderRim(cut);
                foreach (bool low in new[] { true, false })
                    foreach (int frames in new[] { 1, 2, 4 })
                        peak = MathF.Max(peak, CheckApproach(cut, low, frames, rim));
                triangles = Math.Max(triangles, cut.Sleeves.Faces.Length / 3);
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
                    palms = MathF.Max(palms, MathF.Max(CheckPalm(cut, pose, center, false), CheckPalm(cut, pose, center, true)));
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
            Console.WriteLine($"Four crew rigs, up to {triangles} first-person triangles, " +
                              $"ground and deck grip error {error * 1000:F3} mm, palms within {palms * 1000:F1} mm of the rail, " +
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

        static float CheckApproach(Outfit cut, bool low, int frames, List<int> rim)
        {
            var rig = new FigureRig(People, cut.Body);
            var sleeves = new float[rig.Bones.Length];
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
                rig.Solve(pose);
                CheckSleeves(cut, rig, sleeves, rim, BodyMotion.XYZ(at, support.Y + 1.6f), yaw);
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

        // Where the local arms were cut from the body, by the shoulder.
        static List<int> ShoulderRim(Outfit cut)
        {
            var open = Outfit.Rim(cut.Sleeves.Faces, cut.Sleeves.Corners.Length);
            var rim = new List<int>();
            int left = 0;
            for (int i = 0; i < open.Length; i++)
            {
                var v = cut.Sleeves.Corners[i];
                for (int k = 0; k < 32; k += 8) Require(Dressed.Limb((v.Bones >> k) & 255), "local arms still follow the body");
                bool right = v.At.X > 0;
                var shoulder = cut.Body.Marks[(int)(right ? Joint.ArmR : Joint.ArmL)];
                if (!open[i] || Vector3.Distance(v.At, shoulder) > .12f * cut.Shape.Height) continue;
                rim.Add(i);
                if (!right) left++;
            }
            Require(left >= 8 && rim.Count - left >= 8 && cut.Cap > .03f && cut.Cap < .2f, "missing shoulder seam");
            return rim;
        }

        // The hollow end of a sleeve never enters the picture, however far
        // down the player looks and however wide their field of view.
        static void CheckSleeves(Outfit cut, FigureRig rig, float[] sleeves, List<int> rim, Vector3 eye, float yaw)
        {
            var forward = BodyMotion.XYZ(Point.Forward(yaw));
            foreach (float pitch in new[] { -1.48f, -0.64f, -0.24f, 0, 1.48f })
                foreach (float half in new[] { 25 * MathF.PI / 180, 0.585f, MathF.PI / 4 })
                {
                    float angle = pitch - half;
                    var inward = Vector3.UnitY * MathF.Cos(angle) - forward * MathF.Sin(angle);
                    rig.Sleeves(sleeves, eye, inward, cut.Cap);
                    foreach (int i in rim)
                    {
                        var v = cut.Sleeves.Corners[i];
                        Vector3 at = default;
                        for (int k = 0; k < 32; k += 8)
                        {
                            int b = (int)((v.Bones >> k) & 255) * 12;
                            float w = ((v.Weights >> k) & 255) / 255f;
                            at += w * new Vector3(sleeves[b] * v.At.X + sleeves[b + 1] * v.At.Y + sleeves[b + 2] * v.At.Z + sleeves[b + 3],
                                sleeves[b + 4] * v.At.X + sleeves[b + 5] * v.At.Y + sleeves[b + 6] * v.At.Z + sleeves[b + 7],
                                sleeves[b + 8] * v.At.X + sleeves[b + 9] * v.At.Y + sleeves[b + 10] * v.At.Z + sleeves[b + 11]);
                        }
                        float inside = Vector3.Dot(at + rig.Origin - eye, inward);
                        Require(inside < .002f, $"exposed sleeve cut in first person, crew {cut.Shape.Identity}, {inside * 1000:F1} mm at pitch {pitch}");
                    }
                }
        }

        static void CheckLowGrip(BodyShape shape, bool wet, bool below = false)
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
            // On the return a sailor put the load down the slope, then
            // reached from 7 cm above its foot. Test both arms over the
            // lip with all four sets of proportions, also on a late join.
            var axis = below ? at + forward * 1.15f - forward.Right * .11f : at + forward * .85f;
            float bottom = below ? -.07f : .013f;
            var low = Handholds.Tideglass(axis, floor.Y + bottom, yaw);
            var foot = reach.LowShoulder(at, floor.Y, forward, -1, out float y);
            Require((Vector3.Distance(BodyMotion.XYZ(foot, y), low.Left) > reach.ArmReach) == below,
                    "the bank must require a deeper bend than the level lift");
            var remote = motion.Copy();
            BodyPose ready = default;
            for (int t = 1; t < Harbor.ReachDuration; ++t)
            {
                input.Handles = Handholds.Tideglass(axis, floor.Y + bottom, yaw, t / (float)Harbor.ReachDuration);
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
                float moved = below ? i * .05f : MathF.Max(0, (i - 10) * .1f);
                Point target = below ? at + Harbor.CarryAt(forward) : axis + forward * .04f + forward.Right * .19f;
                float raised = below ? Harbor.CarryBottom : Harbor.GripHeight;
                input.Handles = Handholds.Tideglass(axis + (target - axis) * moved,
                                                    floor.Y + bottom + (raised - bottom) * (i * .05f), yaw);
                var local = motion.Step(input, Rules.Seconds);
                var watched = remote.Step(input, Rules.Seconds);
                Require(MathF.Max(local.LeftArm.GripError, local.RightArm.GripError) < 0.0001f &&
                        MathF.Max(watched.LeftArm.GripError, watched.RightArm.GripError) < 0.0001f &&
                        Vector3.Distance(local.LeftFoot.Sole, resting.LeftFoot.Sole) < 0.0001f &&
                        Vector3.Distance(local.RightFoot.Sole, resting.RightFoot.Sole) < 0.0001f,
                        "missed a confirmed lift or moved planted feet");
            }
            float witness = 0;
            long bytes = MeasuredBytes(() =>
            {
                for (int i = 0; i < 80; ++i)
                {
                    var pose = motion.Step(input, Rules.Seconds);
                    witness += new Forearm(pose, false).PalmUp.X + new Forearm(pose, true).PalmUp.Z;
                }
            });
            Require(float.IsFinite(witness), "invalid wrist transform");
            Require(bytes == 0, $"warm wrist updates allocated {bytes} bytes");
        }

        // Measure the drawn hand against the tube it holds: closed round it
        // on both sides, and never buried in the bronze.
        static float CheckPalm(Outfit cut, in BodyPose pose, Vector3 center, bool right)
        {
            var rig = new FigureRig(People, cut.Body);
            rig.Solve(pose);
            var arm = right ? pose.RightArm : pose.LeftArm;
            var wrist = new Forearm(pose, right);
            var outward = arm.Hand - center;
            var knuckles = Vector3.Cross(wrist.PalmUp, wrist.PalmForward);
            Require(MathF.Abs(outward.Length() - Harbor.RailRadius) < 0.00002f &&
                    Vector3.Dot(wrist.PalmUp, Vector3.Normalize(outward)) > 0.9999f &&
                    knuckles.Y * (right ? 1 : -1) > 0.9999f, "palm faced away from its rail");
            float nearest = float.MaxValue, top = 0, underside = 0;
            Joint deepest = default;
            int hand = (int)(right ? Joint.HandR : Joint.HandL), fingers = (int)(right ? Joint.FingersR : Joint.FingersL);
            foreach (var v in cut.Sleeves.Corners)
            {
                int bone = (int)(v.Bones & 255);
                if (bone != hand && (bone < fingers || bone >= fingers + 15)) continue;
                Dressed.Skin(rig, v, out var at, out _);
                var p = at + rig.Origin - center;
                float radius = MathF.Sqrt(p.X * p.X + p.Z * p.Z) - Harbor.RailRadius;
                float gap = MathF.Sqrt(radius * radius + p.Y * p.Y) - Harbor.RailThickness;
                if (gap < nearest) { nearest = gap; deepest = (Joint)bone; }
                top = MathF.Max(top, p.Y);
                underside = MathF.Min(underside, p.Y);
            }
            Require(nearest > -.007f && nearest < .004f && top > Harbor.RailThickness + 0.005f && underside < -Harbor.RailThickness - .005f,
                    $"crew {cut.Shape.Identity} right {right}: rail gap {nearest * 1000:F1} mm at {(int)deepest - fingers}, hand from {underside * 1000:F0} to {top * 1000:F0} mm");
            return MathF.Abs(nearest);
        }

        static void CheckElbowArea(ArmPose arm, Forearm wrist)
        {
            // At the midpoint of a linear blend, an untwisted tube loses only
            // the cosine of half the bend angle in cross-sectional area.
            var upper = Vector3.Normalize(arm.Shoulder - arm.Elbow);
            var front = (wrist.UpperForward + wrist.SleeveForward) * 0.5f;
            var right = (Vector3.Cross(upper, wrist.UpperForward) +
                         Vector3.Cross(wrist.Up, wrist.SleeveForward)) * 0.5f;
            float bend = (upper + wrist.Up).Length() * 0.5f;
            float area = Vector3.Cross(right, front).Length();
            Require(MathF.Abs(area - bend) < 0.0001f && area > 0.10f, "elbow twisted shut");
        }
    }
}
