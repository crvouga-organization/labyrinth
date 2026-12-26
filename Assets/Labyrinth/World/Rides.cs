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
        internal static float RideEdge(float height, LandCell bank, RuinCell ruin, float turn)
        {
            float damp = Saturate((bank.Moisture + bank.Flood + ruin.Damp) / 380f);
            float shade = 1 - bank.Sun / 255f;
            return Travel.RoadRadius + height * (.5f + .35f * damp + .15f * shade) +
                   MathF.Min(Step, Travel.RoadRadius * turn);
        }

        // Keep the water's edge, steep banks and the timber supply.
        // Clipping the ride changes clearance and recruitment. It does
        // not add journeys, level the bed or invent a second road.
        internal void WoodlandRide(IReadOnlyList<Point> haul)
        {
            var cut = new HashSet<int>();
            for (int k = 1; k < haul.Count; k++)
            {
                Point a = haul[k - 1], b = haul[k];
                float turn = k > 1 ? 1 - (a - haul[k - 2]).Unit.Dot((b - a).Unit) : 0;
                int spans = Math.Max(1, (int)MathF.Ceiling(a.Distance(b) / (2 * Step)));
                Point start = a;
                for (int n = 1; n <= spans; n++)
                {
                    Point end = a + (b - a) * (n / (float)spans);
                    Verge(start, end, n == 1 ? turn : 0, cut);
                    start = end;
                }
            }
            foreach (var tree in Plants.Sites)
            {
                if (tree.Kind != Feature.Tree || !cut.Contains(tree.Cell)) continue;
                Point p = Plan.Site.Frame.ToWorld(tree.At);
                Clear(p, p, 1, cells[tree.Cell].Clearing / 255f);
            }
        }

        void Verge(Point a, Point b, float turn, HashSet<int> cut)
        {
            int i = Cell((a + b) * .5f);
            if (i < 0 || Land[i].Depth > 0 || Land[i].Slope > .6f) return;
            // A grass centre can still lie in the shadow of the stand.
            int x = i % Side, z = i / Side;
            float high = 0;
            const int stand = 12 / Step;
            for (int v = Math.Max(0, z - stand); v <= Math.Min(Side - 1, z + stand); v++)
            for (int u = Math.Max(0, x - stand); u <= Math.Min(Side - 1, x + stand); u++)
            {
                var tree = Plants[v * Side + u];
                if (tree.Tree > 0) high = MathF.Max(high, tree.HeightCm * .01f);
            }
            if (high <= 0) return;
            float radius = RideEdge(high, Land[i], Ruins[i], turn);
            // Prefer opening the bank that actually faces the midday
            // sun. Keep the observation in north-up survey coordinates.
            Point center = Plan.Site.Frame.ToGeographic((a + b) * .5f);
            float shadow = high * .45f * MathF.Sin(Plan.Land.Climate.Latitude);
            int extent = (int)MathF.Ceiling((radius + MathF.Abs(shadow)) / Step) + 2;
            for (int v = Math.Max(0, z - extent); v <= Math.Min(Side - 1, z + extent); v++)
            for (int u = Math.Max(0, x - extent); u <= Math.Min(Side - 1, x + extent); u++)
            {
                int j = v * Side + u;
                var bank = Land[j];
                if (bank.Depth > 0 || bank.Slope > .58f || bank.Flood > 195) continue;
                Point p = World(j);
                float edge = radius - shadow * (At(j) - center).Unit.Z;
                float share = Saturate((edge + Step * .5f - Segment(p, a, b)) / Step);
                if (share <= 0 || SeedTree is Point keeper && keeper.Distance(p) < 2 * Step) continue;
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
