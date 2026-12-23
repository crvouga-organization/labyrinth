using System;
using System.Linq;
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
        // At rest brows are level and lips closed. A mood comes of what happens
        // to somebody, and goes again.
        static void CheckFaces()
        {
            float least = 9, most = -9, dull = 9, heavy = -9;
            for (ulong id = 0; id < 40; id++)
            {
                var motion = new BodyMotion(BodyShape.Resident(Rules.Stream(id, 5), 1.7f));
                var pose = default(BodyPose);
                void For(float seconds, float cheer, float alarm)
                {
                    for (int i = 0; i < seconds * 30; i++)
                        pose = motion.Step(new BodyInput(default, 0, 0, default, default, default) { Cheer = cheer, Alarm = alarm }, 1f / 30);
                }
                For(1, .001f, 0);
                var calm = pose.Face;
                Require(MathF.Abs(calm.Brow) < .3f && calm.Knit < .05f && calm.Smile is > -.15f and < .4f && calm.Heavy < .2f && pose.Mouth == 0, $"face {id} is not at rest");
                least = MathF.Min(least, calm.Smile); most = MathF.Max(most, calm.Smile);
                For(1, 1, 0);
                Require(pose.Face.Smile > calm.Smile + .4f, $"face {id} meets a friend and shows nothing");
                For(2, 0, 0); For(.3f, 0, 1);
                Require(pose.Face.Brow > calm.Brow + .4f, $"face {id} is not startled");
                For(4, 0, 0);
                Require(pose.Face.Knit > .1f && pose.Face.Brow < calm.Brow, $"face {id} forgets a fright at once");
                For(60, 0, 0);
                Require(pose.Face.Knit < .05f, $"face {id} never calms down");
                dull = MathF.Min(dull, pose.Face.Heavy); heavy = MathF.Max(heavy, pose.Face.Heavy);
            }
            Require(most - least > .2f && heavy - dull > .25f, "a village shares one face");
            Console.WriteLine(FormattableString.Invariant($"Faces at rest, corners of the mouth {least:F2} to {most:F2}, lids after a minute's wait {dull:F2} to {heavy:F2}"));
        }

        // Sitting, sweeping and angling at every height from a child of six up:
        // where the hips rest, that the boots stay down and that hands hold on.
        static void CheckDayLife()
        {
            CheckFaces();
            foreach (var (pose, job, stint) in new[]
                     {
                         (DayLife.Sleeping, Job.Sleep, Stint.None), (DayLife.Greeting, Job.Greet, Stint.None), (DayLife.Startled, Job.Startled, Stint.None),
                         (DayLife.Mending, Job.Mend, Stint.Mend), (DayLife.Sweeping, Job.Sweep, Stint.Sweep),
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
                bool stands = what is Chattel.Stool or Chattel.Net or Chattel.NetOnGown or Chattel.Mat;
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
            Console.WriteLine($"Day life: eight things in {triangles} triangles; boots within {worstBoot * 1000:F1} mm of the ground, " +
                              $"hands within {worstGrip * 100:F1}% of a height of what they hold, never faster than {worstPace:F1} m/s, mug to {nearest * 100:F0}% of a height from the head");
            CheckNets();
            CheckSkirts();
            CheckFlakes();
            Require(worstBoot < .012f, "a boot leaves the ground: " + boot);
            Require(worstGrip < .02f, "a hand lets go of its tool");
            Require(worstPace < 4.5f, "a hand jumps");
            Require(deepest >= 0, "a hand goes into the ground");
        }

        // However the beach falls, the end of a net lies on it and the rest hangs over the knees.
        static void CheckNets()
        {
            var held = new DayLife.Held[DayLife.Most];
            foreach (var lie in new[] { default, new Point(.15f, -.20f), new Point(-.15f, -.45f) })
            foreach (bool gown in new[] { false, true })
            {
                var body = new BodyMotion(BodyShape.Resident(Rules.Stream(3, 0x6461), 1.72f));
                var support = new FootSupport(default, 0, lie);
                var input = new BodyInput(default, 0, 0, default, support, support) { Stint = Stint.Mend, Lie = lie };
                BodyPose pose = default;
                float left = 9, right = 9;
                var net = Fittings.Daily(gown ? Chattel.NetOnGown : Chattel.Net);
                for (int i = 0; i < 480; i++)
                {
                    pose = body.Step(input, 1 / 60f);
                    if (i < 120) continue;
                    // One of them draws the twine away now and then, and comes back.
                    DayLife.Have(pose, input, 1.72f, held, gown);
                    foreach (var knot in net.Vertices)
                    {
                        var at = Vector3.Transform(knot.Position, held[1].At);
                        left = MathF.Min(left, Vector3.Distance(at, pose.LeftArm.Hand)); right = MathF.Min(right, Vector3.Distance(at, pose.RightArm.Hand));
                    }
                }
                Require(DayLife.Have(pose, input, 1.72f, held, gown) == 2 && held[1].What == (gown ? Chattel.NetOnGown : Chattel.Net), "nobody mends a net");
                float low = 9, high = -9, lap = -9;
                foreach (var v in net.Vertices)
                {
                    var at = Vector3.Transform(v.Position, held[1].At);
                    float over = at.Y - lie.X * at.X - lie.Z * at.Z;
                    lap = MathF.Max(lap, over);
                    if (v.Position.Z < .70f) continue;
                    low = MathF.Min(low, over); high = MathF.Max(high, over);
                }
                Console.WriteLine($"{held[1].What}: its end lies {low * 1000:F0} to {high * 1000:F0} mm over a beach that falls {-lie.Z:F2}, its top {lap:F2} m up, hands within {MathF.Max(left, right) * 1000:F0} mm of it");
                Require(MathF.Max(left, right) < .035f, $"{held[1].What} is out of reach of the hands");
                Require(low > -.012f && low < .01f && high < .12f, $"{held[1].What} does not lie on the ground");
                Require(lap > .56f && lap < .68f, $"{held[1].What} slips out of the hands");
            }
        }

        // What a skirt covers on somebody standing it still covers when they sit.
        static void CheckSkirts()
        {
            int covered = 0, through = 0;
            var zones = new (int Covered, int Through)[12];
            float worst = 0;
            string who = "";
            var worn = new System.Collections.Generic.HashSet<string>();
            for (ulong id = 0; id < 40; id++)
            {
                ulong face = Rules.Stream(id, 5);
                var shape = BodyShape.Resident(face, 1.50f + .01f * id);
                var look = Labyrinth.Motion.Look.Of(People, shape, Wardrobe.For(face, 47, 20 + (int)id, .4f, (Trade)(id % 6)));
                (int First, int End) skirt = default, legs = default;
                string name = "";
                int next = 0;
                foreach (string piece in look.Wears)
                {
                    var range = (next, next += People[piece].Count);
                    if (piece is "smockskirt" or "coatskirt" or "mailskirt" or "jerkinskirt") { skirt = range; name = piece; }
                    if (piece is "tucked" or "trousers" or "breeches") legs = range;
                }
                if (skirt.End == 0 || legs.End == 0) continue;
                worn.Add(name);
                var body = new Dressed(People, shape, look);
                var rig = new FigureRig(People, body);
                var motion = new BodyMotion(shape);
                var input = new BodyInput(default, 0, 0, default, new FootSupport(default, 0), new FootSupport(default, 0)) { Stint = Stint.Sit };
                BodyPose pose = default;
                for (int i = 0; i < 180; i++) pose = motion.Step(input, 1 / 60f);
                rig.Solve(pose);
                var at = new Vector3[body.Corners.Length];
                for (int i = 0; i < at.Length; i++) Dressed.Skin(rig, body.Corners[i], out at[i], out _);
                var faces = body.Faces[0];
                var drawn = new System.Collections.Generic.HashSet<ushort>(faces);
                for (int c = legs.First; c < legs.End; c++)
                {
                    if (!drawn.Contains((ushort)c)) continue;
                    var p = body.Corners[c].At;
                    if (p.Y < .36f * shape.Height || p.Y > .585f * shape.Height) continue;
                    float near = .05f;
                    int over = -1;
                    for (int f = 0; f < faces.Length; f += 3)
                    {
                        if (faces[f] < skirt.First || faces[f] >= skirt.End) continue;
                        var middle = (body.Corners[faces[f]].At + body.Corners[faces[f + 1]].At + body.Corners[faces[f + 2]].At) / 3;
                        float d = Vector3.Distance(middle, p);
                        if (d < near) { near = d; over = f; }
                    }
                    if (over < 0) continue;
                    float Outside(Func<int, Vector3> where, Vector3 of)
                    {
                        Vector3 a = where(faces[over]), b = where(faces[over + 1]), d = where(faces[over + 2]);
                        return Vector3.Dot(of - a, Vector3.Normalize(Vector3.Cross(b - a, d - a)));
                    }
                    float before = Outside(i => body.Corners[i].At, p), now = Outside(i => at[i], at[c]);
                    var outward = body.Corners[faces[over]].At - new Vector3(0, body.Corners[faces[over]].At.Y, 0);
                    float way = Vector3.Dot(outward, Vector3.Cross(body.Corners[faces[over + 1]].At - body.Corners[faces[over]].At, body.Corners[faces[over + 2]].At - body.Corners[faces[over]].At)) > 0 ? 1 : -1;
                    if (before * way > -.001f) continue; // the lining, or bare to begin with
                    covered++;
                    int zone = Math.Clamp((int)((p.Y / shape.Height - .36f) / .04f), 0, 5) + (p.Z > 0 ? 6 : 0);
                    zones[zone].Covered++;
                    if (now * way <= .004f) continue;
                    through++;
                    zones[zone].Through++;
                    if (now * way > worst) { worst = now * way; who = $"{name} of {id}"; }
                }
            }
            Console.WriteLine($"Seated in {string.Join(", ", worn)}: {through} of {covered} covered corners of the trousers come through, at most {worst * 1000:F0} mm ({who})");
            Console.WriteLine("  from the knee up, behind " + string.Join(" ", zones[..6].Select(z => $"{z.Through}/{z.Covered}")) + ", before " + string.Join(" ", zones[6..].Select(z => $"{z.Through}/{z.Covered}")));
            Require(worn.Count >= 2 && covered > 500, "no skirts to sit in");
            // In the fold of the lap a plane says nothing about its neighbour. Judge that by eye.
            float Share((int Covered, int Through)[] of) => of.Sum(z => z.Through) / (float)of.Sum(z => z.Covered);
            Require(Share(zones[..6]) < .02f && Share(zones[6..9]) < .08f, "trousers come through a coat");
        }
    }
}
