using System;
using Labyrinth.Contracts;
using static Labyrinth.World.Geometry;

namespace Labyrinth.World
{
    internal static partial class Settlement
    {
        internal const int Generations = 8, MaxPlots = 32;
        static readonly Trade[] Charter = { Trade.Mill, Trade.Inn, Trade.Fish, Trade.Market, Trade.Grain, Trade.Garden };

        static Plot Mill(Plan plan, TownSurvey town, out MillDrive drive)
        {
            Point wheel = plan.Site.Wheel;
            float best = float.MaxValue;
            drive = default;
            Plot result = default;
            foreach (int sign in new[] { -1, 1 })
            for (int d = 6; d <= 9; d++)
            for (int offset = -2; offset <= 2; offset++)
            {
                // The shaft must intersect the long bank wall. Leave the
                // whole one-metre bearing inside that wall near a bend.
                Point p = Snap(wheel + East * (sign * d) + North * offset);
                var half = new Point(3.3f, 3.2f);
                if (!Lot(plan, p, half, out float relief)) continue;
                if (!town.Free(p, 7.6f) || p.Distance(plan.Site.Landing) < 10 ||
                    plan.Site.Bridge.Contains(p, 5.5f) || Scalar.Abs(p.Z - wheel.Z) > half.Z - 1) continue;
                float price = relief + 0.38f * d + town.Cost(p) + Scalar.Abs(offset) * 0.20f;
                if (price >= best) continue;
                if (drive.Radius == 0) drive = Millrace.Fit(wheel, plan.Site.Landing, plan.Sample);
                if (!MillFloor(plan, p, half, drive, out float level)) continue;
                for (int side = -1; side <= 1; side += 2)
                {
                    var door = p + North * (side * (half.Z + 1));
                    if (plan.Natural(door).Depth > 0 || plan.Site.Bridge.Contains(door, 2)) continue;
                    Point load = door - East * (2 * sign);
                    if (plan.Natural(load).Depth > 0 || plan.Site.Bridge.Contains(load, 1)) continue;
                    float bid = price + 0.05f * load.Distance(plan.Site.Landing);
                    if (bid >= best) continue;
                    result = new Plot(new Block(p, half, level + MillHeight), door, Trade.Mill);
                    best = bid;
                }
            }
            SiteRejected.Unless(best < float.MaxValue, "No dry mill foundation on the measured reach");
            return result;
        }

        static bool Lot(Plan plan, Point p, Point half, out float relief)
        {
            relief = 0;
            float low = float.MaxValue, high = float.MinValue;
            for (int i = -1; i <= 1; i++)
            for (int j = -1; j <= 1; j++)
            {
                var s = plan.Natural(p + new Point(i * half.X, j * half.Z));
                if (s.Depth > 0 || s.Y < Harbor.Sea + 0.83f || s.Flood > 0.65f) return false;
                low = Scalar.Min(low, s.Y);
                high = Scalar.Max(high, s.Y);
            }
            relief = high - low;
            return relief <= 2.45f;
        }

        static void Foundation(Plan plan, Plot plot) =>
            plan.Level(plot.Walls.Center, plot.Walls.Half + new Point(0.8f, 0.8f), Level(plan, plot), 3.5f);
    }
}
