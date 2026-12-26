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
    }
}
