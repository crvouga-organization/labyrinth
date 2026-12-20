using System;

namespace Labyrinth.Contracts
{
    // One closed fixture at a time. Positions are horizontal world metres
    // and elevations are absolute. A ray can pass over the barrel or below
    // the gallery even when its plan projection crosses the footprint.
    public readonly struct QuayFitting
    {
        public readonly Point Center;
        public readonly float Datum;
        enum Kind : byte { Cask, Tower, Pile, Spar, Lamp }
        readonly Kind kind;
        readonly float heel, head;

        public const float FoundationDepth = 5, FoundationRadius = 2.18f, Plinth = .62f;
        public const float Foot = .12f, Knee = .35f, Shoulder = .51f;
        public const float FootRadius = 2.13f, KneeRadius = 2.04f, ShoulderRadius = 2.02f;
        public const float Batter = .033f, GalleryRadius = 2.15f, Pinnacle = 20.92f;
        public static float ShaftRadius(float y) => 1.846f - y * Batter;
        public const float CaskHeight = .79f, HoopWidth = .371f, Swell = .097f;
        public static float HoopRadius(float y) => (HoopWidth + Swell * MathF.Sin(MathF.PI * y)) * CaskHeight;
        public static readonly float CaskRadius = HoopRadius(.47f);
        public static readonly Point LightHalf = new Point(FoundationRadius, FoundationRadius);

        QuayFitting(Point center, float datum, Kind shape, float bottom = 0, float top = 0)
        {
            Center = center; Datum = datum; kind = shape; heel = bottom; head = top;
        }

        public static QuayFitting Light(IIsland island)
        {
            Point p = island.Port.Beacon;
            return new QuayFitting(p, island.Sample(p).Y, Kind.Tower);
        }

        public static QuayFitting Cask(Point landing) =>
            new QuayFitting(landing - new Point(0, Harbor.PierLength) + new Point(-1.16f, 11.94f),
                            Harbor.Deck, Kind.Cask);

        public const int Bays = 5, Piles = 2 * (Bays + 1), PierParts = Piles + 2;
        public const float Span = (Harbor.PierLength - .5f) / Bays;
        public const float Rail = Harbor.PierHalfWidth + .02f, Toe = .24f, PileRadius = .178f, HeelRadius = .189f;
        public const float MastHeight = 3.15f, MastRadius = .118f;
        public const float Yard = 3.04f, Inset = .55f, Drop = .682f, LampSize = 1.05f;
        public static int Mast(int side) => side == 1 ? 4 : 2;
        public static float Heel(float bed) => MathF.Min(Harbor.Sea - .2f, bed - .34f);
        public static float Head(ulong seed, int side, int bay) => .56f + .15f * Rules.Unit(seed, (ulong)(bay + 51 + side));
        public static Point Station(Point landing, int side, int bay) =>
            landing - new Point(0, Harbor.PierLength) + new Point(Rail * side, Toe) + new Point(0, bay * Span);

        // The last two pieces hang above the lane. Keep them separate
        // from the posts so the space below the glass stays open.
        public static QuayFitting Timber(IIsland island, int index)
        {
            if ((uint)index >= PierParts) throw new ArgumentOutOfRangeException(nameof(index));
            Point landing = island.Port.Landing;
            if (index >= Piles)
            {
                int hand = index == Piles ? -1 : 1;
                Point post = Station(landing, hand, Mast(hand));
                return new QuayFitting(post - new Point(hand * Inset, 0), Harbor.Deck, Kind.Lamp);
            }
            int side = index <= Bays ? -1 : 1;
            int bay = index % (Bays + 1);
            Point center = Station(landing, side, bay);
            float bottom = Heel(island.Sample(center).Y);
            return new QuayFitting(center, Harbor.Deck, bay == Mast(side) ? Kind.Spar : Kind.Pile,
                                   bottom, Harbor.Deck + Head(island.Seed, side, bay));
        }

        public static bool NearPier(Point landing, Point a, Point b, float pad)
        {
            float reach = Rail + .19f + pad;
            return MathF.Min(a.X, b.X) <= landing.X + reach && MathF.Max(a.X, b.X) >= landing.X - reach &&
                   MathF.Min(a.Z, b.Z) <= landing.Z + pad && MathF.Max(a.Z, b.Z) >= landing.Z - Harbor.PierLength - pad;
        }

        public float Radius => kind switch
        {
            Kind.Tower => FoundationRadius,
            Kind.Cask => CaskRadius,
            Kind.Lamp => .215f * LampSize,
            _ => HeelRadius
        };
        public int Count => kind == Kind.Tower ? 10 : kind == Kind.Spar ? 3 : kind == Kind.Pile ? 2 : 1;
        // Only the pile head spans the walking level. The buried toe,
        // rising spar and glass still intercept flight and sloping rays.
        public bool WalkingSection(int index) =>
            kind == Kind.Pile || kind == Kind.Spar ? index == 1 : kind != Kind.Lamp;
        public int FootSections => kind == Kind.Tower ? 4 : Count;

        // Conservative circular envelopes around the closed sections.
        // The gallery does not widen the ground-level foot or its shadow.
        public (float Radius, float Bottom, float Top) Section(int index)
        {
            if ((uint)index >= Count) throw new ArgumentOutOfRangeException(nameof(index));
            if (kind == Kind.Cask) return (CaskRadius, Datum, Datum + CaskHeight);
            if (kind == Kind.Lamp) return (Radius, Datum + Yard - Drop, Datum + Yard);
            if (kind == Kind.Pile || kind == Kind.Spar)
            {
                if (index == 0) return (Radius, heel, Datum);
                if (index == 1) return (PileRadius, Datum, head);
                return (MastRadius, head, Datum + MastHeight);
            }
            return index switch
            {
                0 => (FoundationRadius, Datum - FoundationDepth, Datum + Foot),
                1 => (FootRadius, Datum + Foot, Datum + Knee),
                2 => (KneeRadius, Datum + Knee, Datum + Shoulder),
                3 => (ShoulderRadius, Datum + Shoulder, Datum + Plinth),
                4 => (ShaftRadius(Plinth), Datum + Plinth, Datum + 7),
                5 => (ShaftRadius(7), Datum + 7, Datum + 13.55f),
                6 => (GalleryRadius, Datum + 13.55f, Datum + 15.16f),
                7 => (1.39f, Datum + 15.16f, Datum + 18.017f),
                8 => (1.81f, Datum + 18.017f, Datum + 19.84f),
                9 => (.061f, Datum + 19.84f, Datum + Pinnacle),
                _ => throw new ArgumentOutOfRangeException(nameof(index))
            };
        }

        // Project the centre onto a segment, then restrict the projection
        // to the interval in which the moving body spans a given section.
        public bool Blocks(Point a, float from, Point b, float to, float pad, float height)
        {
            float reach = Radius + pad;
            if (Center.X < MathF.Min(a.X, b.X) - reach || Center.X > MathF.Max(a.X, b.X) + reach ||
                Center.Z < MathF.Min(a.Z, b.Z) - reach || Center.Z > MathF.Max(a.Z, b.Z) + reach) return false;
            for (int i = 0; i < Count; ++i)
            {
                var s = Section(i);
                if (Crosses(Center, s.Radius, s.Bottom, s.Top, a, from, b, to, pad, height)) return true;
            }
            return false;
        }

        public static bool Crosses(Point center, float radius, float bottom, float top,
                                   Point a, float from, Point b, float to, float pad, float height)
        {
            if (MathF.Min(from, to) >= top || MathF.Max(from, to) + height < bottom) return false;
            float enter = 0, exit = 1;
            if (to != from)
            {
                float lo = (bottom - height - from) / (to - from);
                float hi = (top - from) / (to - from);
                enter = MathF.Max(0, MathF.Min(lo, hi));
                exit = MathF.Min(1, MathF.Max(lo, hi));
            }
            Point d = b - a;
            float t = d.Squared == 0 ? 0 : (center - a).Dot(d) / d.Squared;
            Point foot = a + d * Rules.Clamp(t, enter, exit);
            float width = radius + pad;
            return (foot - center).Squared < width * width;
        }
    }
}
