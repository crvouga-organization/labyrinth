using System;
using Labyrinth.Contracts;
using static Labyrinth.World.Geometry;

namespace Labyrinth.World
{
    internal sealed partial class BeforeTime
    {
        // A high, dry reservation need not have a spring above it. Harvest a
        // month of rain on 6 x 4 m of dressed pavement, then spill any excess
        // at the lip of the 3 x 3 m tank. Yield decreases with porous stone.
        internal Point Collect(Point first, Point second)
        {
            Point center = default, along = default;
            float best = float.MaxValue;
            foreach (Point p in new[] { first, second })
            foreach (Point axis in Axes)
            {
                Point head = p - axis * 3, toe = p + axis * 3;
                float fall = Plan.Natural(head).Y - Plan.Natural(toe).Y;
                var soil = Ground(toe);
                float work = MathF.Abs(fall - 0.6f) + 2 * (1 - Bearing(soil)) + soil.Flood / 255f;
                if (work >= best) continue;
                best = work;
                center = p;
                along = axis;
            }
            Point collector = center - along * 3, tank = center + along * 3;
            int source = Cell(collector);
            float recovery = 0.55f + 0.25f * land[source].Resistance / 255f;
            float volume = Plan.Land.Climate.RainMm * 0.001f * 24 * recovery;
            float depth = Quantize(MathF.Min(0.85f, volume / 9), 100);
            SiteRejected.Unless(depth > 0, "Paved catchment cannot supply storage");
            float lip = Quantize(Plan.Sample(center).Y - 0.18f, 100);
            float bottom = lip - 0.9f;
            float stage = bottom + depth;
            const float gradient = 0.06f;
            float flow = Quantize(MathF.Min(0.06f, 0.1f * depth), 100);
            for (int z = -5; z <= 5; z++)
            for (int x = -4; x <= 4; x++)
            {
                Point p = center + along * z + along.Right * x;
                int lateral = Math.Abs(x);
                bool basin = z >= 2 && z <= 4 && lateral <= 1;
                bool feed = z >= -1 && z <= 1 && x == 0;
                bool paved = z <= -1 && lateral <= 3;
                bool rim = z >= 1 && lateral <= 2;
                if (!basin && !feed && !paved && !rim && lateral > 1) continue;
                float invert = lip + (1 - z) * gradient;
                float y = basin ? bottom : feed ? invert : rim ? lip + 0.09f :
                          invert + 0.04f + 0.025f * lateral;
                float water = basin ? stage : feed ? invert + flow :
                              rim ? stage : y - 0.02f;
                var natural = Plan.Natural(p);
                ref var change = ref Plan.Ground.Edit((int)p.X, (int)p.Z);
                change.Rise = Cm(y - natural.Y);
                change.WaterRise = Cm(water - natural.Water);
                change.Clear = 255;
            }
            Record(Feature.Terrace, Cause.Water, collector, along, 3, 0.2f, 4);
            Record(Feature.Canal, Cause.Drainage, center, along, 1, flow, 60, source: source);
            Record(Feature.Cistern, Cause.Water, tank, along, 1.5f, depth, source: source);
            Mark(collector, Precinct.Terrace);
            Point feedHead = center - along;
            Mark(Cell(center) == Cell(tank) ? feedHead : center, Precinct.Aqueduct);
            Mark(tank, Precinct.Cistern);
            return center;
        }
    }
}
