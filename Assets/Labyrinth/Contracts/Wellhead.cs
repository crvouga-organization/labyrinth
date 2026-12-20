using System;
using static System.MathF;

namespace Labyrinth.Contracts
{
    // The chart stores the shaft axis. Its dry working edge, windlass and
    // timber frame share one ground datum, in metres in the boat frame.
    public readonly struct Wellhead
    {
        public const float Radius = .944f, Shoulder = .84f, Lip = .93f, Cap = .942f, Foot = -.73f;
        public const float Axle = 1.789f, HalfSpan = 1.112f, Drum = .109f;
        public const float PostOffset = .795f, PostHalf = .0725f, PostTop = 2.49f;
        public const float RoofX = .533f, RoofY = 2.71f, Run = 1.079f, Rise = .632f;
        public const float RoofDepth = 1.832f, Thickness = .119f, HalfRise = (Rise + Thickness) / 2;
        public const float Apron = 2, StandOff = 1.44f, Tolerance = .055f;
        public const float MaximumDepth = 25.4f;
        public const float GripOffset = .89f, GripHeight = 1.18f, Reach = .82f;
        public const float GripHalf = .15f, GripRadius = .036f;
        public static Point Bounds => new Point(HalfSpan, Radius);
        public readonly Point Center, Outward;
        public readonly float Base;
        public Point Stance => Center + Outward * StandOff;
        public Point Grip => Center + Outward * GripOffset;
        public Point Post(int side) => Center + new Point(side * PostOffset, 0);

        public Wellhead(IIsland island) : this(island.Port.Well, island.Port.Landing, island.Sample) { }

        public Wellhead(Point center, Point landing, Func<Point, Surface> sample)
        {
            Center = center;
            Base = sample(center).Y;
            // Between the uprights prefer an even reach from dry ground,
            // then a shorter first journey. A later obstruction cannot move
            // the grip or award a bucket from the far side of the shaft.
            Outward = new Point(0, -1);
            float best = float.PositiveInfinity;
            for (int face = -1; face <= 1; face += 2)
            for (int side = -2; side <= 2; side++)
            {
                Point axis = side == 0 ? new Point(0, face) :
                    Abs(side) == 1 ? new Point(side * .6f, face * .8f) : new Point(side * .4f, face * .6f);
                Point at = center + axis * StandOff;
                Surface s = sample(at);
                float cost = Abs(s.Y - Base) + .04f * at.Distance(landing);
                if (s.Depth > 0 || cost >= best) continue;
                Outward = axis;
                best = cost;
            }
        }

        // SiteRecord.Subtype holds decimetres below local ground plus one.
        // A measured zero and an issued chart without a reading are distinct.
        public static byte Reading(float depth) => checked((byte)(1 + Floor(depth * 10 + .5f)));
        public static float? Depth(byte reading) => reading == 0 ? null : (reading - 1) * .1f;

        // The bucket must also clear the curb. In the absence of a survey
        // reading assume one metre below ground for the work estimate only.
        public static float Lift(IIsland island)
        {
            if (island is ILayeredIsland { Atlas: { } atlas })
                foreach (var site in atlas.Town.Sites)
                    if (site.Kind == Feature.Well && Depth(site.Subtype) is float depth) return Lip + depth;
            return Lip + 1;
        }

        // Check the near handhold from a standing person's working height.
        public bool InReach(Point at, float feet)
        {
            float rise = Base + GripHeight - (feet + 1.2f);
            return (at - Stance).Squared <= Tolerance * Tolerance &&
                   (at - Grip).Squared + rise * rise <= Reach * Reach;
        }

        static bool Clip(float a, float b, float min, float max, ref float lo, ref float hi)
        {
            if (a == b) return a >= min && a <= max;
            float u = (min - a) / (b - a), v = (max - a) / (b - a);
            lo = Max(lo, Min(u, v));
            hi = Min(hi, Max(u, v));
            return lo <= hi;
        }

        static bool Box(Point a, Point b, float x, float z, float lo = 0, float hi = 1) =>
            Clip(a.X, b.X, -x, x, ref lo, ref hi) && Clip(a.Z, b.Z, -z, z, ref lo, ref hi);

        static bool Stone(Point a, Point b, float pad, float lo = 0, float hi = 1)
        {
            Point d = b - a;
            float t = Rules.Clamp(-a.Dot(d) / Max(.00000001f, d.Squared), lo, hi);
            float r = Radius + pad;
            return (a + d * t).Squared <= r * r || hi == 1 && b.Squared <= r * r;
        }

        bool Nearby(Point a, Point b, float pad) =>
            Min(a.X, b.X) <= Center.X + HalfSpan + pad && Max(a.X, b.X) >= Center.X - HalfSpan - pad &&
            Min(a.Z, b.Z) <= Center.Z + Radius + pad && Max(a.Z, b.Z) >= Center.Z - Radius - pad;

        // Walkers reserve the protruding axle ends. The two post bases
        // fit inside the stone. The high roof clears a standing person.
        public bool Crosses(Point a, Point b, float pad)
        {
            if (!Nearby(a, b, pad)) return false;
            a -= Center;
            b -= Center;
            return Stone(a, b, pad) || Box(a, b, HalfSpan + pad, Drum + pad);
        }

        // An issued checkpoint can start a walker within the old permeable
        // shaft. Only an outward step from an existing overlap can escape.
        // Clearance at either endpoint in isolation remains false inside.
        public bool Egress(Point a, Point b, float pad)
        {
            if (a.Equals(b) || !Crosses(a, a, pad)) return false;
            Point d = a - Center, step = b - a;
            if (d.Dot(step) < 0 || (b - Center).Squared <= d.Squared) return false;
            // Moving away from the stone can still cut through the axle.
            // Keep the step level with or moving out of its nearest face.
            if (!Box(d, b - Center, HalfSpan + pad, Drum + pad)) return true;
            float end = HalfSpan + pad - Abs(d.X), side = Drum + pad - Abs(d.Z);
            if (end < 0 || side < 0) return false;
            return end <= side && d.X * step.X >= 0 || side <= end && d.Z * step.Z >= 0;
        }

        // Highest upper face under a descending body. Never hoist a
        // grounded walker to the top of an overlapping obstacle.
        public float Bearing(Point at, float y, float pad)
        {
            Point p = at - Center;
            float x = Abs(p.X), z = Abs(p.Z);
            if (x > HalfSpan + pad || z > Radius + pad) return float.NegativeInfinity;
            if (x <= RoofX + Run * .5f + pad && z <= RoofDepth * .5f + pad)
            {
                // The two panels overlap by 13 mm. Even a small load
                // straddling their seam bears on the higher inner corners.
                float top = Base + RoofY + Min(HalfRise, Thickness * .5f + (RoofX - x + pad) * Rise / Run);
                if (y >= top - .22f) return top;
            }
            if (z <= Drum + pad && y >= Base + Axle + Drum - .22f) return Base + Axle + Drum;
            if (p.Squared <= (Radius + pad) * (Radius + pad) && y >= Base + Cap - .22f) return Base + Cap;
            return float.NegativeInfinity;
        }

        // Sound events use the same height-clipped sections. Only a ray
        // through the well's bounds needs a ground sample or further work.
        public static bool Screens(IIsland island, Point a, float ay, Point b, float by)
        {
            Point center = island.Port.Well;
            a -= center;
            b -= center;
            if (!Box(a, b, HalfSpan, Radius)) return false;
            float level = island.Sample(center).Y;
            return Intersects(a, ay - level, b, by - level, 0, 0);
        }

        // Clip in Y before testing the footprint. A ray can pass above the
        // lip, under the axle and between the uprights. Pad is the horizontal
        // body radius, ay/by are the moving base and height extends upward.
        public bool Blocks(Point a, float ay, Point b, float by, float pad, float height) =>
            Nearby(a, b, pad) && Intersects(a - Center, ay - Base, b - Center, by - Base, pad, height);

        static bool Intersects(Point a, float ay, Point b, float by, float pad, float height)
        {
            float lo = 0, hi = 1;
            if (Clip(ay, by, Foot - height, Cap, ref lo, ref hi) && Stone(a, b, pad, lo, hi)) return true;
            lo = 0; hi = 1;
            if (Clip(ay, by, Axle - Drum - height, Axle + Drum, ref lo, ref hi) &&
                Box(a, b, HalfSpan + pad, Drum + pad, lo, hi)) return true;
            for (int side = -1; side <= 1; side += 2)
            {
                lo = 0; hi = 1;
                Point post = new Point(side * PostOffset, 0);
                if (Clip(ay, by, -height, PostTop, ref lo, ref hi) &&
                    Box(a - post, b - post, PostHalf + pad, PostHalf + pad, lo, hi)) return true;
                lo = 0; hi = 1;
                Point roof = new Point(side * RoofX, 0);
                float slope = side * Rise / Run, half = Thickness * .5f + Abs(slope) * pad;
                if (Clip(ay, by, RoofY - HalfRise - height, RoofY + HalfRise, ref lo, ref hi) &&
                    Clip(ay + slope * (a.X - roof.X), by + slope * (b.X - roof.X),
                         RoofY - half - height, RoofY + half, ref lo, ref hi) &&
                    Box(a - roof, b - roof, Run * .5f + pad, RoofDepth * .5f + pad, lo, hi)) return true;
            }
            return false;
        }
    }
}
