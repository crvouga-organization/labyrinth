using System;
using System.Numerics;
using Labyrinth.Contracts;
using Labyrinth.Life;
using Labyrinth.Motion;
using Labyrinth.Player;
using Labyrinth.Rendering;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // Sitting, sweeping and angling at every height from a child of six up:
        // where the hips rest, that the boots stay down and that hands hold on.
        static void CheckDayLife()
        {
            foreach (var (pose, job, stint) in new[]
                     {
                         (DayLife.Sleeping, Job.Sleep, Stint.None), (DayLife.Mending, Job.Mend, Stint.Mend), (DayLife.Sweeping, Job.Sweep, Stint.Sweep),
                         (DayLife.Sitting, Job.Sit, Stint.Sit), (DayLife.Drinking, Job.Drink, Stint.Drink), (DayLife.Angling, Job.Angle, Stint.Angle)
                     })
            {
                var actor = new ActorPose(3, ActorKind.Resident, new PropPose(default, 0, 0), default, default, 0, 0, 0, pose: (byte)job);
                var input = new BodyInput(default, 0, 0, default, default, default);
                DayLife.Observe(null, actor, ref input);
                Require(pose == (byte)job && input.Stint == stint, $"{job} is seen as {input.Stint}");
            }

            int triangles = 0;
            for (var what = Chattel.Basket; what < Chattel.Count; what++)
            {
                var shape = Fittings.Daily(what);
                float low = 9;
                foreach (var v in shape.Vertices)
                {
                    low = MathF.Min(low, v.Position.Y);
                    Require(MathF.Abs(v.Normal.Length() - 1) < .01f, $"{what} has a bad normal");
                }
                bool stands = what is Chattel.Stool or Chattel.Net or Chattel.Mat;
                Require(!stands || low is > -.08f and < .03f, $"{what} stands {low:F3} m off the ground");
                Require(shape.Indices.Count / 3 is > 20 and < 1500, $"{what} takes {shape.Indices.Count / 3} triangles");
                triangles += shape.Indices.Count / 3;
            }

            string boot = "";
            float worstBoot = 0, worstGrip = 0, worstPace = 0, deepest = 0, nearest = 9;
            var held = new DayLife.Held[DayLife.Most];
            for (int who = 0; who < 24; who++)
            {
                float height = 1.02f + .039f * who;
                var shape = BodyShape.Resident(Rules.Stream((ulong)who, 0x6461), height);
                foreach (var stint in new[] { Stint.Sit, Stint.Mend, Stint.Sweep, Stint.Drink, Stint.Angle })
                {
                    var body = new BodyMotion(shape);
                    BodyInput Now(Stint s) => new BodyInput(default, 0, .4f, default, new FootSupport(default, 0), new FootSupport(default, 0)) { Stint = s };
                    var before = body.Step(Now(Stint.None), 1 / 60f);
                    float sip = 9;
                    for (int i = 0; i < 60 * 16; i++)
                    {
                        var input = Now(i < 60 * 14 ? stint : Stint.None);
                        var pose = body.Step(input, 1 / 60f);
                        string label = $"{stint} at {height:F2} m";
                        worstPace = MathF.Max(worstPace, 60 * MathF.Max(Vector3.Distance(pose.LeftArm.Hand, before.LeftArm.Hand), Vector3.Distance(pose.RightArm.Hand, before.RightArm.Hand)));
                        before = pose;
                        deepest = MathF.Min(deepest, MathF.Min(pose.LeftArm.Hand.Y, pose.RightArm.Hand.Y));
                        foreach (var foot in new[] { pose.LeftFoot, pose.RightFoot })
                            if (i is > 120 and < 60 * 14 && MathF.Abs(foot.Sole.Y) > worstBoot) { worstBoot = MathF.Abs(foot.Sole.Y); boot = $"{label}, {i / 60f:F2} s"; }
                        int things = DayLife.Have(pose, input, height, held);
                        if (i is > 120 and < 60 * 14)
                        {
                            bool sits = stint is Stint.Sit or Stint.Mend or Stint.Drink;
                            Require(pose.Seated == (sits ? 1 : 0) && pose.Doing == stint, $"{label}: seated {pose.Seated}, doing {pose.Doing}");
                            Require(things == stint switch { Stint.Mend or Stint.Drink => 2, _ => 1 }, $"{label} has {things} things");
                            if (sits)
                            {
                                float lift = pose.Pelvis.Y - BodyMotion.Stool * height;
                                Require(held[0].What == Chattel.Stool && lift > .02f * height && lift < .09f * height, $"{label}: hips {lift:F3} m over the seat");
                                Require(pose.Head.Y > .56f * height && pose.Head.Y < .86f * height, $"{label}: head at {pose.Head.Y:F2} m");
                            }
                            float Off(Vector3 hand) => Vector3.Cross(hand - pose.Tool.At, pose.Tool.Axis).Length();
                            if (stint is Stint.Sweep or Stint.Angle)
                            {
                                float grip = MathF.Max(Off(pose.LeftArm.Hand), Off(pose.RightArm.Hand));
                                worstGrip = MathF.Max(worstGrip, grip / height);
                                if (stint == Stint.Sweep) Require(pose.Tool.At.Y > -.001f, $"{label}: the broom goes {pose.Tool.At.Y:F3} m into the ground");
                            }
                            if (stint == Stint.Drink) sip = MathF.Min(sip, Vector3.Distance(pose.RightArm.Hand, pose.Head) / height);
                        }
                        if (i == 60 * 16 - 1) Require(things == 0 && pose.Seated == 0 && pose.Pelvis.Y > .45f * height, $"{label} never gets up again");
                    }
                    if (stint == Stint.Drink) { Require(sip < .12f, $"nobody of {height:F2} m drinks: the mug stays {sip * height:F2} m away"); nearest = MathF.Min(nearest, sip); }
                }
                // A load is carried in something.
                var laden = new BodyMotion(shape);
                var pack = new BodyInput(default, 0, 0, default, new FootSupport(default, 0), new FootSupport(default, 0)) { LoadKg = 6 };
                BodyPose carried = default;
                for (int i = 0; i < 60; i++) carried = laden.Step(pack, 1 / 60f);
                Require(DayLife.Have(carried, pack, height, held) == 1 && held[0].What == Chattel.Basket, "a load without a basket");
            }
            Console.WriteLine($"Day life: seven things in {triangles} triangles; boots within {worstBoot * 1000:F1} mm of the ground, " +
                              $"hands within {worstGrip * 100:F1}% of a height of what they hold, never faster than {worstPace:F1} m/s, mug to {nearest * 100:F0}% of a height from the head");
            Require(worstBoot < .012f, "a boot leaves the ground: " + boot);
            Require(worstGrip < .02f, "a hand lets go of its tool");
            Require(worstPace < 4.5f, "a hand jumps");
            Require(deepest >= 0, "a hand goes into the ground");
        }
    }
}
