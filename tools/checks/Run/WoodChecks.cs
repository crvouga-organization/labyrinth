using System.Linq;
using Labyrinth.Contracts;
using Labyrinth.World;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // The climate decides which tree stands on a root and nothing else.
        // A run finds every bole where the island has it and as thick, so a
        // way that was open stays open. No palm stands in the cold, and
        // under frost there is no broad leaf at all.
        static void CheckClimate(Chart chart)
        {
            foreach (var island in new[] { chart.First, chart.Second })
            {
                var land = ((ILayeredIsland)island).Atlas.Land;
                uint frost = 0;
                while (!RunPlan.For(island, frost).Card.Cold) frost += 2;
                var whole = Woods.For(island).Trunks.ToDictionary(t => (t.At.X, t.At.Z));
                foreach (uint run in new[] { 0u, frost }.Distinct())
                {
                    var plan = RunPlan.For(island, run);
                    string at = $"seed {island.Seed} ({plan.Card.Name})";
                    foreach (var t in plan.Woods.Trunks)
                    {
                        Require(whole.TryGetValue((t.At.X, t.At.Z), out var old) && old.Radius == t.Radius && old.Young == t.Young,
                            $"{at} moved or thickened the tree at {t.At}");
                        // The survey knows trees of up to 32 m, and Standing lets them
                        // grow by 1.28. The others keep to what their kind can reach.
                        // In the wind of the shore a dwarf pine may stay at the height of a knee.
                        Require(t.Height > .2f && t.Height < (t.Surveyed ? 41 : 28) && t.Crown > .1f && t.Crown <= Woods.Widest, $"{at} grew a {t.Kind} of {t.Height:F1} m at {t.At}");
                        Require(!plan.Card.Cold || t.Kind is Timber.Pine or Timber.Fir or Timber.Snag || FieldGuide.Plant(t.Species).Name == "Knee pine",
                            $"{at} has a {t.Kind} in the snow at {t.At}");
                        int cell = SurveyGrid.Index(island.Frame.ToGeographic(t.At));
                        Require(t.Kind != Timber.Palm || cell < 0 || land[cell].Temperature10 >= 190, $"{at} has a palm in the cold at {t.At}");
                    }
                }
            }
        }
    }
}
