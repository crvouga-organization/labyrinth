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
            CheckWatchDelivery(harbor);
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

        static void CheckWatchDelivery(Harbor harbor)
        {
            var ordinary = new ShipWatch(harbor);
            var delivered = ordinary;
            var receipt = new PropPose(harbor.Cradle,Harbor.Deck+Harbor.Lip);
            var empty = Array.Empty<Sailor>();
            var atRest = harbor.Passage(0);
            bool logged = false, ahead = false;
            for (int i = 0; i < 21*Rules.Hz; i++)
            {
                var a = ordinary.Attend(atRest,empty,default,0,Rules.Seconds);
                var b = delivered.Attend(atRest,empty,receipt,0,Rules.Seconds);
                ahead |= ordinary.Doing == Duty.Lookout;
                logged |= delivered.Doing == Duty.Log && b.Handles.Active;
                Require(ordinary.Doing != Duty.Log && !a.Bed.Active && atRest.Center.Equals(harbor.Boat(0)),
                    "the arrival of cargo changed another watch");
            }
            Require(logged && ahead,"cargo did not interrupt the watch to attend the chart");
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
