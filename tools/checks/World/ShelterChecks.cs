using System.Collections.Generic;
using System.Linq;
using Labyrinth.Contracts;
using Labyrinth.World;
using static Labyrinth.Checks.Program;

namespace Labyrinth.Checks
{
    internal static partial class WorldSuite
    {
        static void CheckShelters(SurveyedIsland island)
        {
            var a = island.Atlas;
            var homes = a.Town.Sites.Where(s => s.Kind == Feature.Colony && s.Why == Cause.Shelter).ToArray();
            if (homes.Length == 0) return;

            // Remove only the post-occupation decisions. The altered hull,
            // roads, rock cuts and all the historical food addresses stay.
            var prior = new LayerMap<TownCell>(a.Town.Cells.ToArray(),
                a.Town.Sites.Where(s => s.Kind != Feature.Colony || s.Why != Cause.Shelter).ToArray());
            var town = (ISettlement)island;
            var plan = new Plan(island.Land, island.Region, island.Site, island.Offers,
                                new List<string>(), island.Ground)
            {
                Port = island.Port, Works = island.Works, Farm = island.Farm,
                Drive = town.Drive, Attendant = town.Attendant, FarmTrailhead = town.FarmTrailhead,
                Atlas = new IslandAtlas(a.Land, a.Plants, a.Animals, a.Ancients, a.Ruins, a.Regrowth, a.Wildlife,
                                        prior, a.JointedRock, a.BeddedRock, a.RegionalFlora, a.StandHistory)
            };
            plan.Plots.AddRange(island.Plots);
            plan.Walls.AddRange(island.Walls);
            plan.Road.AddRange(island.Road);
            plan.Trees.AddRange(island.Trees);
            plan.History.AddRange(island.History);
            plan.Homes.AddRange(town.Homes);
            plan.Grazing.AddRange(town.Grazing);
            plan.ToCounter.AddRange(town.ToCounter);
            var first = new SettledIsland(plan);
            var before = WildlifeRoutes.For(first).Ranges;
            var after = WildlifeRoutes.For(island).Ranges;
            Require(before.Count == after.Count && Shelter.Survey(first, default).SequenceEqual(homes),
                    "Occupation did not reproduce the same shelters");
            var disturbed = new WildlifeRoutes.ShelterFit(first, default);
            var restored = new WildlifeRoutes.ShelterFit(island, default);
            int changed = 0;
            for (int i = 0; i < after.Count; ++i)
            {
                var r = after[i];
                var old = before[i];
                Require(r.Colony.Equals(old.Colony) && old.Food.End == r.Food.End && old.Water.End == r.Water.End &&
                        r.BedCount >= old.BedCount, $"Shelter displaced resources or neighbours at {i}");
                bool moved = !old.Food[0].At.Equals(r.Food[0].At) || old.BedCount != r.BedCount;
                for (int j = 0; j < old.BedCount && !moved; ++j)
                {
                    var left = old.Bed(j);
                    var right = r.Bed(j);
                    moved = !left[left.Count - 1].At.Equals(right[right.Count - 1].At);
                }
                if (!moved) continue;
                ++changed;
                var home = homes.Single(h => a.Wildlife.Map.Sites[h.Parent - 1].At.Equals(r.Colony.Root) &&
                                             h.Subtype == r.Colony.Species);
                Require(disturbed.Exposed(i) && !restored.Exposed(i) && r.BedCount == r.Colony.Population &&
                        r.Food.End == TrailEnd.Resource && r.Water.End == TrailEnd.Resource &&
                        r.Food[0].At.Distance(island.Frame.ToWorld(home.At)) < .001f &&
                        r.Water[0].At.Equals(r.Food[0].At), $"Unjustified or incomplete shelter for {i}");
            }
            Require(changed == homes.Length, "The shelter ledger contains an unused address");
        }
    }
}
