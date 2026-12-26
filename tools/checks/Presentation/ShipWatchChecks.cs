using System;
using System.Numerics;
using Labyrinth.Contracts;
using Labyrinth.Motion;
using Duty = Labyrinth.Motion.ShipWatch.Duty;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // Read the lowest skinned leather with the same bones used by
        // the scene and by Studio. An ankle above a floor tells us little
        // about a swinging toe or the soles on a pitched thwart.
        static float BootDistance(Outfit cut, FigureRig rig, in BodyPose pose, in FootSupport floor)
        {
            rig.Solve(pose);
            float left = float.MaxValue, right = float.MaxValue;
            foreach (ref readonly var v in cut.Levels[0].Corners.AsSpan())
            {
                var joint = (Joint)(v.Bones&255);
                if (joint != Joint.FootL && joint != Joint.FootR && joint != Joint.ToeL && joint != Joint.ToeR) continue;
                Dressed.Skin(rig,v,out var p,out _);
                p += rig.Origin;
                float gap = p.Y-floor.Height(new Point(p.X,p.Z));
                if (joint == Joint.FootL || joint == Joint.ToeL) left = MathF.Min(left,gap);
                else right = MathF.Min(right,gap);
            }
            // One boot swings in a step, both must bear while seated.
            return pose.Seated == 1 ? MathF.Max(MathF.Abs(left),MathF.Abs(right)) : MathF.Min(left,right);
        }

        static void CheckShipWatch(Harbor harbor)
        {
            var people = new Sailor[Rules.Crew];
            for (int i = 0; i < people.Length; i++)
                people[i] = new Sailor { Online = true, Life = Condition.Awake, Y = Harbor.Deck, Position = harbor.Seat(i) };
            var watch = new ShipWatch(harbor);
            var cut = ShipWatch.Dress(People);
            var rig = new FigureRig(People,cut.Body);
            var motion = new BodyMotion(cut);
            float under = 0, above = 0;
            var held = harbor.Passage(0);
            const float dt = 1f/60;
            float grip = 0, shift = 0, log = 0, rope = 0, room = float.MaxValue;
            int crossed = 0, ready = 0;
            int visits = 0, stairs = 0;
            Point here = default;
            float high = 0;
            int turns = 0;
            BodyInput Tick(BoatPose hull, float clock, PropPose cargo = default)
            {
                var input = watch.Attend(hull,people,cargo,clock,dt);
                var body = motion.Step(input,dt);
                Point at = input.Position-harbor.Ship;
                float y = input.Bottom;
                if (turns % 13 == 0 && turns < 60*180 &&
                    (at.X < ShipLayout.Inner-.35f || at.Z > ShipLayout.Head+.44f || at.Z < ShipLayout.Toe-.44f))
                {
                    var d = BootDistance(cut,rig,body,input.Left);
                    under = MathF.Min(under,d); above = MathF.Max(above,d);
                }
                if (turns > 0)
                {
                    float moved = MathF.Sqrt((at-here).Squared + (y-high)*(y-high));
                    shift = MathF.Max(shift,moved);
                    Require(moved < .029f,$"watch jumped from {here} y={high} to {at}, {y}, {watch.Doing}");
                }
                if (ShipLayout.InHatch(at) && y > ShipLayout.Floor+.02f && y < Harbor.Deck-.02f)
                {
                    stairs++;
                    Require(MathF.Abs(y-Harbor.Deck+(ShipLayout.Head-at.Z)*ShipLayout.Grade) < .002f,"weight off the stairs");
                }
                if (input.Bottom == Harbor.Deck)
                    foreach (var rider in people) room = MathF.Min(room,rider.Position.Distance(input.Position));
                if (input.Handles.Active)
                {
                    float gap = MathF.Max(Vector3.Distance(body.LeftArm.Hand,input.Handles.Left),
                        Vector3.Distance(body.RightArm.Hand,input.Handles.Right));
                    if (++ready > 49)
                    {
                        crossed |= 1<<(int)watch.Doing;
                        if (watch.Doing == Duty.Brake)
                        {
                            var handle = hull.Fit(harbor,Tender.Gear.BrakeBar);
                            grip = MathF.Max(grip,gap);
                            Require(MathF.Abs(body.LeftArm.Hand.X-handle.At.X) < .01f &&
                                MathF.Abs(body.LeftArm.Hand.Y-handle.Y) < .01f,"hand left the davit lever");
                        }
                        if (watch.Doing == Duty.Log) log = MathF.Max(log,gap);
                        if (watch.Doing == Duty.Stores) rope = MathF.Max(rope,gap);
                    }
                }
                else ready = 0;
                visits |= 1<<(int)watch.Doing;
                turns++;
                here = at; high = y;
                return input;
            }
            for (int j = 0; j < 60*180; j++) Tick(held,0);
            int rounds = 1<<(int)Duty.Brake | 1<<(int)Duty.Lookout | 1<<(int)Duty.Stores | 1<<(int)Duty.Log;
            Require((visits & rounds) == rounds && stairs > 300,$"unfinished watch at {here} {high}, duty {watch.Doing}, {stairs} steps, {visits}");
            people[0] = new Sailor { Online = true, Life = Condition.Asleep, Y = ShipLayout.Floor, Position = harbor.Ship+new Point(-.755f,2.874f) };
            BodyInput rest = default;
            for (int j = 0; j < 60*55; j++) rest = Tick(held,Rules.Night);
            Require(watch.Doing == Duty.OffWatch && rest.Bed.Active && rest.Bed.Bed.X > harbor.Ship.X,
                $"no free lower starboard berth, duty {watch.Doing} at {here} {high}");
            for (int i = 0; i < 2*harbor.Crossing; i++) Tick(harbor.Passage(harbor.Crossing+i*.5f),Rules.Night);
            Require(watch.Doing == Duty.Brake,"watch failed to answer a night return");
            Console.WriteLine($"Watch travel {shift*1000:F1} mm/frame, brake, chart and lashing errors {grip*1000:F1}/{log*1000:F1}/{rope*1000:F1} mm, {stairs} stair samples, nearest crew {room:F3} m");
            Require(crossed == (rounds & ~(1<<(int)Duty.Lookout)) && grip < .008f && rope < .01f && log < .01f && room > .62f,
                "lost the brake, chart or lashing, or went through a waiting crew");
            Console.WriteLine($"Watch boot separation {under*1000:F1} to {above*1000:F1} mm walking and standing.");
            Require(under > -.023f && above < .025f,"watch above or below the deck");
            CheckWatchObstruction(harbor);
            foreach (int hz in new[] { 30, 60, 120 }) CheckReceipt(harbor,hz);
            CheckWatchDelivery(harbor);
            for (int bays = Harbor.WorkingBays; bays <= Harbor.MaxBays; ++bays)
                CheckWatchDelivery(new Harbor(harbor.Landing,bays,davits:true));
            CheckSeaChests(harbor);
        }

        static void CheckSeaChests(Harbor harbor)
        {
            var party = new Sailor[1];
            var hull = harbor.Passage(0);
            var watch = new ShipWatch(harbor);
            for (int i = 0; i < Rules.Crew; i++)
            {
                int side = i%2 == 0 ? -1 : 1;
                Point foot = harbor.Ship+new Point(1.235f*side,5.54f);
                var boots = FootSupport.Ship(harbor,foot,ShipLayout.Floor);
                var input = new BodyInput(foot,boots.Y,-side*MathF.PI/2,default,boots,boots);
                var moving = input; moving.Velocity = new Point(.12f,0);
                BodyMotion.AtMess(ref moving,harbor,true);
                BodyMotion.AtMess(ref input,harbor,true);
                Require(input.Stint == Stint.Sit && moving.Stint == Stint.None,"seat missed the feet or took a moving player");
                var cut = Outfit.Crew(People,i);
                var body = new BodyMotion(cut).Step(input,Rules.Seconds);
                Require(MathF.Abs(BootDistance(cut,new FigureRig(People,cut.Body),body,input.Left)) < .01f,
                    "mess boots off the boards");
                var chest = ShipLayout.SeaChest(side);
                Require(body.Seated == 1 && body.OnBench && body.Pelvis.Y > ShipLayout.Floor+.41f &&
                    body.Pelvis.Y < ShipLayout.Floor+.543f &&
                    MathF.Abs(body.Pelvis.X-harbor.Ship.X-chest.Center.X) <= chest.Half.X-.03f,
                    $"seat {i} missed sea chest {chest.Center}, pelvis {body.Pelvis}");
                if (i == 0) party[0] = new Sailor { Online = true, Y = ShipLayout.Floor, Position = foot };
            }
            int served = 0;
            for (int k = 0; k < 50*Rules.Hz; k++)
            {
                var input = watch.Attend(hull,party,default,.25f*Rules.Day+k,Rules.Seconds);
                if (watch.Doing != Duty.Mess || input.Stint != Stint.Sit) continue;
                Require((input.Position-harbor.Ship).X > 1.2f,"watch pushed a player off the port chest");
                served++;
            }
            Require(served > 14*Rules.Hz,$"watch failed to reach the free mess seat, {served} ticks");
        }

        // One perfectly placed but loose glass, one latched, then
        // the same latched glass behind the sailor who stowed it.
        static void CheckReceipt(Harbor harbor, int hz)
        {
            float dt = 1f/hz;
            var atRest = harbor.Passage(0);
            var receipt = new PropPose(harbor.Cradle,Harbor.Deck+Harbor.Lip);
            var empty = Array.Empty<Sailor>();
            Sailor[] Standing(Point at) => new[] { new Sailor { Online = true, Position = at, Y = Harbor.Deck } };
            var sailor = Standing(harbor.Cradle-new Point(.61f,.301f));
            var obstacle = Standing(harbor.Ship+new Point(-.23f,-8.76f));
            var cut = ShipWatch.Dress(People);
            var motion = new BodyMotion(cut);
            var rig = new FigureRig(People,cut.Body);
            var open = new ShipWatch(harbor);
            var screened = open;
            var blocked = open;
            var asleep = open;
            var replay = open;
            float sight = 0, pressed = 0, delayed = 0, clear = 0, gap = 9, offset = 9;
            bool yielded = false;
            for (int i = 0; i < 46*hz; i++)
            {
                bool written = open.Recorded;
                var t = i*dt;
                var b = open.Attend(atRest,empty,receipt,0,dt,true);
                var pose = motion.Step(b,dt);
                var eyes = rig.Eyes(pose);
                screened.Attend(atRest,t < 24 ? sailor : empty,receipt,0,dt,true);
                blocked.Attend(atRest,t < 26 ? obstacle : empty,receipt,0,dt,true);
                asleep.Attend(atRest,empty,receipt,Rules.Night,dt,true);
                if (t < 26) yielded |= blocked.Doing == Duty.Yield;
                if (t < 24) Require(!screened.Recorded && screened.Doing != Duty.Tally,"watch saw through a sailor");
                if (screened.Recorded && delayed == 0) delayed = t;
                if (blocked.Recorded && clear == 0) clear = t;
                Require(!asleep.Recorded && asleep.Doing != Duty.Tally,"watch saw a stow from a bunk");
                if (i == 16*hz) replay = open;
                if (i > 16*hz)
                {
                    var repeated = replay.Attend(atRest,empty,receipt,0,dt,true);
                    Require(open.Recorded == replay.Recorded && b.Position.Equals(repeated.Position) &&
                        b.Gaze.Equals(repeated.Gaze), "rechecking a delivery changed its outcome");
                }
                open.Eyes(eyes);
                replay.Eyes(eyes);
                if (b.Gaze.Squared > 0 && (b.Position+b.Gaze).Distance(harbor.Cradle) < .01f)
                {
                    if (sight == 0) sight = t;
                    var toward = harbor.Cradle - new Point(eyes.X,eyes.Z);
                    if (t-sight > .10f)
                        Require(toward.Unit.Dot(Point.Forward(pose.EyeYaw)) > .96f, "watch looked past the latch");
                }
                if (written)
                {
                    Require(open.Recorded && (t < pressed+1 || open.Doing != Duty.Tally), "repeated an entry");
                    continue;
                }
                if (!open.Recorded) continue;
                Require(open.Doing == Duty.Tally && b.Handles.Active,"entered a delivery away from the desk");
                pressed = t;
                rig.Solve(pose);
                foreach (ref readonly var v in cut.Levels[0].Corners.AsSpan())
                {
                    var joint = (Joint)(v.Bones&255);
                    if (joint != Joint.HandR && joint < Joint.FingersR) continue;
                    Dressed.Skin(rig,v,out var p,out _);
                    p += rig.Origin;
                    float dy = p.Y-(Harbor.Deck+.87f+.036f);
                    if (dy >= gap) continue;
                    gap = dy;
                    var pos = new Point(p.X,p.Z)-harbor.Ship;
                    offset = pos.Distance(new Point(-.371f,-9.226f));
                }
            }
            Console.WriteLine($"Tally {hz} Hz, seen at {sight:F2} s, entered at {pressed:F2} s, behind a sailor {delayed:F2} s, " +
                $"desk occupied {clear:F2} s, skin {gap*1000:F2} mm above, {offset*1000:F1} mm from centre");
            Require(sight > 8 && pressed > sight+7 && delayed > pressed+8 && yielded && clear > 26,
                "a delivery ignored the watch's round, line of sight or desk clearance");
            Require(MathF.Abs(gap) < .003f && offset < .016f,"watch missed the receipt");
        }

        static void CheckWatchDelivery(Harbor harbor)
        {
            var outfit = ShipWatch.Dress(People);
            var rig = new FigureRig(People,outfit.Body);
            var motion = new BodyMotion(outfit);
            var ordinary = new ShipWatch(harbor);
            var loose = ordinary;
            var receipt = new PropPose(harbor.Cradle,Harbor.Deck+Harbor.Lip);
            var empty = Array.Empty<Sailor>();
            var atRest = harbor.Passage(0);
            bool logged = false, ahead = false;
            float floor = float.MaxValue, ceiling = float.MinValue, off = 0;
            float first = float.MaxValue, last = float.MinValue;
            int ready = 0;
            for (int i = 0; i < 100*Rules.Hz; i++)
            {
                var a = ordinary.Attend(atRest,empty,default,0,Rules.Seconds);
                var b = loose.Attend(atRest,empty,receipt,0,Rules.Seconds);
                var pose = motion.Step(b,Rules.Seconds);
                // Measure dressed fingertips along the centreline of
                // the inked pier, independently of the grip targets.
                if (loose.Doing == Duty.Log && b.Handles.Active && ++ready > 49 && i%5 == 0)
                {
                    rig.Solve(pose);
                    Vector3 left = new Vector3(0,float.MaxValue,0), right = left, pad = left;
                    foreach (ref readonly var v in outfit.Levels[0].Corners.AsSpan())
                    {
                        var joint = (Joint)(v.Bones&255);
                        if (joint != Joint.HandL && joint != Joint.HandR && joint < Joint.FingersL) continue;
                        Dressed.Skin(rig,v,out var p,out _);
                        p += rig.Origin;
                        if (joint == Joint.HandR || joint >= Joint.FingersR)
                        {
                            if (p.Y < right.Y) right = p;
                        }
                        else
                        {
                            if (p.Y < left.Y) left = p;
                            // Three bones per digit from thumb through little.
                            if (joint >= Joint.FingersL && (joint-Joint.FingersL)/3 == 2 && p.Y < pad.Y) pad = p;
                        }
                    }
                    float ink = Harbor.Deck+.87f+.0176f;
                    floor = MathF.Min(floor,MathF.Min(left.Y,right.Y)-ink);
                    ceiling = MathF.Max(ceiling,MathF.Max(pad.Y,right.Y)-ink);
                    off = MathF.Max(off,MathF.Abs(pad.X-harbor.Ship.X-.24f));
                    float along = pad.Z-harbor.Ship.Z+9.48f;
                    first = MathF.Min(first,along);
                    last = MathF.Max(last,along);
                }
                ahead |= ordinary.Doing == Duty.Lookout;
                logged |= loose.Doing == Duty.Log && b.Handles.Active;
                Require(ordinary.Doing == loose.Doing && a.Position.Equals(b.Position) && !loose.Recorded &&
                    atRest.Center.Equals(harbor.Boat(0)), "a loose glass interrupted the watch");
            }
            float heel = ((harbor.Landing.Z-harbor.Ship.Z)*.5f+5)/250;
            float toe = heel-harbor.PierLength/250;
            Console.WriteLine($"Pier {harbor.PierLength:F1} m, trace {1000*first:F1} to {1000*last:F1} mm, ink {1000*toe:F1} to {1000*heel:F1} mm, {1000*off:F1} mm across, skinned hands {1000*floor:F1} to {1000*ceiling:F1} mm off sheet.");
            Require(MathF.Abs(first-toe) < .006f && MathF.Abs(last-heel) < .006f && off < .006f &&
                floor > -.003f && ceiling < .008f,"the watch lost the printed pier");
            Require(logged && ahead,"unpaid watch did not visit the lookout and the chart");
        }

        static void CheckWatchObstruction(Harbor harbor)
        {
            var patrol = new ShipWatch(harbor);
            var empty = Array.Empty<Sailor>();
            var held = harbor.Passage(0);
            for (int i = 0; i < 24*Rules.Hz; i++) patrol.Attend(held,empty,default,0,Rules.Seconds);
            var checkpoint = patrol;
            var onStair = harbor.Ship+new Point(1.84f,-1.02f);
            var obstruction = new[]{ new Sailor { Position = onStair, Y = Harbor.Deck-1.11f, Online = true } };
            var baseline = patrol;
            bool heldUp = false, clear = false, resumed = false;
            for (int i = 0; i < 55*Rules.Hz; i++)
            {
                var crew = i < 23*Rules.Hz ? obstruction : empty;
                var a = patrol.Attend(held,crew,default,0,Rules.Seconds);
                var b = checkpoint.Attend(held,crew,default,0,Rules.Seconds);
                baseline.Attend(held,empty,default,0,Rules.Seconds);
                Require(a.Position.Equals(b.Position) && a.Yaw == b.Yaw && a.Bottom == b.Bottom && checkpoint.Doing == patrol.Doing,
                    "obstructed watch changed after replay");
                if (crew.Length > 0)
                {
                    if (MathF.Abs(a.Bottom-obstruction[0].Y) < 1.3f)
                        Require(a.Position.Distance(onStair) >= .596f,"walked through a blocked companionway");
                    heldUp |= patrol.Doing == Duty.Yield;
                    clear |= baseline.Doing == Duty.Stores;
                    Require(patrol.Doing != Duty.Stores,"reached the cargo through a blocked stair");
                }
                else resumed |= patrol.Doing == Duty.Stores;
            }
            Require(heldUp && clear && resumed,$"watch lost the passage, yielded {heldUp}, ordinary {clear}, resumed {resumed}");
        }
    }
}
