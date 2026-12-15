using System;
using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Labyrinth.Migration.Delivery
{
    internal static class Program
    {
        private static void Main()
        {
            using var contract = JsonDocument.Parse(File.ReadAllBytes("migration/delivery/baseline-v1.json"));
            var baseline = contract.RootElement;
            Check(baseline.GetProperty("format").GetInt32() == 1, "fixture format");
            var host = baseline.GetProperty("host");
            Check(host.GetProperty("checkpointBytes").GetInt32() == LegacyAuthority.HostedLimit &&
                host.GetProperty("maxGeneration").GetString() == LegacyAuthority.LastGeneration.ToString(),
                "authority budgets");
            Authority(baseline.GetProperty("authorityV7"));
            Profiles();
            StarterFixture.Run(baseline);
            Console.WriteLine("Read the v7 authority and four seats. Verified interrupted claims, profile selection and synthetic ticket formats.");
        }

        internal static void Check(bool condition, string name)
        {
            if (!condition) throw new InvalidDataException("Fixture mismatch in " + name);
        }

        internal static void Reject(Action run, string name)
        {
            try { run(); }
            catch (InvalidDataException) { return; }
            throw new InvalidDataException("Accepted invalid " + name);
        }

        private static string Sha256(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

        private static void Authority(JsonElement expected)
        {
            // The only source file opened here is the repository's sanitized v7 fixture.
            using var archive = File.OpenRead("tools/fixtures/authority-v7.gz");
            using var gzip = new GZipStream(archive, CompressionMode.Decompress);
            byte[] raw = new byte[expected.GetProperty("expandedBytes").GetInt32()];
            gzip.ReadExactly(raw);
            Check(gzip.ReadByte() == -1 && Sha256(raw) == expected.GetProperty("expandedSha256").GetString(),
                "authority bytes");
            var original = LegacyAuthority.Read(raw);
            Check(original.Generation == expected.GetProperty("generation").GetUInt64() && original.Pending.Count == 0,
                "generation and extension");
            var simulation = original.Checkpoint.Span;
            Check(simulation.Length == expected.GetProperty("simulationBytes").GetInt32() &&
                Sha256(simulation) == expected.GetProperty("simulationSha256").GetString() &&
                BinaryPrimitives.ReadUInt32LittleEndian(simulation) == 7 &&
                BinaryPrimitives.ReadUInt64LittleEndian(simulation.Slice(4)).ToString() == expected.GetProperty("seed").GetString(),
                "unmodified embedded expedition");
            for (int i = 0; i < 4; i++)
                Check(original.Accounts[i].Ticket == (UInt128)(i + 1) && original.Accounts[i].LeftUnixSeconds == 0,
                    "sanitized seats");

            // Synthetic CLM1 extension, including an absent winner whose old seat
            // is occupied by somebody else. Keep all 128 bits through the import.
            byte[] extended = new byte[raw.Length + 32];
            raw.CopyTo(extended, 0);
            BinaryPrimitives.WriteUInt64LittleEndian(extended, LegacyAuthority.LastGeneration);
            BinaryPrimitives.WriteUInt64LittleEndian(extended.AsSpan(24), 123456789);
            var tail = extended.AsSpan(raw.Length);
            Encoding.ASCII.GetBytes("CLM1", tail);
            BinaryPrimitives.WriteUInt64LittleEndian(tail.Slice(4), 1);
            BinaryPrimitives.WriteUInt32LittleEndian(tail.Slice(12), 8);
            BinaryPrimitives.WriteUInt128LittleEndian(tail.Slice(16), UInt128.MaxValue);
            var restored = LegacyAuthority.Read(extended);
            restored.ValidateClaimRuns(8);
            Check(restored.Generation == LegacyAuthority.LastGeneration &&
                restored.Accounts[0].LeftUnixSeconds == 123456789 &&
                restored.Pending.Count == 1 && restored.Pending[0].Ticket == UInt128.MaxValue &&
                restored.Pending[0].Run == 8 && restored.Checkpoint.Span.SequenceEqual(simulation), "claim preservation");
            Reject(() => restored.ValidateClaimRuns(7), "future claim");
            Reject(() => LegacyAuthority.Read(extended.AsSpan(0, extended.Length - 1)), "torn award");
            Reject(() => LegacyAuthority.Read(extended, extended.Length - 1), "oversize record");
            Reject(() => LegacyAuthority.Read(raw.AsSpan(0, 111)), "truncated header");
            Reject(() => LegacyAuthority.Read(raw.AsSpan(0, raw.Length - 1)), "truncated simulation");
            var repeated = (byte[])raw.Clone();
            raw.AsSpan(8, 16).CopyTo(repeated.AsSpan(32));
            Reject(() => LegacyAuthority.Read(repeated), "ambiguous seat assignment");
            repeated.AsSpan(8, 48).Clear();
            Check(LegacyAuthority.Read(repeated).Accounts[2].Ticket == 3, "vacant seats preserve ordering");
            tail.Slice(16).Clear();
            Reject(() => LegacyAuthority.Read(extended), "empty award recipient");
            tail.Slice(4, 8).Fill(255);
            Reject(() => LegacyAuthority.Read(extended), "unbounded award count");
            tail[0] ^= 1;
            Reject(() => LegacyAuthority.Read(extended), "unknown extension");
            BinaryPrimitives.WriteUInt64LittleEndian(raw, LegacyAuthority.LastGeneration + 1);
            Reject(() => LegacyAuthority.Read(raw), "unsafe generation");
            BinaryPrimitives.WriteUInt64LittleEndian(raw, 0);
            Reject(() => LegacyAuthority.Read(raw), "zero generation");
            BinaryPrimitives.WriteUInt64LittleEndian(raw, 1);
            BinaryPrimitives.WriteUInt64LittleEndian(raw.AsSpan(104), ulong.MaxValue);
            Reject(() => LegacyAuthority.Read(raw), "unbounded simulation length");
        }

        private static void Profiles()
        {
            var state = new
            {
                active = new { build = 10, profile = 2 },
                previous = new { build = 9, profile = 1 },
                testing = new { build = 11, profile = 3 },
                staged = 11,
                blocked = (ulong?)null,
                high = 11,
                digest = new string('a', 64),
                sequence = 3
            };
            var bytes = JsonSerializer.SerializeToUtf8Bytes(state);
            var candidate = LegacyProfiles.ReadState(bytes);
            Check(candidate.Previous?.Profile == 1 && candidate.Active?.Profile == 2 &&
                candidate.Testing?.Profile == 3 && candidate.Staged == 11, "trial roles");
            Check(candidate.Resume(Array.Empty<byte>()) == candidate.Active &&
                candidate.Resume(Encoding.ASCII.GetBytes("ready\n")) == candidate.Active &&
                candidate.Resume(Encoding.ASCII.GetBytes("ready")) == candidate.Testing, "crash boundary");
            Reject(() => LegacyProfiles.ReadState(bytes.AsMemory(0, bytes.Length - 1)), "truncated install state");
            Reject(() => LegacyProfiles.ReadState(Encoding.UTF8.GetBytes(
                Encoding.UTF8.GetString(bytes).Replace("\"high\":11", "\"high\":10"))), "future build");

            var seat = JsonSerializer.SerializeToUtf8Bytes(new { room = "fixture_1", ticket = UInt128.MaxValue.ToString() });
            Check(LegacyProfiles.ReadBrowserTicket(seat, out string room) == UInt128.MaxValue && room == "fixture_1",
                "private browser file");
            Check(LegacyProfiles.ReadSoloTicket(Encoding.ASCII.GetBytes("4")) == 4, "solo ticket");
            foreach (string invalid in new[] { "0", "01", "1.0", "+2", "340282366920938463463374607431768211456" })
                Reject(() => LegacyProfiles.ReadBrowserTicket(
                    JsonSerializer.SerializeToUtf8Bytes(new { room, ticket = invalid }), out _), "ticket digits");
            Reject(() => LegacyProfiles.ReadBrowserTicket(Encoding.ASCII.GetBytes(
                "{\"room\":\"west\",\"ticket\":\"1\",\"ticket\":\"2\"}"), out _), "duplicate ticket field");
            Reject(() => LegacyProfiles.ReadBrowserTicket(new byte[257], out _), "oversize seat file");
            byte[] key = SHA256.HashData(Encoding.ASCII.GetBytes("synthetic binding only"));
            byte[] remote = new byte[48];
            key.CopyTo(remote, 0);
            BinaryPrimitives.WriteUInt128LittleEndian(remote.AsSpan(32), UInt128.MaxValue - 2);
            Check(LegacyProfiles.ReadRemoteTicket(remote, key) == UInt128.MaxValue - 2, "bound remote seat");
            Reject(() => LegacyProfiles.ReadRemoteTicket(remote.AsSpan(0, 47), key), "torn remote seat");
            remote[0] ^= 1;
            Reject(() => LegacyProfiles.ReadRemoteTicket(remote, key), "mismatched remote seat");
        }
    }
}
