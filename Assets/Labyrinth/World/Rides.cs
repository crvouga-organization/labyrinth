using System;
using System.Collections.Generic;
using Labyrinth.Contracts;
using static Labyrinth.World.Geometry;
using static Labyrinth.Contracts.SurveyGrid;

namespace Labyrinth.World
{
    internal sealed partial class TownSurvey
    {
        Dictionary<int, float> scree;

        // A cracked course can shed stone onto a lower bank. Keep the
        // same measured runout used by the woodland, but charge for
        // crossing rather than forbidding the gaps and the working gate.
        void MeasureRubble()
        {
            scree = new Dictionary<int, float>();
            foreach (var wall in Plan.Walls)
            {
                int root = Cell(wall.Center);
                if (root < 0) continue;
                float reach = Woods.RubbleReach(wall.Top, Land[root].BedCm);
                if (reach <= 0) continue;
                float radius = Travel.RoadRadius + reach + wall.Half.Length;
                int x = root % Side, z = root / Side, extent = (int)MathF.Ceiling(radius / Step) + 1;
                for (int v = Math.Max(0, z - extent); v <= Math.Min(Side - 1, z + extent); v++)
                for (int u = Math.Max(0, x - extent); u <= Math.Min(Side - 1, x + extent); u++)
                {
                    int i = v * Side + u;
                    Point delta = World(i) - wall.Center;
                    float dx = MathF.Max(0, MathF.Abs(delta.X) - wall.Half.X);
                    float dz = MathF.Max(0, MathF.Abs(delta.Z) - wall.Half.Z);
                    float run = MathF.Sqrt(dx * dx + dz * dz) - Travel.RoadRadius;
                    if (run >= reach) continue;
                    float drop = Land[root].Height - Land[i].Height;
                    float hazard = Saturate(1 - run / reach) * Saturate(.45f + Ruins[root].Fracture / 255f + .07f * drop);
                    if (!scree.TryGetValue(i, out float old) || old < hazard) scree[i] = hazard;
                }
            }
        }

        // The town carries loads both ways. A shady hollow holds water.
        // Sample one stand away, over dry land only. The seaward edge
        // of an inlet is not an especially attractive ridge.
        internal float CountryCost(Point p, float wear)
        {
            int i = Cell(p);
            if (i < 0) return float.PositiveInfinity;
            const int reach = 24 / Step;
            int x = i % Side, z = i / Side;
            int neighbours = 0, total = 0;
            if (x >= reach && z >= reach && x + reach < Side && z + reach < Side)
                foreach (int d in Terrain.Adjacent)
                {
                    var b = Land[i + reach * d];
                    if (b.Depth > 0) continue;
                    total += b.BedCm;
                    neighbours++;
                }
            var s = Land[i];
            float rise = neighbours > 0 ? (s.BedCm - total / (float)neighbours) * .01f : 0;
            float hollow = Saturate(.5f - rise / 8);
            float damp = (s.Moisture + s.Flood + Ruins[i].Damp) / 510f;
            float unworn = 1 - MathF.Max(wear, Ruins[i].Road / 255f);
            if (scree == null) MeasureRubble();
            scree.TryGetValue(i, out float risk);
            return risk + unworn * (.32f * hollow + .35f * Plants[i].Canopy / 255f + .28f * damp);
        }

        // A woodland ride is kept wider beside tall, damp stands and at
        // bends. Sun and wind can then dry the tread. At most one survey
        // cell of shoulder is spent turning even on a switchback.
        internal static float RideEdge(float height, LandCell bank, RuinCell ruin, float turn,
                                       float sun = 0, float crown = 0)
        {
            float damp = Saturate((bank.Moisture + bank.Flood + ruin.Damp) / 380f);
            float shade = 1 - bank.Sun / 255f;
            // A vertical stem casts a narrow shadow. The horizontal
            // reach of an elliptical crown adds to its projected length.
            float half = height * .5f * (.5f + .35f * damp + .15f * shade - sun);
            return Travel.RoadRadius + MathF.Min(Step, Travel.RoadRadius * turn) +
                   half + MathF.Sqrt(half * half + crown * crown);
        }

        // Preserve steep and flooded banks and the seed tree. Measure both
        // directions. A step in the survey or bringing a load back should
        // leave the same clearance, without adding wear or grading soil.
        internal void WoodlandRide(IReadOnlyList<Point> haul)
        {
            var road = new List<Point>(haul.Count);
            foreach (var p in haul)
            {
                int k = road.Count;
                if (k > 0 && p.Equals(road[k - 1])) continue;
                if (k > 1 && Segment(road[k - 1], road[k - 2], p) < .001f) road[k - 1] = p;
                else road.Add(p);
            }
            float tallest = 0, widest = 0, dispersal = 0;
            foreach (var tree in Plants.Sites)
                if (tree.Kind == Feature.Tree)
                {
                    var source = FieldGuide.Plant(tree.Subtype);
                    dispersal = MathF.Max(dispersal, source.Dispersal);
                    tallest = MathF.Max(tallest, tree.Height);
                    widest = MathF.Max(widest, MathF.Max(tree.Radius, source.Spread));
                }
            if (tallest == 0) return;
            // The ride has to dry year round. At the late-season survey the
            // trees already standing cast their own measured shadows too.
            float annual = .45f * MathF.Sin(Plan.Land.Climate.Latitude);
            float noon = .45f * MathF.Sin(Plan.Land.Climate.NoonTilt());
            float north = MathF.Max(MathF.Abs(annual), MathF.Abs(noon));
            // Conservative bounds include a full-height wet stand, its
            // projected crown, a turning bay and half a survey square.
            float reach = Travel.RoadRadius + tallest * (1 + north) + widest + 1.5f * Step;
            var heights = new Dictionary<int, (float Height, float Crown)>();
            var cut = new HashSet<int>();
            int parentRange = Math.Max(12 / Step, (int)MathF.Ceiling(dispersal / Step));
            float Turn(int k) => k == 0 || k + 1 == road.Count ? 0 :
                1 - (road[k] - road[k - 1]).Unit.Dot((road[k + 1] - road[k]).Unit);
            for (int k = 1; k < road.Count; ++k)
                Verge(Plan.Site.Frame.ToGeographic(road[k - 1]), Plan.Site.Frame.ToGeographic(road[k]),
                      Turn(k - 1), Turn(k), reach, annual, noon, parentRange, heights, cut);
            foreach (var tree in Plants.Sites)
            {
                if (tree.Kind != Feature.Tree || !cut.Contains(tree.Cell)) continue;
                Point p = Plan.Site.Frame.ToWorld(tree.At);
                Clear(p, p, 1, cells[tree.Cell].Clearing / 255f);
            }
        }

        // A short thicket can be overtopped by seed from a taller stand.
        // Estimate shade on an opened bank. The nursery still decides
        // the surviving species and size after the town has used its wood.
        internal static float SeedShade(PlantSpecies species, float height, float distanceSquared)
        {
            float range = species.Dispersal * species.Dispersal;
            return distanceSquared >= range ? 0 : height * (1 - distanceSquared / range);
        }

        (float Height, float Crown) Stand(int i, int reach, Dictionary<int, (float Height, float Crown)> heights)
        {
            if (heights.TryGetValue(i, out var shape)) return shape;
            int x = i % Side, z = i / Side;
            const int stand = 12 / Step;
            var bed = PlantHabitat.Measure(Land, Ruins, i);
            for (int v = Math.Max(0, z - reach); v <= Math.Min(Side - 1, z + reach); v++)
            for (int u = Math.Max(0, x - reach); u <= Math.Min(Side - 1, x + reach); u++)
            {
                int k = v * Side + u;
                var tree = Plants[k];
                if (tree.Tree == 0 || tree.HeightCm < Round(shape.Height * 100)) continue;
                if (Math.Abs(x - u) <= stand && Math.Abs(z - v) <= stand)
                {
                    if (Woodland.TreeAt(Plants, k, out var stem) && stem.Height > shape.Height)
                        shape = (stem.Height, stem.Radius);
                    continue;
                }
                var species = FieldGuide.Plant(tree.Tree);
                float shade = SeedShade(species, tree.HeightCm * .01f, (At(k) - At(i)).Squared);
                if (shade > shape.Height && bed.Fits(species, bed.Sun) && bed.Reproduces(species))
                    shape = (shade, species.Spread);
            }
            heights.Add(i, shape);
            return shape;
        }

        void Verge(Point a, Point b, float start, float end, float reach, float annual, float noon, int parentRange,
                   Dictionary<int, (float Height, float Crown)> heights, HashSet<int> cut)
        {
            if (a.X > b.X || a.X == b.X && a.Z > b.Z)
            {
                (a, b) = (b, a);
                (start, end) = (end, start);
            }
            int First(float value) => Math.Max(0, SurveyGrid.Half + (int)MathF.Floor((value - reach) / Step));
            int Last(float value) => Math.Min(Side - 1, SurveyGrid.Half + (int)MathF.Ceiling((value + reach) / Step));
            int x0 = First(a.X), x1 = Last(b.X);
            int z0 = First(MathF.Min(a.Z, b.Z)), z1 = Last(MathF.Max(a.Z, b.Z));
            Point axis = b - a;
            float length = axis.Length;
            if (length < .001f) return;
            float Pressure(Point at, float lean, float height = 0, float crown = 0)
            {
                float t = Saturate((at - a).Dot(axis) / axis.Squared);
                Point center = a + axis * t, delta = at - center;
                if (delta.Squared >= reach * reach) return 0;
                int i = Index(center);
                if (i < 0 || Land[i].Depth > 0 || Land[i].Slope > .6f) return 0;
                if (height == 0) (height, crown) = Stand(i, parentRange, heights);
                if (height <= 0) return 0;
                float turn = MathF.Max(start * Saturate(1 - t * length / (2 * Step)),
                                       end * Saturate(1 - (1 - t) * length / (2 * Step)));
                float edge = RideEdge(height, Land[i], Ruins[i], turn, lean * delta.Unit.Z, crown);
                return Saturate((edge + Step * .5f - delta.Length) / Step);
            }
            for (int v = z0; v <= z1; ++v)
            for (int u = x0; u <= x1; ++u)
            {
                int j = v * Side + u;
                var bank = Land[j];
                if (bank.Depth > 0 || bank.Slope > .58f || bank.Flood > 195) continue;
                float share = Pressure(At(j), annual);
                if (Plants[j].Tree != 0 && Woodland.TreeAt(Plants, j, out var tree))
                    share = MathF.Max(share, Pressure(tree.At, noon, tree.Height, tree.Radius));
                if (share <= 0 || SeedTree is Point keeper && keeper.Distance(World(j)) < 2 * Step) continue;
                ref var c = ref cells[j];
                byte mark = Fraction(share * (Plan.Port.Abandoned ? .31f : .65f));
                // The four-metre tread record may already be stronger
                // while the real root lies outside the worn ground.
                if (mark > Woods.ClearingThreshold && Plants[j].Tree != 0) cut.Add(j);
                if (c.Clearing >= mark) continue;
                c.Clearing = mark;
                if (c.Year == 0) c.Year = Present;
            }
        }
    }
}
