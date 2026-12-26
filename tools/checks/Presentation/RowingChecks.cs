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
            var keeper = new Boatman.Watch();
            for (int tick = 0; tick <= 2*harbor.Crossing; tick++)
            {
                var pose = harbor.Passage(tick);
                var ride = TestRide(tick);
                var input = keeper.Attend(harbor,pose,ride,Array.Empty<Sailor>(),-1,default,false,Rules.Seconds);
                var body = motion.Step(input,Rules.Seconds);
                keeper.Eyes(pose,rig.Eyes(body));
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
            CheckBoatWatch(harbor);
        }

        // One moving boot through the open bow. Give it a real load,
        // leave the load in the cradle, or start with a seated passenger.
        static void CheckBoatWatch(Harbor harbor)
        {
            var pier = harbor.Passage(Tender.Passage);
            var held = harbor.Passage(0);
            var riders = new Sailor[1];
            var watch = new ShipWatch(harbor);
            var afloat = new Boatman.Watch();
            var seated = afloat;
            var loaded = afloat;
            var light = afloat;
            var below = afloat;
            var far = afloat;
            var restored = afloat;
            var passenger = new BodyMotion(Outfit.Crew(People,0,Ware.None));
            var cut = Boatman.Dress(People);
            var rig = new FigureRig(People,cut.Body);
            var motion = new BodyMotion(cut);
            float turn = 0, difference = 0, returned = 0, speed = 0, last = 0;
            for (int i = 0; i < 120; ++i)
            {
                var crew = Array.Empty<Sailor>();
                float z = MathF.Max(Tender.Toe-.38f,Tender.Head+.42f-.066f*i);
                Point at = pier.World(new Point(.39f,z));
                riders[0] = new Sailor { Online = true, Position = at, Y = MathF.Min(Harbor.Deck,pier.Floor(at)), Moving = i < 37 };
                var glass = new PropPose(at-pier.Forward*.46f,riders[0].Y+.59f);
                var a = afloat.Attend(harbor,pier,default,crew,-1,default,false,Rules.Seconds);
                var b = light.Attend(harbor,pier,default,riders,-1,default,false,Rules.Seconds);
                var c = loaded.Attend(harbor,pier,default,riders,0,glass,false,Rules.Seconds);
                var remote = new PropPose(harbor.Cradle,Harbor.Deck+Harbor.Lip);
                var d = far.Attend(harbor,pier,default,riders,0,remote,false,Rules.Seconds);
                Require(b.Gaze.Equals(d.Gaze) && b.Pitch == d.Pitch,"load seen through the hull");
                if (i < 3 || i > 54) Require(a.Gaze.Equals(c.Gaze) && a.Pitch == c.Pitch,"looked before a step or stared after it");
                if (i == 6)
                {
                    var resumed = restored.Attend(harbor,pier,default,riders,0,glass,false,Rules.Seconds);
                    Require(a.Gaze.Equals(resumed.Gaze),"a checkpoint invented a loaded arrival");
                }
                riders[0].Y -= .65f;
                var wet = below.Attend(harbor,pier,default,riders,0,glass,false,Rules.Seconds);
                Require(a.Gaze.Equals(wet.Gaze),"a swimmer stepped on the sole");
                riders[0].Moving = false;
                riders[0].Position = pier.World(new Point(.4f,Tender.Toe-.38f));
                riders[0].Y = pier.Sole;
                riders[0].Yaw = MathF.PI;
                var sole = FootSupport.Boat(pier,default,riders[0].Position);
                var seat = BodyInput.Crew(riders[0],default,sole,sole);
                passenger.Bench(ref seat,pier,default,true);
                Require(passenger.Step(seat,Rules.Seconds).Seated == 1,"passenger missed the fore thwart");
                var still = seated.Attend(harbor,pier,default,riders,-1,default,false,Rules.Seconds);
                Require(a.Gaze.Equals(still.Gaze),"a seated passenger replayed an arrival");
                var pose = motion.Step(c,Rules.Seconds);
                Require(pose.Seated == 1,"glance lifted the keeper off his thwart");
                difference = MathF.Max(difference,b.Gaze.Distance(c.Gaze));
                turn = MathF.Max(turn,a.Gaze.Distance(c.Gaze));
                var hand = watch.Attend(pier,crew,default,0,Rules.Seconds);
                Require(watch.Doing == ShipWatch.Duty.StandBy && !watch.AtBrake && !hand.Handles.Active,
                    "tending an unloaded brake");
            }
            Require(turn > .3f && turn < .72f && difference > .3f,"lost the small response to a loaded footfall");
            for (int i = Tender.Passage; i <= 2*harbor.Crossing; ++i)
            {
                var hull = harbor.Passage(i);
                var hand = watch.Attend(hull,Array.Empty<Sailor>(),default,0,Rules.Seconds);
                var tackle = hull.Fit(harbor,Tender.Gear.SternYoke);
                float off = hull.World(new Point(0,Tender.SternEye)).Distance(tackle.At);
                if (off > tackle.Half.X)
                    Require(!watch.AtBrake,"hauling a distant boat through the air");
                if (hull.Gathered < 1) Require(watch.AtBrake && hand.Handles.Active,"missed the returning load");
            }

            // Meet the first boarder at the side, then interrupt the
            // glance as the purchases take up. Look through the real eyes.
            var keeper = new Boatman.Watch();
            var galley = new ShipWatch(harbor);
            motion.Reset();
            bool answered = false;
            for (int i = -45; i < Tender.UnderWay; ++i)
            {
                var hull = i < 0 ? held : harbor.Passage(i);
                float x = MathF.Max(.71f,Tender.HalfBeam-(i+8)*.06f);
                riders[0] = new Sailor { Online = true, Position = hull.World(new Point(x,0)), Y = hull.Sole, Moving = x > .71f };
                galley.Attend(hull,riders,default,0,Rules.Seconds);
                var input = keeper.Attend(harbor,hull,default,riders,-1,default,galley.AtBrake,Rules.Seconds);
                var body = motion.Step(input,Rules.Seconds);
                var eyes = rig.Eyes(body);
                keeper.Eyes(hull,eyes);
                if (i >= -15) speed = MathF.Max(speed,MathF.Abs(MathF.Atan2(MathF.Sin(body.HeadYaw-last),MathF.Cos(body.HeadYaw-last))));
                last = body.HeadYaw;
                if (i == -1) answered = input.Pitch > .1f;
                if (i == -15)
                {
                    var bar = hull.Fit(harbor,Tender.Gear.BrakeBar);
                    var line = BodyMotion.XYZ(bar.At,bar.Y)-eyes;
                    var gaze = Point.Forward(body.EyeYaw)*MathF.Cos(body.EyePitch);
                    float aim = Vector3.Dot(Vector3.Normalize(line),BodyMotion.XYZ(gaze,MathF.Sin(body.EyePitch)));
                    Require(aim > .985f && MathF.Min(eyes.Y,bar.Y) > Harbor.Deck+.94f,
                        "keeper missed a working hand across the rail "+aim);
                }
                if (i == Tender.Lower)
                {
                    var gear = TenderRig.Frame(TenderPart.Starboard,harbor,hull,default);
                    var line = gear.Position(new Vector3(0,0,Tender.SternEye))-eyes;
                    var gaze = Point.Forward(body.EyeYaw)*MathF.Cos(body.EyePitch);
                    returned = Vector3.Dot(Vector3.Normalize(line),BodyMotion.XYZ(gaze,MathF.Sin(body.EyePitch)));
                }
                if (i < Tender.Clear) Require(galley.AtBrake,"left a working brake");
            }
            Require(answered && returned > .99f && speed < .16f,$"lost the stern hook, glance {answered}, sight {returned}, turn {speed} rad/tick");
            Console.WriteLine($"Keeper sees the stern hook ({returned:F3}), turns at most {speed:F3} rad/tick after boarding");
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
