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
                    end == Outfitter.SpearLength && Math.Abs(grip - Harbor.RailThickness) < 0.0001f,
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
                float span = depth * MathF.Tan(1.17f / 2);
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
    }
}
