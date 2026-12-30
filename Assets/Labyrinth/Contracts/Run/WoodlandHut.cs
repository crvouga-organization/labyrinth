using System;
using static System.MathF;

namespace Labyrinth.Contracts
{
    // A single room raised on a stone sill. The frame faces the road by
    // quarter turns, so the same measured faces can go into Buildings with
    // the rest of this run's solids. All levels are metres above the sea.
    public sealed class WoodlandHut
    {
        public const float Half = 2.85f, Depth = 2.5f, Skin = .18f, Door = .86f, Lintel = 2.25f;
        public const float Eaves = 2.57f, Window = .69f, Sill = 1.05f, Head = 2.02f;
        public const float Tread = .48f, Reach = 1.07f, Rise = .165f, Pad = 4.12f;
        public const float Counter = -.52f, Bench = .91f, Trade = 1.17f, Board = 1.09f, Lip = .29f;
        public const float Cot = -2, Pillow = -.91f, Quilt = .54f, Rack = -.64f;
        public const float BellSide = .676f, BellFront = .077f, BowlSide = .068f, BowlFront = -.047f;
        public const float Bolster = .716f, HeadY = Quilt + .055f;
        public const float PestleSide = .151f, PestleFront = -.145f, PestleY = .227f;
        public const float RackFront = -Depth + .31f;
        public static float Hook(int i) => .19f * (i - 2);
        public static float SpoonSide(int i) => Hook(i) - .041f * Sin(i * 3.46f);
        public static float SpoonY(int i) => 1.665f - .26f - .06f * Sin(i * 6.99f);
        public const float SpoonFront = RackFront + .069f + .036f;
        public readonly Point Center, Front;
        public int Index { get; internal set; } = -1;
        public Point Bell => At(Trade + BellSide, Counter + BellFront);
        public Point Bowl => At(Trade + BowlSide, Counter + BowlFront);
        public Point Pestle => Bowl + Front.Right * PestleSide + Front * PestleFront;
        public Point Spoon(int i) => At(Rack + SpoonSide(i), SpoonFront);
        public Point Bed => At(Cot, Pillow);
        public Point Roll => Bed + Front * Bolster;
        public readonly float Deck, Base;
        public readonly int Steps;
        public Point Host => At(Trade, Counter - .91f);
        public Point Caller => At(Trade, Counter + .86f);
        public Point Foot => At(0, Depth + Skin / 2 + Tread * Steps + .85f);
        public Point At(float x, float z) => Center + Front.Right * x + Front * z;
        public Point Local(Point at) => new Point((at - Center).Dot(Front.Right), (at - Center).Dot(Front));
        public float Level(int stair) => Deck - Rise * stair;
        public float Along(int stair) => Depth + Skin / 2 + Tread * (stair - .5f);

        public bool Inside(Point at)
        {
            Point p = Local(at);
            return Abs(p.X) < Half && Abs(p.Z) < Depth;
        }

        // A bundle settles on the same board or stone step as the visitor.
        public float Under(Point at)
        {
            Point p = Local(at);
            if (Abs(p.X) <= Half + Skin / 2 && Abs(p.Z) <= Depth + Skin / 2) return Deck;
            if (Abs(p.X) <= Reach && p.Z > Depth)
                for (int i = 1; i <= Steps; i++)
                    if (p.Z <= Along(i) + Tread / 2) return Level(i);
            return float.NegativeInfinity;
        }

        WoodlandHut(Point center, Point front, float deck, float foot, int steps)
        {
            Center = center; Front = front; Deck = deck; Base = foot; Steps = steps;
        }

        // The bank consists of triangles on the north-up survey. Between
        // two timbers a wet vertex or the tip of a ridge can be missed.
        // On a clipped triangle the extreme bed and water heights are at
        // a survey vertex, a sill corner or an edge crossing the sill.
        internal bool DryPlate(Geography frame, Func<Point, Surface> sample)
        {
            const float x = Half + Skin / 2, z = Depth + Skin / 2;
            const int step = SurveyGrid.Step;
            bool Dry(Point p)
            {
                var s = sample(p);
                return s.Depth == 0 && s.Y < Deck;
            }
            // Include either diagonal. A channel turns the ordinary
            // triangulation across a bank. Every point remains on the sill.
            bool Side(Point a, Point b)
            {
                Point u = frame.ToGeographic(a), v = frame.ToGeographic(b);
                bool Cross(float from, float to)
                {
                    float end = Max(from, to);
                    for (float t = Ceiling(Min(from, to) / step) * step; t < end; t += step)
                        if (!Dry(a + (b - a) * ((t - from) / (to - from)))) return false;
                    return true;
                }
                return Dry(a) && Cross(u.X, v.X) && Cross(u.Z, v.Z) &&
                       Cross(u.X - u.Z, v.X - v.Z) && Cross(u.X + u.Z, v.X + v.Z);
            }
            // The half-diagonal is shorter than one survey interval.
            int cell = SurveyGrid.Index(frame.ToGeographic(Center));
            if (cell < 0) return false;
            Point here = SurveyGrid.At(cell);
            for (int i = -1; i <= 1; i++)
            for (int j = -1; j <= 1; j++)
            {
                Point p = frame.ToWorld(here + new Point(i, j) * step);
                Point local = Local(p);
                if (Abs(local.X) <= x && Abs(local.Z) <= z && !Dry(p)) return false;
            }
            Point a = At(-x, -z), b = At(x, -z), c = At(x, z), d = At(-x, z);
            return Side(a, b) && Side(b, c) && Side(c, d) && Side(d, a);
        }

        // Measure the full timber plate. Try each tread count from the top
        // down. A landing must meet the bank across the width of the doorway.
        internal static WoodlandHut Fit(IIsland island, Pitches land, Point at, Point road, out Point[] trail)
        {
            trail = null;
            if (!land.Clear(at, Pad)) return null;
            Point dir = road - at;
            Point front = Abs(dir.X) > Abs(dir.Z) ? new Point(Sign(dir.X), 0) : new Point(0, Sign(dir.Z));
            Point Here(float x, float z) => at + front.Right * x + front * z;
            float low = float.MaxValue, high = float.MinValue;
            for (int i = -5; i <= 5; i++)
            for (int k = -5; k <= 5; k++)
            {
                float y = land.Level(Here(.6f * i, .53f * k), out float water);
                low = Min(low, y); high = Max(high, y);
                if (water > y || high - low > 1.05f) return null;
            }
            float deck = high + .075f;
            for (int n = 0; n <= 4; n++)
            {
                float z = Depth + Skin / 2 + n * Tread;
                float step = deck - n * Rise;
                bool highStep = false;
                for (int side = -1; side <= 1; side++)
                {
                    float y = land.Level(Here(side * .64f, z + .29f), out float water);
                    if (water > y || step < y - .065f) return null;
                    low = Min(low, y);
                    highStep |= step - y > .195f;
                }
                if (highStep) continue;
                // Neither the riser nor the level landing can be buried at
                // its uphill end, even where the path runs across the slope.
                for (int i = 1; i <= n; i++)
                for (int k = -2; k <= 2; k++)
                {
                    Point p = Here(Reach * .5f * k, Depth + Skin / 2 + i * Tread);
                    if (Max(land.Level(p, out _), land.Level(p - front * Tread, out _)) > deck - Rise * i - .015f)
                        return null;
                }
                var hut = new WoodlandHut(at, front, deck, low - .18f, n);
                if (!hut.DryPlate(island.Frame, island.Sample) || !land.Walk(hut.Foot, at, 1.1f)) return null;
                trail = land.Trail(road, hut.Foot);
                if (trail != null && (trail[trail.Length - 2] - hut.Foot).Dot(front) > 0) return hut;
                return null;
            }
            return null;
        }

        internal void Frame(Buildings built)
        {
            void Solid(BuiltKind kind, float x, float z, float w, float d, float bottom, float top)
            {
                Point half = Front.X == 0 ? new Point(w, d) : new Point(d, w);
                built.Add(new Built(kind, AreaKind.None, -1, At(x, z), half, bottom, top));
            }
            const float h = Skin / 2;
            Solid(BuiltKind.Deck, 0, 0, Half + h, Depth + h, Base, Deck);
            for (int i = 1; i <= Steps; i++) Solid(BuiltKind.Deck, 0, Along(i), Reach, Tread / 2, Base, Level(i));
            Solid(BuiltKind.House, 0, -Depth, Half, h, Deck, Deck + Eaves);
            Solid(BuiltKind.House, 0, Depth, Door, h, Deck + Lintel, Deck + Eaves);
            for (int s = -1; s <= 1; s += 2)
            {
                Solid(BuiltKind.House, s * (Half + Door) / 2, Depth, (Half - Door) / 2, h, Deck, Deck + Eaves);
                Solid(BuiltKind.House, s * Half, 0, h, Window, Deck, Deck + Sill);
                Solid(BuiltKind.House, s * Half, 0, h, Window, Deck + Head, Deck + Eaves);
                for (int end = -1; end <= 1; end += 2)
                    Solid(BuiltKind.House, s * Half, end * (Depth + Window) / 2, h, (Depth - Window) / 2, Deck, Deck + Eaves);
            }
            Solid(BuiltKind.Table, Trade, Counter, Board, Lip, Deck, Deck + Bench);
            Solid(BuiltKind.Bed, Cot, Pillow, .54f, 1.03f, Deck, Deck + Quilt);
            Solid(BuiltKind.Shelf, Rack, RackFront, .58f, .21f, Deck, Deck + 1.95f);
        }
    }
}
