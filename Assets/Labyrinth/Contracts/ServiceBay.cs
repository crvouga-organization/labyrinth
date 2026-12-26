using static System.MathF;

namespace Labyrinth.Contracts
{
    // A private tenancy may keep a second pair of hands at a street
    // counter. The worktop and the two standing spaces are in metres
    // from the same door as the room fittings. All points are world XZ
    // on the chart, with the standing height given separately.
    public readonly struct ServiceBay
    {
        public readonly Trade Work;
        public readonly Point Approach, Turn, Aisle, Host, Caller, Facing;
        public readonly float Floor;
        public readonly Interior.Fitting Counter, Forge, Grindstone, Screen;
        // The householder and the specialist can earn a living in
        // different trades. Let the same tenant serve and hang the sign.
        public readonly Person Seller;
        public bool Fitted => Counter.Length > 0;

        // Keep an adult's elbow room while choosing berths and routes.
        // Only the live specialist stops a passing player.
        public const float HostClearance = .35f;
        public Block Standing => new Block(Host, new Point(HostClearance, HostClearance), Floor + 1.8f);
        public Point StaffTurn => Turn + Facing * (Host - Turn).Dot(Facing);

        public const float WheelRadius = .337f, SpindleHeight = .933f;
        public Point Spindle => Grindstone.Center + Grindstone.Face.Right * .087f;
        public Interior.Fitting StoneBearer => Grindstone.Length > 0
            ? new Interior.Fitting(Spindle, Grindstone.Face, 2 * WheelRadius, .43f, SpindleHeight + WheelRadius)
            : default;

        // Hang the heavy tools on the solid cheek nearest the repair
        // bench. Stay behind the bench end and clear of its operator.
        public const float ToolFoot = .522f;
        public Interior.Fitting IronRack => Forge.Length > 0
            ? new Interior.Fitting(Forge.Center + Facing * (Forge.Length * .5f + .083f), Facing, .786f, .166f, 1.637f)
            : default;

        // Continue the footing under the smith's feet as far as the
        // counter. The flags are flush with the surrounding boards.
        public Interior.Fitting Paving
        {
            get
            {
                if (Forge.Length == 0) return default;
                float depth = (Counter.Center - Screen.Center).Dot(Facing) + (Counter.Depth + Screen.Depth) * .5f;
                Point mid = Screen.Center + Facing * ((depth - Screen.Depth) * .5f);
                return new Interior.Fitting(mid, Facing, Screen.Length, depth, 0);
            }
        }

        // Shelf and two jackets on the cool face of the screen, past
        // the full sweep of a tool at the mouth of the hearth.
        public const float ShelfFoot = .993f;
        public Interior.Fitting JacketRack
        {
            get
            {
                if (Forge.Length == 0) return default;
                Point start = Screen.Center + Forge.Face * (Screen.Length * .5f - .074f);
                float wide = (start - Forge.Center).Dot(Forge.Face) - Forge.Depth * .5f - .12f;
                Point at = start - Forge.Face * (wide * .5f) + Facing * (Screen.Depth * .5f + .085f);
                return new Interior.Fitting(at, Facing, wide, .17f, 2.025f);
            }
        }

        public static bool TryGet(IIsland island, int home, out ServiceBay bay)
        {
            bay = default;
            if (island.Port.Abandoned || !Interior.TryGet(island, home, out var room)) return false;
            bay = room.Service;
            return bay.Fitted;
        }

        internal static bool CanForge(in Residence home, ISettlement port)
        {
            if (home.Work != Trade.Grain || Interior.Issued(home)) return false;
            var room = new Interior(home, port.Plots[home.Plot].Walls, home.Plot);
            // A public workshop takes a full side bay in front of the
            // cross wall. Keep the living area and side window behind it.
            return room.HalfWidth >= 3.55f && room.Depth >= 9.15f && room.RangeSide == 0 &&
                   (home.Door - home.Bed).Dot(home.Outward) > 6.4f &&
                   (home.Door - room.Bench.Center).Dot(home.Outward) > 6.4f &&
                   !room.Headward.Equals(-home.Outward) && room.Service.Forge.Length > 0 &&
                   Interior.Clear(home, port.Plots, port.Drive, room);
        }

        internal ServiceBay(in Residence h, in Interior room, Point bedSide, int forgePlot)
        {
            this = default;
            if (bedSide.Squared < .99f) return;
            Point side = -bedSide;
            if (h.Work == Trade.Inn && room.Loft.Built && room.Counter.Length >= 2.49f)
            {
                // The keeper needs the whole walk behind the bar. Only
                // the far end, beyond their stance, belongs to the partner.
                var bar = room.Counter;
                Counter = new Interior.Fitting(bar.Center + side * .97f, bar.Face, .53f, bar.Depth, bar.Height);
            }
            else if (h.Work == Trade.Market && room.Counter.Length >= 2.40f)
                Counter = room.Counter;
            else if (h.Work == Trade.Garden && room.HalfWidth >= 3.88f && room.Depth >= 6.9f)
            {
                // With a bed sheltered by the door leaf, a loaded
                // shoulder must turn farther inside the room.
                Point desk = room.Turn - h.Outward * .71f + side * 2.04f;
                Counter = new Interior.Fitting(desk, h.Outward, 1.56f, .61f, .844f);
            }
            else if (h.Plot == forgePlot && h.Work == Trade.Grain)
            {
                Point bench = room.Turn - h.Outward * .71f + side * 1.84f;
                Counter = new Interior.Fitting(bench, h.Outward, 1.45f, .61f, .915f);
                Point fire = h.Door - h.Outward * 4.13f + side * (room.HalfWidth - .67f);
                Forge = new Interior.Fitting(fire, -side, 1.64f, .87f, 2.24f);
                float wide = room.HalfWidth - .94f;
                Point wall = h.Door - h.Outward * 5.09f + side * (.74f + wide * .5f);
                Screen = new Interior.Fitting(wall, h.Outward, wide, .20f, 2.31f);
            }
            else if (h.Work == Trade.Mill && room.HalfWidth >= 3.97f && room.Depth >= 8.85f &&
                     room.Headward.Equals(-h.Outward))
            {
                // A mill can dress cold tools, even when the ironworker
                // sells from another address. No open fire by the hopper.
                side = bedSide;
                Point basin = h.Door - h.Outward * 4.15f + side * (room.HalfWidth - .67f);
                Grindstone = new Interior.Fitting(basin, -side, 1.64f, .87f, .753f);
                if (forgePlot >= 0) return;
                Point desk = room.Turn - h.Outward * .71f + side * 2.19f;
                Counter = new Interior.Fitting(desk, h.Outward, 1.45f, .61f, .915f);
            }
            else return;
            Work = h.Work;
            Seller = Work switch
            {
                Trade.Inn => Person.Keeper,
                Trade.Market => Person.Builder,
                Trade.Garden => Person.Healer,
                _ => Person.Smith
            };
            Floor = h.Floor;
            Facing = Counter.Face;
            Host = Counter.Center - Facing * .84f;
            Caller = Counter.Center + Facing * .84f;
            Approach = h.Approach;
            Turn = room.Turn;
            Aisle = Turn + side * Max(1.17f, (Caller - h.Door).Dot(side) - .26f);
        }
    }
}
