using System;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using Labyrinth.Contracts;
using Labyrinth.World;
using static Labyrinth.Checks.Program;

namespace Labyrinth.Checks
{
    internal static partial class WorldSuite
    {
        static void Epochs(string[] args)
        {
            int first = Array.IndexOf(args, "--seed"), count = Array.IndexOf(args, "--count");
            ulong seed = first < 0 ? 0 : Rules.ParseSeed(args[first + 1]);
            int total = count < 0 ? 1 : int.Parse(args[count + 1]);
            Require(total >= 1 && total <= 10000, "Invalid survey count");
            for (int n = 0; n < total; n++, seed = Rules.Successor(seed))
            {
                var clock = Stopwatch.StartNew();
                var island = Chronology.Survey(seed, args.Contains("--verbose") ? Console.WriteLine : null,
                                                CancellationToken.None);
                clock.Stop();
                IslandAtlas atlas = island.Atlas;
                Require(atlas != null && atlas.Land.Cells.Count == Terrain.Length, "Missing survey");
                for (int i = 0; i < Terrain.Length; i++)
                {
                    Point p = SurveyGrid.At(i);
                    Require(SurveyGrid.Index(p) == i && p.Equals(Terrain.At(i)), "Survey frame changed");
                    Require(atlas.Land[i].BedCm == island.Land.Cells[i].Bed, "Earthwork replaced bedrock");
                    if (p.X < SurveyGrid.Span && p.Z < SurveyGrid.Span)
                    {
                        int chunk = SurveyGrid.Owner(p);
                        Point d = p - SurveyGrid.Corner(chunk);
                        Require(chunk >= 0 && d.X >= 0 && d.Z >= 0 &&
                                d.X < SurveyGrid.Chunk && d.Z < SurveyGrid.Chunk, "Cell outside its owner");
                    }
                }
                CheckLand(island);
                CheckPlants(island);
                CheckAnimals(island);
                CheckAncients(island);
                CheckRuins(island);
                CheckTown(island);
                Console.WriteLine($"Epochs {seed} {clock.ElapsedMilliseconds}ms {island.Rejections.Count} rejections " +
                    $"{island.Walls.Count} walls, {island.Plots.Count} plots, {atlas.Wildlife.Homes.Count} homes");
            }
        }

        static partial void CheckLand(SurveyedIsland island);
        static partial void CheckPlants(SurveyedIsland island);
        static partial void CheckAnimals(SurveyedIsland island);
        static partial void CheckAncients(SurveyedIsland island);
        static partial void CheckRuins(SurveyedIsland island);
        static partial void CheckTown(SurveyedIsland island);
    }
}
