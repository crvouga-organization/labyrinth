using System;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using Labyrinth.Contracts;
using Labyrinth.Persistence;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        static void CompareSurvey(IArchivedSurvey island, JsonElement expected)
        {
            ulong seed = island.Seed;
            int Count(string field) => expected.GetProperty(field).GetInt32();
            void Compare(string name, Action<BinaryWriter> append)
            {
                using var data = new MemoryStream();
                using var writer = new BinaryWriter(data);
                append(writer);
                string hash = Convert.ToHexStringLower(SHA256.HashData(data.GetBuffer().AsSpan(0, (int)data.Length)));
                Require(hash == expected.GetProperty(name).GetString(), $"Island {seed} differs from original {name}.");
            }
            void PointTo(BinaryWriter writer, Point p)
            {
                writer.Write(p.X);
                writer.Write(p.Z);
            }
            void BlockTo(BinaryWriter writer, Block b)
            {
                PointTo(writer, b.Center);
                PointTo(writer, b.Half);
                writer.Write(b.Top);
            }
            void Floats(string key, JsonElement values, float[] actual, int offset)
            {
                Require(values.GetArrayLength() == actual.Length + offset, "Bad sample size.");
                for (int i = 0; i < actual.Length; i++)
                {
                    float reference = values[i + offset].GetSingle();
                    Require(MathF.Abs(reference - actual[i]) <= 0.0001f,
                        $"Island {seed} {key} field {i} is {actual[i]}, expected {reference}.");
                }
            }

            var town = island.Port;
            var farm = island.Farm;
            var works = island.Works;
            var climate = island.Climate;
            var details = (ISettlement)island;
            Compare("settlement", w => w.Write(SettlementRecord.Encode(details)));
            foreach (var wheel in expected.GetProperty("wheel").EnumerateArray())
            {
                double t = wheel[0].GetDouble();
                var drive = details.Drive;
                Floats("wheel", wheel, new[] { (float)drive.Angle(t), (float)drive.Phase(t),
                    (float)drive.LiftPhase(t) }, 1);
            }
            Require(seed == Rules.ParseSeed(expected.GetProperty("seed").GetString()), "Wrong survey identity.");
            Require(island.Trees.Count == Count("stems") && island.Plots.Count == Count("plots") &&
                island.Walls.Count == Count("walls") && island.Road.Count == Count("road") &&
                farm.Farmer == Count("farmer") && island.Road[0].Equals(town.Landing) &&
                island.Plots[0].Use == Trade.Mill && island.Plots[1].Use == Trade.Inn &&
                island.Sample(town.Bridge.Center).Y < town.Bridge.Top, $"Island {seed} sites differ.");
            var trade = expected.GetProperty("trade");
            Require((byte)town.Supplier == trade[0].GetByte() && town.Stock == trade[1].GetByte() &&
                town.Price == trade[2].GetByte() && town.Abandoned == (trade[3].GetByte() != 0),
                $"Island {seed} ledger differs.");
            Floats("climate", expected.GetProperty("climate"), new[] { climate.RainMm, climate.Latitude,
                climate.DaylightHours, climate.Humidity, climate.HeatC }, 0);
            foreach (var sample in expected.GetProperty("samples").EnumerateArray())
            {
                var p = new Point(sample[0].GetSingle(), sample[1].GetSingle());
                var s = island.Sample(p);
                Floats(p.ToString(), sample, new[] { s.Y, s.Water, s.Moisture, s.Fertility,
                    s.Flood, s.Cover, s.Wear, s.Flow.X, s.Flow.Z }, 2);
            }
            Compare("geometry", writer =>
            {
                foreach (Point p in new[] {
                    island.Frame.Origin, island.Frame.North, town.Center, town.Landing, town.Beacon, town.Wheel,
                    town.Well, town.Market, town.Exit, town.Counter, town.Seller,
                    farm.Gate, farm.Near, farm.Crop, farm.Far, farm.Pasture, farm.Shelter, farm.Drink,
                    farm.Water, farm.Outward, works.Entrance.Center, works.Lock.Center, works.Shortcut.Center,
                    works.Pan, works.Ballast, works.Plate, works.Barrel, works.Fruit, works.Pen, works.Den,
                    works.Latch, works.Chest })
                    PointTo(writer, p);
                BlockTo(writer, town.Bridge);
                foreach (Plot p in island.Plots)
                {
                    BlockTo(writer, p.Walls);
                    PointTo(writer, p.Door);
                    writer.Write((byte)p.Use);
                }
                foreach (Block b in island.Walls) BlockTo(writer, b);
                foreach (Point p in island.Road) PointTo(writer, p);
            });
            Compare("trees", writer =>
            {
                foreach (Stem tree in island.Trees)
                {
                    PointTo(writer, tree.At);
                    writer.Write(tree.Height);
                    writer.Write(tree.Identity);
                }
            });
            int land = 0;
            Compare("natural", writer =>
            {
                for (int z = 0; z < SurveyField.Side; ++z)
                    for (int x = 0; x < SurveyField.Side; ++x)
                    {
                        float y = island.Field.OriginalVertex(x, z);
                        if (y > Harbor.Sea) ++land;
                        writer.Write(y);
                    }
            });
            Require(land == Count("land"), $"Island {seed} land area changed.");
            Compare("occupied", writer =>
            {
                for (int z = -576; z <= 576; z += 2)
                    for (int x = -576; x <= 576; x += 2)
                    {
                        if ((Math.Abs(x) <= 28 && z >= -38 && z <= 8) ||
                            (Math.Abs(x) <= 14 && z >= 8 && z <= 56)) continue;
                        writer.Write(island.Sample(new Point(x, z)).Y);
                    }
            });
        }

        static void CompareRelease(bool export)
        {
            using var doc = JsonDocument.Parse(File.ReadAllBytes("migration/reference/survey-v1.json"));
            var fixture = doc.RootElement;
            var rows = fixture.GetProperty("islands");
            Require(fixture.GetProperty("schema").GetInt32() == 1 && fixture.GetProperty("base").GetString() == Base &&
                rows.GetArrayLength() == LegacyIsland.Seeds.Count && LegacyIsland.Seeds.Count == 38,
                "Wrong survey fixture.");
            var index = ConvertSurveys(LegacyIsland.Seeds, LegacyIsland.Seeds[0], LegacyIsland.Load,
                (island, i) => CompareSurvey(island, rows[i]), export, "survey");
            CompareDraws(index, rows);
            Require(index.Next(7, 0) == 12, "Archived voyage draw has changed.");
            RejectArchive(() => LegacyIsland.Load(34));
            RejectArchive(() => index.Next(34, 0));
            Console.WriteLine($"Compared {index.Seeds.Count} original islands, all natural elevations, occupied coarse heights " +
                "outside the works, geometry, groves, trade, climate and 570 surface samples.");
        }

        static void CompareDraws(IslandIndex index, JsonElement rows)
        {
            var runs = new[] { 0UL, 1UL, ulong.MaxValue };
            for (int i = 0; i < rows.GetArrayLength(); i++)
            {
                var next = rows[i].GetProperty("next");
                ulong seed = index.Seeds[i];
                for (int j = 0; j < runs.Length; j++)
                    Require(index.Next(seed, runs[j]) == Rules.ParseSeed(next[j].GetString()),
                        $"Voyage draw differs at {seed}, run {runs[j]}.");
            }
        }
    }
}
