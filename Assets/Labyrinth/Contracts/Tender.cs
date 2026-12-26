using System;
using System.Collections.Generic;
using static System.MathF;

namespace Labyrinth.Contracts
{
    // The ship's boat in metres from its own sole. Forward is +Z, so
    // the starboard opening comes against the port side of the schooner.
    public static class Tender
    {
        public const float HalfLength = 3.15f, HalfBeam = 1.22f, Depth = .27f;
        public const float Offset = -4.64f, Station = .64f, Span = 2.19f;
        public const float Gap = .84f, Foot = -3.01f;
        public const float Drop = .91f;
        public const float Toe = 1.38f, Head = 2.93f, Landing = .64f;
        public const float Ramp = Drop / (Head - Toe);
        public static readonly float BrowLength = Sqrt((Head-Toe)*(Head-Toe)+Drop*Drop);
        public const float Hinge = 1.185f, HingeY = -.031f, Gate = .64f, GateThickness = .054f;
        public const float YokeHalf = .878f, YokeDepth = .106f, YokeDrop = .175f;
        public const float Haul = 3.8f;
        public const float ScrewPitch = .84f, DrumRadius = .135f, ShaftZ = -2.957f;
        public const int Purchase = 4;
        public const float Stock = -3.072f, Tiller = 1.296f, Grip = 1.231f, GripY = .807f;
        public static Point Handle(float helm) => new Point(0,Stock)+Point.Forward(helm)*Grip;
        public static bool Coxswain(Point q) => q.X > .24f && q.X < .548f &&
            q.Z > Stern+.258f && q.Z < Stern+.474f;
        public const int Lower = 3 * Rules.Hz, Released = Lower + Rules.Hz / 2;
        public const int Clear = Released + 39, Passage = 24 * Rules.Hz;
        public const float Strand = 3.58f, Ring = 1.18f, Gather = 1.43f;
        public static readonly Point FallLine = new Point(Offset, Station);
        public static readonly Point Bell = new Point(-2.87f, -.40f);
        public static float Beam(float z)
        {
            if (z < -1.56f) return HalfBeam - .47f * Rules.Ease((-z-1.56f)/(HalfLength-1.56f));
            return HalfBeam - (HalfBeam-Landing)*Rules.Ease((z-Toe)/(Head-Toe));
        }
        public static Point Block(int end) => new Point(Offset, Station + end*Span);
        public const float Stringer = .104f, Capping = .653f;
        public const float Seat = .405f, Stern = -1.94f;

        // These fittings articulate independently of the boat. Bounds
        // are measured in each fitting's own axes. Angles are radians.
        public enum Gear : byte { Fixed, Brow, GateBoard, BowYoke, SternYoke }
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
            new ShipLayout.Piece(ShipLayout.Part.Deck, -.855f, .855f, -HalfLength, Stern, -Depth, 0),
            new ShipLayout.Piece(ShipLayout.Part.Deck, -Landing, Landing, Head, HalfLength, 0, Drop),
            new ShipLayout.Piece(ShipLayout.Part.Rail, -HalfBeam, -HalfBeam+.094f, Stern, Toe, 0, Capping),
            new ShipLayout.Piece(ShipLayout.Part.Rail, HalfBeam-.094f, HalfBeam, Stern, -Gap, 0, Capping),
            new ShipLayout.Piece(ShipLayout.Part.Rail, HalfBeam-.094f, HalfBeam, Gap, Toe, 0, Capping),
            new ShipLayout.Piece(ShipLayout.Part.Locker, -.948f, .948f, -2.72f, Stern, 0, Seat),
            new ShipLayout.Piece(ShipLayout.Part.Rail, -.764f, .764f, -HalfLength, -2.72f, 0, Capping),
            new ShipLayout.Piece(ShipLayout.Part.Locker, -1.147f, -.874f, -1.13f, .942f, 0, Seat),
            new ShipLayout.Piece(ShipLayout.Part.Locker, -1.042f, -Landing, Toe, 2.398f, 0, Seat),
            new ShipLayout.Piece(ShipLayout.Part.Locker, Landing, 1.042f, Toe, 2.398f, 0, Seat),
            new ShipLayout.Piece(ShipLayout.Part.Rail, -.817f, -Landing, 2.398f, Head, 0, .724f),
            new ShipLayout.Piece(ShipLayout.Part.Rail, Landing, .817f, 2.398f, Head, 0, .724f)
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
            float way = Rules.Ease((t-Clear)/(Passage-Clear));
            Point from = harbor.Ship + FallLine, to = harbor.Berth;
            float run = (to.Z-from.Z)*way;
            const float after = Harbor.ShipHalfLength + HalfLength + 1f - Station;
            float length = to.Z-from.Z-after-Haul;
            float u = Rules.Clamp((run-after)/length,0,1);
            float across = u*u*u*(10+u*(6*u-15));
            float tangent = -Offset * 30*u*u*(1-u)*(1-u)/length;
            Point center = way == 1 ? to : from + new Point(-Offset*across,run);
            // The pinned head runs up its two guides. The free heel
            // rolls forward by 25 cm as the brow comes up to the pier.
            float level = Drop*Rules.Ease((Haul-(to.Z-center.Z))/(Haul-.42f));
            // The tangent controls the heading, its rate of change sets
            // the tiller over. The lead is centred on either straight.
            float helm = -1.57f*u*(1-u)*(1-2*u);
            return new BoatPose(center, Harbor.Deck-Drop*paid, Atan(tangent), paid, parted, gathered, true,level,helm);
        }
    }

    // A single observation supplies contact, camera, gear, wake and sound.
    // Paid, Released and Gathered are independent fractions in [0,1].
    public readonly struct BoatPose
    {
        public readonly Point Center, Forward;
        public readonly float Sole, Yaw, Paid, Released, Gathered, HeadY, Heel, Slope, Helm;
        public readonly bool Davits;
        public BoatPose(Point center, float sole, float yaw = 0, float paid = 0, float released = 0,
                        float gathered = 0, bool davits = false, float headY = 0, float helm = 0)
        {
            Center = center; Sole = sole; Yaw = yaw; Paid = paid;
            Released = released; Gathered = gathered; Davits = davits;
            Forward = yaw == 0 ? new Point(0,1) : Point.Forward(yaw);
            HeadY = headY; Helm = helm;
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
        public float GateAngle => -.5f*MathF.PI*Shut;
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
                    var across = new Point(Tender.Hinge-Tender.Gate*.5f*MathF.Cos(GateAngle),0);
                    return new Tender.Contact(World(across),Sole+Tender.HingeY-Tender.Gate*.5f*MathF.Sin(GateAngle),
                        new Point(Tender.Gate*.5f,Tender.Gap),Tender.GateThickness,Yaw,0,GateAngle);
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
