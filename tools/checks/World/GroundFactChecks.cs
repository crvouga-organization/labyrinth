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
            int beaches = 0, sandy = 0, hills = 0, dunes = 0, woods = 0, bare = 0;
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
                int least = 255, most = 0;
                foreach (int corner in new[] { cell, cell + 1, cell + SurveyGrid.Side, cell + SurveyGrid.Side + 1 })
                {
                    int fallen = plants[corner].Litter;
                    least = Math.Min(least, fallen); most = Math.Max(most, fallen);
                }
                // The survey's own litter stays; only a crown overhead may add to it.
                float crowns = wood.Canopy(at);
                Require(facts.Litter >= least - 1, "the ground forgot the leaves the survey laid");
                Require(crowns > 0 || facts.Litter <= most + 1, "leaves lie where no crown dropped them");
                Require(crowns < .95f || facts.Litter > 200, "the ground forgot the trees above it");
                if (crowns >= .95f) woods++; else if (crowns <= 0 && most == 0) bare++;
            }
            Require(beaches > 0 && sandy == beaches && dunes == 0, $"sand on {sandy} of {beaches} beaches and {dunes} of {hills} hills");
            Console.WriteLine($"Ground facts: {beaches} cells of beach, {woods} under trees and {bare} without litter agree with the survey");
        }
    }
}
