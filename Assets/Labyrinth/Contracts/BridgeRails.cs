using System;
using static System.MathF;

namespace Labyrinth.Contracts
{
    // The port's six bays, in metres in the boat frame. The end posts
    // straddle the ends of the boards. Ancient spans have their own masonry.
    public readonly struct BridgeRails
    {
        public const int Bays = 6, Pieces = Bays * 4 + 2;
        public const float Inset = .084f, Post = .155f, Crown = 1.088f, Stub = .32f;
        public const float Cap = .184f, CapLevel = 1.1f, CapDepth = .08f;
        public const float Rail = .13f, RailLevel = .986f;
        public const float Brace = .081f, Low = .182f, High = .861f;
        public static float ClearWidth(float width) => width - 2 * Inset - Cap;
        readonly Block deck;
        public readonly Point Along, Across;
        public readonly float Span, Width;
        public BridgeRails(Block deck)
        {
            this.deck = deck;
            Along = deck.Half.X > deck.Half.Z ? new Point(1, 0) : new Point(0, 1);
            Across = new Point(Along.Z, Along.X);
            Span = deck.Half.Dot(Along);
            Width = deck.Half.Dot(Across);
        }

        public Point Edge(int side) => deck.Center + Across * ((Width - Inset) * side);
        public Point Axis(int side, int bay) => Edge(side) + Along * (Span * (bay - Bays / 2) / (Bays / 2));
        public float Foot(IIsland island, Point at, int bay) => (bay - Bays / 2) % 2 == 0
            ? Min(deck.Top - .521f, island.Sample(at).Y - .236f) : deck.Top - Stub;

        public bool Near(Point a, Point b, float pad)
        {
            if (Width <= 0) return false;
            float r = pad + Cap / 2;
            return Min(a.X, b.X) <= deck.Center.X + deck.Half.X + r &&
                   Max(a.X, b.X) >= deck.Center.X - deck.Half.X - r &&
                   Min(a.Z, b.Z) <= deck.Center.Z + deck.Half.Z + r &&
                   Max(a.Z, b.Z) >= deck.Center.Z - deck.Half.Z - r;
        }

        // A standing traveller meets the cap and the continuous rail.
        // Reserve the full turn even between two clear road samples.
        public bool Crosses(Point a, Point b, float pad, bool leaving = false)
        {
            if (!Near(a, b, pad)) return false;
            Point rail = Along * Span + Across * (Rail / 2);
            Point cap = new Point(Cap / 2, Cap / 2);
            for (int side = -1; side <= 1; side += 2)
            {
                if (BridgeTimber.Crosses(Edge(side), rail, a, b, pad, leaving)) return true;
                for (int i = 0; i <= Bays; ++i)
                    if (BridgeTimber.Crosses(Axis(side, i), cap, a, b, pad, leaving)) return true;
            }
            return false;
        }

        public BridgeTimber Piece(IIsland island, int side, int index) => Piece(island, side, index, false);

        BridgeTimber Piece(IIsland island, int side, int index, bool aboveFeet)
        {
            int bay = index / 4;
            Point at = Axis(side, bay);
            float y = deck.Top;
            switch (index % 4)
            {
                case 0: return new BridgeTimber(at, new Point(Post, Post),
                                                aboveFeet ? y - Stub : Foot(island, at, bay), y + Crown);
                case 1: return new BridgeTimber(at, new Point(Cap, Cap), y + CapLevel - CapDepth / 2,
                                                y + CapLevel + CapDepth / 2);
                case 2: return new BridgeTimber(at + Along * (Span / Bays), Along * (2 * Span / Bays) + Across * Rail,
                                                y + RailLevel - Rail / 2, y + RailLevel + Rail / 2);
                default: return new BridgeTimber(at + Along * (Span / Bays), Along, 2 * Span / Bays, y + Low, y + High);
            }
        }

        public bool Blocks(IIsland island, Point a, float y, Point b, float to, float pad, float height)
        {
            if (Min(y, to) >= deck.Top + CapLevel + CapDepth / 2 || !Near(a, b, pad)) return false;
            // Sight and sound above the shortest tenon need no bed samples.
            bool aboveFeet = Min(y, to) >= deck.Top - Stub;
            for (int side = -1; side <= 1; side += 2)
            for (int i = 0; i < Pieces; ++i)
                if (Piece(island, side, i, aboveFeet).Blocks(a, y, b, to, pad, height)) return true;
            return false;
        }
    }

    // A finite square section. Size is measured before pitching a brace.
    public readonly struct BridgeTimber
    {
        public readonly Point Center, Size;
        public readonly float Bottom, Top, Depth, Pitch;
        readonly Point half, along;
        readonly float cosine, sine, length;

        internal BridgeTimber(Point center, Point size, float bottom, float top)
        {
            this = default;
            Center = center; Size = size; half = size * .5f;
            Bottom = bottom; Top = top; Depth = top - bottom;
        }

        internal BridgeTimber(Point center, Point axis, float run, float low, float high)
        {
            Center = center; along = axis; Depth = BridgeRails.Brace;
            float rise = high - low;
            length = Sqrt(run * run + rise * rise);
            Pitch = Atan2(rise, run);
            sine = rise / length; cosine = run / length;
            Point width = new Point(axis.Z, axis.X) * Depth;
            Size = axis * length + width;
            half = (axis * (run + Depth * sine) + width) * .5f;
            Bottom = low - Depth * cosine / 2; Top = high + Depth * cosine / 2;
        }

        static bool Clip(float a, float d, float r, ref float enter, ref float exit)
        {
            if (d == 0) return Abs(a) < r;
            float lo = (-r - a) / d, hi = (r - a) / d;
            enter = Max(enter, Min(lo, hi));
            exit = Min(exit, Max(lo, hi));
            return enter < exit;
        }

        public bool Blocks(Point a, float y, Point b, float to, float pad, float height)
        {
            if (Min(y, to) >= Top || Max(y, to) + height <= Bottom) return false;
            float lo = 0, hi = 1, rise = to - y;
            float mid = y + (height - Bottom - Top) * .5f;
            if (!Clip(mid, rise, (Top - Bottom + height) * .5f, ref lo, ref hi)) return false;
            Point delta = b - a;
            if (Pitch != 0)
            {
                // Intersect both pitched faces and both end cuts within
                // that same interval. A ray can pass either side of a brace.
                float u = (a - Center).Dot(along), du = delta.Dot(along);
                if (!Clip(u * cosine + mid * sine, du * cosine + rise * sine,
                          length / 2 + pad * cosine + height / 2 * sine, ref lo, ref hi) ||
                    !Clip(mid * cosine - u * sine, rise * cosine - du * sine,
                          Depth / 2 + pad * sine + height / 2 * cosine, ref lo, ref hi)) return false;
            }
            return Crosses(Center, half, lo == 0 ? a : a + delta * lo, hi == 1 ? b : a + delta * hi, pad);
        }

        // Sweep a round footprint against a box. The expanded sides are
        // flat and the four corners circular, including past the abutment.
        internal static bool Crosses(Point center, Point half, Point a, Point b, float pad, bool leaving = false)
        {
            Point p = a - center, q = b - center, d = b - a;
            if (Min(p.X, q.X) >= half.X + pad || Max(p.X, q.X) <= -half.X - pad ||
                Min(p.Z, q.Z) >= half.Z + pad || Max(p.Z, q.Z) <= -half.Z - pad) return false;
            float x = Abs(p.X) - half.X, z = Abs(p.Z) - half.Z;
            if (x < pad && z < pad && (x <= 0 || z <= 0 || x * x + z * z < pad * pad))
            {
                // A resident saved in old timber may step straight out,
                // never back in or through an unrelated piece.
                if (!leaving) return true;
                if (x > 0 && z > 0)
                    return x * Sign(p.X) * d.X + z * Sign(p.Z) * d.Z <= 0;
                return !(x >= z && p.X * d.X >= 0 && d.X != 0 ||
                         z >= x && p.Z * d.Z >= 0 && d.Z != 0);
            }
            float enter = 0, exit = 1;
            if (Clip(p.X, d.X, half.X + pad, ref enter, ref exit) &&
                Clip(p.Z, d.Z, half.Z + pad, ref enter, ref exit))
            {
                Point hit = p + d * enter;
                if (pad == 0 || Abs(hit.X) <= half.X || Abs(hit.Z) <= half.Z) return true;
                Point corner = new Point(Sign(hit.X) * half.X, Sign(hit.Z) * half.Z);
                float t = d.Squared == 0 ? 0 : Rules.Clamp((corner - p).Dot(d) / d.Squared, enter, exit);
                return (p + d * t - corner).Squared < pad * pad;
            }
            return false;
        }
    }
}
