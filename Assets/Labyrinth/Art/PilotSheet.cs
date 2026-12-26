using System;
using Labyrinth.Contracts;

namespace Labyrinth.Art
{
    // Table coordinates in metres, paper size and orientation fixed to
    // the hull. The printer and the hand taking a bearing share the plot.
    public readonly struct PilotSheet
    {
        public const float Scale = 250;
        public readonly Point Focus, At;
        public readonly float Y;

        public PilotSheet(Harbor harbor)
        {
            Focus = (harbor.Ship+harbor.Landing)*.5f-new Point(0,5);
            foreach (var piece in ShipLayout.Aboard(harbor))
                if (piece.Kind == ShipLayout.Part.Desk)
                {
                    At = harbor.Ship+piece.Center-new Point(.08f,0);
                    Y = Harbor.Deck+piece.Top;
                    return;
                }
            throw new InvalidOperationException("Missing pilot's desk");
        }

        public Point Plot(Point world) => (world-Focus)*(1/Scale);

        // The roll and the lantern rim leave a 220 mm strip beside
        // the chart. The fresh receipt stays on the little slate.
        // Five inked rows fit the latest page of the ship's book.
        public const int Rows = 5;
        public const float Paper = .028f, Slate = .036f;
        public Point Journal => At + new Point(-.655f, .103f);
        public static float Line(int row) => -.17f + row * .051f;
        public const float Slip = .151f;
        public Point Receipt => Journal + new Point(0, Slip);
    }
}
