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

            // Remove only the post-occupation decisions. The occupied ground,
            // roads, rock cuts and all the historical food addresses stay.
            var prior = new LayerMap<TownCell>(a.Town.Cells.ToArray(),
                a.Town.Sites.Where(s => s.Kind != Feature.Colony || s.Why != Cause.Shelter).ToArray());
            var town = (ISettlement)island;
            SettledIsland Mount(Occupation ground)
            {
                var plan = new Plan(island.Land, island.Region, island.Site, island.Offers,
                                    new List<string>(), ground)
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
                return new SettledIsland(plan);
            }

            var first = Mount(island.Ground);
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
                bool reclaimed = old.Water.End == TrailEnd.Dry && r.Water.End == TrailEnd.Resource;
                Require(r.Colony.Equals(old.Colony) && old.Food.End == r.Food.End &&
                        (old.Water.End == r.Water.End || reclaimed) &&
                        r.BedCount >= old.BedCount, $"Shelter displaced resources or neighbours at {i}");
                bool moved = reclaimed || !old.Food[0].At.Equals(r.Food[0].At) || old.BedCount != r.BedCount;
                for (int j = 0; j < old.BedCount && !moved; ++j)
                {
                    var left = old.Bed(j);
                    var right = r.Bed(j);
                    moved = !left[left.Count - 1].At.Equals(right[right.Count - 1].At);
                }
                if (!moved) continue;
                ++changed;
                if (reclaimed)
                {
                    Point centre = island.Frame.ToWorld(SurveyGrid.At(r.Colony.Water));
                    Require(island.Sample(centre).Depth == 0 && r.DrinkingAt is Point tip &&
                            r.DrinkingSource is Point pool &&
                            SurveyGrid.Index(island.Frame.ToGeographic(pool)) == r.Colony.Water &&
                            Waters.For(island).At(tip, 0, 0).Depth > .002f,
                            "A filled pond was replaced by a different pool");

                    // Lose only the small wet remains of this occupied
                    // square. Neither another source nor a dry sip counts.
                    var ground = new Occupation();
                    foreach (var tile in island.Ground.Tiles)
                        ground.Tiles.Add(tile.Key, (Change[])tile.Value.Clone());
                    for (int z = 0; z <= 1; ++z)
                    for (int x = 0; x <= 1; ++x)
                    {
                        int gx = (int)System.Math.Floor(centre.X) + x;
                        int gz = (int)System.Math.Floor(centre.Z) + z;
                        float depth = first.Sample(new Point(gx, gz)).Depth;
                        if (depth == 0) continue;
                        ref var corner = ref ground.Edit(gx, gz);
                        corner.WaterRise = checked((short)(corner.WaterRise - System.Math.Ceiling(100 * depth) - 1));
                    }
                    var dry = Mount(ground);
                    var failed = WildlifeRoutes.For(dry).Ranges[i];
                    Require(failed.Water.End == TrailEnd.Dry && !failed.DrinkingAt.HasValue &&
                            failed.Colony.Equals(old.Colony) && failed.Food.Length == old.Food.Length &&
                            !Shelter.Survey(dry, default).Any(h => h.Subtype == r.Colony.Species &&
                                a.Wildlife.Map.Sites[h.Parent - 1].At.Equals(r.Colony.Root)),
                            "Draining the remaining corner failed to remove its shelter");
                }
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
