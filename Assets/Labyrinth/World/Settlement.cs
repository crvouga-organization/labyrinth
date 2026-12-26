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
            // A tight reach can lose the last storage bay, never the
            // working floor, the dry loading side or the wheel bearing.
            for (int narrow = 0; narrow < 2; ++narrow)
            foreach (int sign in new[] { -1, 1 })
            for (int d = 6; d <= 10; d++)
            for (int offset = -3; offset <= 3; offset++)
            {
                // The shaft must intersect the long bank wall. Leave the
                // whole one-metre bearing inside that wall near a bend.
                Point p = Snap(wheel + East * (sign * d) + North * offset);
                var half = narrow == 0 ? new Point(4.05f, 4.60f) : new Point(3.52f, 3.90f);
                if (!Lot(plan, p, half, out float relief)) continue;
                if (!town.Free(p, half.Z + 4.3f) || p.Distance(plan.Site.Landing) < 10 ||
                    plan.Site.Bridge.Contains(p, half.Z + 2) || MathF.Abs(p.Z - wheel.Z) > half.Z - 1) continue;
                float price = relief + 0.88f * d + 4 * narrow + town.Cost(p) + Math.Abs(offset) * 0.20f;
                if (price >= best) continue;
                if (drive.Radius == 0) drive = Millrace.Fit(wheel, plan.Site.Landing, plan.Sample);
                float run = MathF.Abs(p.X - wheel.X) - half.X - drive.HalfSpan - MillShaft.Projection;
                if (run <= .26f || !MillFloor(plan, p, half, drive, out float level)) continue;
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
                low = MathF.Min(low, s.Y);
                high = MathF.Max(high, s.Y);
            }
            relief = high - low;
            // Keep the cut in proportion to the floor. Small structures
            // still need a gentle seat. Broad halls can terrace a bank,
            // subject to the dry-board, sill and loaded approach tests.
            return relief <= MathF.Max(2.45f, .78f * MathF.Min(half.X, half.Z));
        }

        const float Apron = .8f;
        internal static void Foundation(Plan plan, Plot plot) =>
            plan.Level(plot.Walls.Center, plot.Walls.Half + new Point(Apron, Apron), Level(plan, plot), 3.5f);
    }
}
