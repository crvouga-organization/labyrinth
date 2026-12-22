using System;
using System.Collections.Generic;
using Labyrinth.Contracts;
using static Labyrinth.World.Geometry;

namespace Labyrinth.World
{
    internal static class Holding
    {
        // Walk outward from actual freshwater, across the grazing bank, to a
        // whole cultivated strip. The gate is on the nearer end of the drill.
        internal static Farm Find(Plan plan, int farmer, TownSurvey town)
        {
            var landing = plan.Site.Landing;
            var bridge = plan.Site.Bridge;
            Farm best = default;
            int score = int.MinValue, waterCell = -1;
            int fresh = 0, drinking = 0, meadow = 0, tillage = 0;
            for (int i = 0; i < Terrain.Length; i++)
            {
                if (!plan.Land.Cells[i].Wet || !TownSurvey.Fresh(town.Land[i])) continue;
                Point wet = plan.Site.Frame.ToWorld(Terrain.At(i));
                var relative = wet - landing;
                if (relative.Z < 6 || relative.Z > 140 || Scalar.Abs(relative.X) > 112 ||
                    bridge.Contains(wet, 1) || wet.Distance(plan.Site.Wheel) < 3) continue;
                fresh++;
                for (int h = 0; h < Bearings.Length; h += 2)
                {
                    Point outward = Bearings[h];
                    if (!Bank(plan, wet, outward, out Point drink, out Point water)) continue;
                    drinking++;
                    Point pasture = drink + outward * 6, shelter = drink + outward * 11;
                    if (bridge.Contains(drink, 1) ||
                        bridge.Contains(pasture, 5) || bridge.Contains(shelter, 4) ||
                        Segment(plan.Site.Wheel, shelter, drink) < 4 || pasture.Distance(plan.Site.Wheel) < 7 ||
                        Segment(landing, shelter, drink) < 9) continue;
                    float forage = town.Forage(pasture);
                    if (forage <= 0 || !town.Free(shelter, 5) || town.GradesWell(shelter, new Point(2, 2), 3) ||
                        !ClearOfHomes(town, shelter, drink, 9)) continue;
                    if (!DryStrip(plan, drink, shelter, 0) || !DryStrip(plan, pasture, shelter, 3)) continue;
                    meadow++;
                    for (int offset = -24; offset <= 24; offset += 12)
                    foreach (Point axis in Axes)
                    {
                        if (axis.Dot(outward) < -0.2f) continue;
                        Point crop = Snap(pasture + outward * 16 + outward.Right * offset + axis * 3);
                        if (crop.Distance(landing) < 40 || crop.Distance(landing) > 145 ||
                            crop.Distance(plan.Site.Wheel) < 16 ||
                            plan.Region.Contains(plan.Site.Frame.ToGeographic(crop))) continue;
                        Point along = (crop - landing).Dot(axis) > 0 ? axis : -axis;
                        Point near = crop - along * 11, far = crop + along * 11;
                        Point gate = near - along * 3;
                        int merit = Bid(town, landing, crop, along, gate, pasture, forage);
                        // A failed search reports every dry strip, even a barren one.
                        // Once a strip wins, only a higher bid needs the full walk.
                        if (score != int.MinValue && merit <= score) continue;
                        if (Segment(shelter, gate, far) < 7 || Segment(pasture, gate, far) < 7 ||
                            Segment(plan.Site.Wheel, gate, far) < 14 ||
                            !ClearOfHomes(town, gate, far, 9) || bridge.Contains(crop, 16) ||
                            !DryStrip(plan, gate, far, 4)) continue;
                        tillage++;
                        if (merit == int.MinValue) continue;
                        score = merit;
                        waterCell = i;
                        best = new Farm(farmer, gate, near, crop, far, pasture, shelter, drink, water, -outward);
                    }
                }
            }
            if (score == int.MinValue)
                throw new SiteRejected(FormattableString.Invariant(
                    $"No holding on {fresh} freshwater cells, {drinking} drinking banks, {meadow} meadows, {tillage} dry fields"));
            plan.Level(best.Shelter, new Point(2, 2), plan.Natural(best.Shelter).Y, 3);
            for (int j = -10; j <= 10; j += 5)
                town.Harvest += town.Crop(best.Crop + (best.Far - best.Near).Unit * j) / 5;
            town.Record(Feature.Field, best.Crop, 5, Cause.Soil, town.Cell(best.Crop),
                        best.Near.Distance(best.Far) * 0.5f, 0.65f, best.Far - best.Near);
            town.Record(Feature.Pasture, best.Pasture, 5, Cause.Grazing, town.Cell(best.Pasture),
                        4.6f, 0.15f, best.Outward);
            town.Record(Feature.Workshop, best.Shelter, 5, Cause.Shelter, town.Cell(best.Pasture),
                        2.5f, 2.32f, best.Outward);
            town.Record(Feature.Trail, best.Drink, 5, Cause.Water, waterCell,
                        0.33f, 0, best.Outward);
            town.Stamp(best.Near, best.Far, 5, 4, 1, cultivation: 1);
            town.Stamp(best.Shelter, best.Drink, 5, 4, 0.65f, cultivation: 0.4f);
            return best;
        }

        static int Bid(TownSurvey town, Point landing, Point crop, Point along,
                       Point gate, Point pasture, float forage)
        {
            float yield = 0;
            for (int j = -10; j <= 10; j += 5)
            {
                float row = town.Crop(crop + along * j);
                if (row <= 0) return int.MinValue;
                yield += row;
            }
            float grazing = 8 * forage - town.Cost(gate);
            if (!Rules.Finite(grazing)) return int.MinValue;
            return Round(100 * (yield * 11 + grazing - gate.Distance(landing) * 0.1f -
                                gate.Distance(pasture) * 0.13f));
        }

        static bool ClearOfHomes(TownSurvey town, Point a, Point b, float clearance)
        {
            if (Segment(town.Well, a, b) < 7 || Segment(town.Garden, a, b) < 7 ||
                Segment(town.MillSeat.Walls.Center, a, b) < clearance) return false;
            foreach (var pier in town.Piers)
                if (Segment(pier.Center, a, b) < pier.Half.Length + 5) return false;
            foreach (var house in town.Plan.Plots)
                if (Segment(house.Walls.Center, a, b) < clearance) return false;
            return true;
        }

        internal const int Flock = 6;
        // The armful is gathered at the centre of the pasture. Leave a
        // loaded shoulder and a passing ewe between the fold and the bank.
        internal const float DroveHalfWidth = 1.1f;
        internal static void Graze(Plan plan, TownSurvey town)
        {
            var farm = plan.Farm;
            var sites = new List<(Point At, int Yield)>();
            for (int x = -6; x <= 6; x++)
            for (int z = -6; z <= 6; z++)
            {
                Point p = farm.Pasture + (farm.Outward.Right * x + farm.Outward * z) * 0.75f;
                if (Segment(p, farm.Shelter, farm.Drink) < DroveHalfWidth || !town.Free(p, 0.55f)) continue;
                if (p.Distance(farm.Pasture) > 4.6f || p.Distance(farm.Shelter) < 3.6f ||
                    p.Distance(farm.Drink) < 2 || Segment(p, farm.Gate, farm.Far) < 4.5f ||
                    !GrazingWalk(plan, p)) continue;
                float grass = town.Forage(p);
                if (grass <= 0) continue;
                sites.Add((p, Round(1000 * grass)));
            }
            while (plan.Grazing.Count < Flock)
            {
                int best = -1;
                Point chosen = default;
                foreach (var site in sites)
                {
                    float space = 3;
                    foreach (var other in plan.Grazing) space = Scalar.Min(space, other.Distance(site.At));
                    int rank = site.Yield + Round(70 * space);
                    if (space < 1.6f || rank <= best) continue;
                    best = rank;
                    chosen = site.At;
                }
                SiteRejected.Unless(best >= 0, "Insufficient connected grazing by the fold");
                plan.Grazing.Add(chosen);
            }
        }

        static bool GrazingWalk(Plan plan, Point to)
        {
            Point from = plan.Farm.Pasture;
            var last = plan.Sample(from);
            int steps = Scalar.Max(1, (int)MathF.Ceiling(from.Distance(to) * 4));
            for (int i = 1; i <= steps; i++)
            {
                var at = from + (to - from) * (i / (float)steps);
                var ground = plan.Sample(at);
                if (ground.Depth > 0 || Scalar.Abs(ground.Y - last.Y) > 0.13f) return false;
                foreach (var axis in Axes)
                {
                    var shoulder = plan.Sample(at + axis * 0.33f);
                    if (shoulder.Depth > 0 || Scalar.Abs(shoulder.Y - ground.Y) > 0.18f) return false;
                }
                last = ground;
            }
            return true;
        }

        static bool Bank(Plan plan, Point wet, Point outwards, out Point feet, out Point water)
        {
            water = feet = default;
            for (float delta = 0.25f; delta <= 6; delta += 0.25f)
            {
                Point p = wet + outwards * delta;
                if (plan.NaturalLevels(p).Depth > 0) continue;
                // Resolve the shoreline on the same triangles as contact.
                float a = delta - 0.25f, b = delta;
                for (int j = 0; j < 5; j++)
                {
                    float mid = (a + b) * 0.5f;
                    if (plan.NaturalLevels(wet + outwards * mid).Depth > 0) a = mid;
                    else b = mid;
                }
                feet = wet + outwards * (b + 0.13f);
                water = wet + outwards * (a - 0.39f);
                var support = plan.NaturalLevels(feet);
                var drink = plan.NaturalLevels(water);
                return support.Depth == 0 && drink.Depth >= 0.025f && drink.Water > Harbor.Sea + 0.4f &&
                       Scalar.Abs(support.Y - drink.Water) <= 0.14f;
            }
            return false;
        }

        static bool DryStrip(Plan plan, Point a, Point b, float half)
        {
            var direction = (b - a).Unit;
            for (int side = -1; side <= 1; side++)
            {
                if (side != 0 && half == 0) continue;
                var p = a + direction.Right * (side * half);
                float length = a.Distance(b);
                float previous = plan.NaturalLevels(p).Y;
                for (int i = 0; i <= (int)MathF.Ceiling(length); i++)
                {
                    var sample = plan.NaturalLevels(p + direction * Scalar.Min(i, length));
                    if (sample.Y < Harbor.Deck || sample.Depth > 0 ||
                        Scalar.Abs(sample.Y - previous) > 0.37f) return false;
                    previous = sample.Y;
                }
            }
            return true;
        }

        internal static bool Contains(Farm farm, Point p, float margin) =>
            Segment(p, farm.Gate, farm.Far) < 4.5f + margin ||
            Segment(p, farm.Shelter, farm.Drink) < 4 + margin;
    }
}
