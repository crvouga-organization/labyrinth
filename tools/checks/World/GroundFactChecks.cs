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
            int beaches = 0, sandy = 0, hills = 0, dunes = 0, woods = 0, bare = 0;
            for (int cell = 0; cell < SurveyGrid.Count; cell++)
            {
                var geographic = SurveyGrid.At(cell);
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
                int cover = Math.Max((int)plants[cell].Litter, (int)(.85f * plants[cell].Canopy));
                Require(Math.Abs(facts.Litter - cover) <= 1, "the ground forgot the trees above it");
                if (cover > 120) woods++; else if (cover == 0) bare++;
            }
            Require(beaches > 0 && sandy == beaches && dunes == 0, $"sand on {sandy} of {beaches} beaches and {dunes} of {hills} hills");
            Console.WriteLine($"Ground facts: {beaches} cells of beach, {woods} under trees and {bare} without litter agree with the survey");
        }
    }
}
