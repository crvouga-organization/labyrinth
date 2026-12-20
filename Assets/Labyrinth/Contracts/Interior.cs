using System;
using static System.MathF;

namespace Labyrinth.Contracts
{
    // The chart saves the centre on the floor. The nearer of the two
    // enclosing walls is the long edge of a mat. The bolster goes at the
    // other wall, away from the open floor. All heights are above datum.
    public readonly partial struct Interior
    {
        public const float MatLength = 2.08f, MatWidth = .94f;
        public const float PillowLength = .36f, PillowWidth = .62f;
        public const float HalfOpening = .566f;

        public readonly Point Bed, Headward;
        public readonly float Floor;
        public Point Pillow => Bed + Headward * .78f;
        public float MatY => Floor + .07f;
        public float PillowY => Floor + .155f;

        // The roster is indexed by person. An address can be vacant.
        // Earlier charts have a straight passage to a central sleeping mat.
        public static bool TryGet(IIsland island, int residentId, out Interior room)
        {
            room = default;
            if (!(island is ISettlement town) || (uint)residentId >= town.Homes.Count) return false;
            var home = town.Homes[residentId];
            if (Issued(home)) return false;
            room = new Interior(home, town.Plots[home.Plot].Walls);
            return true;
        }

        public static bool Issued(in Residence home) =>
            home.Bed.Distance(home.Door - home.Outward * 2) < .001f;

        public Interior(in Residence home, in Block walls)
        {
            Bed = home.Bed;
            Floor = home.Floor;
            Point side = home.Outward.Right;
            float offset = (Bed - walls.Center).Dot(side);
            float flank = Abs(walls.Half.Dot(side)) - Abs(offset);
            float back = Abs(walls.Half.Dot(home.Outward)) + (Bed - walls.Center).Dot(home.Outward);
            Headward = flank < back ? -home.Outward : side * Math.Sign(offset);
        }
    }
}
