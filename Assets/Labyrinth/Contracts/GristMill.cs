using static System.MathF;

namespace Labyrinth.Contracts
{
    // All stations are measured into the mill from the sleeve wall.
    // A narrow, wet reach leaves a smaller wheel beneath the same stone.
    public readonly struct GristMill
    {
        public const float Face = .896f, Rim = .072f, GearEnd = 1.135f;
        public const float Spindle = 1.64f, Far = 2.216f, Half = .585f;
        public const float Largest = .668f, Lid = .343f, Hopper = .581f;
        public readonly Point Wall, Axis;
        public readonly float Floor, Axle, Radius;
        readonly float roof;
        public bool Fitted => Radius > 0;
        public Point Center => Wall + Axis * Spindle;
        public Point Hub => Wall + Axis * Face;
        public Point Outlet => Wall + Axis * Far;
        public float Stone => Axle + Radius * .62f + .231f;
        public float Vat => Stone + Lid;
        public float Crown => Vat + Hopper;
        public int Teeth => 2 * (int)Round(Radius * 17);
        public MillPart Pit => new MillPart(new Block(Wall + Axis * ((MillShaft.End + GearEnd) * .5f),
            new Point((GearEnd - MillShaft.End) * .5f, Radius), Axle + Radius), Axle - Radius);
        public MillPart Frame => new MillPart(new Block(Wall + Axis * ((GearEnd + Far) * .5f),
            new Point((Far - GearEnd) * .5f, Half), Crown), Floor);
        public MillPart Feed => new MillPart(new Block(Center, new Point(.121f, .121f), roof), Crown);

        // A wheel close to a corner leaves the miller standing slightly
        // to one side of the meal spout, clear of the leaf and back bench.
        public Point Turn(Interior room)
        {
            float reach = (room.Door - Center).Dot(room.Outward);
            return room.Door - room.Outward * Rules.Clamp(reach, 1.94f, room.Depth - 2.06f);
        }

        public Point Stance(Interior room) =>
            Turn(room) + Axis * ((Outlet - room.Door).Dot(Axis) + .53f);

        internal GristMill(Point wall, Point axis, float floor, float axle, in Block shell)
        {
            Wall = wall;
            Axis = axis;
            Floor = floor;
            Axle = axle;
            roof = shell.Top;
            // The opposite wall must keep the resident's turn, day bench
            // and mattress. Retain a socket and bearing on compact charts.
            float side = shell.Half.Z - Abs(shell.Center.Z - wall.Z);
            Radius = Min(Largest, Min(side - .25f, axle - floor - .077f));
            if (shell.Half.X < 3.5f || shell.Half.Z < 3.88f || Radius < .40f ||
                Crown + .25f > shell.Top) Radius = 0;
        }

        public bool Screens(Point a, float y, Point b, float end) =>
            Fitted && (Pit.Crosses(a, y, b, end, 0, 0) || Frame.Crosses(a, y, b, end, 0, 0) ||
                       Feed.Crosses(a, y, b, end, 0, 0));
    }
}
