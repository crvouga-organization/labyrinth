using System;
using System.Globalization;
using System.IO;
using System.Text.Json;
using Labyrinth.Contracts;
using Labyrinth.World;

namespace Labyrinth.Checks
{
    // Separate explicit survey command. Never create a chart on a normal replay.
    public static class ShoreStudy
    {
        public static void Write(string directory, ulong seed)
        {
            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory, "survey.chart");
            byte[] bytes = Surveyor.Create(seed, null, default).Encode();
            Chart mounted = Surveyor.Read(bytes, seed);
            Program.Require(mounted.First.Seed == seed && mounted.Second.Seed == Rules.Successor(seed) &&
                bytes.AsSpan().SequenceEqual(mounted.Encode()), "Changed chart on mount");
            File.WriteAllBytes(path, bytes);
            var land = (SurveyedIsland)mounted.First;
            var landing = land.Port.Landing;
            var harbor = new Harbor(landing);
            float shallowest = float.PositiveInfinity;
            for (int t = 0; t <= Harbor.Journey; ++t)
            {
                Point center = harbor.Boat(t);
                foreach (int side in new[] { -1, 0, 1 })
                foreach (int end in new[] { -1, 0, 1 })
                {
                    Point q = center + new Point(side * Harbor.BoatHalfWidth, end * Harbor.BoatHalfLength);
                    shallowest = MathF.Min(shallowest, land.Sample(q).Depth);
                }
            }
            Console.WriteLine($"Survey {seed} paired with {mounted.Second.Seed}, {land.Plots.Count} plots, " +
                $"landing ({landing.X:F2}, {landing.Z:F2}), shallowest launch sample {shallowest:F2} m");
            File.WriteAllBytes(Path.Combine(directory, "survey.json"), JsonSerializer.SerializeToUtf8Bytes(new
            {
                schema = 1, seed = seed.ToString(CultureInfo.InvariantCulture),
                second = mounted.Second.Seed.ToString(CultureInfo.InvariantCulture),
                chart_sha256 = CrossingStudy.Digest(path), chart_bytes = bytes.Length,
                landing_x = landing.X, landing_z = landing.Z, bank_y = land.Sample(landing).Y,
                shallowest_launch_m = shallowest, sites = land.Offers, rejected = land.Rejections,
                plots = land.Plots.Count, trees = land.Trees.Count, walls = land.Walls.Count,
                first_country_m = land.CountryMetres, scale = land.Scale
            }));
            CrossingStudy.Export(directory, 0, land);
        }
    }
}
