using System;
using System.Collections.Generic;
using Labyrinth.Contracts;
using static Labyrinth.World.Geometry;

namespace Labyrinth.World
{
    internal sealed partial class TownSurvey
    {
        internal float ShoalStock = 1;
        internal Point? SeedTree { get; private set; }

        // The coarse shore ranking can see grazing pressure. An actual
        // hunting camp must share a reachable range with an edible species.
        internal static float Game(AnimalMap animals, int i)
        {
            var exposure = animals.Map[i];
            if (exposure.Home == 0 || exposure.Grazers == 0) return 0;
            var herd = animals.Homes[exposure.Home - 1];
            if (herd.Population == 0) return 0;
            var kind = FieldGuide.Animal(herd.Species).Form;
            return kind is Creature.Hare or Creature.Deer or Creature.Goat or Creature.Boar or Creature.Waterbird
                ? Game(exposure) : 0;
        }

        int TimberRoot(int cell)
        {
            for (int k = 0; k < Plants.Sites.Count; k++)
            {
                var s = Plants.Sites[k];
                if (s.Cell == cell && s.Kind == Feature.Tree) return k + 1;
            }
            throw new SiteRejected("Timber without a surveyed root");
        }

        // Reserve an actual standing stem when taking a better lease.
        // The yard is chosen before the first expansion. The next house
        // cannot consume its seed tree while the timber is being hauled.
        internal bool ReserveGrove(int cell)
        {
            var stem = Plants.Sites[TimberRoot(cell) - 1];
            Point root = Plan.Site.Frame.ToWorld(stem.At);
            var port = Plan.Port;
            var harbor = new Harbor(port.Landing);
            if (Segment(root, port.Beacon, harbor.Ship) < 3 ||
                Segment(root, port.Beacon, harbor.Berth) < 3 ||
                port.Bridge.Contains(root, 3) || root.Distance(port.Wheel) < 5 ||
                Holding.Contains(Plan.Farm, root, 4)) return false;
            // A full-cover probe detects changes even on a sparse bank.
            var bed = Plan.Land.Sample(stem.At, levelsOnly: true);
            var now = Plan.Ground.Apply(new Surface(bed.Y, bed.Water, 0, 0, 0, 1, 0, default), root);
            if (now.Cover < 1 || now.Y != bed.Y || now.Wear > 0 || now.Depth > 0) return false;
            foreach (Point axis in Axes)
                if (Plan.Sample(root + axis).Wear > .01f) return false;
            SeedTree = root;
            return true;
        }

        int Witness(Calling work)
        {
            if (work.Job == Livelihood.Forester) return TimberRoot(work.Resource);
            if (work.Job == Livelihood.Hunter)
            {
                var herd = Wildlife.Homes[Wildlife.Map[work.Resource].Home - 1];
                for (int k = 0; k < Wildlife.Map.Sites.Count; k++)
                {
                    var s = Wildlife.Map.Sites[k];
                    if (s.Kind == Feature.Colony && s.At.Equals(herd.Root) && s.Subtype == herd.Species) return k + 1;
                }
                throw new SiteRejected("Game range without a colony");
            }
            if (work.Job == Livelihood.Innkeeper)
                return Sites.FindIndex(s => s.Kind == Feature.Court) + 1;
            return 0;
        }

        // Only the closest reachable stems can be skidded to the yard.
        // Preserve its seed tree. A farther root, a stump or a load brought
        // in by sea cannot silently supply a second lot in a later season.
        internal int Hew(int grove, Point yard, int wanted, int year)
        {
            if (wanted <= 0) return 0;
            Point reserved = SeedTree ?? throw new SiteRejected("Timber haul without a grove");
            var timber = new List<(float cost, int item)>();
            for (int i = 0; i < Plants.Sites.Count; i++)
            {
                SiteRecord s = Plants.Sites[i];
                if (s.Kind != Feature.Tree || s.Cell == grove || s.Height < 3 || cells[s.Cell].Clearing > 0) continue;
                Point at = Plan.Site.Frame.ToWorld(s.At);
                float run = yard.Distance(at);
                if (run > 28 || run < 2 || Plan.Region.Contains(s.At) || !Free(at, 1) || Plan.Sample(at).Depth > 0)
                    continue;
                timber.Add((run + Cost(at) - 3 * Timber(Plants[s.Cell]), i));
            }
            timber.Sort();
            int logs = 0;
            foreach (var choice in timber)
            {
                if (logs == wanted || !Rules.Finite(choice.cost)) break;
                SiteRecord stem = Plants.Sites[choice.item];
                Point root = Plan.Site.Frame.ToWorld(stem.At);
                if (cells[stem.Cell].Clearing > 0 || !SkidTrail(root, yard, reserved, out Point[] path)) continue;
                Record(Feature.FallenTree, root, year, Cause.Timber, stem.Cell, stem.Radius,
                       0.18f, yard - root, stem.Subtype, Epoch.Plants, parent: choice.item + 1);
                Clear(root, root, 1.5f, 1);
                Stamp(root, root, year, 1.5f, 1);
                int cut = Sites.Count;
                for (int k = 1; k < path.Length; k++)
                {
                    Point a = path[k - 1], b = path[k];
                    Record(Feature.Trail, (a + b) * 0.5f, year, Cause.Timber, grove, a.Distance(b) * 0.5f,
                           0, b - a, 0, Epoch.Town, parent: cut);
                }
                Walk(path, year, SkidWidth, 0.4f);
                logs++;
            }
            return logs;
        }

        // A skid clears a worn strip, including the metre interpolation
        // corners that support the seed tree and its four neighbours.
        const float SkidWidth = 0.95f;
        const float RootMargin = 1 + 1.415f;
        const float RootSpace = SkidWidth + RootMargin;
        bool SkidTrail(Point root, Point yard, Point reserved, out Point[] path)
        {
            path = null;
            if (Segment(reserved, root, yard) >= RootSpace)
            {
                if (!Skid(root, yard)) return false;
                path = new[] { root, yard };
                return true;
            }
            // Try one turn on either side of the bole. Keep the same
            // distance budget, bank, contact and slope as a direct haul.
            Point along = (yard - root).Unit, best = default;
            float length = float.MaxValue;
            for (int side = -1; side <= 1; side += 2)
            for (int k = 0; k < 5; k++)
            {
                Point turn = reserved + along.Right * (side * (RootSpace + 0.5f * k)) + along * 1.5f;
                float run = root.Distance(turn) + turn.Distance(yard);
                if (run > 28 || run >= length || Segment(reserved, root, turn) < RootSpace ||
                    Segment(reserved, turn, yard) < RootSpace || !Skid(root, turn) || !Skid(turn, yard)) continue;
                best = turn;
                length = run;
            }
            if (length == float.MaxValue) return false;
            path = new[] { root, best, yard };
            return true;
        }

        bool Skid(Point root, Point yard)
        {
            int n = Math.Max(1, (int)MathF.Ceiling(root.Distance(yard) * 2));
            float y = Plan.Sample(root).Y;
            for (int k = 0; k <= n; k++)
            {
                Point p = root + (yard - root) * (k / (float)n);
                Surface s = Plan.Sample(p);
                if (s.Depth > 0 || MathF.Abs(y - s.Y) > 0.23f || !Free(p, 1) ||
                    Holding.Contains(Plan.Farm, p, 2) || Bridge.Contains(p, 1) ||
                    Plan.Port.Wheel.Distance(p) < 5 || Plan.Port.Beacon.Distance(p) < 4) return false;
                foreach (Plot home in Plan.Plots)
                    if (home.Walls.Contains(p, 1)) return false;
                y = s.Y;
            }
            return true;
        }
    }
}
