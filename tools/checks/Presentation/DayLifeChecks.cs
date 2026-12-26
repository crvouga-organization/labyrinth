using System;
using System.Linq;
using System.Numerics;
using Labyrinth.Art;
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

        static void Passengers()
        {
            var harbor = new Harbor(new Point(2,73));
            float margin = float.PositiveInfinity, lift = 0;
            for (int seat = 0; seat < Rules.Crew; ++seat)
            {
                int side = seat%2 == 0 ? -1 : 1;
                var cut = Outfit.Crew(People,seat);
                var motion = new BodyMotion(cut);
                for (int phase = 0; phase < harbor.Crossing; ++phase)
                {
                    Point boat = harbor.Boat(phase);
                    var support = FootSupport.Deck(boat);
                    // All four backs against a seat. Keep boots planted
                    // in the moving frame, even at peak crossing speed.
                    var at = boat + new Point(side*1.055f,seat < 2 ? -1.57f : -.57f);
                    float yaw = side * -MathF.PI * .5f;
                    var input = new BodyInput(at,Harbor.Deck,yaw,default,support,support);
                    bool free = phase > 10 && phase < harbor.Crossing-20;
                    motion.Bench(ref input,boat,free);
                    var pose = motion.Step(input, Rules.Seconds);
                    if (phase > 36 && free)
                    {
                        float d = MathF.Abs(pose.Pelvis.X - boat.X) - LaunchLayout.BenchX;
                        margin = MathF.Min(margin, LaunchLayout.BenchHalf.X - MathF.Abs(d));
                        lift = MathF.Max(lift,MathF.Abs(pose.LeftFoot.Sole.Y - Harbor.Deck));
                        lift = MathF.Max(lift,MathF.Abs(pose.RightFoot.Sole.Y - Harbor.Deck));
                        Require(pose.Seated == 1 && pose.Pelvis.Y > Harbor.Deck + LaunchLayout.SeatHeight &&
                            pose.Pelvis.Y < Harbor.Deck + LaunchLayout.SeatHeight + .132f, "passenger missing the seat");
                    }
                    if (phase == harbor.Crossing-1) Require(pose.Seated == 0,"passenger unable to rise");
                    var aisle = new BodyInput(boat,Harbor.Deck,yaw,default,support,support);
                    motion.Bench(ref aisle,boat,true);
                    Require(aisle.Stint == Stint.None, "an empty aisle offered a seat");
                    var back = new BodyInput(at,Harbor.Deck,-yaw,default,support,support);
                    motion.Bench(ref back,boat,true);
                    Require(back.Stint == Stint.None, "sitting on the wrong side of the board");
                }
            }
            Require(margin > .05f && lift < .02f, $"lost the seat by {-margin:F3} m or the deck by {lift:F3} m");
            Console.WriteLine($"Four passengers crossing, seat edge margin {margin*1000:F1} mm, boot lift {lift*1000:F1} mm");
        }

        static void TenderPassengers()
        {
            var harbor = new Harbor(new Point(2,73),davits:true);
            float margin = float.PositiveInfinity, lift = 0;
            for (int seat = 0; seat < Rules.Crew; ++seat)
            {
                var cut = Outfit.Crew(People,seat);
                var motion = new BodyMotion(cut);
                var rig = new FigureRig(People,cut.Body);
                bool stern = seat >= 2;
                var spot = new Point(seat%2 == 0 ? -.42f : .42f,stern ? -.81f : .74f);
                for (int phase = 0; phase < 2*harbor.Crossing; ++phase)
                {
                    var pose = harbor.Passage(phase);
                    Point at = pose.World(spot);
                    var floor = new FootSupport(at,pose.Sole,default,1,pose.Center,pose.Yaw);
                    var input = new BodyInput(at,pose.Sole,pose.Yaw + (stern ? 0 : MathF.PI),default,floor,floor);
                    bool free = phase > 10 && phase < 2*harbor.Crossing-20;
                    motion.Bench(ref input, pose, default, free);
                    var body = motion.Step(input,Rules.Seconds);
                    if (!free || phase < 37) continue;
                    var p = pose.Local(new Point(body.Pelvis.X,body.Pelvis.Z));
                    float gap = stern ? Tender.Stern-p.Z : MathF.Min(p.Z-Tender.Toe,MathF.Abs(p.X)-Tender.Landing);
                    margin = MathF.Min(gap,margin);
                    lift = MathF.Max(lift,MathF.Max(MathF.Abs(body.LeftFoot.Sole.Y-pose.Sole),MathF.Abs(body.RightFoot.Sole.Y-pose.Sole)));
                    if (phase%41 == 0)
                        lift = MathF.Max(lift,MathF.Abs(BootDistance(cut,rig,body,floor)));
                    Require(body.Seated == 1 && body.Pelvis.Y > pose.Sole+Tender.Seat &&
                        body.Pelvis.Y < pose.Sole+Tender.Seat+.132f, "cutter seat lost traveller "+seat+" at "+phase);
                    var aisle = new BodyInput(pose.Center,pose.Sole,pose.Yaw,default,floor,floor);
                    motion.Bench(ref aisle,pose,default,true);
                    Require(aisle.Stint == Stint.None, "cutter aisle offered a seat");
                }
            }
            Console.WriteLine($"Four cutter seats, nearest edge {margin*1000:F1} mm, boot lift {lift*1000:F1} mm");
            Require(margin > .05f && lift < .02f,"passenger slipped on a thwart");
            CheckRowing();
        }

        static void CheckBasketGrip(BodyShape shape, DayLife.Held[] held)
        {
            float h = shape.Height;
            foreach (float speed in new[] { 0, .7f, 1.2f })
            foreach (float kg in new[] { 1, 4, 8, 12 })
            {
                var motion = new BodyMotion(shape);
                for (int i = 0; i < 90; ++i)
                {
                    var at = new Point(0, speed * i / 60);
                    var foot = new FootSupport(at, Harbor.Deck);
                    var input = new BodyInput(at, Harbor.Deck, 0, new Point(0, speed), foot, foot)
                        { LoadKg = i >= 5 && i < 75 ? kg : 0 };
                    var pose = motion.Step(input, 1 / 60f);
                    int count = DayLife.Have(pose, input, h, held);
                    if (input.LoadKg == 0) { Require(count == 0, "an empty hand kept its basket"); continue; }
                    Require(count == 1 && held[0].What == Chattel.Basket, "a load without a basket");
                    if (i < 40) continue;
                    Require(MathF.Abs(pose.Effort - kg / Harbor.CargoKg) < .02f, "basket weight lost at the shoulder");
                    var basket = held[0].At;
                    var seen = new Vector3(at.X, Harbor.Deck + WickerBasket.High * h, at.Z + WickerBasket.Forward * h);
                    Require(Vector3.Distance(seen, basket.Translation) < h * .06f &&
                        basket.Translation.Z > at.Z + h * .17f, "the visible rim and its wearer disagree");
                    Palm(pose.LeftArm, -1);
                    Palm(pose.RightArm, 1);
                    void Palm(ArmPose arm, int side)
                    {
                        var edge = Vector3.Transform(new Vector3(side * WickerBasket.HalfWidth, 0, 0), basket);
                        Require(Vector3.Distance(edge, arm.Hand) < .012f &&
                            Vector3.Distance(arm.Hand, arm.Shoulder) < shape.Arm + shape.Forearm + .001f,
                            "a hand misses the wicker or stretches through the rim");
                    }
                }
            }
        }

        // Sitting, sweeping and angling at every height from a child of six up:
        // where the hips rest, that the boots stay down and that hands hold on.
        static void CheckDayLife()
        {
            Passengers();
            TenderPassengers();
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
                CheckBasketGrip(shape, held);
            }
            Console.WriteLine($"Day life shows {(int)Chattel.Count} objects in {triangles} triangles, boots within {worstBoot * 1000:F1} mm of the ground, " +
                              $"hands within {worstGrip * 100:F1}% of a height of what they hold, never faster than {worstPace:F1} m/s, mug to {nearest * 100:F0}% of a height from the head");
            CheckSkirts();
            Require(worstBoot < .012f, "a boot leaves the ground: " + boot);
            Require(worstGrip < .02f, "a hand lets go of its tool");
            Require(worstPace < 4.5f, "a hand jumps");
            Require(deepest >= 0, "a hand goes into the ground");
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
