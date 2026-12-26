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
        public readonly bool Winding;

        public const float FoundationDepth = 5, FoundationRadius = 2.18f, Plinth = .62f;
        public const float Foot = .12f, Knee = .35f, Shoulder = .51f;
        public const float FootRadius = 2.13f, KneeRadius = 2.04f, ShoulderRadius = 2.02f;
        public const float Batter = .033f, GalleryRadius = 2.15f, Pinnacle = 20.92f;
        public static float ShaftRadius(float y) => 1.846f - y * Batter;
        public const float CaskHeight = .79f, HoopWidth = .371f, Swell = .097f;
        public static float HoopRadius(float y) => (HoopWidth + Swell * MathF.Sin(MathF.PI * y)) * CaskHeight;
        public static readonly float CaskRadius = HoopRadius(.47f);
        public static readonly Point LightHalf = new Point(FoundationRadius, FoundationRadius);

        QuayFitting(Point center, float datum, Kind shape, float bottom = 0, float top = 0, bool winding = false)
        {
            Center = center; Datum = datum; kind = shape; heel = bottom; head = top;
            Winding = winding;
        }

        public static QuayFitting Light(IIsland island)
        {
            Point p = island.Port.Beacon;
            float y = island.Sample(p).Y;
            return new QuayFitting(p, y, Kind.Tower, winding: LightStation.Seated(island,p,y));
        }

        public static QuayFitting Cask(Point landing) =>
            new QuayFitting(landing - new Point(0, Harbor.IssuedLength) + new Point(-1.16f, 11.94f),
                            Harbor.Deck, Kind.Cask);

        public const float Span = Harbor.Bay;
        public const float Rail = Harbor.PierHalfWidth + .02f, Toe = .24f, PileRadius = .178f, HeelRadius = .189f;
        public const float MastHeight = 3.15f, MastRadius = .118f;
        public const float Yard = 3.04f, Inset = .55f, Drop = .682f, LampSize = 1.05f;
        public static int Mast(Harbor harbor, int side) => side == 1 ? harbor.Bays - 1 : 2;
        public static float Heel(float bed) => MathF.Min(Harbor.Sea - .2f, bed - .34f);
        public static float Head(ulong seed, int side, int bay) => .56f + .15f * Rules.Unit(seed, (ulong)(bay + 51 + side));
        public static Point Station(Harbor harbor, int side, int bay) =>
            harbor.Toe + new Point(Rail * side, Toe) + new Point(0, bay * Span);

        // The last two pieces hang above the lane. Keep them separate
        // from the posts so the space below the glass stays open.
        public static QuayFitting Timber(IIsland island, int index)
        {
            var harbor = island.Port.Harbor;
            if ((uint)index >= harbor.PierParts) throw new ArgumentOutOfRangeException(nameof(index));
            if (index >= harbor.Piles)
            {
                int hand = index == harbor.Piles ? -1 : 1;
                Point post = Station(harbor, hand, Mast(harbor, hand));
                return new QuayFitting(post - new Point(hand * Inset, 0), Harbor.Deck, Kind.Lamp);
            }
            int side = index <= harbor.Bays ? -1 : 1;
            int bay = index % (harbor.Bays + 1);
            Point center = Station(harbor, side, bay);
            float bottom = Heel(island.Sample(center).Y);
            return new QuayFitting(center, Harbor.Deck, bay == Mast(harbor, side) ? Kind.Spar : Kind.Pile,
                                   bottom, Harbor.Deck + Head(island.Seed, side, bay));
        }

        public static bool NearPier(Harbor harbor, Point a, Point b, float pad)
        {
            Point landing = harbor.Landing;
            float reach = Rail + .19f + pad;
            return MathF.Min(a.X, b.X) <= landing.X + reach && MathF.Max(a.X, b.X) >= landing.X - reach &&
                   MathF.Min(a.Z, b.Z) <= landing.Z + pad && MathF.Max(a.Z, b.Z) >= harbor.Toe.Z - pad;
        }

        public float Radius => kind switch
        {
            Kind.Tower => FoundationRadius,
            Kind.Cask => CaskRadius,
            Kind.Lamp => .215f * LampSize,
            _ => HeelRadius
        };
        const int Gallery = LightStation.Lower + 6;
        public int Count => kind == Kind.Tower ? Gallery + (Winding ? LightStation.Upper + LightStation.Posts : 0) :
            kind == Kind.Spar ? 3 : kind == Kind.Pile ? 2 : 1;
        // Only the pile head spans the walking level. The buried toe,
        // rising spar and glass still intercept flight and sloping rays.
        public bool WalkingSection(int index) =>
            kind == Kind.Pile || kind == Kind.Spar ? index == 1 : kind != Kind.Lamp &&
            (kind != Kind.Tower || index < LightStation.Lower);
        public Point SectionCenter(int index)
        {
            if (kind != Kind.Tower) return Center;
            if (Winding)
            {
                if (index == LightStation.Bench) return Center + LightStation.Oil;
                if (index >= Gallery + LightStation.Upper)
                    return Center + LightStation.Post(index - Gallery - LightStation.Upper);
                if (index >= Gallery) return Center + LightStation.SleeveAxis(index - Gallery);
            }
            return index < LightStation.Lower ? Center + LightStation.Offset(index) : Center;
        }
        public int FootSections => kind == Kind.Tower ? LightStation.Lower : Count;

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
            if (index < LightStation.Walls)
                return (FoundationRadius - LightStation.SillRadius, Datum - FoundationDepth, Datum + Plinth);
            if (index < 2 * LightStation.Walls)
                return (LightStation.ShaftPad, Datum + Plinth, Datum + LightStation.Soffit);
            if (index < LightStation.Bench)
                return (LightStation.Cheek, Datum - FoundationDepth, Datum + LightStation.Soffit);
            if (index == LightStation.Bench)
                return (LightStation.BenchRadius, Datum - FoundationDepth, Datum + LightStation.BenchHeight);
            if (Winding)
            {
                if (index >= Gallery + LightStation.Upper)
                    return (LightStation.PostRadius, Datum + LightStation.Watch, Datum + LightStation.Watch + LightStation.Hand);
                if (index >= Gallery)
                    return (LightStation.Thick, Datum + LightStation.Soffit, Datum + LightStation.Crown);
                // A suspended spindle leaves the store accessible below.
                if (index == LightStation.Lower)
                    return (LightStation.Core, Datum + 1.995f, Datum + LightStation.Watch);
                if (index == LightStation.Lower + 1)
                    return (LightStation.Core, Datum + LightStation.Watch, Datum + LightStation.Crown);
            }
            return (index - LightStation.Lower) switch
            {
                0 => (ShaftRadius(LightStation.Soffit), Datum + LightStation.Soffit, Datum + 7),
                1 => (ShaftRadius(7), Datum + 7, Datum + 13.55f),
                2 => (GalleryRadius, Datum + 13.55f, Datum + 15.16f),
                3 => (1.39f, Datum + 15.16f, Datum + 18.017f),
                4 => (1.81f, Datum + 18.017f, Datum + 19.84f),
                5 => (.061f, Datum + 19.84f, Datum + Pinnacle),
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
                if (Crosses(SectionCenter(i), s.Radius, s.Bottom, s.Top, a, from, b, to, pad, height)) return true;
            }
            return height <= 2 * pad + .0001f && Stairs(a, from + pad, b, to + pad, pad);
        }

        // Point heights in this test are at the centre of the swept shaft.
        public bool Stairs(Point a, float from, Point b, float to, float pad)
        {
            if (!Winding) return false;
            float r = LightStation.Rim + pad;
            if (Center.X < MathF.Min(a.X, b.X) - r || Center.X > MathF.Max(a.X, b.X) + r ||
                Center.Z < MathF.Min(a.Z, b.Z) - r || Center.Z > MathF.Max(a.Z, b.Z) + r) return false;
            return LightStation.Screens(a - Center, from - Datum, b - Center, to - Datum, pad);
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
