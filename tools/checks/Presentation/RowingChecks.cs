using System;
using System.Numerics;
using Labyrinth.Art;
using Labyrinth.Contracts;
using Labyrinth.Motion;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        static void CheckRowing()
        {
            var harbor = new Harbor(new Point(2,73),davits:true);
            var cut = Boatman.Dress(People);
            var rig = new FigureRig(People,cut.Body);
            var motion = new BodyMotion(cut);
            float lift = 0, reach = 0, turn = 0;
            var lastHand = new Vector3[2];
            int fastest = 0, held = 0;
            float gap = 0, step = 0, eye = float.MaxValue, chest = 0, blade = 0;
            var lastGrip = new Vector3[2]; var lastBlade = new Vector3[2];
            int misses = 0, travel = 0, sweep = 0, strokes = 0;
            bool immersed = false;
            for (int tick = 0; tick <= 2*harbor.Crossing; tick++)
            {
                var pose = harbor.Passage(tick);
                var ride = TestRide(tick);
                var input = Boatman.Pose(pose,ride);
                var body = motion.Step(input,Rules.Seconds);
                if (tick%13 == 0) lift = MathF.Max(lift,MathF.Abs(BootDistance(cut,rig,body,input.Left)));
                Require(body.Seated == 1,"keeper left the rowing thwart at "+tick);
                var ribs = pose.Local(new Point(body.Chest.X,body.Chest.Z));
                chest = MathF.Max(chest,MathF.Abs(ribs.Z-Tender.Oarsman));
                float gaze = body.HeadYaw-pose.Yaw-MathF.PI;
                turn = MathF.Max(turn,MathF.Abs(MathF.Atan2(MathF.Sin(gaze),MathF.Cos(gaze))));
                for (int side = -1; side <= 1; side += 2)
                {
                    int k = (side+1)/2;
                    var arm = side < 0 ? body.RightArm : body.LeftArm;
                    var oar = Tender.Oar(pose,side);
                    var part = side < 0 ? TenderPart.PortOar : TenderPart.StarboardOar;
                    var mount = TenderRig.Frame(part,harbor,pose,ride);
                    // Measure along the rendered shaft from its pivot.
                    float length = (oar.Pin-oar.Grip).Length / MathF.Cos(oar.Pitch);
                    float error = Vector3.Distance(arm.Hand,mount.Position(-Vector3.UnitZ*length));
                    float duty = (side < 0 ? input.PullRight : input.PullLeft).Value.Amount;
                    if (oar.Working > 0 || oar.Wet > 0)
                        Require(duty == 1, "keeper let go of a working blade at "+tick);
                    if (duty == 1)
                    {
                        if (error > gap) { misses = tick; gap = error; }
                        held++;
                    }
                    if (tick%harbor.Crossing == 0)
                        Require(duty == 0 && error > .3f,"loom still gripped alongside at "+tick);
                    var hand = BodyMotion.XYZ(pose.Local(new Point(arm.Hand.X,arm.Hand.Z)),arm.Hand.Y-pose.Sole);
                    float distance = Vector3.Distance(lastHand[k],hand);
                    if (tick > 0 && distance > reach) { reach = distance; fastest = tick; }
                    lastHand[k] = hand;
                    var local = BodyMotion.XYZ(oar.Grip,oar.GripY);
                    var tip = BodyMotion.XYZ(oar.Blade,oar.BladeY);
                    var dr = Vector3.Distance(local,lastGrip[k]);
                    var br = Vector3.Distance(tip,lastBlade[k]);
                    if (tick > 0 && dr > step) { travel = tick; step = dr; }
                    if (tick > 0 && br > blade) { sweep = tick; blade = br; }
                    lastGrip[k] = local; lastBlade[k] = tip;
                    if (side < 0)
                    {
                        if (oar.Wet > 0 && !immersed) strokes++;
                        immersed = oar.Wet > 0;
                    }
                    if (oar.Drive > .7f) Require(oar.Feather < .03f && oar.Wet > .8f,"dry drive at "+tick);
                    eye = MathF.Min(eye,Vector3.Distance(arm.Elbow,body.Chest));
                }
            }
            Console.WriteLine($"Holds {held}, hand travel {reach*1000:F1} mm/tick at {fastest}, gaze turns {turn:F3} rad");
            Require(reach < .12f && turn > .60f,"keeper snapped to the loom or failed to look over the side");
            Console.WriteLine($"Keeper grip error {gap*1000:F1} mm at {misses}, peak travel {step*1000:F1} mm/tick at {travel}, blade {blade*1000:F1} mm/tick at {sweep}, elbow to chest {eye*1000:F1} mm, rock {chest*1000:F1} mm, {strokes} catches");
            Require(strokes == Tender.Strokes*2 && gap < .004f && step < .085f && eye > .15f && chest > .125f && blade < .19f,
                "lost the grip, balance or rowing rhythm");
            Console.WriteLine($"Oarsman boot separation at most {lift*1000:F1} mm in a moving cutter.");
            Require(lift < .02f,"boatman's boots lost the sole");
            CheckAftSeats(harbor);
            CheckShipWatch(harbor);
        }

        static Ride TestRide(int tick) => new Ride(.053f*MathF.Sin(tick*.103f),
            .014f*MathF.Cos(tick*.082f),.023f*MathF.Sin(tick*.06f));

        // At the stern the two seated passengers share their bench
        // with the keeper. The worst clearance is at the very end of
        // a grip, as it swings into the space behind a passenger.
        static void CheckAftSeats(Harbor harbor)
        {
            float clear = float.MaxValue;
            for (int seat = 0; seat < Rules.Crew; ++seat)
            {
                int side = seat%2 == 0 ? -1 : 1;
                var cut = Outfit.Crew(People,seat,Ware.Mail);
                var rig = new FigureRig(People,cut.Body);
                var motion = new BodyMotion(cut);
                var part = side < 0 ? TenderPart.PortOar : TenderPart.StarboardOar;
                for (int tick = 0; tick <= 2*harbor.Crossing; tick++)
                {
                    var boat = harbor.Passage(tick);
                    var ride = TestRide(tick);
                    Point feet = boat.World(new Point(side*.42f,-.76f));
                    var floor = FootSupport.Boat(boat,ride,feet);
                    // Two hold a fixed compass bearing through the
                    // bend. Two glance nearly 45 degrees off the bow.
                    float yaw = seat < 2 ? 0 : boat.Yaw + side*.777f;
                    var input = new BodyInput(feet,floor.Y,yaw,default,floor,floor);
                    motion.Bench(ref input,boat,ride,true);
                    var body = motion.Step(input,Rules.Seconds);
                    Require(body.Seated == 1 && input.Gaze.Dot(Point.Forward(yaw)) > .999f,
                        "glancing over the gunwale lost the seat or gaze at "+tick);
                    if (tick%Rules.Hz == 0)
                    {
                        var rise = new BodyInput(feet,floor.Y,boat.Yaw+side*MathF.PI*.5f,default,floor,floor);
                        motion.Bench(ref rise,boat,ride,true);
                        Require(rise.Stint == Stint.None,"turning to leave stuck a traveller to the thwart");
                    }
                    var oar = Tender.Oar(boat,side);
                    if (tick%Rules.Hz != 0 && (oar.Working == 0 || oar.Working > .97f)) continue;
                    rig.Solve(body);
                    var mount = TenderRig.Frame(part,harbor,boat,ride);
                    var inverse = Quaternion.Conjugate(mount.Turn);
                    foreach (ref readonly var v in cut.Levels[0].Corners.AsSpan())
                    {
                        Dressed.Skin(rig,v,out var z,out _);
                        var q = Vector3.Transform(z+rig.Origin-mount.At,inverse);
                        // Bound the ash handle and the thicker upper
                        // loom by capsules, including their rounded ends.
                        float along = MathF.Max(0,-Tender.Inboard-Tender.GripEnd-q.Z);
                        float radius = q.Z < -.6f ? .023f : Tender.SleeveRadius;
                        float gap = MathF.Sqrt(q.X*q.X+q.Y*q.Y+along*along)-radius;
                        clear = MathF.Min(clear,gap);
                    }
                }
            }
            Console.WriteLine($"Oar clearance past four seated coats of mail {clear*1000:F1} mm");
            Require(clear > .01f,"grip swings into a seated traveller");
        }
    }
}
