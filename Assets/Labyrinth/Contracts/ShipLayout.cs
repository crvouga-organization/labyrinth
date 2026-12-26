using System;
using System.Collections.Generic;

namespace Labyrinth.Contracts
{
    // In metres from the middle of the main deck. +Z faces the launch,
    // +X is starboard. Only the berth translates when the island changes.
    public static class ShipLayout
    {
        public const float Draught = 1.8f;
        // Issued charts guaranteed 1.60 m. Fit a shoal keel just below
        // the same hold floor there, keeping the original berth and seats.
        public static float Keel(Harbor harbor) =>
            Harbor.Sea - (harbor.Bays == Harbor.IssuedBays ? 1.58f : Draught);
        public const float Drop = 2.22f, DeckThickness = .14f;
        public const float Floor = Harbor.Deck - Drop;
        public const float HalfDeck = 3.25f, HalfHold = 2.24f;
        public const float Aft = -7.45f, Fore = 6.15f;
        public const float WingAft = -5.32f, WingFore = 1.37f, Wing = 2.68f;

        // Cut on plank seams. The bottom landing continues under the
        // transverse header, with room to step off before turning inboard.
        public const float Inner = 1.085f, Outer = 2.605f, Mid = (Inner + Outer) * .5f;
        public const float Head = 1.08f, Run = 4.2f, Toe = Head - Run, End = Toe - .44f;
        public const int Steps = 14;
        public const float Rise = Drop / Steps, Tread = Run / Steps, Grade = Drop / Run;
        public const float Ceiling = 2.32f, CabinAft = -10.01f, CabinFore = -6.29f, CabinSide = 1.98f;
        public const float JambL = -1.39f, JambR = .03f, Lintel = 2.13f;
        public const float Transom = -9.95f, Sill = 1.01f, Mullion = 1.99f, Window = 1.52f;
        public const float Bulkhead = 1.33f, PassageL = -1.65f, PassageR = -.10f;
        public static readonly Point Foremast = new Point(0, .85f), Mainmast = new Point(0, -4.65f);
        public static readonly Point Trophies = new Point(-2.46f, 3.35f);
        public const float StoresX = -2.317f, StoresAft = -3.687f, StoresFore = -2.041f;

        public static bool InHatch(Point q) => q.X >= Inner && q.X <= Outer && q.Z >= End && q.Z <= Head;

        public static bool InHold(Point q) =>
            q.Z >= Aft && q.Z <= Fore && q.X >= -HalfHold &&
            q.X <= (q.Z >= WingAft && q.Z <= WingFore ? Wing : HalfHold);

        public static bool InCabin(Point q) =>
            MathF.Abs(q.X) <= CabinSide && q.Z >= CabinAft && q.Z <= CabinFore;

        // The tops of the nosings form one uninterrupted pitch for a
        // capsule. Keep the lifted main deck and the sole below distinct.
        public static float Bearing(Point q, float feet)
        {
            if (InHatch(q)) return Harbor.Deck - Rules.Clamp((Head - q.Z) * Grade, 0, Drop);
            return feet < Harbor.Deck - .6f && InHold(q) ? Floor : Harbor.Deck;
        }

        public static bool Inside(Point q, float y) => InHold(q) && y >= Floor - .2f && y < Harbor.Deck;

        public enum Part : byte
        {
            Deck, Sole, Rail, Coaming, Mast, Gallery, Lashings, Wheel, Bulkhead, Lining,
            Cabin, Roof, Cot, Desk, Locker, Bunks, Mess, Cargo, Windlass, Cathead, Bench
        }

        // Heights here are offsets from the upper deck. Keep the actual
        // lower and upper faces, including the empty space below a header.
        public readonly struct Piece
        {
            public readonly Part Kind;
            public readonly Point Center, Half;
            public readonly float Bottom, Top;
            public Piece(Part kind, float left, float right, float aft, float fore, float bottom, float top)
            {
                Kind = kind;
                Center = new Point((left + right) * .5f, (aft + fore) * .5f);
                Half = new Point((right - left) * .5f, (fore - aft) * .5f);
                Bottom = bottom;
                Top = top;
            }
        }

        // The brake and bitts leave a clear working side aft. The
        // starboard cathead keeps the spare anchor away from the launch.
        public static readonly Piece Windlass = new Piece(Part.Windlass,-1.324f,1.324f,9.079f,9.799f,0,1.125f);
        public static readonly Piece Cathead = new Piece(Part.Cathead,2.082f,2.964f,7.223f,7.429f,0,1.315f);
        public static readonly Piece Mess = new Piece(Part.Mess,-.84f,.84f,5.10f,5.98f,-Drop,-Drop+.76f);
        public const float SeatY = .413f, SeatX = 1.839f, BenchHalf = .206f;
        public static Piece SeaChest(int side) => new Piece(Part.Bench, SeatX*side-BenchHalf,SeatX*side+BenchHalf,
            Mess.Center.Z-.414f,Mess.Center.Z+.414f,-Drop,-Drop+SeatY);
        public static Point MessPlace(int side) => new Point((SeatX-BenchHalf+Mess.Half.X)*.5f*side,Mess.Center.Z);

        public static readonly IReadOnlyList<Piece> Pieces = Array.AsReadOnly(Build(false));
        static readonly IReadOnlyList<Piece> PortGate = Array.AsReadOnly(Build(true));
        public static IReadOnlyList<Piece> Aboard(Harbor harbor) => harbor.Davits ? PortGate : Pieces;

        static Piece[] Build(bool davits)
        {
            const float stern = -Harbor.ShipHalfLength, bow = Harbor.ShipHalfLength;
            const float wall = .12f;
            var list = new List<Piece>();
            void Fit(Part kind, float x0, float x1, float z0, float z1, float y0, float y1) =>
                list.Add(new Piece(kind, x0, x1, z0, z1, y0, y1));

            Fit(Part.Deck, -HalfDeck, HalfDeck, stern, End, -DeckThickness, 0);
            Fit(Part.Deck, -HalfDeck, Inner, End, Head, -DeckThickness, 0);
            Fit(Part.Deck, Outer, HalfDeck, End, Head, -DeckThickness, 0);
            Fit(Part.Deck, -HalfDeck, HalfDeck, Head, bow, -DeckThickness, 0);
            Fit(Part.Sole, -HalfHold, HalfHold, Aft, Fore, -Drop - .08f, -Drop);
            Fit(Part.Sole, HalfHold, Wing, WingAft, WingFore, -Drop - .08f, -Drop);
            Fit(Part.Coaming, Inner - .075f, Inner, End, Head, -Drop, .91f);
            Fit(Part.Coaming, Outer, Outer + .075f, End, Head, -Drop, .91f);
            Fit(Part.Coaming, Inner - .075f, Outer + .075f, End - .08f, End, 0, .91f);

            // The wing lets the stair open into the cargo room without
            // surrendering the aisle between the masts and the port bins.
            Fit(Part.Lining, -HalfHold, HalfHold, Aft, Aft + .07f, -Drop, -DeckThickness);
            Fit(Part.Lining, -HalfHold, HalfHold, Fore - .07f, Fore, -Drop, -DeckThickness);
            Fit(Part.Lining, -HalfHold, -HalfHold + .07f, Aft, Fore, -Drop, -DeckThickness);
            Fit(Part.Lining, HalfHold - .07f, HalfHold, Aft, WingAft, -Drop, -DeckThickness);
            Fit(Part.Lining, HalfHold - .07f, HalfHold, WingFore, Fore, -Drop, -DeckThickness);
            Fit(Part.Lining, Wing - .07f, Wing, WingAft, WingFore, -Drop, -DeckThickness);
            Fit(Part.Lining, HalfHold - .07f, Wing, WingAft, WingAft + .07f, -Drop, -DeckThickness);
            Fit(Part.Lining, HalfHold - .07f, Wing, WingFore - .07f, WingFore, -Drop, -DeckThickness);
            Fit(Part.Bulkhead, -HalfHold, PassageL, Bulkhead - .04f, Bulkhead + .04f, -Drop, -DeckThickness);
            Fit(Part.Bulkhead, PassageR, HalfHold, Bulkhead - .04f, Bulkhead + .04f, -Drop, -DeckThickness);

            void Mast(Point p, float radius, float height) =>
                Fit(Part.Mast, p.X - radius, p.X + radius, p.Z - radius, p.Z + radius, -Drop, height);
            Mast(Foremast, .25f, 11.95f);
            Mast(Mainmast, .29f, 14.15f);
            Fit(Part.Gallery, Trophies.X - .37f, Trophies.X + .37f, Trophies.Z - 1.94f, Trophies.Z + 1.94f, 0, 1.56f);
            if (davits)
                Fit(Part.Lashings,StoresX-.46f,StoresX+.46f,StoresAft,StoresFore,0,.953f);
            else Fit(Part.Lashings, -2.85f, -1.77f, -3.57f, -.13f, 0, 1.23f);
            Fit(Part.Wheel, .70f, 1.96f, -5.36f, -4.81f, 0, 1.53f);

            // A clear opening to port of the mainmast. The glazed stern
            // lights are a real recess between the sill and the head.
            Fit(Part.Cabin, -CabinSide, -CabinSide + wall, CabinAft, CabinFore, 0, Ceiling);
            Fit(Part.Cabin, CabinSide - wall, CabinSide, CabinAft, CabinFore, 0, Ceiling);
            Fit(Part.Cabin, -CabinSide + wall, JambL, CabinFore - wall, CabinFore, 0, Ceiling);
            Fit(Part.Cabin, JambR, CabinSide - wall, CabinFore - wall, CabinFore, 0, Ceiling);
            Fit(Part.Cabin, JambL, JambR, CabinFore - wall, CabinFore, Lintel, Ceiling);
            Fit(Part.Cabin, -CabinSide + wall, CabinSide - wall, CabinAft, CabinAft + wall, 0, Sill);
            Fit(Part.Cabin, -CabinSide + wall, CabinSide - wall, CabinAft, CabinAft + wall, Mullion, Ceiling);
            Fit(Part.Cabin, -CabinSide + wall, -Window, CabinAft, CabinAft + wall, Sill, Mullion);
            Fit(Part.Cabin, Window, CabinSide - wall, CabinAft, CabinAft + wall, Sill, Mullion);
            Fit(Part.Roof, -CabinSide, CabinSide, CabinAft, CabinFore, Ceiling, 2.68f);
            list.Add(ShipBerth.Cabin);
            Fit(Part.Desk, -.93f, 1.57f, -9.84f, -9.12f, 0, .87f);
            Fit(Part.Locker, -1.82f, -1.40f, -9.70f, -8.15f, 0, 1.68f);
            list.Add(ShipBerth.Port);
            list.Add(ShipBerth.Starboard);
            list.Add(Mess);
            list.Add(SeaChest(-1));
            list.Add(SeaChest(1));
            if (davits) { list.Add(Windlass); list.Add(Cathead); }
            Fit(Part.Cargo, -2.09f, -1.20f, -5.46f, -1.26f, -Drop, -Drop + 1.66f);
            Fit(Part.Cargo, -1.82f, 1.82f, -7.25f, -6.33f, -Drop, -Drop + 1.22f);

            // Match the varying width of the upper rail. These outward
            // fillers close the corners of the straight deck bearings.
            Fit(Part.Rail, -Harbor.Beam(stern), Harbor.Beam(stern), stern, stern + .16f, -Drop, .94f);
            Fit(Part.Rail, -Harbor.Beam(bow), Harbor.Beam(bow), bow - .16f, bow, -Drop, davits ? .94f : 0);
            const float aftGate = Tender.Station - Tender.Gap, foreGate = Tender.Station + Tender.Gap;
            if (davits)
            {
                // A landing tread bridges the rubbing strips. Its end
                // just meets the inboard edge of the suspended tender.
                Fit(Part.Deck, Tender.Offset + Tender.HalfBeam, -HalfDeck, aftGate, foreGate, -DeckThickness, 0);
                Fit(Part.Rail, -HalfDeck, -HalfDeck + .16f, aftGate, foreGate, -Drop, 0);
                for (int end = -1; end <= 1; end += 2)
                {
                    var step = Tender.Block(end);
                    Fit(Part.Mast,Tender.Foot-.183f,Tender.Foot+.111f,step.Z-.138f,step.Z+.138f,0,3.252f);
                }
            }
            for (float z = stern; z < bow; z += .5f)
            {
                float inside = MathF.Min(Harbor.Beam(z), Harbor.Beam(z + .5f)) - .16f;
                Fit(Part.Rail, inside, HalfDeck, z, z + .5f, -Drop, .94f);
                if (!davits || z + .5f <= aftGate || z >= foreGate)
                    Fit(Part.Rail, -HalfDeck, -inside, z, z + .5f, -Drop, .94f);
                else
                {
                    if (z < aftGate) Fit(Part.Rail, -HalfDeck, -inside, z, aftGate, -Drop, .94f);
                    if (z + .5f > foreGate) Fit(Part.Rail, -HalfDeck, -inside, foreGate, z + .5f, -Drop, .94f);
                }
            }
            return list.ToArray();
        }
    }
}
