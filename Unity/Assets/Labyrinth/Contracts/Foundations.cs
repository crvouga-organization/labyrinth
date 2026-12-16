using System;

namespace Labyrinth.Contracts
{
    // A level bearing for each rigid fitting. Grade the occupied surface only.
    // The original elevation field and the water survey remain available.
    public readonly struct Foundations
    {
        public const float Cell = 0.5f;
        public const float PanHalf = 1.70f, PlateHalf = 1.18f, Lip = 0.012f;
        readonly Bed chest, pan, plate;

        public Foundations(in Works works, float chestY, float plateY)
        {
            chest = new Bed(works.Chest, Chest.WorldHalf(works), chestY);
            pan = new Bed(works.Pan, new Point(PanHalf, PanHalf), works.Lock.Base);
            plate = new Bed(works.Plate, new Point(PlateHalf, PlateHalf), plateY);
        }

        public Surface Apply(Point at, Surface ground)
        {
            float y = ground.Y;
            if (!chest.Fit(at, ref y) && !pan.Fit(at, ref y)) plate.Fit(at, ref y);
            if (y == ground.Y) return ground;
            return new Surface(y, ground.Water, ground.Moisture, ground.Fertility, ground.Flood,
                               ground.Cover, ground.Wear, ground.Flow);
        }

        readonly struct Bed
        {
            // Include every vertex of every collision triangle under the footprint.
            // The first two cells beyond the bearing blend into the adjacent slope.
            const float Verge = 2 * Cell;
            readonly Point low, high;
            readonly float floor;

            public Bed(Point center, Point half, float floor)
            {
                low = new Point(Cell * MathF.Floor((center.X - half.X) / Cell),
                                Cell * MathF.Floor((center.Z - half.Z) / Cell));
                high = new Point(Cell * MathF.Ceiling((center.X + half.X) / Cell),
                                 Cell * MathF.Ceiling((center.Z + half.Z) / Cell));
                this.floor = floor;
            }

            public bool Fit(Point p, ref float height)
            {
                if (p.X <= low.X - Verge || p.X >= high.X + Verge ||
                    p.Z <= low.Z - Verge || p.Z >= high.Z + Verge) return false;
                float gap = MathF.Max(MathF.Max(low.X - p.X, p.X - high.X),
                                      MathF.Max(low.Z - p.Z, p.Z - high.Z));
                height = gap <= 0 ? floor : floor + (height - floor) * Rules.Ease(gap / Verge);
                return true;
            }
        }
    }
}
