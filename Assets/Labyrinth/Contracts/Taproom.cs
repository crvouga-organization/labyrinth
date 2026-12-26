using static System.MathF;

namespace Labyrinth.Contracts
{
    // Each place has a real walk in from one end of the bench. Stand
    // between its front rail and the table, then sit back onto the oak.
    // All points are in the chart's world coordinates.
    public readonly struct DiningPlace
    {
        public const int Count = 2;
        public readonly Point DoorTurn, Aisle, End, At, Seat, Facing;
        public readonly float Height;

        public DiningPlace(in Interior room, int index)
        {
            Point outwards = -room.Table.Face;
            Facing = -outwards;
            Point along = room.Outward * (index % 2 == 0 ? 1 : -1);
            var bench = room.DiningBench(-1);
            float middle = .5f * ((bench.Center - room.Table.Center).Dot(outwards)
                                  + .5f * (room.Table.Depth - bench.Depth));
            Point aisle = room.Table.Center + outwards * middle;
            Point setting = along * (room.Table.Length * .29f);
            At = aisle + setting;
            Seat = bench.Center + setting + Facing * .070f;
            Height = bench.Height;
            End = aisle + along * (room.Table.Length * .5f + .53f);
            // Pass behind the hinged leaf before turning toward the front end.
            DoorTurn = room.Turn + outwards * 1.54f;
            Aisle = DoorTurn + room.Outward * (End - DoorTurn).Dot(room.Outward);
        }

        // A guest who brings a stool to the yard keeps it. Only the
        // confirmed place on a fitted bench supplies a different support.
        public static bool AtTable(IIsland island, Point at, float bottom, out DiningPlace place)
        {
            place = default;
            if (!(island is ISettlement town)) return false;
            for (int i = 0; i < town.Homes.Count; i++)
            {
                var lease = town.Homes[i];
                if (lease.Work != Trade.Inn || Abs(bottom - lease.Floor) > .065f ||
                    !town.Plots[lease.Plot].Walls.Contains(at) ||
                    !Interior.TryGet(island, i, out var room) || !room.Loft.Built) continue;
                for (int j = 0; j < Count; j++)
                {
                    var seat = new DiningPlace(room, j);
                    if (seat.At.Distance(at) >= .086f) continue;
                    place = seat;
                    return true;
                }
            }
            return false;
        }
    }
}
