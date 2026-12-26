using System;
using System.Collections.Generic;
using Labyrinth.Contracts;
using Labyrinth.Art;
using static System.MathF;
using Ship = Labyrinth.Contracts.ShipLayout;

namespace Labyrinth.Motion
{
    // The standing watch is a member of the ship's complement. Their
    // ordinary work needs no inventory or seat in the expedition. Keep
    // them moving off camera, at the speed of the observed world.
    public struct ShipWatch
    {
        public enum Duty : byte { Brake, Lookout, Stores, Log, OffWatch, Passage, Yield, Mess, StandBy, Tally }
        enum Place : byte { Cross, Gate, Brake, PortWalk, Bow, Hatch, Door, Cabin, Desk, Slate, Foot, Alley, Bin, Bunks, Port, Starboard, Meet, Turn, Left, Right, PortMess, StarboardMess }

        // Walking bearings are in metres from the weather deck. The
        // companionway is the one edge between upper and lower spaces.
        readonly struct Bearing
        {
            public readonly Point At;
            public readonly Place Parent;
            public Bearing(float x, float z, Place parent = Place.Cross) { At = new Point(x,z); Parent = parent; }
        }
        // Take bearings on the same pieces the shipwright fitted. A
        // taller chart table or a shifted pen changes the task, too.
        static Ship.Piece Find(Ship.Part part)
        {
            foreach (var piece in Ship.Pieces)
                if (piece.Kind == part && (part != Ship.Part.Cargo || piece.Half.Z > piece.Half.X)) return piece;
            throw new InvalidOperationException("Missing ship fitting " + part);
        }
        static readonly Ship.Piece Table = Find(Ship.Part.Desk), Bins = Find(Ship.Part.Cargo);
        static float Pitch => Bins.Half.Z*2/5;
        static float CaseSize => Pitch*.878f;
        static float CaseZ => Bins.Center.Z+Pitch;
        static readonly Bearing[] Ways =
        {
            new Bearing(-1.07f,2.168f),
            new Bearing(-.917f,Tender.Brake.Z),
            new Bearing(-2.226f,Tender.Brake.Z,Place.Gate),
            new Bearing(-1.58f,2.76f),
            new Bearing(-1.52f,7.129f,Place.PortWalk),
            new Bearing(Ship.Mid,1.874f),
            new Bearing(-.732f,-5.948f,Place.Gate),
            new Bearing(-.699f,-7.377f,Place.Door),
            new Bearing(Table.Center.X-.214f,Table.Center.Z+Table.Half.Z+.369f,Place.Cabin),
            new Bearing(Table.Center.X-.55f,Table.Center.Z+Table.Half.Z+.355f,Place.Cabin),
            new Bearing(Ship.Mid,Ship.End-.398f,Place.Hatch),
            new Bearing(-.766f,Ship.End-.398f,Place.Foot),
            new Bearing(Bins.Center.X+Bins.Half.X+.457f,CaseZ,Place.Alley),
            new Bearing(-.751f,2.11f,Place.Bin),
            new Bearing(-.735f,2.795f,Place.Bunks),
            new Bearing(.735f,2.795f,Place.Bunks),
            new Bearing(0,3.138f,Place.Bunks),
            new Bearing(0,4.68f,Place.Meet),
            new Bearing(Ship.MessPlace(-1).X,4.68f,Place.Turn),
            new Bearing(Ship.MessPlace(1).X,4.68f,Place.Turn),
            new Bearing(Ship.MessPlace(-1).X,Ship.Mess.Center.Z,Place.Left),
            new Bearing(Ship.MessPlace(1).X,Ship.Mess.Center.Z,Place.Right)
        };

        readonly Harbor harbor;
        readonly PilotSheet page;
        Place from, to, goal;
        Point here, speed;
        float yaw, age, pause, lookout, inventory, records, idle, resting;
        float glance;
        bool witnessed;
        System.Numerics.Vector3 eyes;
        public void Eyes(System.Numerics.Vector3 observed) => eyes = observed;
        public bool Recorded { get; private set; }
        byte meal;
        public Duty Doing { get; private set; }
        public bool AtBrake { get; private set; }
        public static Outfit Dress(Figure figure) => Outfit.Watch(figure,BodyShape.Resident(0x7361696c7472696dul,1.74f));

        public ShipWatch(Harbor port)
        {
            this = default;
            harbor = port;
            page = new PilotSheet(port);
            from = to = goal = Place.Brake;
            here = Ways[(int)goal].At;
            yaw = -PI*.5f;
            lookout = 8; inventory = 18; records = 41;
        }

        static Place Next(Place at, Place target)
        {
            for (Place p = target; p != Place.Cross; p = Ways[(int)p].Parent)
                if (Ways[(int)p].Parent == at) return p;
            return Ways[(int)at].Parent;
        }

        bool Flight => from == Place.Hatch && to == Place.Foot || from == Place.Foot && to == Place.Hatch;
        float Feet(Point p) => Flight ? Harbor.Deck-Rules.Clamp((Ship.Head-p.Z)*Ship.Grade,0,Ship.Drop) :
            from >= Place.Foot ? Ship.Floor : Harbor.Deck;
        static bool Cot(Place p) => p == Place.Port || p == Place.Starboard;

        // The hoist is slack once its hooks are clear. On the way
        // back the hand needs the bar as the eye enters the yoke.
        bool OnFall(in BoatPose boat)
        {
            if (boat.Gathered < 1) return true;
            if (boat.Tick <= Tender.Passage) return false;
            Point stern = boat.World(new Point(0,Tender.SternEye));
            return stern.Distance(harbor.Ship + Tender.Block(-1)) < Tender.YokeHalf;
        }

        // A returning boat and a new entry in the book interrupt routine
        // inspections. Never take a cot someone is using or approaching.
        Place Work(in BoatPose boat, IReadOnlyList<Sailor> people, float clock)
        {
            bool port = true, other = true, casting = false, left = true, right = true;
            for (int i = 0; i < people.Count; i++)
            {
                var p = people[i];
                if (!p.Online || p.Life == Condition.Dead) continue;
                Point q = p.Position-harbor.Ship;
                if (Abs(p.Y-Ship.Floor) < .32f && Abs(q.Z-3.11f) < 1.75f)
                {
                    port &= q.X > -.13f;
                    other &= q.X < .13f;
                }
                if (Abs(p.Y-Ship.Floor) < .32f && q.Z > 4.42f)
                {
                    left &= q.X > -.43f;
                    right &= q.X < .43f;
                }
                if (p.Active && Abs(p.Y-Harbor.Deck) < .3f &&
                    q.X < -1.548f && q.X > Tender.Offset-Tender.HalfBeam && Abs(q.Z-Tender.Station) < 1.77f)
                    casting = true;
            }
            if (boat.Tick > 0 && boat.Tick < Tender.Clear || boat.Tick > Tender.Passage+90 ||
                boat.Tick == 0 && casting) return Place.Brake;
            if (clock >= Rules.Night && (port || other)) return port ? Place.Port : Place.Starboard;
            if (witnessed && (!Recorded || goal == Place.Slate && pause < 2.68f)) return Place.Slate;
            if (clock < Rules.Day*.2f) meal = 0;
            bool ready = meal == 0 && clock >= Rules.Day*.23f && clock < Rules.Day*.36f ||
                meal < 2 && clock >= Rules.Day*.54f && clock < Rules.Day*.65f;
            if (ready && (left || right)) return left ? Place.PortMess : Place.StarboardMess;
            if (goal != Place.Brake && goal != Place.Slate && !Cot(goal) && goal != Place.PortMess && goal != Place.StarboardMess && (from != goal || pause < 6)) return goal;
            float next = Min(lookout,Min(inventory,records));
            if (next > age) return Place.Brake;
            return next == inventory ? Place.Bin : next == records ? Place.Desk : Place.Bow;
        }

        // Provide a lane to an approaching traveller without stepping off
        // a stair or through the cargo. A blocked corridor costs real time.
        bool Space(Point p, float floor)
        {
            if (Flight && (p.X < Ship.Inner+.287f || p.X > Ship.Outer-.287f)) return false;
            float feet = floor-Harbor.Deck;
            var pieces = Ship.Aboard(harbor);
            for (int i = 0; i < pieces.Count; ++i)
            {
                var item = pieces[i];
                if (item.Kind == Ship.Part.Deck || item.Kind == Ship.Part.Sole || item.Top < feet+.054f ||
                    item.Bottom > feet+1.745f) continue;
                Point d = item.Center-p;
                if (Abs(d.X) < item.Half.X+.278f && Abs(d.Z) < item.Half.Z+.278f) return false;
            }
            return true;
        }

        float Room(Point at, float bottom, IReadOnlyList<Sailor> people, in PropPose cargo)
        {
            Point p = at+harbor.Ship;
            float d = 4;
            for (int i = 0; i < people.Count; i++)
            {
                var human = people[i];
                if (!human.Online || human.Life == Condition.Dead || Abs(human.Y-bottom) >= 1.44f) continue;
                // The saved feet stay beside the bunk. The occupied
                // mattress is already solid and the bunk alley is free.
                if (human.Life == Condition.Asleep && ShipBerth.Beside(harbor,human,out _)) continue;
                d = Min(d,(human.Position-p).Squared);
            }
            if (cargo.Visible && Abs(cargo.Bottom-bottom) < 1.62f) d = Min(d,(cargo.At-p).Squared);
            return d;
        }

        void Walk(float dt, IReadOnlyList<Sailor> people, in PropPose cargo)
        {
            Point target = Ways[(int)to].At;
            Point diff = target-here;
            float gap = diff.Length;
            float now = Room(here,Feet(here),people,cargo);
            if (gap < .006f && now >= .604f*.604f) { here = target; from = to; speed = default; return; }
            float pace = Flight ? .815f : 1.238f;
            pace = Min(pace,Sqrt(5.04f*gap));
            Point way = gap > .005f ? diff.Unit : Point.Forward(yaw);
            const float clearance = .697f*.697f;
            bool blocked = Room(here+way*Min(.244f,gap),Feet(here),people,cargo) < clearance;
            if (blocked)
            {
                Doing = Duty.Yield;
                float best = Min(now,.601f*.601f);
                Point dodge = default;
                for (int i = 0; i < 2; i++)
                {
                    Point aim = i == 0 ? way.Right : -way.Right;
                    Point test = here+aim*.243f;
                    if (!Space(test,Feet(test))) continue;
                    float free = Room(test,Feet(test),people,cargo);
                    if (free > best) { best = free; dodge = aim; }
                }
                if (dodge.Squared == 0 && now < .601f*.601f && Space(here-way*.243f,Feet(here-way*.243f)))
                    dodge = -way;
                way = dodge;
                pace = .765f;
            }
            Point change = way*pace-speed;
            speed += change.Unit*Min(change.Length,dt*3.86f);
            Point step = speed*dt;
            if (!blocked && step.Dot(diff) >= diff.Squared) step = diff;
            Point there = here+step;
            if (Room(there,Feet(there),people,cargo) < Min(now,.601f*.601f) || !Space(there,Feet(there)))
            {
                speed = default;
                Doing = Duty.Yield;
                return;
            }
            here = there;
        }

        // Only the open stretch of foredeck forward of the hatch has
        // a clear view across to the jaws. A carrier between the watch
        // and the glass can still hide the fastening.
        bool SeesLatch(IReadOnlyList<Sailor> people, in PropPose cargo)
        {
            if (!cargo.Visible || cargo.At.Distance(harbor.Cradle) > Harbor.CargoRadius ||
                here.Z <= Ship.Head || Feet(here) < Harbor.Deck || Flight) return false;
            // The preceding pose supplies the true origin. For a
            // warm-up without a body use the measured walking stance.
            var eye = new Point(eyes.X,eyes.Z);
            float height = eyes.Y;
            if (eye.Distance(here+harbor.Ship) > .50f)
            {
                eye = here+harbor.Ship+Point.Forward(yaw)*.16f;
                height = Harbor.Deck+1.60f;
            }
            var look = harbor.Cradle - eye;
            if (look.Squared > 3.5f*3.5f || look.Dot(Point.Forward(yaw)) < .26f*look.Length) return false;
            for (int i = 0; i < people.Count; i++)
            {
                var p = people[i];
                if (!p.Online || p.Life == Condition.Dead) continue;
                var reach = new CrewReach((ulong)i);
                if (QuayFitting.Crosses(p.Position,reach.HalfShoulders,p.Y,p.Y+reach.Height,
                    eye,height,harbor.Cradle,Harbor.Deck+Harbor.Lip+.07f,0,0)) return false;
            }
            return true;
        }

        public BodyInput Attend(in BoatPose boat, IReadOnlyList<Sailor> people, in PropPose cargo, float clock, float delta,
                                bool secured = false)
        {
            float dt = Rules.Clamp(delta,0,.1f);
            age += dt;
            if (!secured) { witnessed = Recorded = false; glance = 0; }
            else if (!witnessed)
            {
                glance = SeesLatch(people,cargo) ? glance+dt : 0;
                if (glance >= .24f) witnessed = true;
            }
            var request = Work(boat,people,clock);
            if (request != goal)
            {
                goal = request;
                pause = 0;
                // Finish rising before leaving the side of the bunk.
                if (resting > 0) idle = .97f;
                if (from != to && Next(from,goal) != to) (from,to) = (to,from);
            }
            if (idle > 0) idle -= dt;
            if (from == to && from != goal && idle <= 0) to = Next(from,goal);
            float floor = Feet(here);
            bool pressed = Room(here,floor,people,cargo) < .604f*.604f;
            bool arrived = from == to && to == goal && !pressed &&
                here.Distance(Ways[(int)goal].At) < .025f;
            Point face;
            if (!arrived)
            {
                Doing = Duty.Passage;
                Walk(dt,people,cargo);
                face = speed.Squared > .005f ? speed.Unit : Point.Forward(yaw);
                pause = 0;
            }
            else
            {
                pause += dt;
                speed = default;
                switch (goal)
                {
                    case Place.Bow:
                        Doing = Duty.Lookout;
                        face = (harbor.Landing-harbor.Ship-here).Unit;
                        if (pause >= 6) lookout = age+27;
                        break;
                    case Place.Bin:
                        Doing = Duty.Stores; face = new Point(-1,0);
                        if (pause >= 6) inventory = age+71;
                        break;
                    case Place.Desk:
                        Doing = Duty.Log; face = new Point(0,-1);
                        if (pause >= 6) records = age+94;
                        break;
                    case Place.Slate:
                        Doing = Duty.Tally; face = new Point(0,-1);
                        break;
                    case Place.PortMess:
                    case Place.StarboardMess:
                        Doing = Duty.Mess; face = new Point(goal == Place.PortMess ? 1 : -1,0);
                        if (pause >= 19) meal = (byte)(clock >= Rules.Day*.54f ? 2 : 1);
                        break;
                    case Place.Port:
                    case Place.Starboard:
                        Doing = Duty.OffWatch; face = new Point(goal == Place.Port ? -1 : 1,0);
                        break;
                    default:
                        Doing = OnFall(boat) ? Duty.Brake : Duty.StandBy;
                        face = new Point(-1,0);
                        break;
                }
            }
            resting = Doing == Duty.OffWatch || Doing == Duty.Mess ? pause : 0;
            float turn = Atan2(Sin(face.Yaw-yaw),Cos(face.Yaw-yaw));
            yaw += Rules.Clamp(turn,-3.0f*dt,3.0f*dt);
            Point at = harbor.Ship+here;
            var boots = FootSupport.Ship(harbor,at,Feet(here));
            var input = new BodyInput(at,boots.Y,yaw,speed,boots,boots);
            AtBrake = false;
            if (glance > 0 && !witnessed)
            {
                input.Gaze = harbor.Cradle-at;
                input.Pitch = Atan2(Harbor.Lip+.07f-1.596f,input.Gaze.Length);
            }
            if (!arrived || Abs(turn) > .24f) return input;
            switch (Doing)
            {
                case Duty.StandBy:
                    // The unloaded bar sits on its pawl. Follow the
                    // returning boat before taking the strain.
                    input.Gaze = boat.Center-at;
                    input.Pitch = Atan2(boat.Sole-Harbor.Deck-1.57f,input.Gaze.Length);
                    break;
                case Duty.Brake:
                    AtBrake = true;
                    var lever = boat.Fit(harbor,Tender.Gear.BrakeBar);
                    Point across = new Point(0,.213f);
                    input.Handles = new Handholds(BodyMotion.XYZ(lever.At-across,lever.Y),
                        BodyMotion.XYZ(lever.At+across,lever.Y));
                    input.Gaze = boat.Center-at;
                    input.Pitch = -.236f;
                    break;
                case Duty.Lookout:
                    input.Gaze = Point.Forward(yaw+.713f*Sin(pause*.971f));
                    input.Pitch = -.096f+.031f*Cos(pause*1.714f);
                    break;
                case Duty.Stores:
                    // Check both vertical lashings on the fourth case.
                    // One hand holds the standing part, one follows it.
                    float side = CaseSize*.937f;
                    var rope = harbor.Ship+new Point(Bins.Center.X+side*.51f+.027f,CaseZ);
                    var offset = new Point(0,side*.289f);
                    float lift = Harbor.Deck+Bins.Bottom+CaseSize+side*.5f;
                    input.Handles = new Handholds(BodyMotion.XYZ(rope-offset,lift+.083f),
                        BodyMotion.XYZ(rope+offset,lift+.139f*Sin(2.57f*pause)));
                    input.Gaze = rope+offset-at;
                    input.Pitch = -.56f;
                    break;
                case Duty.Log:
                    // Hold the sheet with the right and trace the
                    // actual length of the pier from heel to toe.
                    var berth = harbor.Landing+(harbor.Toe-harbor.Landing)*(.5f-.5f*Cos(1.8f*pause));
                    var finger = page.At+page.Plot(berth);
                    // Handholds refer to grip centres. With the watch's
                    // cupped fingers the pad of the middle finger
                    // is 16 mm to port and 15 mm aft, below the grip.
                    input.Handles = new Handholds(BodyMotion.XYZ(finger+new Point(.016f,.0145f),page.Y+.0645f),
                        BodyMotion.XYZ(page.At+new Point(-.228f,.192f),page.Y+.0606f));
                    input.Gaze = finger-at;
                    input.Pitch = -.76f;
                    break;
                case Duty.Tally:
                    var slate = page.Receipt;
                    float press = Rules.Ease((pause-1.1f)/.66f) - Rules.Ease((pause-2.1f)/.49f);
                    input.Handles = new Handholds(
                        BodyMotion.XYZ(page.At+new Point(-.244f,.205f),page.Y+.061f),
                        BodyMotion.XYZ(slate+new Point(.027f,.024f),page.Y+PilotSheet.Slate+.040f+.069f*(1-press)));
                    input.Gaze = slate-at;
                    input.Pitch = -.81f;
                    if (pause >= 1.94f) Recorded = true;
                    break;
                case Duty.Mess:
                    BodyMotion.AtMess(ref input,harbor,true);
                    input.Pitch = -.324f+.118f*Sin(.617f*pause);
                    break;
                case Duty.OffWatch:
                    var witness = new Sailor { Position = at,Y = boots.Y,Life = Condition.Asleep };
                    input.Life = witness.Life;
                    input.RestAboard(harbor,witness);
                    break;
            }
            return input;
        }
    }
}
