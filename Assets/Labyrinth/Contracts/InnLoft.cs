using System.Collections.Generic;
using static System.MathF;

namespace Labyrinth.Contracts
{
    // The innkeeper keeps the window bench downstairs. Visitors climb
    // beside the serving counter and turn behind the flue to reach the
    // sleeping gallery. Distances are in metres from the threshold.
    public readonly struct InnLoft
    {
        public const float Rise = 2.48f, Run = 3.86f, Width = 1.31f;
        public const int Steps = 14;
        public const float Tread = Run / Steps, Riser = Rise / Steps;
        public const float Toe = 1.186f, Head = Toe + Run, Deck = .178f, Guard = .984f;
        public const float Edge = .175f, Stringer = .105f, Rail = .095f;
        public const float FootRail = .138f, Cap = .11f, Spindle = .084f;
        public const float Inner = 3.12f, Return = .60f;
        public readonly Point Door, Across, Inward;
        public readonly float Half, Depth, Floor, Tie;
        const float BedOffset = .55f, BedPitch = 1.13f;
        public readonly int Berths;
        public bool Built => Berths > 0;
        public float Level => Floor + Rise;
        public float EdgeX => Half - Edge;
        public float StairX => EdgeX - Width;
        public float LandingX => EdgeX - Width * .5f;
        public float Back => Depth - Edge;
        public float Passage => Depth - 1.67f;
        public float Overlook => Depth * .51f;
        public Point Foot => At(LandingX, Toe);
        public Point Turn => At(StairX - .81f, Toe - .57f);
        public Point Apron => At(LandingX, Toe - .57f);
        public Point Landing => At(LandingX, Head + .51f);
        public Point Bend => At(LandingX, (Back + Passage) * .5f);
        public Point Aisle => At(-.48f, (Back + Passage) * .5f);
        public Point View => At(-.48f, Overlook + .62f);

        public static float Plate(float height, float span) =>
            Rules.Clamp(Max(3.91f, height - .48f * span), 2.61f, height - .43f);

        internal InnLoft(in Residence h, Block wall, Point side, float half, float depth)
        {
            this = default;
            if (h.Work != Trade.Inn || half < 5.12f || depth < 8.24f || side.Squared < .99f ||
                Plate(wall.Top - h.Sill, Min(half, depth * .5f)) + h.Sill < h.Floor + Rise + 2.21f) return;
            Door = h.Door;
            Across = -side;
            Inward = -h.Outward;
            Half = half;
            Depth = depth;
            Floor = h.Floor;
            Tie = Plate(wall.Top - h.Sill, Min(half, depth * .5f)) + h.Sill;
            Berths = h.Income > h.Residents ? 3 : 2;
        }

        public Point At(float x, float z) => Door + Across * x + Inward * z;
        Block Span(float left, float far, float front, float rear, float top)
        {
            Point half = Across * ((far - left) * .5f) + Inward * ((rear - front) * .5f);
            return new Block(At((left + far) * .5f, (front + rear) * .5f), new Point(Abs(half.X), Abs(half.Z)), top);
        }

        public Block Flight => Span(StairX - Stringer, EdgeX, Toe, Head, Level);
        public Block Stair => Span(StairX, EdgeX, Toe, Head, Level);
        public Block EndWall => Span(StairX, EdgeX, Head - .087f, Head, Level - .41f);
        public Block LandingDeck => Span(Inner, EdgeX, Head, Passage, Level);
        public Block Walkway => Span(Return, EdgeX, Passage, Back, Level);
        public Block Gallery => Span(-EdgeX, Return, Overlook, Back, Level);
        public Block Berth(int i)
        {
            float z = Overlook + BedOffset + i * BedPitch;
            return Span(-EdgeX + .213f, -EdgeX + .213f + Interior.MatLength, z, z + Interior.MatWidth,
                        Level + .07f);
        }

        // A landlord who cannot afford the third pallet keeps linen
        // and a wash set in that same bay. Bound the breakable vessels
        // separately so that a ray above the lid clears the empty end.
        public Block LinenChest
        {
            get
            {
                if (Berths != 2) return default;
                float z = Overlook + BedOffset + BedPitch * 2 + Interior.MatWidth * .5f;
                return Span(-EdgeX + .281f, -EdgeX + 1.774f, z - .306f, z + .306f, Level + .566f);
            }
        }
        public Block Ewer
        {
            get
            {
                Block chest = LinenChest;
                return Berths == 2 ? new Block(chest.Center - Across * .469f, new Point(.131f, .131f), chest.Top + .381f) : default;
            }
        }
        public Block Basin
        {
            get
            {
                Block chest = LinenChest;
                return Berths == 2 ? new Block(chest.Center - Across * .091f, new Point(.19f, .19f), chest.Top + .128f) : default;
            }
        }

        // Roll the strip of rushes along the open ends of the beds,
        // short of the adjoining passage. It grows with the rooming list.
        public Block Runner
        {
            get
            {
                float x = -EdgeX + .213f + Interior.MatLength + .048f;
                float z = Overlook + BedOffset;
                return Span(x, x + .80f, z - .068f, z + BedPitch * (Berths - 1) + Interior.MatWidth + .068f,
                            Level + Interior.Weave);
            }
        }

        // The partitions screen faces without closing the foot of a
        // bed or the central passage. They grow with the number of beds.
        public Block Divider(int i)
        {
            float z = Overlook + BedOffset - (BedPitch - Interior.MatWidth) * .5f + i * BedPitch;
            return Span(-EdgeX + .198f, -EdgeX + 1.41f, z - .031f, z + .031f, Level + 1.07f);
        }

        public Block Headboard
        {
            get
            {
                float z = Overlook + BedOffset - (BedPitch - Interior.MatWidth) * .5f;
                return Span(-EdgeX + .116f, -EdgeX + .198f, z - .031f,
                            z + Berths * BedPitch + .031f, Level + .77f);
            }
        }

        public IEnumerable<Block> Boards()
        {
            yield return LandingDeck;
            yield return Walkway;
            yield return Gallery;
            for (int i = 0; i < Berths; i++) yield return Berth(i);
        }

        public IEnumerable<Block> Rails()
        {
            yield return Span(-EdgeX, Return, Overlook, Overlook + Rail, Level + Guard);
            yield return Span(Return - Rail, Return, Overlook + Rail, Passage, Level + Guard);
            yield return Span(Return, Inner, Passage, Passage + Rail, Level + Guard);
            yield return Span(Inner, Inner + Rail, Head, Passage, Level + Guard);
            yield return Span(Inner + Rail, StairX, Head, Head + Rail, Level + Guard);
        }

        // Keep sight through the gallery open at a seated height.
        // Even the widest space between uprights is narrower than a body.
        public static int Gaps(Block rail) =>
            (int)Max(1, Ceiling((2 * Max(rail.Half.X, rail.Half.Z) - Spindle) / .34f));

        public Block Upright(Block rail, int i)
        {
            float extent = Max(rail.Half.X, rail.Half.Z) - Spindle * .5f;
            bool alongX = rail.Half.X > rail.Half.Z;
            Point axis = alongX ? new Point(1, 0) : new Point(0, 1);
            Point at = rail.Center + axis * ((2f * i / Gaps(rail) - 1) * extent);
            return new Block(at, new Point(Spindle, Spindle) * .5f, Level + Guard - Cap);
        }

        public Block Hanger(bool end)
        {
            float x = end ? Return - .063f : (Return - EdgeX) * .5f;
            return new Block(At(x, Overlook + .053f), new Point(.06f, .06f), Tie - .085f);
        }

        // The closed stringer and cupboards below the stairs meet the
        // ground. Only the tread tops use a continuous walking slope.
        public IEnumerable<Block> Cheek()
        {
            for (int i = 0; i < Steps; i += 2)
                yield return Span(StairX - Stringer, StairX, Toe + i * Tread, Toe + (i + 2) * Tread,
                                  Floor + Guard + (i + 1) * Riser);
        }

        public Block Step(int i) => Span(StairX, EdgeX, Toe + i * Tread, Toe + (i + 1) * Tread,
                                         Floor + Riser * (i + 1));

        public bool OnStair(Point p) => Stair.Contains(p, Interior.SupportTolerance);

        public bool OnDeck(Point p)
        {
            const float pad = Interior.SupportTolerance;
            return Walkway.Contains(p, pad) || LandingDeck.Contains(p, pad) || Gallery.Contains(p, pad);
        }

        public float Bearing(Point at, float feet)
        {
            if (OnStair(at)) return Floor + Rules.Clamp((at - Foot).Dot(Inward) / Run, 0, 1) * Rise;
            if (feet < Level - .22f || !OnDeck(at)) return float.NegativeInfinity;
            for (int i = 0; i < Berths; i++)
                if (Berth(i).Contains(at, Interior.SupportTolerance)) return Berth(i).Top;
            return Level;
        }

        public bool Screens(Point a, float y, Point b, float end)
        {
            if (Max(y, end) < Level - Deck || Min(y, end) > Level) return false;
            float bottom = Level - Deck;
            bool Cross(Block board) => new MillPart(board, bottom).Crosses(a, y, b, end, 0, 0);
            return Cross(LandingDeck) || Cross(Walkway) || Cross(Gallery);
        }
    }
}
