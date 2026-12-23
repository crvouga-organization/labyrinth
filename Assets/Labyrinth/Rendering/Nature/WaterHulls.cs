using System;
using System.Numerics;
using Labyrinth.Contracts;

namespace Labyrinth.Rendering
{
    // Keeps the drawn sea out of the hulls. The home ship lies still, and the
    // launch rides the long waves only, so a high crest would come up through
    // their decks. Near a hull the picture's sea gives way: it stays under the
    // deck, and the higher a crest stands over that, the further out it has
    // its full height again. The authority's waves are left as they are.
    internal readonly struct WaterHulls
    {
        public const float Deck = Harbor.Deck - Harbor.Sea;
        readonly Point launch, ship;
        readonly Ride ride;
        readonly bool known;

        public WaterHulls(Harbor harbor, Point launch, in Ride ride) { this.launch = launch; ship = harbor.Ship; this.ride = ride; known = true; }

        // As the shaders read them.
        public Vector4 Launch => new Vector4(launch.X, launch.Z, ride.Heave, ride.Pitch);
        public Vector4 Ship => new Vector4(ship.X, ship.Z, ride.Roll, known ? 1 : 0);

        // Metres over still water, as the picture draws the sea where it would
        // stand at this level. Cell is the size of the grid it is drawn with.
        public float Kept(Point p, float level, float cell = 0)
        {
            if (!known) return level;
            float spare = HULL_SPARE * cell;
            Point a = p - launch, b = p - ship;
            level = HullKept(level, HULL_DECK + ride.Lift(a), max(0, HullOff(a.X, a.Z, 0) - spare));
            return HullKept(level, HULL_DECK, max(0, HullOff(b.X, b.Z, 1) - spare));
        }

        // Whether something at this height stands on a deck, whatever the sea does.
        // Feet are reported on the level deck, bodies on the one that heaves.
        public bool Aboard(Point p, float y)
        {
            Point a = p - launch, b = p - ship;
            y -= Harbor.Deck - .3f;
            return known && (HullOff(a.X, a.Z, 0) <= 0 && y > MathF.Min(0, ride.Lift(a)) || HullOff(b.X, b.Z, 1) <= 0 && y > 0);
        }

        // The words of LabyrinthSurf.hlsl, so that one text serves both.
        internal const float HULL_DECK = Deck, HULL_SPARE = 1.5f;
        static float abs(float x) => MathF.Abs(x);
        static float sqrt(float x) => MathF.Sqrt(x);
        static float max(float x, float y) => MathF.Max(x, y);
        static float clamp(float x, float low, float high) => MathF.Min(high, MathF.Max(low, x));
        static float lerp(float a, float b, float t) => a + (b - a) * t;

        // <hulls>
        // Half the width of a deck so far ahead of its middle, for the launch
        // at 0 and the home ship at 1. Harbor.cs has the true lines, and this
        // is nowhere narrower.
        internal static float HullBeam(float along, float ship)
        {
            float s = along / 4.5f, t = along / 10.5f, fore = max(t, 0), aft = max(-t, 0);
            float slim = 2.04f * (1 - .215f * s * s * s * s - .055f * s);
            float wide = max(3.31f * (1 - .72f * fore * fore * fore * fore - .31f * aft * aft * aft), 1.34f);
            return lerp(slim, wide, ship);
        }

        // Metres from a place to the side of a hull, 0 inside of it.
        internal static float HullOff(float across, float along, float ship)
        {
            float ends = lerp(4.5f, 10.5f, ship), past = max(0, abs(along) - ends);
            float beside = max(0, abs(across) - HullBeam(clamp(along, -ends, ends), ship));
            return sqrt(past * past + beside * beside);
        }

        // The level of the sea so far off a deck, both in metres over still
        // water: a hand under the deck at most, and less and less held down
        // further out.
        internal static float HullKept(float level, float deck, float off)
        {
            float over = level - (deck - .10f + .10f * off + .03f * off * off);
            return level - .5f * (over + sqrt(over * over + .004f));
        }
        // </hulls>
    }
}
