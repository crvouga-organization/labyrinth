using System;
using Labyrinth.Art;
using Labyrinth.Contracts;
using Labyrinth.World;
using static Labyrinth.Checks.Program;

namespace Labyrinth.Checks
{
    internal static partial class WorldSuite
    {
        // The fitter and movement read just the two levels. Probe both
        // triangles where occupation crosses a tile edge or ends altogether.
        static void CheckGroundLevels(SurveyedIsland island)
        {
            void Match(Point p)
            {
                Surface surface = island.Sample(p);
                float bed = ((IIslandLevels)island).Elevation(p, out float water);
                Require(BitConverter.SingleToInt32Bits(bed) == BitConverter.SingleToInt32Bits(surface.Y) &&
                        BitConverter.SingleToInt32Bits(water) == BitConverter.SingleToInt32Bits(surface.Water),
                        "Ground levels disagree with the full survey");
            }

            foreach (int key in island.Ground.Tiles.Keys)
            {
                int x = ((key & 255) - 128) * Occupation.Edge, z = ((key >> 8) - 128) * Occupation.Edge;
                for (int i = -1; i < Occupation.Edge; ++i)
                {
                    Match(new Point(x - .25f, z + i + .125f));
                    Match(new Point(x + i + .125f, z - .25f));
                    Match(new Point(x + Occupation.Edge - .75f, z + i + .875f));
                    Match(new Point(x + i + .875f, z + Occupation.Edge - .75f));
                }
            }
            Match(new Point(1801, -1801));

            // Four tiles meet at the origin. The diagonal takes half of
            // each opposite corner. Replace an entire tile as when fitting
            // water, then abandon a trial grade and check the old neighbour.
            var grade = new Occupation();
            grade.Edit(-1, -1).Rise = 50;
            grade.Edit(0, 0).Rise = 150;
            int origin = Occupation.Key(0, 0);
            void Crossing(float rise, float waterRise)
            {
                float y = 0, level = 0;
                grade.Grade(new Point(-.5f, -.5f), ref y, ref level, true, out _, out _);
                Require(y == rise && level == waterRise, "Stale grade across a tile corner");
                float fixedY = 0;
                grade.Grade(new Point(-1, -1), ref fixedY, ref level, true, out _, out _);
                Require(fixedY == .5f, "Replacing a tile moved the opposite bank");
            }
            Crossing(1, 0);
            var next = new Change[Occupation.TileArea];
            next[0] = new Change { Rise = -50, WaterRise = 100 };
            grade.SetTile(origin, next);
            Crossing(0, .5f);
            grade.RemoveTile(origin);
            Crossing(.25f, 0);
            grade.Edit(0, 0).Rise = 50;
            Crossing(.5f, 0);
        }

        // What the ground shader is told must be what the survey found: sand on
        // the beaches, litter under the trees, and neither of them elsewhere.
        static void CheckGroundFacts(SurveyedIsland island)
        {
            CheckGroundLevels(island);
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
