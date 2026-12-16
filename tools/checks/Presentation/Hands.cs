using System;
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
            Require(!ViewFrame.LiftOffered(view, 0) && !ViewFrame.LiftOffered(view, eye),
                    "local offer leaked to a survivor");
            party[3].Online = false;
            Require(!ArmPanels.Visible(true, party[ViewFrame.Watching(view)].Life),
                    "showed a grip with no surviving crew");
            party[0].Life = Condition.Awake;
            Require(ViewFrame.LiftOffered(view, 0), "missed confirmed lift");
            view.Offers = new[] { new PlayOffer(OfferKind.Opening) };
            Require(!ViewFrame.LiftOffered(view, 0), "reached during unsealing");
            view.Offers = new[] { new PlayOffer(OfferKind.Reclaim) };
            Require(!ViewFrame.LiftOffered(view, 0), "reclaimed unowned cargo");
            view.Grip = Grip.Resident;
            Require(ViewFrame.LiftOffered(view, 0), "missed admitted reclaim");
            view.Cargo = default;
            Require(!ViewFrame.LiftOffered(view, 0), "reached for hidden cargo");

            int triangles = 0;
            float error = 0;
            var harbor = new Harbor(new Point(22, 75));
            for (int seat = 0; seat < Rules.Crew; ++seat)
            {
                var shape = BodyShape.For((ulong)seat);
                CheckLowGrip(shape, false);
                CheckLowGrip(shape, true);
                var cut = loaded?[seat] ?? new Outfit(shape, Wardrobe.For(shape.Identity));
                Require(cut.IsCrew == (loaded != null), "skin origin");
                var subset = new ArmPanels(cut);
                int index = 0, parts = 0;
                foreach (int original in cut.Indices)
                {
                    var joint = cut[original].Joint;
                    int part = joint switch
                    {
                        Bone.HandL => 1, Bone.SleeveL => 2, Bone.ArmL => 4,
                        Bone.HandR => 8, Bone.SleeveR => 16, Bone.ArmR => 32, _ => 0
                    };
                    if (part == 0) continue;
                    parts |= part;
                    Require(index < subset.Indices.Length && subset.Source[subset.Indices[index++]] == original,
                            "first-person panel changed binding, dye or winding");
                }
                Require(index == subset.Indices.Length && index % 3 == 0 && parts == 63,
                        "missing wrist, palm or sleeve");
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
                              $"first-person triangles, ground and deck grip error {error * 1000:F3} mm");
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
            input.Handles = Handholds.Tideglass(axis, floor.Y + 0.013f, yaw, active: false);
            var ready = motion.Step(input, Rules.Seconds);
            Require(ready.Effort == 0 && !input.Handles.Active &&
                    Vector3.Distance(ready.LeftArm.Hand, low.Left) < Vector3.Distance(resting.LeftArm.Hand, low.Left) &&
                    Vector3.Distance(ready.LeftArm.Hand, low.Left) > 0.02f, "offer took the weight or failed to prepare");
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
