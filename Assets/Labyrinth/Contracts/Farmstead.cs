using System;
using static System.MathF;

namespace Labyrinth.Contracts
{
    // Mount the saved holding in the landing frame. Always keep the five
    // original footprints. An open hurdle can stand off to one side where
    // charted approaches are clear. Drills and pasture yield underfoot.
    public readonly struct Farmstead
    {
        public const float PostRadius = .11f, MangerRadius = .38f, Lip = .43f;
        public const float Bay = 2, Span = 1.4f, PlateHeight = 2.32f;
        public const float Verge = 3.8f, Lane = .68f;
        public const float Eave = 1.76f, Gable = 2.38f, Skin = .16f, Pitch = .92f;
        public static readonly float Rake = Sqrt(1 + Pitch * Pitch);
        public static readonly float Angle = Atan(Pitch);
        public readonly Point Center, Forward;
        public readonly float Plate;
        public readonly FieldMargin Field;
        readonly Foot[] feet;
        public int Count => feet?.Length ?? 0;
        public Foot this[int i] => feet[i];

        // Centre plane of two identical, mitred slopes. The feet bear
        // independently but there is one level plate across the four posts.
        public float Ridge => Plate + .17f + Span * Pitch + Skin * Rake * .5f;
        public float Plane(float across) => Ridge - Abs(across) * Pitch;

        public static Point Post(Farm f, int i) =>
            f.Shelter + f.Outward.Right * ((i & 1) == 0 ? -Span : Span) + f.Outward * (i < 2 ? -Bay : Bay);
        public static Point Manger(Farm f) => f.Shelter + f.Outward.Right * 1.24f;
        public static Point Bedding(Farm f, int i) =>
            f.Shelter + f.Outward * ((i - 1) * 1.05f) - f.Outward.Right * .86f;

        public static bool Working(IIsland map) =>
            !map.Port.Abandoned && map.Plots.Count > 0 && map.Farm.Outward.Squared > 0 && map.Farm.Farmer >= 0;

        public Farmstead(IIsland map)
        {
            this = default;
            if (!Working(map)) return;
            Farm f = map.Farm;
            Field = new FieldMargin(map);
            Center = f.Shelter;
            Forward = f.Outward;
            feet = new Foot[5];
            float floor = map.Sample(Center).Y;
            for (int i = 0; i < 4; i++)
            {
                Point at = Post(f, i);
                float y = map.Sample(at).Y;
                floor = Max(floor, y);
                feet[i] = new Foot(at, y, PostRadius, 0);
            }
            Plate = floor + PlateHeight;
            for (int i = 0; i < 4; i++)
                feet[i] = new Foot(feet[i].At, feet[i].Ground, PostRadius, Plate);
            Point tub = Manger(f);
            float bed = map.Sample(tub).Y;
            feet[4] = new Foot(tub, bed, MangerRadius, bed + Lip);
        }

        public readonly struct Foot
        {
            public readonly Point At;
            public readonly float Ground, Radius, Top;
            public float Bottom => Ground - .14f;

            internal Foot(Point at, float ground, float radius, float top)
            {
                At = at; Ground = ground; Radius = radius; Top = top;
            }

            public bool Blocks(Point a, float ay, Point b, float by, float pad, float height)
            {
                if (Min(ay, by) >= Top) return false;
                float start = 0, end = 1;
                if (!Clip(ay, by, Bottom - height, Top, ref start, ref end)) return false;
                Point d = b - a;
                float t = Rules.Clamp((At - a).Dot(d) / Max(d.Squared, .000001f), start, end);
                float r = Radius + pad;
                return (a + d * t - At).Squared < r * r || end == 1 && (b - At).Squared < r * r;
            }
        }

        // The mouths and hooves use the surveyed grazing stations. Keep
        // the original footprints on fallow holdings for the ground pass.
        public static bool Browsed(IIsland map, Point p, float pad)
        {
            if (!(map is ISettlement town)) return false;
            var stations = town.Grazing;
            float extent = .66f + pad;
            for (int i = 0; i < stations.Count; i++)
                if ((stations[i]-p).Squared < extent*extent) return true;
            return false;
        }

        public static bool Cultivated(IIsland map, Point p, float pad) =>
            Cultivated(map.Farm,p,pad) || Browsed(map,p,pad);

        // Keep the weeds out to the turned edge of the two banks. Older
        // charts have a much longer headland between Gate and Near.
        public static bool Cultivated(Farm f, Point p, float pad)
        {
            if (f.Outward.Squared == 0) return false;
            Point d = p - f.Shelter;
            if (Abs(d.Dot(f.Outward)) < Gable + pad &&
                Abs(d.Dot(f.Outward.Right)) < Eave + .08f + pad) return true;
            Point row = f.Far - f.Near;
            Point offset = p - f.Near;
            float length = row.Length;
            if (length <= .01f) return false;
            Point along = row * (1 / length);
            float s = offset.Dot(along);
            if (s < -f.Gate.Distance(f.Near) - .5f - pad || s > length + .6f + pad) return false;
            return Abs(offset.Dot(along.Right)) < Verge + pad;
        }

        // How far inside the standing crop, in metres, below 0 outside it. It
        // is sown in a strip on either side of the lane from Near to Far.
        public static float Sown(Farm f, Point p)
        {
            Point row = f.Far - f.Near, offset = p - f.Near;
            float length = row.Length;
            if (f.Outward.Squared == 0 || length <= .01f) return -9;
            float along = offset.Dot(row) / length, across = Abs(offset.Dot(row.Right)) / length;
            return Min(Min(along, length - along), Min(across - Lane - .1f, Verge - .5f - across));
        }

        // Birds must be able to climb after landing. Reserve the overhang,
        // including the fringe, for their take-off and approach.
        public bool UnderCover(Point a, Point b, float y, float pad)
        {
            if (Field != null && Field.Blocks(a, y-pad, b, y-pad, pad, 2*pad)) return true;
            if (!Nearby(a, b, pad) || y > Ridge + Skin + pad) return false;
            Point p = a - Center, q = b - Center;
            float low = 0, high = 1, across = Eave + .08f + pad, along = Gable + .08f + pad;
            return Clip(p.Dot(Forward), q.Dot(Forward), -along, along, ref low, ref high) &&
                   Clip(p.Dot(Forward.Right), q.Dot(Forward.Right), -across, across, ref low, ref high);
        }

        public bool Nearby(Point a, Point b, float pad)
        {
            if (feet == null) return false;
            float r = 3.1f + 1.42f * pad;
            return Min(a.X, b.X) <= Center.X + r && Max(a.X, b.X) >= Center.X - r &&
                   Min(a.Z, b.Z) <= Center.Z + r && Max(a.Z, b.Z) >= Center.Z - r;
        }

        // Swept upright body (feet plus height) or inclined sight ray.
        // Clip in both roof planes as well as on the world vertical.
        public bool Roof(Point a, float ay, Point b, float by, float pad, float height)
        {
            if (feet == null || Max(ay, by) + height < Plane(Eave) - Skin * .5f ||
                Min(ay, by) > Ridge + Skin * .5f || !Nearby(a, b, pad)) return false;
            Point p = a - Center, q = b - Center;
            float low = 0, high = 1;
            if (!Clip(p.Dot(Forward), q.Dot(Forward), -Gable - pad, Gable + pad, ref low, ref high))
                return false;
            float x = p.Dot(Forward.Right), u = q.Dot(Forward.Right);
            float y = ay - Ridge, v = by - Ridge;
            for (int side = -1; side <= 1; side += 2)
            {
                float left = low, right = high;
                float normal = Skin * Rake * .5f + Pitch * pad;
                float edge = Skin * .5f * Pitch / Rake;
                if (Clip(x * side, u * side, -edge - pad, Eave + edge + pad, ref left, ref right) &&
                    Clip(y, v, -Eave * Pitch - Skin * .5f / Rake - height, Skin * .5f / Rake, ref left, ref right) &&
                    Clip(x * side - y * Pitch, u * side - v * Pitch, -pad,
                         Eave * Rake * Rake + pad + height * Pitch, ref left, ref right) &&
                    Clip(y + x * side * Pitch, v + u * side * Pitch, -normal - height, normal, ref left, ref right))
                    return true;
            }
            return false;
        }

        internal static bool Clip(float a, float b, float min, float max, ref float low, ref float high)
        {
            if (a == b) return a >= min && a <= max;
            float x = (min - a) / (b - a), y = (max - a) / (b - a);
            low = Max(low, Min(x, y));
            high = Min(high, Max(x, y));
            return low <= high;
        }
    }
}
