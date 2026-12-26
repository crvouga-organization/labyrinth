using System;
using System.Collections.Generic;

namespace Labyrinth.Contracts
{
    // One unloading face opens to the centre aisle of the pier. The
    // splitting table is at the seaward shutter. Freight takes the
    // shorter carry towards shore, out of the path of the catch.
    public readonly struct Wharf
    {
        public readonly int FishSide;
        public readonly bool Store;
        public int Count => FishSide == 0 ? 0 : Store ? 2 : 1;

        public Wharf(int fishSide, bool store)
        {
            if (fishSide != -1 && fishSide != 1) throw new ArgumentOutOfRangeException(nameof(fishSide));
            FishSide = fishSide;
            Store = store;
        }

        // Enumerated once when the contact indexes are installed.
        public static IEnumerable<(Block Box, float Bottom)> Parts(Harbor harbor)
        {
            for (int h = 0; h < harbor.Wharf.Count; h++)
            {
                var house = harbor.Wharf.House(harbor, h);
                for (int i = 0; i < house.Parts; i++) yield return house.Part(i);
            }
        }

        public PierHouse House(Harbor harbor, int i)
        {
            if ((uint)i >= Count) throw new ArgumentOutOfRangeException(nameof(i));
            return new PierHouse(harbor, i == 0 ? FishSide : -FishSide, i == 0);
        }
    }

    // Metres from the rail, towards the outside of the pier. The walking
    // floor, beams and walls use the same three trestle intervals.
    public readonly struct PierHouse
    {
        public const float Half = 1.5f * Harbor.Bay, Depth = 6.32f, Jamb = 1.10f;
        public const float Front = .52f, Back = 6.01f, Wall = .084f, Window = 1.78f;
        public const float Head = 2.46f, Counter = .88f, Apron = .21f;
        public const float RailHeight = 1.05f, Upright = .119f;
        public const float HatchCentre = (Front + Back) * .5f, HatchHalf = 1.08f;
        public const float Roller = .89f, HatchHead = 2.86f, Hoist = 3.19f, Overhang = 1.62f;
        public const float Stack = 1.93f;
        public const int Frames = 4;
        public static float Station(int i) => Front + (Back - Front) * i / Frames;
        public int Parts => Airing ? 12 + 2 * Frames : TakingIn ? 18 : 12;
        public readonly int Side, First;
        public readonly bool Fish, Airing, TakingIn;
        public readonly Point Rail;
        public float Eaves => Fish ? 2.93f : 3.62f;
        public float Ridge => Eaves + (Fish ? 1.42f : 1.97f);
        public Point At(float outboard, float along = 0) => Rail + new Point(Side * outboard, along);
        public Point Door => At(Front);
        public Point Bench => At(Back - .71f);
        public Block Floor => new Block(At(Depth * .5f), new Point(Depth * .5f, Half + Apron), Harbor.Deck);
        public bool Roof(Point at, float pad = 0)
        {
            Point d = at - Rail;
            return d.X * Side >= Front - pad && d.X * Side <= Back + pad && MathF.Abs(d.Z) <= Half + pad;
        }

        public PierHouse(Harbor harbor, int side, bool fish)
        {
            Side = side;
            Fish = fish;
            // Keep freight under cover. The lee-side splitting stage
            // dries through opposing openings above the splash boards.
            Airing = fish && harbor.Davits;
            TakingIn = !fish && harbor.Davits;
            First = fish ? 1 : harbor.Bays - 5;
            Rail = harbor.Toe + new Point(side * Harbor.PierHalfWidth,
                QuayFitting.Toe + First * Harbor.Bay + Half);
        }

        // Bottom and top in absolute metres. An open shutter is clear
        // from its sill to the beam. Nothing crosses the doorway at eye
        // height. A porter can carry a load straight to the working table.
        public (Block Box, float Bottom) Part(int index)
        {
            int sign = (index & 1) == 0 ? -1 : 1;
            float mid = (Front + Back) * .5f;
            switch (index)
            {
                case 0: case 1:
                    return Piece(At(Front, sign * (Half + Jamb) * .5f), Wall, (Half - Jamb) * .5f, 0, Eaves);
                case 2: case 3:
                    return Piece(At(Back, sign * (Half + Window) * .5f), Wall, (Half - Window) * .5f, 0, Eaves);
                case 4 when TakingIn:
                    return Piece(At(mid, -Half), (Back - Front) * .5f + Wall, Wall, 0, Roller);
                case 4: case 5:
                    return Piece(At(mid, sign * Half), (Back - Front) * .5f + Wall, Wall, 0, Airing ? RailHeight : Eaves);
                case 6:
                    return Piece(At(Front), Wall, Jamb, Head, Eaves);
                case 7:
                    return Piece(At(Back), Wall, Window, 0, 1.13f);
                case 8:
                    return Piece(At(Back), Wall, Window, Head, Eaves);
                case 9:
                    return Piece(Bench, .56f, 1.63f, 0, Counter);
                case 10 when TakingIn: case 15 when TakingIn:
                    return Piece(At(mid + sign * Stack, -Half + .79f), .53f, .54f, 0, 1.55f);
                case 10:
                    return Piece(At(mid, -Half + .79f), 1.78f, .64f, 0, Fish ? .77f : 1.55f);
                case 11:
                    return Piece(At(Back - 1.20f, Half - .92f), .93f, .73f, 0, Fish ? 1.04f : 1.84f);
                case 12 when TakingIn: case 13 when TakingIn:
                    float wing = (Back - Front) * .5f + Wall - HatchHalf;
                    return Piece(At(mid + sign * (HatchHalf + wing * .5f), -Half),
                                 wing * .5f, Wall, Roller, HatchHead);
                case 14 when TakingIn:
                    return Piece(At(mid, -Half), (Back - Front) * .5f + Wall, Wall, HatchHead, Eaves);
                case 16 when TakingIn:
                    return Piece(At(mid, -Half), .117f, Overhang, Hoist - .125f, Hoist + .125f);
                case 17 when TakingIn:
                    return Piece(At(mid, -Half - Overhang + .19f), .134f, .156f, 2.16f, Hoist - .125f);
                default:
                    if (index < 12 || index >= Parts) throw new ArgumentOutOfRangeException(nameof(index));
                    // Three intervening pairs of posts under the ties,
                    // followed by the two continuous eave beams.
                    if (index < Parts - 2)
                        return Piece(At(Station(1 + (index - 12) / 2), sign * Half),
                                     Upright, Upright, RailHeight, Eaves);
                    return Piece(At(mid, sign * Half), (Back - Front) * .5f, Upright, Head, Eaves);
            }
        }

        static (Block, float) Piece(Point p, float x, float z, float low, float high) =>
            (new Block(p, new Point(x, z), Harbor.Deck + high), Harbor.Deck + low);
    }
}
