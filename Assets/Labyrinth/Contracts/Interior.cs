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

        public readonly Point Bed, Headward, Door, Outward;
        public readonly float Sill, HalfWidth, Depth;
        public readonly Fitting Bench, Seat, Cupboard;
        public readonly Fitting Counter, Table, Hearth;
        public readonly InnLoft Loft;
        public readonly ServiceBay Service;
        public readonly sbyte RangeSide;
        public float UpperLight => Loft.Built ? Loft.Level + 1.345f - Sill : 3.12f;
        public readonly float Floor;
        public Point Pillow => Bed + Headward * .78f;
        public float MatY => Floor + .07f;
        public float PillowY => Floor + .155f;

        // Get through the door and past the end of its leaf before
        // turning. Never approach a jamb on the diagonal from a bed.
        public Point Turn => Door - Outward * (Headward.Equals(Outward) ? 2.31f : 1.92f);

        // The roster is indexed by person. An address can be vacant.
        // Earlier charts have a straight passage to a central sleeping mat.
        public static bool TryGet(IIsland island, int residentId, out Interior room)
        {
            room = default;
            if (!(island is ISettlement town) || (uint)residentId >= town.Homes.Count) return false;
            var home = town.Homes[residentId];
            if (Issued(home)) return false;
            room = new Interior(home, town.Plots[home.Plot].Walls, Market.For(island).ForgePlot);
            return true;
        }

        static int Owner(IIsland island, Block walls)
        {
            if (island is ISettlement town)
                for (int i = 0; i < town.Homes.Count; i++)
                    if (town.Plots[town.Homes[i].Plot].Walls.Equals(walls)) return i;
            return -1;
        }

        public static bool AtPlot(IIsland island, Block walls, out Interior room) =>
            TryGet(island, Owner(island, walls), out room);

        public bool Furnished => Bench.Length > 0;

        // An abandoned house still has its sill, leaf and boards. A
        // surveyed lane ends one metre outside the centre of the opening.
        // Retain the earlier contact for issued beds and offset entries.
        public static bool Shell(IIsland island, Plot plot, out Interior room)
        {
            Block wall = plot.Walls;
            int owner = Owner(island, wall);
            if (owner >= 0) return TryGet(island, owner, out room);
            room = default;
            if (!(island is ISettlement && island is ILayeredIsland { Atlas: { } })) return false;
            Point delta = plot.Door - wall.Center;
            Point normal = Abs(delta.X) > Abs(delta.Z) ? new Point(Math.Sign(delta.X), 0) :
                                                        new Point(0, Math.Sign(delta.Z));
            float depth = 2 * Abs(wall.Half.Dot(normal)), half = Abs(wall.Half.Dot(normal.Right));
            if (half < 1.5f || depth < 2.5f ||
                delta.Distance(normal * (1 + depth * .5f)) > .001f) return false;
            Point door = plot.Door - normal, jamb = normal.Right * .5f;
            float sill = .065f + Max(island.Sample(door).Y,
                Max(island.Sample(door + jamb).Y, island.Sample(door - jamb).Y));
            if (wall.Top <= sill + 2.18f) return false;
            room = new Interior(door, normal, half, depth, sill);
            return true;
        }

        Interior(Point door, Point outward, float half, float depth, float sill)
        {
            this = default;
            Door = door;
            Outward = outward;
            HalfWidth = half;
            Depth = depth;
            Sill = sill;
            Floor = sill + .028f;
        }

        public static bool Issued(in Residence home) =>
            home.Bed.Distance(home.Door - home.Outward * 2) < .001f;

        public Interior(in Residence home, in Block walls, int forgePlot = -1)
        {
            Bed = home.Bed;
            Floor = home.Floor;
            Door = home.Door;
            Outward = home.Outward;
            Sill = home.Sill;
            HalfWidth = Abs(walls.Half.Dot(Outward.Right));
            Depth = 2 * Abs(walls.Half.Dot(Outward));
            float offset = (Bed - walls.Center).Dot(Outward.Right);
            Point side = Outward.Right * Math.Sign(offset);
            Loft = new InnLoft(home, walls, side, HalfWidth, Depth);
            (Counter, Table, Hearth) = PublicBays(home.Work, Door, Outward, side, HalfWidth, Depth, Loft.Built);
            float flank = HalfWidth - Abs(offset);
            float along = (Bed - walls.Center).Dot(Outward);
            Headward = flank > Depth * .5f - Abs(along) ? side : along > 0 ? Outward : -Outward;

            // A lengthwise mat against the back frees the rear window for
            // work. A transverse mat or one sheltered by the door leaves a
            // whole flank free. Use the window nearest the far corner.
            Point back = Door - Outward * Depth;
            bool rear = Headward.Equals(-Outward);
            float bay = Depth > 5 ? .75f : .5f;
            float length = home.Work == Trade.Mill || home.Work == Trade.Inn ? 2.12f :
                           home.Work == Trade.Garden ? 1.54f : 1.78f;
            Point bench = rear ? back + Outward * .61f - side * .12f :
                                 Door - Outward * (Depth * bay) - side * (HalfWidth - .61f);
            Point face = rear ? Outward : side;
            Bench = new Fitting(bench, face, length, .70f, .796f);
            Seat = new Fitting(bench + face * .74f + (rear ? -side : Outward) * .32f,
                               face, home.Residents > 1 ? .96f : .432f, .36f, .438f);

            // Keep sacks off wet masonry. At the mill the opposite flank
            // takes the shaft, so build on the dry side below the bed.
            bool mill = home.Work == Trade.Mill;
            Point dry = mill ? -side : side;
            Point store = rear ? Door - Outward * (Depth * (mill ? .25f : .48f)) - dry * (HalfWidth - .53f) :
                                 back + Outward * .53f - side * (Headward.Equals(side) ? .60f : 0);
            // With a stair in this bay, move stores to the rear kitchen
            // wall, leaving the loaded approach to the bench clear.
            if (Loft.Built && rear) store = back + Outward * .53f - side * 3.04f;
            Cupboard = new Fitting(store, rear && !Loft.Built ? dry : Outward,
                                   home.Residents > 1 ? 1.66f : 1.32f, .52f, .734f);
            RangeSide = 0;
            Service = default;
            Service = new ServiceBay(home, this, side, forgePlot);
            RangeSide = FitRange(home.Work);
        }
    }
}
