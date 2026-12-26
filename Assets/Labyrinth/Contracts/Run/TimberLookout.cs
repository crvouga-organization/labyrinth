using System;
using static System.MathF;

namespace Labyrinth.Contracts
{
    // A single address on the run. The opening in the rail, ladder,
    // footing and map rest share the frame facing its approach trail.
    public sealed class TimberLookout
    {
        public const float Height = 3.16f, Half = 1.06f, Leg = .82f;
        public const float Rail = .97f, RailRadius = .045f, Gap = .46f, Guard = .94f;
        public const float Table = -.76f, TableLip = -.53f, Work = .81f;
        public const float HandHeight = 1.055f, HandLean = .088f;
        public const float Foot = 1.86f, Landing = .44f, RungBottom = 1.26f, RungTop = 1.07f;
        public readonly int Index;
        public readonly Point Center, Forward;
        public readonly float Floor, Base;
        public readonly LadderFlight Ladder;
        public Point Toe => At(0, Foot);
        public Point Head => At(0, Landing);
        public Point Desk => At(0, Table);
        public float Deck => Base + Height;
        public int Rungs => Ladder.Count + 1;
        public int Ticks => 12 + (int)((Deck - Floor + Foot - Landing) * Rules.Hz / RunRules.ClimbPace);

        internal TimberLookout(IIsland island, int index, Spot spot)
        {
            Index = index;
            Center = spot.At;
            Forward = spot.Facing;
            Base = spot.Y;
            Floor = island.Sample(Toe).Y;
            float rise = Deck - Floor;
            int steps = (int)Round(rise / .30f);
            Ladder = new LadderFlight(At(0, RungBottom), -Forward, Floor, rise, RungBottom - RungTop,
                rise / steps, rise / steps, steps - 1, Gap + RailRadius, Gap + RailRadius, .034f, 0, rise);
        }

        public Point At(float right, float front) => Center + Forward.Right * right + Forward * front;
        public Point Local(Point p) => new Point((p - Center).Dot(Forward.Right), (p - Center).Dot(Forward));
        public bool Above(float y) => y > (Deck + Floor) * .5f;

        public bool Over(Point p)
        {
            Point q = Local(p);
            return Abs(q.X) <= Half && Abs(q.Z) <= Half;
        }

        public bool OnTimber(Point at, float y)
        {
            if ((at - Center).Squared > 5) return false;
            if (Abs(y - Deck) < .06f && Over(at)) return true;
            float rung = (y - Floor - Ladder.First - Ladder.Radius) / Ladder.Step;
            if (rung < -.14f || rung > Ladder.Count - .86f || Abs(rung - Round(rung)) > .14f) return false;
            Point d = at - Ladder.Axis(y - Ladder.Radius);
            return Abs(d.Dot(Forward.Right)) <= Ladder.Width && Abs(d.Dot(Forward)) < .055f;
        }

        public bool OccupiedBy(Vital v) => v.Climb > 0 && v.ClimbTo == Index;

        // A high shot can pass through the open length of a rail, but
        // neither a reach nor a sightline goes through the planked floor.
        public bool Crosses(Point from, float y, Point to, float end, float pad = 0)
        {
            float reach = Half * 1.42f + pad;
            if (Min(from.X, to.X) > Center.X + reach || Max(from.X, to.X) < Center.X - reach ||
                Min(from.Z, to.Z) > Center.Z + reach || Max(from.Z, to.Z) < Center.Z - reach) return false;
            Point a = Local(from), b = Local(to);
            bool Board(float x, float z, float w, float d, float bottom, float top) =>
                new MillPart(new Block(new Point(x, z), new Point(w, d), Deck + top), Deck + bottom)
                    .Crosses(a, y - pad, b, end - pad, pad, 2 * pad);
            if (Board(0, 0, Half, Half, -.072f, 0) ||
                Board(0, Table, .745f, TableLip - Table, Work - .07f, Work) ||
                Board(0, -Rail, Rail, RailRadius, Guard - RailRadius, Guard + RailRadius)) return true;
            for (int i = -1; i <= 1; i += 2)
            {
                if (Board(i * Rail, 0, RailRadius, Rail, Guard - RailRadius, Guard + RailRadius) ||
                    Board(i * (Rail + Gap) / 2, Rail, (Rail - Gap) / 2, RailRadius, Guard - RailRadius, Guard + RailRadius)) return true;
                for (int j = -1; j <= 1; j += 2)
                    if (Board(i * Leg, j * Leg, .108f, .108f, -Height - 1, 0) ||
                        Board(i * Rail, j * Rail, .058f, .058f, 0, 2.04f)) return true;
            }
            return false;
        }

        // Move beside the rungs until the soles are clear of the beam.
        // The last stride is over the lip through the opening in the rail.
        public void Climb(float progress, out Point at, out float y)
        {
            const float lip = RungTop + .42f;
            float rise = Deck - Floor;
            float length = rise + lip - Landing;
            float along = Rules.Clamp(progress, 0, 1) * length;
            float up = Min(along, rise);
            float front = Foot + (lip - Foot) * (up / rise) - (along - up);
            at = At(0, front);
            y = Floor + up;
        }
    }
}
