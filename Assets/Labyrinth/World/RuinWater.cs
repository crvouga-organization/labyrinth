using System;
using System.Collections.Generic;
using Labyrinth.Contracts;
using static Labyrinth.World.Geometry;

namespace Labyrinth.World
{
    internal sealed partial class AfterTime
    {
        // Follow groundwater into a washed-out floor between standing walls.
        // The lowest intact rim limits the pool even in saturated earth.
        void Inundate()
        {
            var basins = new List<(float Score, int Index, int Side, float Head, float Bed)>();
            for (int i = 0; i < runs.Length; i++)
            {
                Run r = runs[i];
                if (r.Half < HalfBay) continue;
                // Evaluate each pair from the west or south wall only.
                Point side = r.Along.X == 0 ? East : North;
                Point at = r.Original.Center + side * HalfBay;
                if (!interior.Contains(at) || Reserved(at) ||
                    !dividers.Contains(at + side * HalfBay)) continue;
                bool before = dividers.Contains(at - r.Along * HalfBay);
                bool after = dividers.Contains(at + r.Along * HalfBay);
                if (before && after) continue;
                int source = Cell(at);
                var soil = land[source];
                var floor = built[source];
                float head = HeadCm(soil) * 0.01f;
                // Concentrated runoff removes the bedding and then works on
                // the jointed substrate. The allowance is metres in 3200 y.
                float water = Saturate(MathF.Sqrt(soil.Catchment) * soil.Moisture / 510f);
                float weakness = 1 - (floor.Floor > 0 ? floor.Bond : soil.Resistance) / 255f;
                float scour = water * (0.65f + 1.48f * weakness + 0.78f * r.Damage + soil.SoilCm * 0.008f);
                float bed = Floor(at).Y - scour;
                if (head - bed < 0.15f || head <= Harbor.Sea || head > 160) continue;

                Point axis = before ? -r.Along : r.Along;
                // The former threshold and the two wall footings form the
                // rim. Preserve each side of the cut and walk into the water.
                float high = float.MinValue;
                for (int j = -HalfBay; j <= HalfBay; j++)
                foreach (Point d in Axes)
                {
                    float edge = Floor(at + d * HalfBay + d.Right * j).Y;
                    head = Scalar.Min(head, edge - 0.15f);
                    if (axis.Dot(d) != 0) high = Scalar.Max(high, edge);
                }
                head = Quantize(head, 100);
                bed = Scalar.Max(bed, high - HalfBay * Ramp);
                if (head - bed < 0.15f || head <= Harbor.Sea) continue;
                basins.Add((bed - head, i, before ? -1 : 1, head, bed));
            }
            basins.Sort();
            foreach (var basin in basins)
            {
                Run r = runs[basin.Index];
                Point at = r.Original.Center + (r.Along.X == 0 ? East : North) * HalfBay;
                Point along = r.Along * basin.Side;
                if (!dividers.Contains(at + along * HalfBay) &&
                    !Detour(at - along * Bay, at + along * Bay, at)) continue;
                // Inundating a different branch must leave the earlier fall
                // with its own short, dry alternative in both directions.
                if (blocked.HasValue && !Detour(blocked.Value.From, blocked.Value.To, at)) continue;
                if (!Enclosed(at, basin.Head) || !Settle(at, along, basin.Head, basin.Bed)) continue;
                Proof.AgedPassages(plan, token);
                return;
            }
        }

        // Test the actual interpolated floor and stage, including both
        // shoulders of the approach. A dry edge must not skirt the water.
        bool PoolAccess(Occupation trial, Point at, Point along)
        {
            Surface Sample(Point p) => beds.Apply(p, trial.Apply(plan.Natural(p), p, levelsOnly: true));
            var cuts = new List<float>(96);
            // Include the last strip next to the walls, leaving less than
            // the radius of a sailor between the water and solid stone.
            Point side = along.Right * (HalfBay - HalfStone - .25f);
            FaceEdges(frame, at - side, at + side, cuts);
            foreach (float t in cuts)
                if (Sample(at + side * (2 * t - 1)).Depth < .05f) return false;
            for (int k = -1; k <= 1; k++)
            {
                Point start = at + along.Right * k - along * HalfBay;
                FaceEdges(frame, start, start + along * Bay, cuts);
                var last = Sample(start);
                if (last.Depth > 0) return false;
                float previous = 0;
                foreach (float t in cuts)
                {
                    if (t == previous) continue;
                    var next = Sample(start + along * (Bay * t));
                    if (Scalar.Abs(next.Y - last.Y) > .62f * Bay * (t - previous) + .001f) return false;
                    previous = t;
                    last = next;
                }
                if (last.Depth > 0) return false;
            }
            return true;
        }

        const float Ramp = 0.50f;
        bool Enclosed(Point at, float head)
        {
            // A water delta is interpolated on a different grid to the
            // original catchment. Only use a constant natural stage, and
            // require a dry rim at half-metre resolution all the way round.
            float stage = plan.Natural(at).Water;
            if (stage >= head) return false;
            for (int z = -HalfBay; z <= HalfBay; z++)
            for (int x = -HalfBay; x <= HalfBay; x++)
            {
                Point p = at + new Point(x, z);
                var s = Floor(p);
                if (s.Depth > 0 || Scalar.Abs(s.Water - stage) > 0.001f) return false;
                if (Scalar.Abs(z) == HalfBay && x < HalfBay && Floor(p + East * .5f).Y < head + .08f)
                    return false;
                if (Scalar.Abs(x) == HalfBay && z < HalfBay && Floor(p + North * .5f).Y < head + .08f)
                    return false;
            }
            return true;
        }

        bool Settle(Point at, Point along, float level, float floor)
        {
            // A cut can meet an existing grade at an impassable lip.
            // Only copy affected tiles. A failed fit leaves no water,
            // clearing, empty tile or record in the next candidate.
            var trial = new Occupation();
            float before = Floor(at).Y;
            short water = Cm(level - plan.Natural(at).Water);
            for (int x = -HalfBay; x <= HalfBay; x++)
            {
                Point line = at + along.Right * x;
                float first = Floor(line - along * HalfBay).Y;
                float last = Floor(line + along * HalfBay).Y;
                for (int z = -HalfBay; z <= HalfBay; z++)
                {
                    Point p = line + along * z;
                    int u = Round(p.X), v = Round(p.Z), key = Occupation.Key(u, v);
                    if (!trial.Tiles.ContainsKey(key) && plan.Ground.Tiles.TryGetValue(key, out var old))
                        trial.Tiles.Add(key, (Change[])old.Clone());
                    ref Change delta = ref trial.Edit(u, v);
                    delta.WaterRise = water;
                    if (Scalar.Abs(x) == HalfBay || Scalar.Abs(z) == HalfBay) continue;
                    float slope = Scalar.Max(first - Ramp * (HalfBay + z), last - Ramp * (HalfBay - z));
                    float cut = Scalar.Max(floor, slope);
                    delta.Rise = Math.Min(delta.Rise, Cm(cut - plan.Natural(p).Y));
                    delta.Clear = 255;
                }
            }
            if (!PoolAccess(trial, at, along)) return false;
            foreach (var tile in trial.Tiles) plan.Ground.Tiles[tile.Key] = tile.Value;
            var pool = Floor(at);
            int source = Cell(at);
            float reached = Saturate((before - level) / (before - floor));
            sites.Add(new SiteRecord
            {
                At = frame.ToGeographic(at), Direction = GeographicAxis(along), Y = pool.Y,
                Radius = HalfBay - HalfStone, Height = pool.Depth, Kind = Feature.Flood,
                Why = Cause.Seepage, From = Epoch.Land, Source = source,
                Year = (ushort)(Scalar.Max(1, (int)MathF.Ceiling(reached * Steps)) * Interval)
            });
            // Sample at the true geographic nodes, not the nearest point on
            // the rotated grid. Depth is measured above the settled floor.
            for (int x = -2; x <= 2; x++)
            for (int z = -2; z <= 2; z++)
            {
                int j = source + x + z * SurveyGrid.Side;
                Point p = frame.ToWorld(SurveyGrid.At(j));
                if (Scalar.Abs(p.X - at.X) >= HalfBay || Scalar.Abs(p.Z - at.Z) >= HalfBay) continue;
                ref RuinCell here = ref cells[j];
                here.FloodCm = (ushort)Round(100 * Floor(p).Depth);
                here.Fracture = Scalar.Max(here.Fracture, Fraction((plan.Natural(p).Y - Floor(p).Y) / 3));
            }
            return true;
        }
    }
}
