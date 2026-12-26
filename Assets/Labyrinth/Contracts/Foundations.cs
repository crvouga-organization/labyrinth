using System;

namespace Labyrinth.Contracts
{
    // The shutter occupies this section in its guides from the moment its
    // bottom leaves the sill. The portal in the chart supplies the width.
    public readonly struct GateSize
    {
        public const float OuterTravel = 5, OuterDepth = .8f;
        public static readonly GateSize Outer = new GateSize(6, OuterDepth);
        public static readonly GateSize Grille = new GateSize(4.4f, .19f, grated: true);
        public static readonly GateSize Sluice = new GateSize(3.6f, .19f);

        public readonly float Height, HalfDepth;
        public readonly bool Grated;

        GateSize(float height, float halfDepth, bool grated = false)
        {
            Height = height;
            HalfDepth = halfDepth;
            Grated = grated;
        }
    }

    // A level bearing for each rigid fitting. Grade the occupied surface only.
    // The original elevation field and the water survey remain available.
    public readonly struct Foundations
    {
        public const float Cell = 0.5f;
        public const float SupportNormal = .85f;

        // Horizontal edges meet at the right angle of each terrain
        // triangle. Compare squared cosines with the live support test.
        public static bool Bears(float riseX, float riseZ) =>
            Cell * Cell > SupportNormal * SupportNormal * (Cell * Cell + riseX * riseX + riseZ * riseZ);

        public const float PanHalf = 1.70f, PlateHalf = 1.18f, Lip = 0.012f;
        public const float CaskRadius = .38f, CaskHeight = 1.02f;
        public const float BallastHalf = 0.56f, RunnerHalf = BallastHalf + 0.06f;

        public static float RunnerLength(float travel) => travel + BallastHalf - PanHalf;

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
            // The contact mesh needs a normal Y above 0.85, even when both axes
            // climb away from a corner. 1 / sqrt(1 + 2 * 0.42²) exceeds 0.85.
            const float Slope = 0.42f, Verge = 5f;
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
                float dx = MathF.Max(0, MathF.Max(low.X - p.X, p.X - high.X));
                float dz = MathF.Max(0, MathF.Max(low.Z - p.Z, p.Z - high.Z));
                float square = dx * dx + dz * dz;
                if (square == 0) { height = floor; return true; }
                if (square >= Verge * Verge) return false;
                float gap = MathF.Sqrt(square), limit = Slope * gap;
                float delta = height - floor;
                if (MathF.Abs(delta) <= limit) return false;
                float grade = floor + (delta < 0 ? -limit : limit);
                // Keep the original hillside wherever it already meets the grade.
                // Ease the outermost metre back to untouched ground.
                height = gap <= Verge - 1 ? grade : grade + (height - grade) * Rules.Ease(gap - (Verge - 1));
                return true;
            }
        }
    }
}
