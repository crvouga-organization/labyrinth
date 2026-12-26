using System;
using System.Collections.Generic;
using static System.MathF;

namespace Labyrinth.Contracts
{
    // The survey reserves a square plinth and records the required height
    // of the lookout. Cut the door on the side reached by the old patrol road.
    // Heights for the stair and all the wall pieces are absolute metres.
    public sealed class GateWatch
    {
        public const float Bore = 1.17f, Jamb = .63f, Lintel = 2.35f;
        public const float Arrow = .14f, Sill = .96f, Light = .91f;
        public const float Guard = .89f, Tread = .154f, Post = .036f;
        public readonly Point Center, RoadEnd, Outlook;
        public readonly float Half, Top, Base;
        public readonly WindingStair Stair;
        public readonly HistoricalSlab Plinth;
        public float Floor => Stair.Floor;
        public float Deck => Stair.Watch;
        public Point Door => Stair.Door;
        public Point Entry => Center + Door * (Half + .71f);
        public Point SillAt => Center + Door * Half;
        public Point Landing => Center + Stair.Radial(Stair.Steps + WindingStair.Landing * .5f) * WindingStair.Pace;
        public IReadOnlyList<HistoricalSlab> Walls { get; }
        public IReadOnlyList<Opening> Openings { get; }
        public readonly struct Opening
        {
            public readonly Point Normal;
            public readonly float Foot;
            internal Opening(Point outward, float bottom) { Normal = outward; Foot = bottom; }
        }

        internal GateWatch(SiteRecord site, Geography frame, IReadOnlyList<SiteRecord> roads, float grade)
        {
            var bank = new HistoricalSlab(site, frame);
            Center = bank.Center;
            Half = bank.Half.X;
            Base = bank.Bottom;
            Top = bank.Top;
            Outlook = (frame.ToWorld(site.At + site.Direction) - Center).Unit;
            RoadEnd = Road(frame, roads);
            Point approach = RoadEnd - Center;
            // The old roads often meet a corner at precisely 45 degrees.
            // Take the clockwise face in a survey tie, even if conversion
            // through the boat frame shifted the last fraction of a mm.
            float lead = Abs(approach.X) - Abs(approach.Z);
            bool eastWest = Abs(lead) < .0005f ? approach.X * approach.Z > 0 : lead > 0;
            Point door = eastWest
                ? new Point(Sign(approach.X), 0) : new Point(0, Sign(approach.Z));
            float floor = grade + .06f, lift = Top - Guard - floor;
            // At walking radius, project one wedge normal to its spoke.
            // The upward face normal must pass the same strict support
            // test as a boot at rest. Cut the rise in whole millimetres.
            float run = WindingStair.Pace * Sin(WindingStair.StepArc);
            float normal = Foundations.SupportNormal;
            float limit = run * Sqrt(1 / (normal * normal) - 1);
            float rise = (Ceiling(limit * 1000) - 1) / 1000;
            int treads = (int)Ceiling(lift / rise);
            Stair = new WindingStair(door, treads, floor, lift / treads, Tread);
            Plinth = new HistoricalSlab(Center, new Point(1, 0), bank.Half, Base, Floor);
            var walls = new List<HistoricalSlab>();
            var openings = new List<Opening>();
            Point n = door;
            for (int side = 0; side < 4; side++, n = n.Right)
            {
                float bottom = Base;
                // The masonry around each opening forms a reveal all the
                // way through the wall. No sight ray stops on a false slit.
                void Wall(float x0, float x1, float low, float high)
                {
                    if (high <= low) return;
                    Point at = Center + n * ((Half + Bore) / 2) + n.Right * ((x0 + x1) / 2);
                    walls.Add(new HistoricalSlab(at, n, new Point((Half - Bore) / 2, (x1 - x0) / 2), low, high));
                }
                void OpeningAt(float width, float foot, float head)
                {
                    Wall(-Half, Half, bottom, foot);
                    Wall(-Half, -width, foot, head);
                    Wall(width, Half, foot, head);
                    bottom = head;
                }
                if (side == 0) OpeningAt(Jamb, Floor, Floor + Lintel);

                // Cut one loop per turn at the head of an actual step.
                // Reject any which would eat the next landing or its sill.
                for (int step = 0; step < treads; step++)
                {
                    if (n.Dot(Stair.Radial(step + .5f)) < Cos(WindingStair.StepArc * .5f) - .0001f) continue;
                    float foot = Stair.Nosing(step) + Sill;
                    if (foot < bottom + .38f || foot + Light > Deck - .34f) continue;
                    openings.Add(new Opening(n, foot));
                    OpeningAt(Arrow, foot, foot + Light);
                }
                Wall(-Half, Half, bottom, Top);
            }
            Walls = walls.AsReadOnly();
            Openings = openings.AsReadOnly();
        }

        Point Road(Geography frame, IReadOnlyList<SiteRecord> roads)
        {
            Point nearest = default;
            float distance = float.PositiveInfinity;
            foreach (var r in roads)
            {
                if (r.Kind != Feature.Road || r.Why != Cause.Access) continue;
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    Point d = frame.ToWorld(r.At + r.Direction * (sign * r.Radius)) - Center;
                    if (d.Squared < 1 || d.Squared >= distance) continue;
                    nearest = d;
                    distance = d.Squared;
                }
            }
            // The patrol road is trimmed one pace clear of the old footing.
            // Never pave a line clear across a later occupied district.
            return Center + (distance < 25 ? nearest : Outlook * (Half + .8f));
        }

        public Point Rail(int i) => Center + Stair.Radial(Stair.End) *
            (WindingStair.Core + .036f + i * ((Bore - WindingStair.Core - .08f) / 4));

        public bool Inside(Point p) => Plinth.Contains(p);

        public float Bearing(Point p, float feet)
        {
            float stair = Stair.Bearing(p - Center, feet);
            return float.IsNegativeInfinity(stair) && Inside(p) ? Floor : stair;
        }

        // An apple may rest on the flat landing or in the entry room,
        // never halfway along a winding pitch. Keep the entire fruit over
        // the same level, including the gap immediately after the last post.
        public bool OnLanding(Point p, float radius)
        {
            Point d = p - Center;
            float edge = WindingStair.Rim * Cos(WindingStair.StepArc * .5f) - radius;
            return d.Squared <= edge * edge && d.Squared >= (WindingStair.Core + radius) * (WindingStair.Core + radius) &&
                d.Dot(Stair.Radial(Stair.Steps).Right) <= -radius && d.Dot(Stair.Radial(Stair.End).Right) >= radius;
        }

        public bool Screens(Point a, float from, Point b, float to, float radius)
        {
            if (Min(a.X, b.X) > Center.X + Half + radius || Max(a.X, b.X) < Center.X - Half - radius ||
                Min(a.Z, b.Z) > Center.Z + Half + radius || Max(a.Z, b.Z) < Center.Z - Half - radius) return false;
            return Blocks(a, from - radius, b, to - radius, radius, 2 * radius, false);
        }

        internal bool Blocks(Point a, float from, Point b, float to, float pad, float height, bool step)
        {
            foreach (var wall in Walls)
                if (wall.Blocks(a, from, b, to, pad, height)) return true;
            if (QuayFitting.Crosses(Center, WindingStair.Core, Base, Top, a, from, b, to, pad, height)) return true;
            for (int i = 0; i < 5; i++)
                if (QuayFitting.Crosses(Rail(i), Post, Deck, Top, a, from, b, to, pad, height)) return true;
            if (step) return false;
            if (Plinth.Blocks(a, from, b, to, pad, height)) return true;
            return Stair.Screens(a - Center, from + pad, b - Center, to + pad, pad);
        }
    }
}
