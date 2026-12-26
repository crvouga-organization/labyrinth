using System.Collections.Generic;
using System.Threading;
using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.World
{
    // Occupation is later than the food web. Leave enough space for
    // the entire group to bed down, including in the middle of a day
    // when residents are using their doors and lanes.
    internal static class Shelter
    {
        internal static List<SiteRecord> Survey(IIsland island, CancellationToken token)
        {
            var sites = new List<SiteRecord>();
            var atlas = ((ILayeredIsland)island).Atlas;
            if (!atlas.StandHistory) return sites;
            var routes = WildlifeRoutes.For(island, token).Ranges;
            WildlifeRoutes.ShelterFit fit = null;
            foreach (var range in routes)
            {
                token.ThrowIfCancellationRequested();
                var c = range.Colony;
                var s = range.Species;
                if (range.BedCount == 0 || c.Home != Refuge.Lair || s.Form == Creature.Cat ||
                    range.Food.End != TrailEnd.Resource || range.Water.End is not (TrailEnd.Resource or TrailEnd.Dry)) continue;
                fit ??= new WildlifeRoutes.ShelterFit(island, token);
                if (!fit.Exposed(range.Index)) continue;
                var old = island.Frame.ToGeographic(range.Food[0].At);
                if (!WildlifeRoutes.LostShelter(atlas, SurveyGrid.Index(old)) && Take(old)) continue;

                // The historical entrance and both intact resource addresses
                // bound this search. Try the nearer, better sheltered sites
                // first. A failed search leaves the original journey intact.
                int tries = 0;
                foreach (var option in Candidates(atlas, range, old))
                {
                    token.ThrowIfCancellationRequested();
                    if (Take(SurveyGrid.At(option.Cell)) || ++tries == 16) break;
                }

                bool Take(Point at)
                {
                    if (!fit.Try(range.Index, at, out float room)) return false;
                    var records = atlas.Wildlife.Map.Sites;
                    int parent = 0;
                    for (int i = 0; i < records.Count; ++i)
                    {
                        var site = records[i];
                        if (site.Kind != Feature.Colony || site.Subtype != c.Species || !site.At.Equals(c.Root)) continue;
                        parent = i + 1;
                        break;
                    }
                    if (parent == 0) throw new System.InvalidOperationException("Lost animal colony");
                    sites.Add(new SiteRecord {
                        Kind = Feature.Colony, Subtype = c.Species, Why = Cause.Shelter, At = at,
                        Y = island.Sample(island.Frame.ToWorld(at)).Y, Direction = range.Site.Direction,
                        Radius = room, Height = s.Length, Source = c.Cell, Parent = parent,
                        From = Epoch.Animals, Year = TownSurvey.Present
                    });
                    return true;
                }
            }
            return sites;
        }

        static List<(float Cost, int Cell)> Candidates(IslandAtlas atlas, WildRange range, Point prior)
        {
            var c = range.Colony;
            var s = range.Species;
            float spread = range.BedRadius;
            float near = Max(4 * SurveyGrid.Step, c.Root.Distance(prior) + 2 * SurveyGrid.Step);
            float radius = Min(Min(s.Radius, s.WaterRange), Max(near, 8 * spread));
            int rings = (int)Ceiling(radius / SurveyGrid.Step);
            var candidates = new List<(float Cost, int Cell)>();
            Point food = SurveyGrid.At(c.Food), water = SurveyGrid.At(c.Water);
            int historic = atlas.Regrowth[c.Cell].Cover;
            for (int z = -rings; z <= rings; ++z)
            for (int x = -rings; x <= rings; ++x)
            {
                int j = SurveyGrid.Index(c.Root + new Point(x, z) * SurveyGrid.Step);
                if (WildlifeRoutes.LostShelter(atlas, j) || atlas.Land[j].Depth > 0) continue;
                Point p = SurveyGrid.At(j);
                float distance = c.Root.Distance(p);
                if (distance > radius || p.Distance(food) > s.Radius || p.Distance(water) > s.WaterRange) continue;
                int cover = PlantSupport.Remaining(atlas.Regrowth[j].Cover, atlas.Town[j]);
                if (cover * 2 < historic) continue;

                // A single retained bush in a logged clearing offers
                // less cover than a continuous stand of the same species.
                float shelter = 0;
                for (int dz = -1; dz <= 1; ++dz)
                for (int dx = -1; dx <= 1; ++dx)
                {
                    int k = SurveyGrid.Index(p + new Point(dx, dz) * SurveyGrid.Step);
                    if (WildlifeRoutes.LostShelter(atlas, k) || atlas.Land[k].Depth > 0) continue;
                    shelter += PlantSupport.Remaining(atlas.Regrowth[k].Cover, atlas.Town[k]) / 255f;
                }
                float cost = distance / radius + p.Distance(food) / s.Radius + p.Distance(water) / s.WaterRange
                             - cover / 255f - shelter / 9;
                candidates.Add((cost, j));
            }
            candidates.Sort();
            return candidates;
        }
    }
}
