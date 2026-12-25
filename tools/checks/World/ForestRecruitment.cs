using System;
using Labyrinth.Contracts;
using Labyrinth.World;
using static Labyrinth.Checks.Program;
using static Labyrinth.Contracts.SurveyGrid;

namespace Labyrinth.Checks
{
    internal static partial class WorldSuite
    {
        // Inspect the population the player actually meets. The atlas alone
        // misses the younger generation between its widely spaced adults.
        static void CheckRecruitment(SurveyedIsland island)
        {
            var atlas = island.Atlas;
            var wood = Woods.For(island);
            var roots = new bool[Count];
            int kept = 0, recruits = 0, palms = 0, needles = 0;
            float far = 0;
            Require(atlas.RegionalFlora, "Fresh survey lost its recruitment rules");
            foreach (var trunk in wood.Trunks)
            {
                int i = Index(island.Frame.ToGeographic(trunk.At));
                var species = FieldGuide.Plant(trunk.Species);
                var bed = PlantHabitat.Measure(atlas.Land, atlas.Ruins, i);
                if (species.Form == GrowthForm.Palm) palms++;
                if (species.Form == GrowthForm.Conifer) needles++;
                if (trunk.Surveyed)
                {
                    Require(!roots[i] && atlas.Regrowth[i].Tree == trunk.Species && bed.Reproduces(species),
                        $"Replaced an inventoried {species.Name} on {island.Seed} at {i}");
                    roots[i] = true;
                    kept++;
                    continue;
                }

                bool under = (species.Support & Rooting.Litter) != 0 && species.Light.Max < 1;
                byte light = under ? atlas.Regrowth[i].Light : bed.Sun;
                Require(bed.Fits(species, light) && bed.Reproduces(species) && atlas.Town[i].Cultivation == 0,
                    $"Unsuitable {species.Name} on {island.Seed} at {i}, {bed.Temperature:F1}°C, {bed.Salt:P0} salt");
                float distance = float.PositiveInfinity;
                foreach (int j in wood.Around(trunk.At, species.Dispersal))
                {
                    ref readonly var donor = ref wood[j];
                    if (donor.Surveyed && donor.Species == trunk.Species)
                        distance = MathF.Min(distance, donor.At.Distance(trunk.At));
                }
                Require(distance <= species.Dispersal, $"No source for {species.Name} on {island.Seed} at {i}");
                far = MathF.Max(far, distance);
                var seat = island.Sample(trunk.At);
                Require(seat.Depth == 0 && seat.Wear == 0 && species.Elevation.Allows(seat.Y - Harbor.Sea),
                    $"Root left the dry, untrampled bank on {island.Seed} at {i}");
                recruits++;
            }
            Require(kept == island.Trees.Count, "Missing mature stems");
            Console.WriteLine($"Forest {island.Seed} {kept} retained, {recruits} recruits up to {far:F2} m from a parent, " +
                              $"{palms} palms, {needles} conifers");
        }
    }
}
