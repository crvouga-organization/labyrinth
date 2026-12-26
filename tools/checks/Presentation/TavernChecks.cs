using System;
using Labyrinth.Contracts;
using Labyrinth.Life;
using Labyrinth.Motion;
using Labyrinth.Player;
using Labyrinth.Rendering;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // Walk up facing along the board, turn, sit, stand and turn out.
        // Only the yard drinkers bring their own furniture.
        internal static void CheckDining(IIsland island, DiningPlace place, float floor)
        {
            var held = new DayLife.Held[DayLife.Most];
            foreach (float h in new[] { 1.45f, 1.72f, 1.92f })
            {
                var rig = new BodyMotion(BodyShape.Resident(island.Seed + (ulong)(100 * h), h));
                for (int t = 0; t <= 90; t++)
                {
                    var at = place.At + place.Facing.Right * .018f;
                    float yaw = t == 0 ? place.Facing.Right.Yaw : place.Facing.Yaw;
                    var actor = new ActorPose(1, ActorKind.Resident, new PropPose(at, floor, yaw),
                        default, at + place.Facing, pose: (byte)(t < 60 ? Job.Drink : Job.Rest));
                    var foot = new FootSupport(at, floor);
                    var input = new BodyInput(at, floor, yaw, default, foot, foot);
                    DayLife.Observe(island, actor, ref input);
                    var pose = rig.Step(input, Rules.Seconds);
                    int n = DayLife.Have(pose, input, h, held);
                    for (int k = 0; k < n; k++) Require(held[k].What != Chattel.Stool, "Two seats at one place");
                    if (t == 0 || t == 90) Require(pose.Seated == 0, "Sat facing along the bench");
                    if (t < 40 || t >= 60) continue;
                    float lift = pose.Pelvis.Y - floor - place.Height;
                    float gap = new Point(pose.Pelvis.X, pose.Pelvis.Z).Distance(place.Seat);
                    Require(n == 1 && held[0].What == Chattel.Mug && pose.OnBench && pose.Seated == 1 &&
                            gap < .025f && lift > .02f * h && lift < .09f * h &&
                            MathF.Abs(pose.LeftFoot.Sole.Y - floor) < .025f &&
                            MathF.Abs(pose.RightFoot.Sole.Y - floor) < .025f,
                            $"Missed the bench by {gap:F3} m with hips {lift:F3} m high for {h:F2} m adult");
                }
            }
        }
    }
}
