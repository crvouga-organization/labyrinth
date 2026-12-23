using System;
using System.Numerics;
using Labyrinth.Contracts;

namespace Labyrinth.Rendering
{
    internal sealed partial class Fittings
    {
        // Everything still in a court, or in a block of them, on its own origin.
        internal sealed class Bed
        {
            // Courts along a side of a block. Every court by itself: the walls
            // hide it as soon as nothing of it shows, and what is left is a
            // third of what blocks of two by two leave, in as many draws.
            public const int Side = 1;
            public static (int, int) Key(Point at) => ((int)MathF.Floor(at.X / (Maze.Pitch * Side)), (int)MathF.Floor(at.Z / (Maze.Pitch * Side)));

            public Point At;
            public float Y;
            // Set once all is built that will ever stand there.
            public bool Done, Bare;
            // Fine work lies on something bigger that already throws the shadow.
            public readonly Fittings Core = new Fittings(), Fine = new Fittings();
            // What grows there: closed hedges and bark, then the leaves, then
            // those that only show from close by. Far off, coarse hedges stand
            // in for all of it.
            public readonly Mantle Solid = new Mantle(), Cards = new Mantle(), Close = new Mantle(), Distant = new Mantle();
            public Vector3 Origin => new Vector3(At.X, Y, At.Z);
        }

        static uint Dye(uint a, uint b, float t)
        {
            t = Rules.Clamp(t, 0, 1);
            uint Mix(int shift) => (uint)((a >> shift & 255) + ((b >> shift & 255) - (float)(a >> shift & 255)) * t) << shift;
            return Mix(16) | Mix(8) | Mix(0);
        }
    }
}
