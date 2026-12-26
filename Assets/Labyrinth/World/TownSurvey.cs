using System;
using System.Collections.Generic;
using Labyrinth.Contracts;
using static Labyrinth.World.Geometry;

namespace Labyrinth.World
{
    // One attempt, after the second succession. A failed candidate never
    // modifies the plants, colonies or structures another crew would find.
    internal sealed partial class TownSurvey
    {
        internal readonly Plan Plan;
        internal readonly List<Block> Piers = new List<Block>();
        internal readonly List<Block> Refuges = new List<Block>(2);
        readonly List<Block> logs = new List<Block>();
        internal readonly List<Block> Trunks = new List<Block>();
        internal readonly Wharf Wharf;
        internal readonly LayerMap<LandCell> Land;
        internal readonly LayerMap<PlantCell> Plants;
        internal readonly AnimalMap Wildlife;
        internal readonly LayerMap<AncientCell> Ancients;
        internal readonly LayerMap<RuinCell> Ruins;

        internal TownSurvey(Plan plan, LayerMap<LandCell> land, LayerMap<PlantCell> regrowth,
                            AnimalMap wildlife, LayerMap<AncientCell> ancients, LayerMap<RuinCell> ruins)
        {
            Plan = plan;
            Wharf = WorkingShore.Fit(plan.Land, plan.Site);
            Land = land;
            Plants = regrowth;
            Wildlife = wildlife;
            Ancients = ancients;
            Ruins = ruins;
            foreach (var site in ancients.Sites)
            {
                // The refuge predates the road. Preserve its whole footprint
                // until we know where the occupant can stand after regrowth.
                if (site.Kind == Feature.Guardian)
                    Refuges.Add(new Block(plan.Site.Frame.ToWorld(site.At),
                                          new Point(site.Radius, site.Radius), site.Y + site.Height));
                if (site.Kind != Feature.Shrine && site.Kind != Feature.Watchtower) continue;
                var slab = new HistoricalSlab(site, plan.Site.Frame);
                Piers.Add(new Block(slab.Center, slab.Bounds, slab.Top));
            }
            foreach (var site in ruins.Sites)
            {
                if (site.Kind != Feature.FallenTree) continue;
                Point a = plan.Site.Frame.ToWorld(site.At - site.Direction * site.Radius);
                Point b = plan.Site.Frame.ToWorld(site.At + site.Direction * site.Radius);
                // Preserve both 0.75 m bank transfers and every metre node
                // contributing to their interpolated contact.
                Point half = new Point(MathF.Abs(a.X - b.X), MathF.Abs(a.Z - b.Z)) * 0.5f;
                logs.Add(new Block((a + b) * 0.5f, half + new Point(2.5f, 2.5f), site.Y + site.Height));
                if (!LogCrossing.Lodged(site)) continue;
                // Loaded roads need both shoulders clear. Follow the
                // taper in short reaches to keep the banks available.
                int n = (int)MathF.Ceiling(a.Distance(b));
                Point step = (b - a) * (1f / n);
                for (int i = 0; i < n; ++i)
                {
                    float width = .5f * LogCrossing.Width(site.Height, i / (float)n) +
                                  LogCrossing.Crook(site.Height);
                    Trunks.Add(new Block(a + step * (i + .5f), half * (1f / n) +
                        new Point(width, width), site.Y + site.Height));
                }
            }
        }

        internal bool ThroughRefuge(Point a, Point b, float radius)
        {
            foreach (var refuge in Refuges)
                if (Segment(refuge.Center, a, b) < refuge.Half.X + radius) return true;
            return false;
        }

        internal bool Undisturbed(Point p, float pad)
        {
            foreach (var log in logs)
                if (log.Contains(p, pad)) return false;
            return true;
        }

        internal bool Free(Point p, float pad)
        {
            if (!Undisturbed(p, pad)) return false;
            foreach (var refuge in Refuges)
                if (refuge.Contains(p, pad)) return false;
            foreach (var pier in Piers)
                if (pier.Contains(p, pad)) return false;
            if (Plan.Port.Stock == 0) return true;
            var stand = new TradeStand(Plan.Port);
            if (!stand.Present) return true;
            return !stand.Table.Contains(p, pad) && p.Distance(stand.Post(1)) > pad + TradeStand.PostHalf &&
                   p.Distance(stand.Post(-1)) > pad + TradeStand.PostHalf;
        }

        internal int Cell(Point at) => SurveyGrid.Index(Plan.Site.Frame.ToGeographic(at));
        internal Point World(int cell) => Plan.Site.Frame.ToWorld(SurveyGrid.At(cell));

        internal static bool Fresh(LandCell s) =>
            s.Depth >= 0.025f && s.WaterCm > Terrain.Tide + 40 && s.Salt < 112 &&
            (s.Form & Landform.Sea) == 0;

        internal static float Fish(LandCell s, AnimalCell fauna)
        {
            // Nearshore grounds reached by small craft, distinct from the
            // fresh river that feeds the wheel. Depth proxies benthic habitat.
            if (s.Depth < 0.4f || s.WaterCm > Terrain.Tide + 1 || s.Catchment != 0) return 0;
            return Saturate((s.Depth - 0.3f) / 1.2f) * Saturate(1.16f - s.Depth / 14) *
                   (0.8f + 0.2f * fauna.Grazers / 255f);
        }

        internal static float Timber(PlantCell p) =>
            p.Tree == 0 ? 0 : Saturate(p.HeightCm / 1200f) * (0.45f + 0.55f * p.Canopy / 255f);

        internal static float Game(AnimalCell a) =>
            a.Grazers / 255f * (1 - 0.5f * a.Predators / 255f);

        internal static float Crop(LandCell s, PlantCell p)
        {
            if (s.Depth > 0 || s.Slope > 0.48f || s.Salt >= 200) return 0;
            float rooting = Saturate((s.SoilCm - 4) / 36f);
            float water = Saturate(1.16f - MathF.Abs(s.Moisture / 255f - 0.65f));
            return s.Fertility / 255f * (1 - s.Flood / 255f) * (1 - s.Salt / 255f) *
                   (1 - s.Slope) * rooting * water * (0.6f + 0.4f * s.Sun / 255f) *
                   (1 - 0.37f * p.Canopy / 255f);
        }

        internal float Crop(Point p)
        {
            int i = Cell(p);
            return i < 0 || Ruins[i].WallCm > 0 || Ruins[i].FloodCm > 0 ? 0 : Crop(Land[i], Plants[i]);
        }

        internal float Forage(Point p)
        {
            int i = Cell(p);
            if (i < 0 || Ruins[i].WallCm > 0 || Ruins[i].FloodCm > 0) return 0;
            var s = Land[i];
            var plants = Plants[i];
            return (1 - s.Salt / 255f) * (1 - s.Flood / 255f) * (1 - plants.Canopy / 255f) *
                   (s.Fertility / 255f * (0.35f + s.Moisture / 255f) + plants.Leaves / 510f);
        }

        // Risk on undisturbed ground. Only the occupation overlay subsequently
        // changes daylight exposure. Neither pass moves or deletes a predator.
        internal static float Danger(LandCell s, AnimalCell a, RuinCell r, float disturbance = 0) =>
            Saturate((0.35f * s.Flood + 0.20f * r.Debris + 0.75f * a.Predators * (1 - disturbance)) / 255f +
                     0.25f * s.Slope);

        internal float Cost(Point p)
        {
            int i = Cell(p);
            if (i < 0) return float.PositiveInfinity;
            var s = Land[i];
            var r = Ruins[i];
            if (r.WallCm > 0 || r.FloodCm > 5 || r.Debris > 220 || s.Slope > 0.62f ||
                (s.Form & (Landform.Cliff | Landform.Cave)) != 0) return float.PositiveInfinity;
            var growth = Plants[i];
            return 9 * Danger(s, Wildlife.Map[i], r) + 3 * Timber(growth) + growth.Cover / 255f +
                   s.Wind / 170f + r.Debris / 64f + s.Salt / 128f;
        }

        internal float Access(Point p, float wear)
        {
            int i = Cell(p);
            if (i < 0) return float.PositiveInfinity;
            var r = Ruins[i];
            // Travel.Field checks the actual fitted walls and interpolated
            // water. A four-metre tile can also contain the open half of
            // an aperture. Charge for the broken footing near those edges.
            var a = Wildlife.Map[i];
            var s = Land[i];
            float open = MathF.Max(wear, MathF.Max(r.Road, a.Trail * 0.35f) / 255f);
            float effort = 0.18f + (Plants[i].Cover * 0.67f + s.Flood * 1.6f + r.Debris) / 255f +
                           MathF.Min(1, r.WallCm / 100f + r.FloodCm / 25f);
            // Charge for disturbing the ground around a working camp's
            // seed tree. A route can still use the grove if the banks
            // leave no better option, at the cost of future timber.
            if (SeedTree is Point root)
            {
                const float space = Travel.RoadRadius + RootMargin;
                effort += 0.5f * MathF.Max(0, space * space - (root - p).Squared);
            }
            return 1 + (1 - open) * (effort + Danger(s, a, r));
        }
    }
}
