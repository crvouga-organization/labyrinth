using System;
using System.Numerics;
using Labyrinth.Contracts;
using Labyrinth.Life;
using Labyrinth.Motion;
using Labyrinth.Player;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        static void CheckStationPose(ISettlement town, in Resident worker)
        {
            var r = worker;
            ActorPose Pose(Job job, Point at, float cycle, float kg = 0) =>
                new ActorPose(r.Id, ActorKind.Resident, new PropPose(at, r.Y, r.Yaw), r.Velocity, r.Gaze,
                              kg, cycle, pose: (byte)job);
            var before = Pose(Job.Tend, r.Position, 0.97f);
            var current = Pose(r.Job, r.Position, 0.05f);
            var work = WorkObservation.Observe(town, current, before, 0.5f);
            Require(work.Active && work.Role == r.Role && MathF.Abs(work.Phase - 0.01f) < 0.00001f,
                    $"lost {r.Role} at the station or skipped a phase wrap");
            foreach (var other in new[] { Pose(Job.Startled, r.Position, 0), Pose(Job.Walk, r.Position, 0),
                         Pose(Job.Rest, r.Position, 0), Pose(Job.Tend, r.Position, 0, 2),
                         Pose(Job.Tend, r.Home.Bed, 0) })
                Require(!WorkObservation.Observe(town, other, current, 1).Active, $"work gesture leaked from {r.Role}");
        }

        static void CheckHandWork()
        {
            const float dt = 1f / 60;
            const int period = 100, shapes = 16;
            float palm = 0, elbow = 0, speed = 0, shortest = float.PositiveInfinity;
            float separation = float.PositiveInfinity;
            float Radius(Vector3 p) => new Point(p.X, p.Z).Length;
            void Arm(ArmPose arm, BodyShape shape)
            {
                palm = MathF.Max(palm, Radius(arm.Hand));
                elbow = MathF.Max(elbow, Radius(arm.Elbow));
                Require(Radius(arm.Shoulder) <= 0.265f &&
                        MathF.Abs(Vector3.Distance(arm.Shoulder, arm.Elbow) - shape.Arm) < 0.0001f &&
                        MathF.Abs(Vector3.Distance(arm.Elbow, arm.Hand) - shape.Forearm) < 0.0001f,
                        "tending stretched an arm or pushed the shoulder out of the lane");
            }
            float Speed(ArmPose arm, ArmPose before) => MathF.Max(Vector3.Distance(arm.Hand, before.Hand),
                Vector3.Distance(arm.Elbow, before.Elbow)) / dt;
            var samples = new Vector3[10, 8];
            for (int job = 0; job < samples.GetLength(0); job++)
            for (int i = 0; i < shapes; i++)
            {
                var role = (MarketRole)job;
                var shape = BodyShape.Resident((ulong)(i * 5), i % 2 == 0 ? 1.49f : 1.92f);
                var solver = new BodyMotion(shape);
                float yaw = i * 1.5f;
                var input = new BodyInput(default, 0, yaw, default, default, default)
                {
                    Rain = 0.9f, Wind = Point.Forward(i * 4) * 9
                };
                var previous = solver.Step(input, dt);
                var idle = solver.Copy();
                var left = previous.LeftFoot.Sole;
                var right = previous.RightFoot.Sole;
                float travel = 0;
                BodyMotion released = null;
                for (int frame = 0; frame < 3 * period + 60; frame++)
                {
                    input.Gaze = Point.Forward(yaw + 1.3f * MathF.Sin(frame * 0.02f)) * 3;
                    input.Work = default;
                    var quiet = idle.Step(input, dt);
                    if (frame < 3 * period)
                        input.Work = new HandWork(role, (frame % period) / (float)period, frame >= 2 * period);
                    else released ??= solver.Copy();
                    var pose = solver.Step(input, dt);
                    speed = MathF.Max(speed, MathF.Max(Speed(pose.LeftArm, previous.LeftArm),
                                                       Speed(pose.RightArm, previous.RightArm)));
                    if (frame >= period && frame < 3 * period)
                    {
                        Arm(pose.LeftArm, shape);
                        Arm(pose.RightArm, shape);
                        separation = MathF.Min(separation, Vector3.Distance(pose.LeftArm.Hand, pose.RightArm.Hand));
                        if (frame < 2 * period)
                        {
                            travel += Vector3.Distance(pose.LeftArm.Hand, previous.LeftArm.Hand) +
                                      Vector3.Distance(pose.RightArm.Hand, previous.RightArm.Hand);
                            if (i == 0 && frame % (period / 4) == 0)
                            {
                                int j = (frame - period) / (period / 4);
                                samples[job, 2 * j] = pose.LeftArm.Hand;
                                samples[job, 2 * j + 1] = pose.RightArm.Hand;
                            }
                        }
                    }
                    Require(pose.LeftFoot.Planted && pose.RightFoot.Planted &&
                            Vector3.Distance(pose.LeftFoot.Sole, left) < 0.0001f &&
                            Vector3.Distance(pose.RightFoot.Sole, right) < 0.0001f && pose.Grip == 0,
                            "work lifted a planted foot or created a grip");
                    if (released != null)
                    {
                        var other = released.Step(input, dt);
                        Require(pose.LeftArm.Hand.Equals(other.LeftArm.Hand) &&
                                pose.RightArm.Hand.Equals(other.RightArm.Hand), "work release replay");
                        if (frame >= 3 * period + 25)
                            Require(pose.LeftArm.Hand.Equals(quiet.LeftArm.Hand) &&
                                    pose.RightArm.Hand.Equals(quiet.RightArm.Hand), "work persisted after release");
                    }
                    previous = pose;
                }
                shortest = MathF.Min(shortest, travel);
            }
            for (int a = 0; a < samples.GetLength(0); a++)
            for (int b = 0; b < a; b++)
            {
                float difference = 0;
                for (int i = 0; i < samples.GetLength(1); i++)
                    difference += Vector3.Distance(samples[a, i], samples[b, i]);
                Require(difference > 0.10f, $"indistinguishable work cycles for {(MarketRole)a} and {(MarketRole)b}");
            }
            Console.WriteLine($"Working hands, 10 roles, {shapes} proportions, radius {palm:F3}m, elbow {elbow:F3}m, " +
                              $"closest hands {separation:F3}m, shortest cycle {shortest:F3}m, peak {speed:F2}m/s");
            Require(palm <= 0.23f && elbow <= 0.265f && separation > 0.08f && shortest > 0.10f && speed < 4,
                    "work motion or clearance");
        }
    }
}
