namespace Labyrinth.Contracts
{
    // Stand beyond the end of the stool with the table beside the working arm.
    // Keep the feet outside the front rail as the hips settle onto the seat.
    public readonly struct HouseBench
    {
        public readonly Point At, Seat, Facing, Outward, Window, Edge;
        public readonly float Height, Board;
        public Point Turn => At + Outward * .655f;
        public readonly BenchPiece Piece;
        readonly Point origin;

        public HouseBench(in Interior room, MarketRole role)
        {
            var seat = room.Seat;
            Outward = room.Bench.Face;
            Facing = Outward.Right;
            if ((seat.Center - room.Bench.Center).Dot(Facing) > 0) Facing = -Facing;
            At = seat.Center + Facing * (seat.Length * .5f + .336f);
            Seat = seat.Center + Facing * (seat.Length * .5f - .166f);
            Height = seat.Height;
            Piece = BenchPiece.On(room, role);
            Board = room.Floor + room.Bench.Height;
            origin = room.Bench.Center - Facing * (room.Counter.Length > 0 ? 0 : BenchPiece.Offset(role));
            Window = room.Window;
            Edge = default;
            Point rail = room.Bench.Center + Outward * (room.Bench.Depth * .5f - .014f);
            Edge = rail + Facing * (Surface(.5f, out _) - rail).Dot(Facing);
        }

        public Point Surface(float progress, out float height)
        {
            float u = Piece.Grip + (Piece.Stop - Piece.Grip) * progress;
            Point local = Piece.A + (Piece.B - Piece.A) * u;
            height = Board + Piece.Start + (Piece.End - Piece.Start) * u + Piece.Radius;
            return origin + Facing * local.X + Outward * local.Z;
        }
    }
}
