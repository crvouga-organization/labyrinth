using System;
using System.Threading;
using Labyrinth.Contracts;
using static Labyrinth.World.Geometry;

namespace Labyrinth.World
{
    internal static class Woodland
    {
        internal const int MaxTrees = 8192;

        // Occupation can fell an existing tree. It cannot re-site one or
        // fund another tree from a second estimate of vegetation density.
        internal static void Plant(Plan plan, LayerMap<PlantCell> regrowth, CancellationToken token)
        {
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
                // cleared. Shallow-water trees remain in the survey only,
                // since the voyage stem inventory requires dry contacts.
                var bed = plan.Land.Sample(site.At, levelsOnly: true);
                var ground = plan.Ground.Apply(new Surface(bed.Y, bed.Water, 0, 0, 0, 1, 0, default), p);
                if (ground.Depth > 0 || ground.Y != bed.Y || ground.Cover < 1 || ground.Wear > 0 ||
                    plan.Sample(p).Depth > 0 || !Clear(plan, p)) continue;
                ulong identity = (ulong)(uint)cell << 8 | site.Subtype;
                plan.Trees.Add(new Stem(p, site.Height, identity));
            }
            SiteRejected.Unless(plan.Trees.Count <= MaxTrees, "Woodland exceeds chart budget");
        }

        // Issued survey recipe, retained while its chart path is callable.
        internal static void Plant(Plan plan, CancellationToken token)
        {
            // A stem belongs to a geographic sample. Changing a road or a lot
            // can remove it, but never rerolls the rest of the forest.
            ulong grove = Rules.Stream(plan.Land.Seed, 701);
            for (int i = 0; i < Terrain.Length; i++)
            {
                if ((i & 4095) == 0) token.ThrowIfCancellationRequested();
                var earth = plan.Land.Cells[i];
                if (earth.Wet || earth.Cover < 42) continue;
                ulong identity = Rules.Stream(grove, (ulong)i);
                float density = earth.Cover / 255f;
                if (Rules.Unit(identity, 1) > density * density * 0.27f) continue;
                var at = Terrain.At(i) + new Point(Signed(identity, 2), Signed(identity, 3)) * 1.24f;
                Point p = plan.Site.Frame.ToWorld(at);
                var s = plan.Sample(p);
                if (s.Depth > 0 || s.Y < Harbor.Sea + 0.82f || s.Cover < 0.2f || s.Wear > 0 ||
                    !Clear(plan, p)) continue;
                var habitat = plan.Land.Biome(s);
                float height = 3.8f + s.Fertility * 5.6f + s.Cover * 3.4f + Signed(identity, 4) * 2.7f;
                if (habitat == Habitat.Jungle) height *= 1.47f;
                plan.Trees.Add(new Stem(p, Quantize(height, 100), identity));
            }
            SiteRejected.Unless(plan.Trees.Count <= MaxTrees, "Woodland exceeds chart budget");
        }

        static bool Clear(Plan plan, Point p)
        {
            var port = plan.Port;
            if (p.Distance(port.Landing) < 192)
            {
                var harbor = new Harbor(port.Landing);
                if (port.Bridge.Contains(p, 3) || p.Distance(port.Wheel) < 5 ||
                    p.Distance(port.Landing) < 8 || p.Distance(port.Center) < 9 ||
                    p.Distance(port.Well) < 4 || Holding.Contains(plan.Farm, p, 4) ||
                    Segment(p, port.Beacon, harbor.Ship) < 3 || Segment(p, port.Beacon, harbor.Berth) < 3)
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
