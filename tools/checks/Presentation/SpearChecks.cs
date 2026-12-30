using System;
using System.Numerics;
using Labyrinth.Contracts;
using Labyrinth.Motion;
using Labyrinth.Player;
using Labyrinth.Rendering;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        static void CheckSpear()
        {
            CheckSpearSpace();
            CheckBoardingTools();
            var mesh = Fittings.Spear();
            float end = 0, grip = 0, worst = 0, minEdge = 1;
            bool binding = false, steel = false, wood = false;
            foreach (var v in mesh.Vertices)
            {
                end = Math.Max(end, v.Position.Z);
                binding |= v.Material == 0;
                wood |= v.Material == 1;
                steel |= v.Material == 2;
                Require(MathF.Abs(v.Normal.Length() - 1) < 0.0001f, "spear face normal");
            }
            // The palm is between the two ends of a tapered rod. Measure
            // where the mesh edges actually cross the grip plane.
            for (int i = 0; i < mesh.Indices.Count; i++)
            {
                var a = mesh.Vertices[mesh.Indices[i]].Position;
                var b = mesh.Vertices[mesh.Indices[i % 3 == 2 ? i - 2 : i + 1]].Position;
                if (a.Z * b.Z < 0)
                    grip = Math.Max(grip, Vector3.Lerp(a, b, -a.Z / (b.Z - a.Z)).Length());
            }
            Require(mesh.Indices.Count / 3 <= 640 && binding && steel && wood &&
                    end == Outfitter.SpearLength && Math.Abs(grip - WeaponFit.HandleRadius) < 0.0001f,
                    "spear length, bound grip, finish or mesh budget");

            var island = new ControlIsland { Seed = 7 };
            for (int seat = 0; seat < Rules.Crew; seat++)
            {
                var view = OnDeck(island, 50);
                var shape = BodyShape.For((ulong)seat);
                var actor = new BodyMotion(shape);
                var observed = new SpearObservation();
                ref var p = ref ((Sailor[])view.Crew)[seat];
                p = view.Crew[0];
                p.Gear = Gear.Spear;
                p.Selected = Outfitter.SpearSlot;
                p.Yaw = seat * MathF.PI / 2;
                p.Pitch = 0;
                var floor = new FootSupport(p.Position, p.Y);
                var poseInput = BodyInput.Crew(p, default, floor, floor);
                BodyPose Pose()
                {
                    poseInput.Spear = observed.Observe(view, view, seat, 1, view.Contacts);
                    return actor.Step(poseInput, 0);
                }
                var pose = Pose();
                var ahead = Point.Forward(p.Yaw);
                var eye = BodyMotion.XYZ(p.Position, p.Y + 1.60f);
                var tip = pose.RightArm.Hand + pose.SpearAxis * end - eye;
                float depth = Vector3.Dot(tip, BodyMotion.XYZ(ahead));
                float span = depth * MathF.Tan(FrameFacts.VerticalFov / 2);
                float x = Vector3.Dot(tip, BodyMotion.XYZ(ahead.Right)) / (span * 1.6f);
                float y = tip.Y / span;
                minEdge = Math.Min(minEdge, x);
                Require(depth > 0 && x > 0.1f && x < 0.85f && y < 0 && y > -0.85f,
                    $"seat {seat} guard covers centre or leaves canvas at {x:F3},{y:F3}");
                p.Selected = Outfitter.WrapsSlot;
                var empty = Pose();
                Require(empty.SpearAxis == default && empty.LeftFoot.Sole == pose.LeftFoot.Sole,
                        "slot selection disturbed the planted foot or failed to put the spear away");
                p.Selected = Outfitter.SpearSlot;
                p.Gear = Gear.Wraps;
                Require(Pose().SpearAxis == default, "armed without hire");
                p.Gear |= Gear.Spear;
                view.Grip = Grip.Player;
                view.Holder = seat;
                Require(Pose().SpearAxis == default, "spear through a load");
                view.Grip = Grip.Stowing;
                Require(Pose().SpearAxis == default, "spear through the cradle");
                view.Grip = Grip.Free;
                view.Holder = -1;
                view.ReachingSeat = seat;
                Require(Pose().SpearAxis == default, "spear through an incoming handoff");
                view.ReachingSeat = -1;
                view.BarrelHolder = seat;
                Require(Pose().SpearAxis == default, "spear through the barrel");
                view.BarrelHolder = -1;
                var shoulder = shape.Crew.StandingShoulder(p.Position, p.Y, ahead, 1, out float height);
                var axis = Vector3.Normalize(BodyMotion.XYZ(ahead + ahead.Right * 0.18f, -0.12f));
                var hit = BodyMotion.XYZ(shoulder, height) + axis * (end + shape.Crew.ArmReach);
                p.StrikeTicks = Rules.StrikeDuration;
                view.HunterHealth = 0;
                view.Contacts = new[] {
                    new PlayContact(50, 1, ContactKind.Thrust, seat, new Point(hit.X, hit.Z), hit.Y, 0.6f),
                    new PlayContact(50, 2, ContactKind.Thrust, (seat + 1) % Rules.Crew, default, 0, 0.6f)
                };
                var thrust = Pose();
                var palm = new Forearm(thrust, true);
                var arm = thrust.RightArm;
                worst = Math.Max(worst, Vector3.Distance(arm.Hand + palm.PalmForward * end, hit));
                Require(worst < 0.0005f && Math.Abs(Vector3.Dot(palm.PalmForward, palm.PalmUp)) < 0.0001f &&
                        Math.Abs(Vector3.Distance(arm.Shoulder, arm.Elbow) - shape.Arm) < 0.0001f &&
                        Math.Abs(Vector3.Distance(arm.Elbow, arm.Hand) - shape.Forearm) < 0.0001f &&
                        thrust.LeftFoot.Sole == pose.LeftFoot.Sole,
                        $"seat {seat} strike missed by {worst:F6} m or stretched the arm");
                view.Contacts = Array.Empty<PlayContact>();
                p.StrikeTicks--;
                view.Tick++;
                Require(Pose().RightArm.Hand == arm.Hand, "lost the hit point after the contact left the frame");
                float previous = 0;
                for (; p.StrikeTicks > 0; p.StrikeTicks--, view.Tick++)
                {
                    var lifted = Pose();
                    float travel = Vector3.Distance(lifted.RightArm.Hand, arm.Hand);
                    Require(travel + 0.0001f >= previous && travel < previous + 0.10f, "discontinuous recovery");
                    previous = travel;
                }
                Require(Vector3.Distance(Pose().RightArm.Hand, pose.RightArm.Hand) < 0.0001f,
                        "guard drift after recovery");

                // Reconnect mid-strike with no surviving cue. The stunned
                // body's shoulder is the same point on the published view.
                var hunter = new PropPose(new Point(hit.X, hit.Z), hit.Y - Outfitter.HunterShoulder);
                view.Actors = new[] { new ActorPose(193, ActorKind.Hunter, hunter, default, default) };
                view.HunterHealth = 1;
                view.HunterStun = Rules.HunterStun - 1;
                p.StrikeTicks = Rules.StrikeDuration - 1;
                observed = default;
                actor.Reset();
                var restored = Pose();
                Require(Vector3.Distance(restored.RightArm.Hand + restored.SpearAxis * end, hit) < 0.0005f,
                        "restored contact ignored hunter shoulder");
                p.StrikeTicks = 0;
                actor.Reset();
                var prior = Pose();
                var centre = p.Position + ahead * 0.66f;
                view.ReachingSeat = seat;
                poseInput.Spear = observed.Observe(view, view, seat, 1, view.Contacts);
                for (int step = 1; step <= Harbor.ReachDuration; step++)
                {
                    poseInput.Handles = Handholds.Tideglass(centre, p.Y + Harbor.GripHeight, p.Yaw,
                                                            step / (float)Harbor.ReachDuration);
                    var transfer = actor.Step(poseInput, Rules.Seconds);
                    Require(transfer.SpearAxis == default && Vector3.Distance(prior.RightArm.Hand,
                        transfer.RightArm.Hand) < 0.18f, "spear reappeared or hand jumped during a reach");
                    prior = transfer;
                }
                Require(Vector3.Distance(prior.RightArm.Hand, poseInput.Handles.Right) < 0.0005f,
                        "previous guard displaced the incoming grip");
            }
            Console.WriteLine($"Spear {mesh.Indices.Count / 3} triangles, {end:F3} m beyond grip, worst tip error " +
                $"{1000 * worst:F3} mm, closest level guard {minEdge:P1} of half width from centre.");
        }

        static float CheckToolGrip(Outfit cut, FigureRig rig, in BodyPose pose, ref FigureCorner[] closed)
        {
            // The rigid shaft and the skinned distal pads have independent
            // transforms. Measure the posed vertices at the player's eye.
            rig.Solve(pose);
            Span<float> nearest = stackalloc float[5];
            nearest.Fill(float.PositiveInfinity);
            int shaded = 0;
            Require(rig.ClosedGrip, "an armed hand failed to close");
            if (closed == null)
            {
                closed = (FigureCorner[])cut.Sleeves.Corners.Clone();
                Dressed.CloseGrip(closed, rig, pose.RightArm.Hand, pose.SpearAxis);
            }
            int saved = 0;
            for (int i = 0; i < closed.Length; ++i)
            {
                ref readonly var v = ref cut.Sleeves.Corners[i];
                int bone = (int)(v.Bones & 255) - (int)Joint.FingersR;
                Dressed.Skin(rig, closed[i], out var at, out var normal);
                Dressed.Skin(rig, v, out var expected, out var surface);
                Require(Vector3.Distance(at, expected) < .00001f && Vector3.Dot(normal, surface) > .9999f &&
                        v.Weave == closed[i].Weave && v.Kind == closed[i].Kind, "a cached grip slipped or changed surface");
                if (v.Weights != closed[i].Weights)
                {
                    Require(closed[i].Weights == 255 && closed[i].Bones == (uint)Joint.HandR,
                            "a grip lost a joint outside the palm");
                    for (int k = 8; k < 32; k += 8) if ((v.Weights >> k & 255) != 0) saved++;
                }
                if (closed[i].Colour != v.Colour)
                {
                    Require((bone >= 0 || (v.Bones & 255) == (uint)Joint.HandR) &&
                            (closed[i].Colour & 0xffffff) == (v.Colour & 0xffffff) &&
                            closed[i].Colour < v.Colour, "a closed fist changed the dye or the other arm");
                    if (bone >= 0) shaded |= 1 << (bone / 3);
                }
                if ((uint)bone >= 15 || bone % 3 != 2) continue;
                var offset = at + rig.Origin - pose.RightArm.Hand;
                float along = Vector3.Dot(offset, pose.SpearAxis);
                if (MathF.Abs(along) > .06f) continue;
                float gap = (offset - pose.SpearAxis * along).Length() - WeaponFit.HandleRadius;
                nearest[bone / 3] = MathF.Min(nearest[bone / 3], gap);
            }
            Require(saved > 0, "a curled hand still reads every joint");
            Require(shaded == 31, $"crew {cut.Shape.Identity} failed to shade all five digits at the grip ({shaded})");
            float worst = 0;
            for (int digit = 0; digit < nearest.Length; digit++)
            {
                worst = MathF.Max(worst, MathF.Abs(nearest[digit]));
                Require(MathF.Abs(nearest[digit]) < .003f,
                        $"crew {cut.Shape.Identity}, digit {digit} off the handle by {nearest[digit] * 1000:F2} mm");
            }
            return worst;
        }

        static void CheckBoardingTools()
        {
            int tools = 0;
            for (Ware ware = Ware.Knife; ware <= Ware.Count; ware++)
            {
                if (ware != Ware.Count && !Wares.IsWeapon(ware)) continue;
                var fit = WeaponFit.Of(ware);
                var tool = Fittings.Weapon(ware);
                float first = 0, last = 0;
                foreach (var v in tool.Vertices)
                {
                    var p = v.Position;
                    float radius = p.Z < fit.Neck ? .09f : fit.Radius;
                    Require(p.X * p.X + p.Y * p.Y <= radius * radius + .000001f,
                            $"{ware} exceeds the guard at {p}");
                    first = Math.Min(first, p.Z);
                    last = Math.Max(last, p.Z);
                }
                Require(Math.Abs(first + fit.Butt) < .003f && Math.Abs(last - fit.Tip) < .003f &&
                        tool.Indices.Count / 3 <= 1024, $"{ware} end fit or triangle count");
                if (ware == Ware.Knife)
                {
                    // The two ferrules stay outside the grip even on the
                    // prop lying on deck. Measure the actual turned profile.
                    bool cap = false, guard = false;
                    foreach (var v in tool.Vertices)
                    {
                        var p = v.Position;
                        float r = MathF.Sqrt(p.X * p.X + p.Y * p.Y);
                        if (p.Z < -.05f && r > WeaponFit.HandleRadius && v.Material == 2) cap = true;
                        if (p.Z >= fit.Neck && MathF.Abs(r - fit.Radius) < .0001f) guard = true;
                        Require(MathF.Abs(p.Z) > .05f || r <= WeaponFit.HandleRadius + .0001f,
                                "knife fittings entered the closed hand");
                    }
                    Require(cap && guard && tool.Indices.Count / 3 <= 448, "knife lost a ferrule or exceeded its budget");
                }
                // Measure the shaft at both edges of the palm, excluding
                // the cutlass knuckle bow outside the closed hand.
                foreach (float z in new[] { -.04f, .04f })
                {
                    float radius = 0;
                    for (int i = 0; i < tool.Indices.Count; i++)
                    {
                        var a = tool.Vertices[tool.Indices[i]].Position;
                        var b = tool.Vertices[tool.Indices[i % 3 == 2 ? i - 2 : i + 1]].Position;
                        if ((a.Z - z) * (b.Z - z) >= 0) continue;
                        var p = Vector3.Lerp(a, b, (z - a.Z) / (b.Z - a.Z));
                        float r = MathF.Sqrt(p.X * p.X + p.Y * p.Y);
                        if (r < .04f) radius = Math.Max(radius, r);
                    }
                    Require(MathF.Abs(radius - WeaponFit.HandleRadius) < .0001f,
                            $"{ware} handle radius {radius:F4} m at {z:F2} m");
                }
                if (ware == Ware.Count) continue;

                // Lay the actual prop down. Both sides of its centre have
                // to bear weight. Merely raising it clear can leave it on
                // one ferrule with a visible gap under the blade.
                var pile = Fittings.Pile(ware);
                float low = 0, high = 0;
                foreach (var v in pile.Vertices)
                {
                    var p = v.Position;
                    Require(p.Y >= -.00001f, $"{ware} under the floor by {-p.Y}");
                    if (p.Y > .0001f) continue;
                    low = Math.Min(low, p.Z);
                    high = Math.Max(high, p.Z);
                }
                Require(low < 0 && high > 0 && high - low > .2f * (fit.Tip + fit.Butt),
                        $"{ware} has no stable rest, support from {low} to {high}");
                tools++;
            }

            var axe = Fittings.Weapon(Ware.Axe);
            var support = new FootSupport(default, 0);
            float lowest = 0, closest = 1, gap = 0;
            for (int seat = 0; seat < Rules.Crew; ++seat)
            {
                var cut = Outfit.Crew(People, seat, Ware.None);
                var rig = new FigureRig(People, cut.Body);
                var motion = new BodyMotion(cut);
                var input = new BodyInput(default, 0, 0, default, support, support)
                    { Spear = SpearMotion.Swing(0, 0) };
                var pose = motion.Step(input, 0);
                FigureCorner[] closed = null;
                for (int i = 0; i < 120; ++i)
                {
                    pose = motion.Step(input, 1f / 60);
                    if (i % 30 == 0) gap = MathF.Max(gap, CheckToolGrip(cut, rig, pose, ref closed));
                    var grip = pose.RightArm.Hand - Vector3.UnitY * 1.6f;
                    var wrist = new Forearm(pose, true);
                    var right = Vector3.Cross(wrist.PalmUp, wrist.PalmForward);
                    float half = grip.Z * MathF.Tan(FrameFacts.VerticalFov / 2);
                    Require(half > 0 && grip.Y < -.22f * half && grip.Y > -.98f * half &&
                            grip.X > 0 && grip.X < half * 1.6f, $"seat {seat} lost the axe grip at {grip}");
                    lowest = Math.Max(lowest, .5f - .5f * grip.Y / half);
                    foreach (var v in axe.Vertices)
                    {
                        var p = v.Position;
                        if (p.Z < WeaponFit.Of(Ware.Axe).Neck) continue;
                        var tip = grip + right * p.X + wrist.PalmUp * p.Y + wrist.PalmForward * p.Z;
                        float edge = tip.X / (tip.Z * MathF.Tan(FrameFacts.VerticalFov / 2) * 1.78f);
                        Require(tip.Z > 0 && edge > .12f && edge < .93f,
                                $"axe obscures the path or leaves the picture for seat {seat}");
                        closest = Math.Min(closest, edge);
                    }
                }

                // Reuse the same fitted mesh through a swing and a thrust.
                foreach (var attack in new[] { SpearMotion.Swing(1, 0), SpearMotion.Swing(0, 1), new SpearMotion(true, 1) })
                {
                    input.Spear = attack;
                    for (int i = 0; i < 15; i++)
                        gap = MathF.Max(gap, CheckToolGrip(cut, rig, motion.Step(input, 1f / 60), ref closed));
                }
                rig.Solve(pose, far: true);
                Require(!rig.ClosedGrip, "a distant rig reused a stale grip");
                pose.Grip = .4f;
                pose.RailForward = Point.Forward(0);
                rig.Solve(pose);
                Require(!rig.ClosedGrip, "a hand opening for a rail stayed closed");
                pose.SpearAxis = default;
                rig.Solve(pose);
                Require(!rig.ClosedGrip, "an empty hand stayed closed");
            }
            Console.WriteLine($"{tools} tools resting on both ends. At level, lowest fist {lowest:P1} down, " +
                              $"closest edge {closest:P1} of half width from centre, fingertip gap at most {gap * 1000:F2} mm.");
        }
    }
}
