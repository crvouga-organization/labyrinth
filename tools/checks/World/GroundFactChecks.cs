using System;
using Labyrinth.Art;
using Labyrinth.Contracts;
using Labyrinth.World;
using static Labyrinth.Checks.Program;

namespace Labyrinth.Checks
{
    internal static partial class WorldSuite
    {
        // What the ground shader is told must be what the survey found: sand on
        // the beaches, litter under the trees, and neither of them elsewhere.
        static void CheckGroundFacts(SurveyedIsland island)
        {
            var atlas = island.Atlas;
            var plants = atlas.Regrowth ?? atlas.Plants;
            var wood = Woods.For(island);
            int beaches = 0, sandy = 0, hills = 0, dunes = 0, woods = 0, bare = 0, swept = 0;
            for (int cell = 0; cell < SurveyGrid.Count; cell++)
            {
                // Inside the cell, so that a rounded corner cannot fall in the sea.
                if (cell % SurveyGrid.Side == SurveyGrid.Side - 1 || cell / SurveyGrid.Side == SurveyGrid.Side - 1) continue;
                var geographic = SurveyGrid.At(cell) + new Point(1.3f, .9f);
                if (!LandSurface.Sample(atlas.Land, geographic, out var bed)) continue;
                var at = island.Frame.ToWorld(geographic);
                float beach = bed.Area(Landform.Beach);
                bool wet = bed.Area(Landform.Lake | Landform.Pond | Landform.Marsh | Landform.Channel) > 0;
                var facts = new GroundFacts(island, at, Harbor.Sea + 9, 1);
                if (beach >= .99f) { beaches++; if (facts.Sand > 240) sandy++; }
                else if (beach == 0 && !wet) { hills++; if (facts.Sand > 0) dunes++; }
                // Only the reach of the waves can lay sand where none was surveyed.
                var low = new GroundFacts(island, at, Harbor.Sea, 1);
                Require(low.Sand >= facts.Sand && low.Moisture == facts.Moisture && low.Litter == facts.Litter,
                    "the tide changed more than the sand");
                // Recover the retained litter independently at each corner.
                // The known offset inside this cell gives the area weights.
                const float east = 1.3f / SurveyGrid.Step, north = .9f / SurveyGrid.Step;
                float before = 0, kept = 0;
                for (int n = 0; n < 4; n++)
                {
                    int corner = cell + n % 2 + n / 2 * SurveyGrid.Side;
                    float weight = (n % 2 == 0 ? 1 - east : east) * (n < 2 ? 1 - north : north);
                    var use = atlas.Town[corner];
                    int lost = atlas.RegionalFlora ? Math.Max(use.Traffic, Math.Max(use.Cultivation, use.Clearing)) : 0;
                    before += weight * plants[corner].Litter;
                    kept += weight * plants[corner].Litter * (255 - lost) / 255;
                }
                // A standing crown can add a new fall, even by a cleared lane.
                float crowns = wood.Canopy(at);
                Require(facts.Litter >= kept - 1, $"Lost undisturbed litter at {cell} on {island.Seed}");
                Require(crowns > 0 || facts.Litter <= kept + 1, $"Extra fallen leaves at {cell} on {island.Seed}");
                Require(crowns < .95f || facts.Litter > 200, "the ground forgot the trees above it");
                if (crowns >= .95f) woods++; else if (crowns <= 0 && before == 0) bare++;
                if (crowns == 0 && before - kept > 1) swept++;
            }
            Require(beaches > 0 && sandy == beaches && dunes == 0, $"sand on {sandy} of {beaches} beaches and {dunes} of {hills} hills");
            Console.WriteLine($"Ground facts: {beaches} cells of beach, {woods} under trees, {swept} swept and {bare} without litter agree with the survey");
        }
    }
}
