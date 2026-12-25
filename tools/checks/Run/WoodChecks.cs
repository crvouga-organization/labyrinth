using System;
using System.Linq;
using Labyrinth.Contracts;
using Labyrinth.World;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // The return voyage may find different clearings. It must recognise
        // the same species and the same bole in every surviving crown.
        static void CheckClimate(Chart chart)
        {
            foreach (var island in new[] { chart.First, chart.Second })
            {
                var atlas = ((ILayeredIsland)island).Atlas;
                var whole = Woods.For(island).Trunks.ToDictionary(t => (t.At.X, t.At.Z));
                // Consecutive landfalls on this same bank. A tropical
                // island need never draw a wintry theme.
                foreach (uint run in new[] { 0u, 2u })
                {
                    var plan = RunPlan.For(island, run);
                    string at = $"seed {island.Seed} ({plan.Card.Name})";
                    // Hold every clearing fixed and change only the frost.
                    var other = Woods.Cleared(island, plan, !plan.Card.Cold);
                    Require(other.Count == plan.Woods.Count, $"{at} changed the clearings in a cold spell");
                    for (int i = 0; i < plan.Woods.Count; ++i)
                    {
                        ref readonly var t = ref plan.Woods[i];
                        ref readonly var changed = ref other[i];
                        Require(whole.TryGetValue((t.At.X, t.At.Z), out var old) && old.Radius == t.Radius && old.Young == t.Young,
                            $"{at} moved or thickened the tree at {t.At}");
                        Require(t.At.Equals(changed.At) && t.Radius == changed.Radius,
                            $"{at} lost the same passage during frost at {t.At}");
                        // The survey knows trees of up to 32 m, and Standing lets them
                        // grow by 1.28. The others keep to what their kind can reach.
                        // Wind and flocks press some to a shrub.
                        Require(t.Height > 0 && t.Height < (t.Surveyed ? 41 : 28) && t.Crown > 0 && t.Crown <= Woods.Widest, $"{at} grew a {t.Kind} of {t.Height:F1} m at {t.At}");
                        if (atlas.RegionalFlora)
                            Require(old.Species == t.Species && old.Kind == t.Kind && old.Height == t.Height && old.Crown == t.Crown &&
                                    changed.Species == t.Species && changed.Kind == t.Kind && changed.Height == t.Height && changed.Crown == t.Crown,
                                $"{at} changed the standing tree at {t.At} between voyages");
                        else
                        {
                            var frozen = plan.Card.Cold ? t : changed;
                            Require(frozen.Kind is Timber.Pine or Timber.Fir or Timber.Snag || FieldGuide.Plant(frozen.Species).Name == "Knee pine",
                                $"{at} has a {frozen.Kind} in the snow at {frozen.At}");
                        }
                        int cell = SurveyGrid.Index(island.Frame.ToGeographic(t.At));
                        Require(t.Kind != Timber.Palm || cell < 0 || atlas.Land[cell].Temperature10 >= 190, $"{at} has a palm in the cold at {t.At}");
                    }
                }
            }
        }

        // Nobody steps out of a door into a tree. Names every stem of the
        // island that a run has to fell for that.
        static void CheckDoors(IIsland island)
        {
            var plan = RunPlan.For(island);
            Require(plan != null, $"seed {island.Seed} has no run to walk");
            int doors = 0, felled = 0;
            float nearest = float.MaxValue;
            foreach (var (sill, outward) in Woods.Doors(island))
            {
                Point step = sill + outward * Woods.DoorStep;
                doors++;
                foreach (var t in Woods.For(island).Trunks)
                {
                    if (!Woods.Reaches(t, sill, step, Woods.DoorRoom)) continue;
                    felled++;
                    Console.WriteLine($"  seed {island.Seed}: {(t.Surveyed ? "surveyed" : "grown")} {t.Kind} of {t.Height:F0} m, {200 * t.Radius:F0} cm thick, {(t.At - sill).Dot(outward) - t.Radius:F1} m before the door at {sill}");
                }
                foreach (var t in plan.Woods.Trunks)
                {
                    Require(!Woods.Reaches(t, sill, step, Woods.DoorRoom), $"seed {island.Seed}: a {t.Kind} stands in the door at {sill}");
                    nearest = MathF.Min(nearest, t.At.Distance(sill) - t.Radius);
                }
            }
            Console.WriteLine($"Seed {island.Seed}: {doors} doors, {felled} trees felled before them, the nearest left stands {nearest:F1} m from a sill");
        }
    }
}
