using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using Labyrinth.Contracts;
using Labyrinth.Persistence;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        public static void LegacyChecks(string[] args)
        {
            int i = 1;
            bool export = i < args.Length && args[i] == "--export";
            if (export) ++i;
            if (i == args.Length)
            {
                CompareRelease(export);
                return;
            }
            if (args[i++] != "--room" || (args.Length - i != 1 && args.Length - i != 3))
                throw new ArgumentException("legacy [--export] [--room path [verifiedSeed verifiedSha256]]");
            string path = args[i++];
            if (new FileInfo(path).Length > Rules.ChartLimit) throw new InvalidDataException("Room exceeds limit.");
            byte[] raw = File.ReadAllBytes(path);
            ulong seed;
            string expected;
            bool pinned = i == args.Length;
            string proof = "room";
            if (pinned)
            {
                using var doc = JsonDocument.Parse(File.ReadAllBytes("migration/reference/chart-v1.json"));
                var fixture = doc.RootElement;
                using var boundary = JsonDocument.Parse(File.ReadAllBytes("migration/reference/wrap-v1.json"));
                if (Convert.ToHexStringLower(SHA256.HashData(raw)) == boundary.RootElement.GetProperty("sha256").GetString())
                {
                    fixture = boundary.RootElement;
                    proof = "wrap-room";
                }
                Require(fixture.GetProperty("schema").GetInt32() == 1 && fixture.GetProperty("base").GetString() == Base,
                    "Wrong room fixture version.");
                seed = Rules.ParseSeed(fixture.GetProperty("seed").GetString());
                expected = fixture.GetProperty("sha256").GetString();
            }
            else
            {
                seed = Rules.ParseSeed(args[i++]);
                expected = args[i];
            }
            var source = Banks.Source.Pair(raw, seed, expected);
            ulong next = Rules.Successor(seed);
            RejectArchive(() => Banks.Source.Pair(raw, next, expected));
            raw[^1] ^= 1;
            RejectArchive(() => Banks.Source.Pair(raw, seed, expected));
            raw[^1] ^= 1;
            using var observation = pinned ?
                JsonDocument.Parse(File.ReadAllBytes($"migration/reference/{proof}-v1.json")) : null;
            JsonElement rows = default;
            if (pinned)
            {
                var fixture = observation.RootElement;
                rows = fixture.GetProperty("islands");
                Require(fixture.GetProperty("schema").GetInt32() == 1 &&
                    fixture.GetProperty("base").GetString() == Base &&
                    fixture.GetProperty("source_sha256").GetString() == expected && rows.GetArrayLength() == 2,
                    "Wrong room observations.");
            }
            var index = ConvertSurveys(source.Seeds, source.First, id => LegacyIsland.Load(source, id),
                (page, row) =>
                {
                    Require(page.SourceSha256 == expected, "Lost room provenance.");
                    if (pinned) CompareSurvey(page, rows[row]);
                }, export, pinned ? proof : null);
            if (pinned)
            {
                CompareDraws(index, rows);
                Console.WriteLine("Both pages match the original room surveys and all 30 surface samples.");
            }
            Require(index.Next(seed, 0) == next && index.Next(next, 1) == seed, "Incorrect room succession.");
            Require(Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path))) == expected,
                "Source chart changed during import.");
            Console.WriteLine($"Mounted verified original room {seed} and {next}, source preserved.");
        }

        static void RejectArchive(Action action)
        {
            try { action(); }
            catch (InvalidDataException) { return; }
            throw new Exception("Accepted an invalid archive.");
        }

        static void DamageChecks(byte[] page, ulong seed, IslandIndex index, byte[] catalog)
        {
            RejectArchive(() => IslandArchive.Read(page, Rules.Successor(seed)));
            RejectArchive(() => IslandArchive.Read(page[..^1], seed));
            RejectArchive(() => IslandArchive.Read(new byte[IslandArchive.PageLimit + 1], seed));
            RejectArchive(() => index.Mount(page, index.Seeds[1]));
            RejectArchive(() => IslandIndex.Read(catalog[..^1]));
            var bad = (byte[])page.Clone();
            bad[bad.Length / 2] ^= 1;
            RejectArchive(() => IslandArchive.Read(bad, seed));
            RejectArchive(() => index.Mount(bad, seed));

            // Bypass the envelope check to exercise bounded structural decoding.
            static void Seal(byte[] bytes) =>
                SHA256.HashData(bytes.AsSpan(0, bytes.Length - 32)).CopyTo(bytes.AsSpan(bytes.Length - 32));
            void InvalidWord(int offset, int bits)
            {
                Array.Copy(page, bad, page.Length);
                BinaryPrimitives.WriteInt32LittleEndian(bad.AsSpan(offset), bits);
                Seal(bad);
                RejectArchive(() => IslandArchive.Read(bad, seed));
            }
            InvalidWord(0, 0);                // schema
            InvalidWord(16, 0);               // source revision
            InvalidWord(52, 0x7fc00000);      // nonfinite frame
            InvalidWord(164, int.MaxValue);   // plot count
            var longer = new byte[page.Length + 1];
            Array.Copy(page, longer, page.Length);
            Seal(longer);
            RejectArchive(() => IslandArchive.Read(longer, seed));
            var duplicate = (byte[])catalog.Clone();
            // Header, original request, revision, SHA-256, count, then 44-byte rows.
            Array.Copy(duplicate, 56, duplicate, 100, 8);
            Seal(duplicate);
            RejectArchive(() => IslandIndex.Read(duplicate));
            // The fixed directory is followed by wheel, farm and 12 occupied addresses.
            Array.Copy(catalog, duplicate, catalog.Length);
            int firstHome = 56 + index.Seeds.Count * 44 + 48 + 56;
            duplicate[firstHome + 61] = duplicate[firstHome];
            Seal(duplicate);
            RejectArchive(() => IslandIndex.Read(duplicate));
        }

        static byte[] CheckPair(byte[] catalog, IReadOnlyList<ulong> ids, ulong first, byte[][] pages,
                                Action<IArchivedSurvey, int> check)
        {
            byte[] Page(ulong seed) => pages[ids[0] == seed ? 0 : 1];
            byte[] chart = ArchivePair.Write(catalog, Page);
            Require(ArchivePair.Matches(chart) && !ArchivePair.Matches(catalog) && chart.Length <= Rules.ChartLimit,
                "Unexpected pair envelope.");
            var mounted = ArchivePair.Read(chart, first);
            Require(mounted.First.Seed == first && mounted.Second.Seed == Rules.Successor(first),
                "Incorrect requested voyage order.");
            foreach (var page in new[] { mounted.First, mounted.Second })
            {
                int row = page.Seed == ids[0] ? 0 : 1;
                check((IArchivedSurvey)page, row);
                Require(IslandArchive.Write(page).AsSpan().SequenceEqual(pages[row]), "Changed room geometry.");
            }
            RejectArchive(() => ArchivePair.Write(catalog, _ => pages[0]));
            RejectArchive(() => ArchivePair.Read(chart, Rules.Successor(first)));
            RejectArchive(() => ArchivePair.Read(chart[..^1], first));
            byte[] expected = mounted.Encode();
            chart[^1] ^= 1;
            RejectArchive(() => ArchivePair.Read(chart, first));
            Require(mounted.Encode().AsSpan().SequenceEqual(expected), "Mutable caller alias to room chart.");
            expected[0] ^= 1;
            chart[^1] ^= 1;
            Require(mounted.Encode().AsSpan().SequenceEqual(chart), "Mutable response alias to room chart.");
            Console.WriteLine($"Canonical two-page room chart {chart.Length} bytes, " +
                $"SHA-256 {Convert.ToHexStringLower(SHA256.HashData(chart))}.");
            return chart;
        }

        static void CheckReceipt(string proof, IslandIndex index, long total, byte[] catalog, byte[] chart)
        {
            using var doc = JsonDocument.Parse(File.ReadAllBytes("migration/reference/conversion-v1.json"));
            JsonElement root = doc.RootElement;
            var row = root.GetProperty("cases").GetProperty(proof);
            Require(root.GetProperty("schema").GetInt32() == 1 && root.GetProperty("base").GetString() == Base &&
                row.GetProperty("source_sha256").GetString() == index.SourceSha256 &&
                row.GetProperty("source_revision").GetUInt32() == index.SurveyRevision &&
                Rules.ParseSeed(row.GetProperty("first").GetString()) == index.First &&
                row.GetProperty("pages").GetInt32() == index.Seeds.Count && row.GetProperty("page_bytes").GetInt64() == total &&
                row.GetProperty("index_bytes").GetInt32() == catalog.Length &&
                row.GetProperty("index_sha256").GetString() == Convert.ToHexStringLower(SHA256.HashData(catalog)),
                "Changed conversion receipt for " + proof);
            if (chart == null)
            {
                using var survey = JsonDocument.Parse(File.ReadAllBytes("migration/reference/survey-v1.json"));
                Require(row.GetProperty("settlement_sources_sha256").GetString() ==
                    survey.RootElement.GetProperty("settlement_sources_sha256").GetString(),
                    "Changed settlement source receipt.");
                return;
            }
            Require(row.GetProperty("chart_bytes").GetInt32() == chart.Length &&
                row.GetProperty("chart_sha256").GetString() == Convert.ToHexStringLower(SHA256.HashData(chart)),
                "Changed room chart receipt for " + proof);
        }

        static IslandIndex ConvertSurveys(IReadOnlyList<ulong> ids, ulong first, Func<ulong, IIsland> load,
                                         Action<IArchivedSurvey, int> check, bool export, string proof)
        {
            var builder = new IslandIndex.Builder(first);
            byte[] firstPage = null;
            byte[][] pair = ids.Count == 2 ? new byte[2][] : null;
            long total = 0;
            int largest = 0;
            string stage = null;
            const string root = ".local/reference/converted";
            if (export)
            {
                stage = Path.Combine(root, Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(stage);
            }
            try
            {
                for (int i = 0; i < ids.Count; ++i)
                {
                    ulong seed = ids[i];
                    var settlement = (ISettlement)load(seed);
                    byte[] bytes = IslandArchive.Write(settlement);
                    var page = builder.Add(bytes, seed, settlement);
                    if (pair != null) pair[i] = bytes;
                    Require(IslandArchive.Write(page).AsSpan().SequenceEqual(bytes), $"Noncanonical page {seed}.");
                    check(page, i);
                    if (i == 0)
                    {
                        firstPage = bytes;
                        RejectArchive(() => builder.Add(bytes, seed, settlement));
                        RejectArchive(() => builder.Write());
                    }
                    total += bytes.Length;
                    largest = Math.Max(largest, bytes.Length);
                    if (export) File.WriteAllBytes(Path.Combine(stage, $"{seed}.island"), bytes);
                }

                byte[] catalog = builder.Write();
                var index = IslandIndex.Read(catalog);
                Require(ids.SequenceEqual(index.Seeds) && first == index.First, "Changed archive identity.");
                index.Mount(firstPage, ids[0]);
                DamageChecks(firstPage, ids[0], index, catalog);
                byte[] room = pair == null ? null : CheckPair(catalog, ids, first, pair, check);
                if (proof != null) CheckReceipt(proof, index, total, catalog, room);
                if (room == null)
                {
                    string pin = File.ReadAllText("migration/catalogue/islands.sha256").Trim();
                    Require(Convert.ToHexStringLower(SHA256.HashData(catalog)) == pin,
                        "The produced collection differs from the staged product.");
                    RejectArchive(() => ArchivePair.Write(catalog, _ => firstPage));
                }
                if (export)
                {
                    File.WriteAllBytes(Path.Combine(stage, "islands.index"), catalog);
                    if (room != null) File.WriteAllBytes(Path.Combine(stage, "room.chart"), room);
                    string target = Path.Combine(root, Convert.ToHexStringLower(SHA256.HashData(catalog)));
                    if (!Directory.Exists(target)) Directory.Move(stage, target);
                    Require(File.ReadAllBytes(Path.Combine(target, "islands.index")).AsSpan().SequenceEqual(catalog),
                        "Existing index differs.");
                    foreach (ulong id in ids)
                        index.Mount(File.ReadAllBytes(Path.Combine(target, $"{id}.island")), id);
                    if (room != null)
                    {
                        var saved = File.ReadAllBytes(Path.Combine(target, "room.chart"));
                        Require(ArchivePair.Read(saved, first).Encode().AsSpan().SequenceEqual(room),
                            "Existing room chart differs.");
                    }
                    Console.WriteLine($"Verified exported survey at {target}");
                }
                Console.WriteLine($"Canonical archive of {ids.Count} islands, {total} bytes, largest page {largest} bytes. " +
                    "Wrong IDs, duplicates, damage, invalid counts, revisions and trailing data rejected.");
                return index;
            }
            finally
            {
                if (stage != null && Directory.Exists(stage)) Directory.Delete(stage, true);
            }
        }
    }
}
