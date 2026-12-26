using System;
using System.Threading;
using Labyrinth.Contracts;
using static Labyrinth.World.Geometry;

namespace Labyrinth.World
{
    internal static class Woodland
    {
        internal const int MaxTrees = 8192;

        // Clear the crown rather than just the trunk. Early launches
        // followed the ship's axis. Side davits shift the whole turn.
        static bool ClearWater(Harbor harbor, Point p, float radius)
        {
            if (p.Z > harbor.Landing.Z + radius || p.Z < harbor.Ship.Z - Harbor.ShipHalfLength - radius)
                return true;
            if (harbor.OnPier(p, radius)) return false;
            if (harbor.Davits) return !PlantSupport.BlocksBerth(harbor, p, radius);
            float half = p.Z >= harbor.Berth.Z + Harbor.BoatHalfLength + radius ? Harbor.PierHalfWidth :
                         p.Z > harbor.Ship.Z + Harbor.ShipHalfLength + radius ? Harbor.BoatHalfWidth :
                         Harbor.Beam(0);
            return MathF.Abs(p.X - harbor.Landing.X) > half + radius;
        }

        static ulong Identity(int cell, byte species) => (ulong)(uint)cell << 8 | species;

        internal static bool TreeAt(LayerMap<PlantCell> inventory, int cell, out SiteRecord tree)
        {
            // The inventory is in survey order, with the bole before its vine.
            var sites = inventory.Sites;
            int lo = 0, hi = sites.Count;
            while (lo < hi)
            {
                int mid = (lo + hi) / 2;
                if (sites[mid].Cell < cell) lo = mid + 1;
                else hi = mid;
            }
            tree = lo == sites.Count ? default : sites[lo];
            return tree.Cell == cell && tree.Kind == Feature.Tree;
        }

        internal static bool Supported(SurveyedIsland island, Stem tree)
        {
            var surface = island.Sample(tree.At);
            var atlas = island.Atlas;
            if (atlas == null) return surface.Depth == 0;
            int cell = SurveyGrid.Index(island.Frame.ToGeographic(tree.At));
            if (cell < 0) return false;
            byte id = atlas.Regrowth[cell].Tree;
            if (id == 0 || id > FieldGuide.PlantCount || tree.Identity != Identity(cell, id)) return false;

            if (!TreeAt(atlas.Regrowth, cell, out var site) || site.Subtype != id ||
                site.Height != tree.Height || !island.Frame.ToWorld(site.At).Equals(tree.At) ||
                !ClearWater(island.Port.Harbor, tree.At, site.Radius)) return false;
            if (surface.Depth == 0) return true;
            var plant = FieldGuide.Plant(id);
            var bed = PlantHabitat.Measure(atlas.Land, atlas.Ruins, cell);
            return plant.Form == GrowthForm.Mangrove && bed.Fits(plant, bed.Sun) &&
                   plant.Depth.Allows(surface.Depth) && MathF.Abs(surface.Water - Harbor.Sea) < .01f;
        }

        // Keep the original three-metre service strips to the ship
        // and the berth. The shoal and stern can see the lamp over low
        // scrub. Keep the whole moving crown out of each sightline.
        internal readonly struct Lantern
        {
            readonly Point lens, shoal;
            readonly Harbor harbor;
            readonly float top;

            internal Lantern(TownSurvey town)
            {
                lens = town.Plan.Port.Beacon;
                shoal = town.World(town.Shoal);
                harbor = town.Plan.Port.Harbor;
                top = town.Plan.Sample(lens).Y + Settlement.FocalHeight;
            }

            internal bool Allows(Point root, in SiteRecord tree)
            {
                if (Segment(root, lens, harbor.Ship) < 3 || Segment(root, lens, harbor.Berth) < 3) return false;
                return !Screens(root, tree, harbor.Ship, lens, top) &&
                       !Screens(root, tree, harbor.Berth, lens, top) &&
                       !Screens(root, tree, harbor.Ship - North * Harbor.ShipHalfLength, lens, top) &&
                       !Screens(root, tree, shoal, lens, top);
            }

            internal static bool Screens(Point root, in SiteRecord tree, Point eye, Point lens, float top)
            {
                // The crown can move by 11.1 cm in a gust. Enclose the
                // bole as well, and resolve the lower edge of the lens.
                const float from = Harbor.Deck + 1.6f;
                float to = top - .21f;
                return QuayFitting.Crosses(root, tree.Radius + .12f, MathF.Min(from, to),
                    tree.Y + tree.Height + .002f, eye, from, lens, to, 0, 0);
            }
        }

        // Occupation can fell an existing tree. It cannot re-site one or
        // fund another tree from a second estimate of vegetation density.
        internal static void Plant(TownSurvey town, CancellationToken token)
        {
            var plan = town.Plan;
            var regrowth = town.Plants;
            var light = new Lantern(town);
            token.ThrowIfCancellationRequested();
            for (int i = 0; i < regrowth.Sites.Count; i++)
            {
                if ((i & 255) == 0) token.ThrowIfCancellationRequested();
                var site = regrowth.Sites[i];
                if (site.Kind != Feature.Tree) continue;
                int cell = site.Cell;
                SiteRejected.Unless(cell >= 0 && site.Subtype != 0 && regrowth[cell].Tree == site.Subtype &&
                                    site.Height >= 1 && site.Height <= 32, "Inconsistent woodland site");
                Point p = plan.Site.Frame.ToWorld(site.At);
                // Apply the actual grading and clearing at the root. Start
                // with full cover so a bare geological sample can also be
                // cleared. Only a tidal mangrove can stand in water.
                var bed = plan.Land.Sample(site.At, levelsOnly: true);
                var ground = plan.Ground.Apply(new Surface(bed.Y, bed.Water, 0, 0, 0, 1, 0, default), p);
                if (ground.Y != bed.Y || ground.Cover < 1 || ground.Wear > 0 ||
                    !ClearWater(plan.Port.Harbor, p, site.Radius) ||
                    !Clear(plan, p) || !light.Allows(p, site)) continue;
                var surface = plan.Sample(p);
                if (surface.Depth > 0)
                {
                    var species = FieldGuide.Plant(site.Subtype);
                    if (species.Form != GrowthForm.Mangrove || !species.Depth.Allows(surface.Depth) ||
                        MathF.Abs(surface.Water - Harbor.Sea) >= .01f) continue;
                }
                plan.Trees.Add(new Stem(p, site.Height, Identity(cell, site.Subtype)));
            }
            SiteRejected.Unless(plan.Trees.Count <= MaxTrees, "Woodland exceeds chart budget");
        }

        static bool Clear(Plan plan, Point p)
        {
            var port = plan.Port;
            if (p.Distance(port.Landing) < 192)
            {
                if (port.Bridge.Contains(p, 3) || p.Distance(port.Wheel) < 5 ||
                    p.Distance(port.Landing) < 8 || p.Distance(port.Center) < 9 ||
                    p.Distance(port.Well) < 4 || Holding.Contains(plan.Farm, p, 4))
                    return false;
                foreach (var plot in plan.Plots) if (plot.Walls.Contains(p, 3.5f)) return false;
                foreach (var axis in Axes) if (plan.Sample(p + axis).Wear > 0.01f) return false;
            }
            if (p.Squared < 148 * 148)
            {
                var w = plan.Works;
                if (p.Distance(w.Entrance.Center) < 8 || p.Distance(w.Lock.Center) < 16 ||
                    p.Distance(w.Shortcut.Center) < 8 || p.Distance(w.Sluice.Center) < 16 ||
                    p.Distance(w.Chest) < 8) return false;
                foreach (var wall in plan.Walls)
                    if (wall.Contains(p, 3)) return false;
            }
            for (int i = 1; i < plan.Road.Count; i++)
                if (Segment(p, plan.Road[i - 1], plan.Road[i]) < 2.4f) return false;
            return true;
        }
    }
}
