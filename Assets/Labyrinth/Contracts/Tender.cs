using System;
using System.Collections.Generic;
using static System.MathF;

namespace Labyrinth.Contracts
{
    // The ship's boat in metres from its own sole. Forward is +Z, so
    // the starboard opening comes against the port side of the schooner.
    public static partial class Tender
    {
        public const float HalfLength = 2.88f, HalfBeam = 1.04f, Depth = .27f;
        public const float Offset = -4.46f, Station = .64f;
        public const float Gap = .84f, Foot = -3.01f;
        public const float Drop = .91f;
        // Highest permitted bed, including clearance for the loaded hull.
        public const float MaxBed = Harbor.Deck - Drop - Depth - .56f;
        public const float Toe = 1.106f, Head = 2.639f, Landing = .578f;
        // The after purchase must clear the rowing pins. The forward
        // purchase bears on the solid stem, beyond the travelling brow.
        public const float SternEye = -2.016f, BowEye = Head+.108f;
        public static float Eye(int end) => end > 0 ? BowEye : SternEye;
        public const float Ramp = Drop / (Head - Toe);
        public static readonly float BrowLength = Sqrt((Head-Toe)*(Head-Toe)+Drop*Drop);
        public const float Hinge = 1.018f, HingeY = -.037f, Gate = .448f, GateThickness = .036f;
        public const float YokeHalf = .726f, YokeDepth = .106f, YokeDrop = .175f;
        public const float Haul = 3.8f;
        public const float DrumRadius = .135f;
        public const int Purchase = 4;
        public static readonly Point Brake = new Point(Foot+.093f,Station+SternEye);
        public const float BrakePivot = .941f, HandleRise = .354f, HandleHalf = .287f;
        public const int Lower = 3 * Rules.Hz, Released = Lower + Rules.Hz / 2;
        public const int Clear = Released + 39, Passage = 30 * Rules.Hz;
        public const float Strand = 3.58f, Ring = 1.18f, Gather = 1.43f;
        public static readonly Point FallLine = new Point(Offset, Station);
        public static readonly Point Bell = new Point(-2.87f, -.40f);
        public static float Sheer(float z) => .177f*Rules.Ease((-z-.925f)/1.955f) +
            .451f*Rules.Ease((z-.818f)/2.062f);
        public static float Beam(float z)
        {
            if (z < -.892f) return HalfBeam - .619f * Rules.Ease((-z-.892f)/(HalfLength-.892f));
            return HalfBeam - (HalfBeam-Landing)*Rules.Ease((z-Toe)/(Head-Toe));
        }
        public static Point Block(int end) => new Point(Offset, Station + Eye(end));
        public const float Stringer = .085f, Capping = .482f;
        public const float Seat = .387f, Stern = -1.176f;

        // These fittings articulate independently of the boat. Bounds
        // are measured in each fitting's own axes. Angles are radians.
        public enum Gear : byte
        {
            Fixed, Brow, GateBoard, UpperGate, PortLoom, PortBlade, StarboardLoom, StarboardBlade, BrakeBar, BowYoke, SternYoke
        }
        public readonly struct Contact
        {
            public readonly Point At, Half;
            public readonly float Y, Height, Yaw, Pitch, Roll;
            public Contact(Point at, float y, Point half, float height, float yaw = 0, float pitch = 0, float roll = 0)
            {
                At = at; Y = y; Half = half; Height = height; Yaw = yaw; Pitch = pitch; Roll = roll;
            }
        }

        // Physical boards in boat space. The two open sides are the
        // starboard boarding gap and the bow steps onto the landing.
        public static readonly IReadOnlyList<ShipLayout.Piece> Boards = Array.AsReadOnly(new[]
        {
            new ShipLayout.Piece(ShipLayout.Part.Deck, -HalfBeam, HalfBeam, Stern, Toe, -Depth, 0),
            new ShipLayout.Piece(ShipLayout.Part.Deck, -.66f, .66f, -HalfLength, Stern, -Depth, 0),
            new ShipLayout.Piece(ShipLayout.Part.Deck, -Landing, Landing, Head, HalfLength, 0, Drop),
            new ShipLayout.Piece(ShipLayout.Part.Rail, -HalfBeam, -HalfBeam+.073f, Stern, Toe, 0, Capping),
            new ShipLayout.Piece(ShipLayout.Part.Rail, HalfBeam-.073f, HalfBeam, Stern, -Gap, 0, Capping),
            new ShipLayout.Piece(ShipLayout.Part.Rail, HalfBeam-.073f, HalfBeam, Gap, Toe, 0, Capping),
            new ShipLayout.Piece(ShipLayout.Part.Locker, -.911f, .911f, -1.702f, Stern, 0, Seat),
            new ShipLayout.Piece(ShipLayout.Part.Locker, -.344f, .344f, -1.882f, -1.212f, Seat, 1.48f),
            new ShipLayout.Piece(ShipLayout.Part.Rail, -.611f, .611f, -HalfLength, -2.507f, 0, .648f),
            new ShipLayout.Piece(ShipLayout.Part.Locker, -.946f, -Landing, Toe, 1.775f, 0, Seat),
            new ShipLayout.Piece(ShipLayout.Part.Locker, Landing, .946f, Toe, 1.775f, 0, Seat),
            new ShipLayout.Piece(ShipLayout.Part.Rail, -.725f, -Landing, 1.775f, Head, 0, .536f),
            new ShipLayout.Piece(ShipLayout.Part.Rail, Landing, .725f, 1.775f, Head, 0, .536f)
        });

        // Complete the turn before the stem meets the jetty. A quintic
        // lateral sweep keeps both heading and turn rate continuous at the
        // ends. The stern must first pass the tip of the schooner's bow.
        internal static BoatPose Fit(Harbor harbor, float phase)
        {
            float t = Min(phase, 2*Passage-phase);
            float paid = Rules.Ease(t / Lower);
            float parted = Rules.Ease((t-Lower)/(Released-Lower));
            float gathered = Rules.Ease((t-Released)/(Clear-Released));
            float way = Course(t);
            float offing = PushOff * Rules.Ease((t-Clear)/(UnderWay-Clear-9));
            Point from = harbor.Ship + FallLine, to = harbor.Berth;
            float run = (to.Z-from.Z)*way;
            const float after = Harbor.ShipHalfLength + HalfLength + 1f - Station;
            float length = to.Z-from.Z-after-Haul;
            float u = Rules.Clamp((run-after)/length,0,1);
            float across = u*u*u*(10+u*(6*u-15));
            float tangent = (offing-Offset) * 30*u*u*(1-u)*(1-u)/length;
            Point center = way == 1 ? to : from + new Point((offing-Offset)*across-offing,run);
            // The pinned head runs up its two guides. The free heel
            // rolls forward by 25 cm as the brow comes up to the pier.
            float level = Drop*Rules.Ease((Haul-(to.Z-center.Z))/Haul);
            return new BoatPose(center, Harbor.Deck-Drop*paid, Atan(tangent), paid, parted, gathered, true,level,phase,offing);
        }
    }

    // A single observation supplies contact, camera, gear, wake and sound.
    // Paid, Released and Gathered are independent fractions in [0,1].
    public readonly struct BoatPose
    {
        public readonly Point Center, Forward;
        public readonly float Sole, Yaw, Paid, Released, Gathered, HeadY, Heel, Slope, Tick, Offing;
        public readonly bool Davits;
        public BoatPose(Point center, float sole, float yaw = 0, float paid = 0, float released = 0,
                        float gathered = 0, bool davits = false, float headY = 0, float tick = 0, float offing = 0)
        {
            Center = center; Sole = sole; Yaw = yaw; Paid = paid;
            Released = released; Gathered = gathered; Davits = davits;
            Forward = yaw == 0 ? new Point(0,1) : Point.Forward(yaw);
            HeadY = headY; Tick = tick; Offing = offing;
            float reach = MathF.Sqrt(Tender.BrowLength*Tender.BrowLength-headY*headY);
            Heel = Tender.Head-reach;
            Slope = headY/reach;
        }

        public Point World(Point local) => Center + Forward.Right*local.X + Forward*local.Z;
        public Point Local(Point world)
        {
            Point d = world-Center;
            return Yaw == 0 ? d : new Point(d.Dot(Forward.Right), d.Dot(Forward));
        }

        public Point DriftTo(in BoatPose next, Point world) =>
            Yaw == 0 && next.Yaw == 0 ? next.Center-Center : next.World(Local(world))-world;
        public float Rise(float z) => z >= Tender.Head ? Tender.Drop : MathF.Max(0,(z-Heel)*Slope);
        public float Floor(Point world) => Sole + (Davits ? Rise(Local(world).Z) : 0);
        public float BrowAngle => -MathF.Atan(Slope);
        // The load comes back onto the pawl at either stop. Lift the
        // brake against the first turn, then let the pull die away.
        public float BrakeAngle
        {
            get
            {
                float t = MathF.Min(Tick,2*Tender.Passage-Tick);
                float lower = Rules.Ease(t/11)*Rules.Ease((Tender.Lower-t)/11);
                float gather = Rules.Ease((t-Tender.Released)/8)*Rules.Ease((Tender.Clear-t)/8);
                return -.411f-.485f*(lower+gather);
            }
        }
        public float GateAngle => -.5f*MathF.PI*Shut;
        public float UpperAngle => -MathF.PI-GateAngle;
        public float JointX => Tender.Hinge-.5f*Tender.Gate*MathF.Cos(GateAngle);
        public float JointY => Tender.HingeY-.5f*Tender.Gate*MathF.Sin(GateAngle)+.044f*MathF.Cos(GateAngle);
        public Tender.Contact Fit(Harbor harbor, Tender.Gear gear)
        {
            switch (gear)
            {
                case Tender.Gear.Brow:
                    float depth = Tender.Stringer*.5f;
                    var middle = new Point(0, (Tender.Head+Heel)*.5f-depth*MathF.Sin(BrowAngle));
                    return new Tender.Contact(World(middle),Sole+HeadY*.5f-depth*MathF.Cos(BrowAngle),
                        new Point(Tender.Landing-.032f,Tender.BrowLength*.5f),Tender.Stringer,Yaw,BrowAngle);
                case Tender.Gear.GateBoard:
                case Tender.Gear.UpperGate:
                    bool upper = gear == Tender.Gear.UpperGate;
                    float turn = upper ? UpperAngle : GateAngle;
                    float x = (upper ? JointX : Tender.Hinge)-Tender.Gate*.25f*MathF.Cos(turn);
                    float y = (upper ? JointY : Tender.HingeY)-Tender.Gate*.25f*MathF.Sin(turn);
                    return new Tender.Contact(World(new Point(x,0)),Sole+y,
                        new Point(Tender.Gate*.25f,Tender.Gap),Tender.GateThickness,Yaw,0,turn);
                case Tender.Gear.PortLoom:
                case Tender.Gear.PortBlade:
                case Tender.Gear.StarboardLoom:
                case Tender.Gear.StarboardBlade:
                    bool port = gear == Tender.Gear.PortLoom || gear == Tender.Gear.PortBlade;
                    bool blade = gear == Tender.Gear.PortBlade || gear == Tender.Gear.StarboardBlade;
                    var oar = Tender.Oar(this,port ? -1 : 1);
                    // A rigid spoon and a slim loom, both fixed at the pin.
                    // Keep the milled lip and the leather button inside the
                    // working clearance, even as the blade turns flat.
                    float tip = blade ? Tender.Outboard : Tender.Outboard-Tender.BladeLength;
                    float heel = blade ? tip-Tender.BladeLength : -Tender.Inboard-Tender.GripEnd;
                    float ratio = (tip+heel)*.5f/Tender.Outboard;
                    Point at = oar.Pin+(oar.Blade-oar.Pin)*ratio;
                    float level = oar.PinY+(oar.BladeY-oar.PinY)*ratio;
                    return new Tender.Contact(World(at),Sole+level,
                        new Point(blade ? Tender.SpoonEdge*.5f : Tender.SleeveRadius,(tip-heel)*.5f),
                        blade ? Tender.SpoonWidth : Tender.SleeveRadius*2,Yaw+oar.Yaw,oar.Pitch,
                        blade ? oar.Roll : 0);
                case Tender.Gear.BrakeBar:
                    float angle = BrakeAngle;
                    var lever = Tender.Brake-new Point(MathF.Sin(angle)*Tender.HandleRise,0);
                    return new Tender.Contact(harbor.Ship+lever,
                        Harbor.Deck+Tender.BrakePivot+MathF.Cos(angle)*Tender.HandleRise,
                        new Point(.027f,Tender.HandleHalf),.054f,roll:angle);
                case Tender.Gear.BowYoke:
                case Tender.Gear.SternYoke:
                    return new Tender.Contact(harbor.Ship+Tender.Block(gear == Tender.Gear.BowYoke ? 1 : -1),
                        RingY-.068f,new Point(Tender.YokeHalf,Tender.YokeDepth*.5f),Tender.YokeDrop);
                default: throw new ArgumentOutOfRangeException(nameof(gear));
            }
        }
        public bool Dry(Point world, float y) => Davits && y >= Sole - .12f && Contains(world);
        public float Shut => Rules.Ease(Paid/.194f);
        public float RingY => Sole + Tender.Ring + Gathered*(Tender.Gather + Tender.Drop);
        public bool Contains(Point world, float padX = 0, float padZ = 0)
        {
            Point p = Local(world);
            return Abs(p.Z) <= (Davits ? Tender.HalfLength : Harbor.BoatHalfLength) - padZ &&
                   Abs(p.X) <= (Davits ? Tender.Beam(p.Z) : Harbor.BoatHalfWidth) - padX;
        }
    }
}
