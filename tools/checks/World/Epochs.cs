using System;
using System.Diagnostics;
using System.IO;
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
            CheckWaterDelta();
            CheckSpecies();
            CheckGridEdges();
            CheckRouteFrontier();
            CheckBankSections();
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
                if (args.Contains("--coast")) DistrictChecks.Coast(island);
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
                CheckQuay(island);
                CheckShoreFittings(island);
                CheckBridgeRails(island);
                CheckGroundFacts(island);
                CheckOutcrops(island);
                CheckCaveRecovery(island);
                CheckPlants(island);
                if (args.Contains("--canopy")) CheckCanopy(island);
                if (args.Contains("--meadow")) CheckMeadow(island);
                CheckAnimals(island);
                CheckAncients(island);
                CheckRuins(island);
                if (args.Contains("--stone-art")) CheckStoneArt(island);
                CheckTown(island);
                CheckWell(island);
                CheckDrive(island);
                CheckInteriors(island);
                if (args.Contains("--farm-art")) CheckFarmArt(island);
                if (args.Contains("--day"))
                    Require(WatchVillage(island, replayAfternoon: true), $"Village day failed on {seed}");
                if (args.Contains("--guardians")) CheckGuardians(island);
                if (args.Contains("--market"))
                {
                    CheckBoatExchange(island);
                    CheckMarket(island);
                }
                if (args.Contains("--archive")) CheckLayeredChart(island, args, n == 0);
                Console.WriteLine($"Epochs {seed} {clock.ElapsedMilliseconds}ms {island.Rejections.Count} rejections " +
                    $"{island.Walls.Count} walls, {island.Plots.Count} plots, {atlas.Wildlife.Homes.Count} homes");
            }
        }

        static void CheckLayeredChart(SurveyedIsland first, string[] args, bool damage)
        {
            var second = Chronology.Survey(Rules.Successor(first.Seed), null, CancellationToken.None);
            var original = new Chart(first, second);
            byte[] bytes = original.Encode();
            var guest = Surveyor.Read(bytes, first.Seed);
            var a = (SurveyedIsland)guest.First;
            var b = (SurveyedIsland)guest.Second;
            Require(a.Atlas != null && b.Atlas != null &&
                    ChartCodec.Encode(a, b).SequenceEqual(bytes), "A mounted survey lost layer data");
            CheckBankCopy(first, a);
            CheckBankCopy(second, b);
            if (damage) Damage(original);
            int save = Array.IndexOf(args, "--export");
            if (save >= 0)
            {
                string dir = Directory.CreateDirectory(args[save + 1]).FullName;
                string file = Path.Combine(dir, FormattableString.Invariant($"{first.Seed}.chart"));
                File.WriteAllBytes(file, bytes);
            }
            Console.WriteLine($"Both atlas banks round-tripped in {bytes.Length} bytes");
        }

        static void CheckWaterDelta()
        {
            // A later impoundment straddles the geographic origin. Inverse
            // samples on either side of a 16 m tile boundary must agree.
            var change = new Occupation();
            var natural = new Surface(3, 2, .75f, .4f, .1f, .5f, 0, default);
            change.Edit(-1, 0).WaterRise = 150;
            change.Edit(0, 0).WaterRise = 200;
            Point at = new Point(-.5f, 0);
            var here = change.Apply(natural, at);
            var far = change.Apply(natural, new Point(1, 0));
            Require(here.Y == natural.Y && here.Water == 3.75f && here.Depth == .75f &&
                    change.Apply(natural, at, true).Water == here.Water && far.Water == natural.Water,
                    "Flood changed the bed, disagreed with support or escaped its basin");
        }

        static void CheckGridEdges()
        {
            // Adjacent floats on opposite sides of a half-centimetre boundary.
            float bank = -594.5849609375f;
            Require(new Point(bank, MathF.BitDecrement(bank)).ToString() == "(-594.58, -594.59)" &&
                    new Point(-1.125f, 1.375f).ToString() == "(-1.12, 1.38)" &&
                    new Point(-.001f, 0).ToString() == "(0.00, 0.00)",
                    "Rejected landing coordinates changed at a centimetre boundary");
            for (int i = 0; i <= SurveyGrid.Chunks; i++)
            for (int j = 0; j < SurveyGrid.Chunks; j++)
            {
                float edge = i * SurveyGrid.Chunk - SurveyGrid.Span;
                float middle = j * SurveyGrid.Chunk - SurveyGrid.Span + 1;
                for (int k = -1; k <= 1; k++)
                {
                    float n = k < 0 ? MathF.BitDecrement(edge) : k > 0 ? MathF.BitIncrement(edge) : edge;
                    int ix = k < 0 ? i - 1 : i;
                    bool inside = ix >= 0 && ix < SurveyGrid.Chunks;
                    Require(SurveyGrid.Owner(new Point(n, middle)) == (inside ? j * SurveyGrid.Chunks + ix : -1) &&
                            SurveyGrid.Owner(new Point(middle, n)) == (inside ? ix * SurveyGrid.Chunks + j : -1),
                            "Incorrect chunk ownership at " + n);
                }
            }
        }

        static partial void CheckStoneArt(SurveyedIsland island);
        static partial void CheckOutcrops(SurveyedIsland island);
        static partial void CheckInteriors(SurveyedIsland island);
        static partial void CheckBoatExchange(SurveyedIsland island);
        static partial void CheckFarmArt(SurveyedIsland island);
        static partial void CheckWell(SurveyedIsland island);
        static partial void CheckDrive(SurveyedIsland island);
        static partial void CheckRouteFrontier();
        static partial void CheckGuardians(SurveyedIsland island);
        static partial void CheckMarket(SurveyedIsland island);
        static partial void CheckLand(SurveyedIsland island);
        static partial void CheckPlants(SurveyedIsland island);
        static partial void CheckCanopy(SurveyedIsland island);
        static partial void CheckMeadow(SurveyedIsland island);
        static partial void CheckAnimals(SurveyedIsland island);
        static partial void CheckAncients(SurveyedIsland island);
        static partial void CheckRuins(SurveyedIsland island);
        static partial void CheckTown(SurveyedIsland island);
    }
}
