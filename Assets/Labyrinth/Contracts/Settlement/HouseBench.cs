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

        public static float Reach(float phase)
        {
            float t = phase % 1;
            return Rules.Ease((t - .03f) / .27f) * Rules.Ease((.97f - t) / .27f);
        }

        // Mean seated eye height on the dressed rig. A full reach
        // drops the eyes by about three per cent of standing height.
        public static float Eyes(float seatHeight, float stature, float reach) =>
            seatHeight + (.48f - .03f * reach) * stature;

        public Point Surface(float progress, out float height)
        {
            float u = Piece.Grip + (Piece.Stop - Piece.Grip) * progress;
            Point local = Piece.A + (Piece.B - Piece.A) * u;
            height = Board + Piece.Start + (Piece.End - Piece.Start) * u + Piece.Radius;
            return origin + Facing * local.X + Outward * local.Z;
        }
    }
}
