using System;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Threading;
using Labyrinth.Contracts;
using Labyrinth.Persistence;
using Labyrinth.World;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        static void CheckIndex(string path, ulong? filter, Action<IIsland> check) =>
            ReadPages(path, id => !filter.HasValue || id == filter.Value, (island, _) => check(island));

        static void ReadPages(string path, Func<ulong, bool> include, Action<IIsland, byte[]> check)
        {
            string directory = Path.GetDirectoryName(path);
            byte[] ReadBounded(string name, int limit)
            {
                using var file = File.OpenRead(name);
                if (file.Length < 1 || file.Length > limit)
                    throw new InvalidDataException($"Unexpected file size for {name}");
                byte[] data = new byte[(int)file.Length];
                file.ReadExactly(data);
                return data;
            }

            var bytes = ReadBounded(path, IslandIndex.Limit);
            string digest = Convert.ToHexStringLower(SHA256.HashData(bytes));
            if (Path.GetFileName(directory).Length == digest.Length)
                Require(Path.GetFileName(directory) == digest, "index digest");
            var index = IslandIndex.Read(bytes);
            foreach (ulong seed in index.Seeds)
            {
                if (!include(seed)) continue;
                string file = Path.Combine(directory, $"{seed}.island");
                int length = index.PageSize(seed);
                byte[] page;
                if (File.Exists(file))
                {
                    page = ReadBounded(file, length);
                }
                else
                {
                    var packed = ReadBounded(file + ".br", BrotliEncoder.GetMaxCompressedLength(length));
                    page = new byte[length];
                    using var decoder = new BrotliDecoder();
                    var state = decoder.Decompress(packed, page, out int read, out int written);
                    if (state != System.Buffers.OperationStatus.Done || read != packed.Length || written != length)
                        throw new InvalidDataException($"Damaged island {seed}");
                }
                check(index.Mount(page, seed), page);
            }
        }

        static void SettlementDays(string[] args)
        {
            bool profile = args[^1] == "--profile";
            if (profile) args = args[..^1];
            int visited = 0, failed = 0;
            void CheckDay(IIsland chart)
            {
                visited++;
                try
                {
                    if (profile) LifeProfile(chart);
                    else if (!WatchVillage(chart)) failed++;
                }
                catch (InvalidDataException e)
                {
                    Console.Error.WriteLine($"Island {chart.Seed} failed during day {visited}. {e.Message}");
                    failed++;
                }
            }

            if (args[0] == "--survey")
            {
                if ((args.Length != 2 && args.Length != 4) || args.Length == 4 && args[2] != "--pairs")
                    throw new ArgumentException("Use life --survey SEED [--pairs COUNT] [--profile]");
                ulong id = Rules.ParseSeed(args[1]);
                int pairs = args.Length == 4 ? int.Parse(args[3]) : 1;
                if (pairs <= 0) throw new ArgumentOutOfRangeException(nameof(pairs));
                for (int i = 0; i < pairs; i++)
                {
                    var charts = Surveyor.Create(id, null, CancellationToken.None);
                    var bytes = charts.Encode();
                    var read = Surveyor.Read(bytes, id);
                    Require(read.First.Seed == id && read.Second.Seed == Rules.Successor(id) &&
                            bytes.AsSpan().SequenceEqual(read.Encode()), "chart pair changed on reload");
                    CheckDay(read.First);
                    CheckDay(read.Second);
                    id = Rules.Successor(read.Second.Seed);
                }
            }
            else
            {
                if (args.Length != 2 && args.Length != 4 || args.Length == 4 && args[2] != "--seed")
                    throw new ArgumentException("Use life --index PATH [--seed SEED] [--profile]");
                string path = Path.GetFullPath(args[1]);
                if (Directory.Exists(path)) path = Path.Combine(path, "islands.index");
                ulong? filter = args.Length == 4 ? Rules.ParseSeed(args[3]) : null;
                CheckIndex(path, filter, CheckDay);
            }
            Console.WriteLine($"{(profile ? "Profiled islands" : "Island days watched")} {visited}. {failed} failed.");
            Require(visited > 0 && failed == 0, "incomplete village days");
        }
    }
}
