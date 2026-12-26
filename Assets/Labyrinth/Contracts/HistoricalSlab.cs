using System;
using static System.MathF;

namespace Labyrinth.Contracts
{
    // These forms stand free of the maze wall list. Distances are metres
    // along and across the span in the mounted (boat) frame.
    public readonly struct HistoricalSlab
    {
        public readonly Point Center, Along, Half;
        public readonly float Top, Bottom;
        public readonly Feature Kind;
        public readonly GateWatch Watch;
        public bool Pier => Kind == Feature.Shrine || Kind == Feature.Watchtower;
        public Point Bounds => new Point(Abs(Along.X) * Half.X + Abs(Along.Z) * Half.Z,
                                         Abs(Along.Z) * Half.X + Abs(Along.X) * Half.Z);
        // The site is retained as a broad bound for vegetation and routes.
        // A mounted tower also owns the open courses inside that bound.
        public HistoricalSlab(SiteRecord s, Geography frame) : this(s, frame, null) { }

        internal HistoricalSlab(Point center, Point along, Point half, float bottom, float top)
        {
            Center = center; Along = along; Half = half;
            Bottom = bottom; Top = top; Kind = Feature.Watchtower; Watch = null;
        }

        internal HistoricalSlab(SiteRecord s, Geography frame, GateWatch watch)
        {
            Watch = watch;
            Kind = s.Kind;
            if (s.Radius <= 0 || s.Height <= 0 ||
                Kind is not (Feature.Shrine or Feature.Watchtower or Feature.Bridge or Feature.Roof))
                throw new ArgumentException("Invalid freestanding masonry", nameof(s));
            Center = frame.ToWorld(s.At);
            if (Kind == Feature.Bridge)
            {
                Along = (frame.North.Right * s.Direction.X + frame.North * s.Direction.Z).Unit;
                Half = new Point(s.Radius, s.Subtype * .05f);
                if (Half.Z <= 0 || Along.Squared < .99f)
                    throw new ArgumentException("Bridge span has no bearing", nameof(s));
                Top = s.Y;
                Bottom = Top - s.Height;
            }
            else
            {
                float side = Kind == Feature.Roof ? s.Radius : s.Radius * .70710678f;
                Along = new Point(1, 0);
                Half = new Point(side, side);
                Bottom = s.Y;
                Top = Bottom + s.Height;
            }
        }

        public bool Contains(Point p, float pad = 0)
        {
            Point d = p - Center;
            return Abs(d.Dot(Along)) <= Half.X + pad && Abs(d.Dot(Along.Right)) <= Half.Z + pad;
        }

        // Clip a swept upright body, or a sight ray if height and pad are zero.
        public bool Blocks(Point a, float ay, Point b, float by, float pad, float height, bool step = false)
        {
            Point p = a - Center, q = b - Center;
            float low = 0, high = 1;
            return Trim(p.Dot(Along), q.Dot(Along), -Half.X - pad, Half.X + pad, ref low, ref high) &&
                   Trim(p.Dot(Along.Right), q.Dot(Along.Right), -Half.Z - pad, Half.Z + pad, ref low, ref high) &&
                   Trim(ay, by, Bottom - height, Top, ref low, ref high) &&
                   (Watch == null || Watch.Blocks(a, ay, b, by, pad, height, step));
        }

        static bool Trim(float a, float b, float min, float max, ref float start, ref float end)
        {
            if (a == b) return a >= min && a <= max;
            float x = (min - a) / (b - a), y = (max - a) / (b - a);
            start = Max(start, Min(x, y));
            end = Min(end, Max(x, y));
            return start <= end;
        }
    }
}
