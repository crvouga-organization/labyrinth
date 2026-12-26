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
        public const int Steps = 6;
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
        public static float Rise(float z) => Rules.Clamp((z-Toe)*Ramp, 0, Drop);
        public static Point Block(int end) => new Point(Offset, Station + end*Span);
        public const float Stringer = .104f, Capping = .653f;
        public const float Seat = .405f, Stern = -1.94f;

        // Physical boards in boat space. The two open sides are the
        // starboard boarding gap and the bow steps onto the landing.
        public static readonly IReadOnlyList<ShipLayout.Piece> Boards = Array.AsReadOnly(new[]
        {
            new ShipLayout.Piece(ShipLayout.Part.Deck, -HalfBeam, HalfBeam, Stern, Toe, -Depth, 0),
            new ShipLayout.Piece(ShipLayout.Part.Deck, -.855f, .855f, -HalfLength, Stern, -Depth, 0),
            new ShipLayout.Piece(ShipLayout.Part.Deck, -Landing, Landing, Head, HalfLength, Drop-Stringer, Drop),
            new ShipLayout.Piece(ShipLayout.Part.Rail, -HalfBeam, -HalfBeam+.094f, Stern, Toe, 0, Capping),
            new ShipLayout.Piece(ShipLayout.Part.Rail, HalfBeam-.094f, HalfBeam, Stern, -Gap, 0, Capping),
            new ShipLayout.Piece(ShipLayout.Part.Rail, HalfBeam-.094f, HalfBeam, Gap, Toe, 0, Capping),
            new ShipLayout.Piece(ShipLayout.Part.Locker, -.948f, .948f, -2.72f, Stern, 0, Seat),
            new ShipLayout.Piece(ShipLayout.Part.Rail, -.764f, .764f, -HalfLength, -2.72f, 0, Capping),
            new ShipLayout.Piece(ShipLayout.Part.Locker, -1.147f, -.874f, -1.13f, .942f, 0, Seat)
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
            float length = to.Z-from.Z-after-3.8f;
            float u = Rules.Clamp((run-after)/length,0,1);
            float across = u*u*u*(10+u*(6*u-15));
            float tangent = -Offset * 30*u*u*(1-u)*(1-u)/length;
            Point center = way == 1 ? to : from + new Point(-Offset*across,run);
            return new BoatPose(center, Harbor.Deck-Drop*paid, Atan(tangent), paid, parted, gathered, true);
        }
    }

    // A single observation supplies contact, camera, gear, wake and sound.
    // Paid, Released and Gathered are independent fractions in [0,1].
    public readonly struct BoatPose
    {
        public readonly Point Center, Forward;
        public readonly float Sole, Yaw, Paid, Released, Gathered;
        public readonly bool Davits;
        public BoatPose(Point center, float sole, float yaw = 0, float paid = 0, float released = 0,
                        float gathered = 0, bool davits = false)
        {
            Center = center; Sole = sole; Yaw = yaw; Paid = paid;
            Released = released; Gathered = gathered; Davits = davits;
            Forward = yaw == 0 ? new Point(0,1) : Point.Forward(yaw);
        }

        public Point World(Point local) => Center + Forward.Right*local.X + Forward*local.Z;
        public Point Local(Point world)
        {
            Point d = world-Center;
            return Yaw == 0 ? d : new Point(d.Dot(Forward.Right), d.Dot(Forward));
        }

        public Point DriftTo(in BoatPose next, Point world) =>
            Yaw == 0 && next.Yaw == 0 ? next.Center-Center : next.World(Local(world))-world;
        public float Floor(Point world) => Sole + (Davits ? Tender.Rise(Local(world).Z) : 0);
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
