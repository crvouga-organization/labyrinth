using System;
using Labyrinth.Contracts;
using static Labyrinth.World.Geometry;

namespace Labyrinth.World
{
    internal sealed partial class BeforeTime
    {
        // Cost of grubbing out old roots before laying a level seat. Use
        // the first stand, while its trees still occupy the unbuilt site.
        internal float Roots(Point p)
        {
            var v = plants[Cell(p)];
            float tree = v.Tree == 0 ? 0 : .32f + .68f * Saturate(v.HeightCm / 1300f);
            return v.Shrub == 0 ? tree : Scalar.Max(tree, .48f);
        }

        // The lined apron, feeder and tank share a measured bed. The rim
        // sets the grade of all the surrounding earthworks before the three
        // records are written. Only the edited ground and records ship.
        internal readonly struct Tank
        {
            internal readonly Point Feed, Along;
            internal readonly float Slope, Depth, Film;
            readonly float lip;

            internal Point Center => Feed + Along * 3;

            internal Tank(Point feed, Point along, float gradient, float lip, float depth)
            {
                Feed = feed;
                Along = along;
                Slope = gradient;
                this.lip = lip;
                Depth = depth;
                Film = Quantize(Scalar.Min(.06f, .1f * depth), 100);
            }

            internal bool Lining(Point p, out float y, out float level, out bool wet)
            {
                Point d = p - Feed;
                float lateral = Scalar.Abs(d.Dot(Along.Right)), z = d.Dot(Along);
                bool basin = z >= 2 && z <= 4 && lateral <= 1;
                bool feed = z >= -1 && z <= 1 && lateral == 0;
                bool rim = z >= 1 && lateral <= 2;
                wet = basin || feed;
                y = level = 0;
                float half = z <= -1 ? 3 : z >= 1 ? 2 : 1;
                if (z < -5 || z > 5 || lateral > half) return false;

                // The full apron pitches towards a trough down the centre.
                // A 75 cm draw tank has freeboard above the normal design
                // rainfall. Provide overflow room in a wetter climate too.
                float bottom = lip - Scalar.Max(.75f, Depth + .06f);
                float invert = lip + (1 - z) * Slope;
                y = basin ? bottom : feed ? invert : rim ? lip + .09f :
                    invert + .04f + .025f * lateral;
                level = feed ? invert + Film : rim ? bottom + Depth : y - .02f;
                return true;
            }
        }

        // The screen overlooks the draw point. The water can come from
        // across the hill, down from the threshold or out of the open rear
        // bay. Price a fall to a sheltered, sound bed, with a preference for
        // the early catchment. All dimensions are in metres.
        internal Tank Collect(Portal sill, Point side, bool openRear, Func<Point, float> bed)
        {
            int best = int.MaxValue;
            Point center = default, along = default;
            float gradient = 0, lip = 0;
            void Bid(int x, int z, Point axis)
            {
                Point toe = sill.Along(z) + side * x;
                Point head = toe - axis * 6, feed = toe - axis * 3;
                float fall = Plan.Natural(head).Y - Plan.Natural(toe).Y;
                float slope = Quantize(Rules.Clamp(fall / 6, .04f, .14f), 100);
                // A loaded keeper needs a sound approach from the vestibule.
                // Keep the near draw edge below the threshold and within a
                // third of a metre of fall per metre of run. A forward apron
                // keys straight into the sill and occupies the whole run.
                float invert = axis.Equals(sill.Outward) ? sill.Base - slope * 6 - .06f :
                    Rules.Clamp(bed(feed) - .18f, sill.Base - .09f - (z - 4) / 3f, sill.Base - .15f);
                var soil = Ground(toe);
                float cut = Scalar.Abs(invert - bed(toe)) +
                            Scalar.Abs(invert + 4 * slope - bed(head));
                float work = Scalar.Abs(fall - slope * 6) + cut + 2 * (1 - Bearing(soil)) +
                             Roots(toe) + Roots(head) * .5f + soil.Flood / 255f -
                             .45f * Saturate(soil.Catchment / 16f);
                int cost = Round(work * 100);
                if (cost >= best) return;
                best = cost;
                center = feed;
                along = axis;
                gradient = slope;
                lip = Quantize(invert, 100);
            }

            // Leave two dry side stairs. The collector needs three metres
            // on both sides, the tank two. The rear partition ends at 12 m.
            for (int x = 4; x <= 5; x++)
            for (int z = 7; z <= 8; z++) Bid(x, z, -side);
            for (int x = 5; x <= 6; x++) Bid(x, 9, sill.Outward);
            // Avoid the end of the bearing wall at x = 6 m. Three
            // metres of apron on either side must fit in the rear bay.
            if (openRear) Bid(2, 6, -sill.Outward);

            // A 6 x 4 m paved collector feeds the nominal 3 x 3 m tank.
            // The sloping sides blend into a one-metre grid. Use the design
            // area to set a stage and query the fitted water for wet extent.
            Point collector = center - along * 3;
            int source = Cell(collector);
            float recovery = 0.55f + 0.25f * land[source].Resistance / 255f;
            float supply = Plan.Land.Climate.RainMm * 0.001f * 24 * recovery;
            float depth = Quantize(Scalar.Min(0.85f, supply / 9), 100);
            SiteRejected.Unless(depth > 0, "Paved catchment cannot supply storage");
            return new Tank(center, along, gradient, lip, depth);
        }

        internal void MarkWater(Tank water)
        {
            Point center = water.Feed, along = water.Along;
            Point collector = center - along * 3, tank = water.Center;
            int source = Cell(collector);
            Record(Feature.Terrace, Cause.Water, collector, along, 3, .2f, 4);
            Record(Feature.Canal, Cause.Drainage, center, along, 1, water.Film,
                   (byte)Round(1000 * water.Slope), source: source);
            Record(Feature.Cistern, Cause.Water, tank, along, 1.5f, water.Depth, source: source);
            Mark(collector, Precinct.Terrace);
            Point feedHead = center - along;
            Mark(Cell(center) == Cell(tank) ? feedHead : center, Precinct.Aqueduct);
            Mark(tank, Precinct.Cistern);
        }
    }
}
