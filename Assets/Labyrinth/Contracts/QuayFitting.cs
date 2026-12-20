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
        readonly bool light;

        public const float FoundationDepth = 5, FoundationRadius = 2.18f, Plinth = .62f;
        public const float Foot = .12f, Knee = .35f, Shoulder = .51f;
        public const float FootRadius = 2.13f, KneeRadius = 2.04f, ShoulderRadius = 2.02f;
        public const float Batter = .033f, GalleryRadius = 2.15f, Pinnacle = 20.92f;
        public static float ShaftRadius(float y) => 1.846f - y * Batter;
        public const float CaskHeight = .79f, HoopWidth = .371f, Swell = .097f;
        public static float HoopRadius(float y) => (HoopWidth + Swell * MathF.Sin(MathF.PI * y)) * CaskHeight;
        public static readonly float CaskRadius = HoopRadius(.47f);
        public static readonly Point LightHalf = new Point(FoundationRadius, FoundationRadius);

        QuayFitting(Point center, float datum, bool tower)
        {
            Center = center; Datum = datum; light = tower;
        }

        public static QuayFitting Light(IIsland island)
        {
            Point p = island.Port.Beacon;
            return new QuayFitting(p, island.Sample(p).Y, true);
        }

        public static QuayFitting Cask(Point landing) =>
            new QuayFitting(landing - new Point(0, Harbor.PierLength) + new Point(-1.16f, 11.94f),
                            Harbor.Deck, false);

        public float Radius => light ? FoundationRadius : CaskRadius;
        public int Count => light ? 10 : 1;
        public int FootSections => light ? 4 : 1;

        // Conservative circular envelopes around the closed sections.
        // The gallery does not widen the ground-level foot or its shadow.
        public (float Radius, float Bottom, float Top) Section(int index)
        {
            if (!light && index == 0) return (CaskRadius, Datum, Datum + CaskHeight);
            if (!light) throw new ArgumentOutOfRangeException(nameof(index));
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
            Point d = b - a;
            float t = d.Squared == 0 ? 0 : (Center - a).Dot(d) / d.Squared;
            for (int i = 0; i < Count; ++i)
            {
                var s = Section(i);
                if (MathF.Min(from, to) >= s.Top || MathF.Max(from, to) + height < s.Bottom) continue;
                float enter = 0, exit = 1;
                if (to != from)
                {
                    float lo = (s.Bottom - height - from) / (to - from);
                    float hi = (s.Top - from) / (to - from);
                    enter = MathF.Max(0, MathF.Min(lo, hi));
                    exit = MathF.Min(1, MathF.Max(lo, hi));
                }
                Point foot = a + d * Rules.Clamp(t, enter, exit);
                float width = s.Radius + pad;
                if ((foot - Center).Squared < width * width) return true;
            }
            return false;
        }
    }
}
