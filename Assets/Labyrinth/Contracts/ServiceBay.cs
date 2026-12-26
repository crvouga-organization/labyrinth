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
        public readonly Interior.Fitting Counter, Forge;
        public bool Fitted => Counter.Length > 0;

        // Keep an adult's elbow room while choosing berths and routes.
        // Only the live specialist stops a passing player.
        public const float HostClearance = .35f;
        public Block Standing => new Block(Host, new Point(HostClearance, HostClearance), Floor + 1.8f);
        public Point StaffTurn => Turn + Facing * (Host - Turn).Dot(Facing);

        // Hang the heavy tools on the solid cheek nearest the repair
        // bench. Stay behind the bench end and clear of its operator.
        public const float ToolFoot = .522f;
        public Interior.Fitting IronRack => Forge.Length > 0
            ? new Interior.Fitting(Forge.Center + Facing * (Forge.Length * .5f + .083f), Facing, .786f, .166f, 1.637f)
            : default;

        public static bool TryGet(IIsland island, int home, out ServiceBay bay)
        {
            bay = default;
            if (island.Port.Abandoned || !Interior.TryGet(island, home, out var room)) return false;
            bay = room.Service;
            return bay.Fitted;
        }

        internal ServiceBay(in Residence h, in Interior room, Point bedSide)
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
            else if (h.Work == Trade.Mill && room.HalfWidth >= 3.97f && room.Depth >= 8.85f &&
                     room.Headward.Equals(-h.Outward))
            {
                // Work the dry wall, opposite the drive. Leave the whole
                // meal spout and shaft bay to the miller.
                side = bedSide;
                Point desk = room.Turn - h.Outward * .71f + side * 2.19f;
                Counter = new Interior.Fitting(desk, h.Outward, 1.45f, .61f, .915f);
                Point soot = h.Door - h.Outward * 4.15f + side * (room.HalfWidth - .67f);
                Forge = new Interior.Fitting(soot, -side, 1.64f, .87f, 2.24f);
            }
            else return;
            Work = h.Work;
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
