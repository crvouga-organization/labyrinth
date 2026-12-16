using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using Labyrinth.Contracts;
using Labyrinth.Migration.Checkpoints;
using static Labyrinth.Migration.Checkpoints.CheckpointConverter;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        private const string History = "migration/reference/history-v1.json";
        private static string Sha(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

        private static string ExtractHistory()
        {
            var info = new ProcessStartInfo("python3") {
                ArgumentList = { "migration/reference/capture.py", "extract" },
                RedirectStandardOutput = true, UseShellExecute = false
            };
            using var proc = Process.Start(info);
            string output = proc.StandardOutput.ReadToEnd().Trim();
            proc.WaitForExit();
            const string prefix = "Verified 20 checkpoints in ";
            Require(proc.ExitCode == 0 && output.StartsWith(prefix, StringComparison.Ordinal), "history extraction");
            string directory = output[prefix.Length..];
            Require(Path.GetDirectoryName(directory) == Path.GetFullPath(".local/reference") &&
                    Path.GetFileName(directory).StartsWith("extract-", StringComparison.Ordinal) &&
                    new DirectoryInfo(directory).LinkTarget == null, "private extraction path");
            return directory;
        }

        private static void WithPrivateRoot(Action<string> run)
        {
            string root = Directory.CreateTempSubdirectory("labyrinth-restore-").FullName;
            try { run(root); }
            finally { Directory.Delete(root, recursive: true); }
        }

        public static void RestoreChecks(string[] args)
        {
            if (args.Length == 3 && args[1] is "--before-rename" or "--after-rename")
            {
                InterruptCheckpoint(args[2], args[1] == "--after-rename");
                return;
            }
            Require(args.Length == 1, "unexpected restore options");
            using var document = JsonDocument.Parse(File.ReadAllBytes(History));
            var index = document.RootElement;
            var cases = index.GetProperty("cases");
            Require(index.GetProperty("schema").GetInt32() == 1 && index.GetProperty("base").GetString() == Base &&
                    cases.EnumerateObject().Count() == 20, "checkpoint inventory");
            string directory = ExtractHistory();
            var inputs = new Dictionary<string, byte[]>();
            try
            {
                foreach (var test in cases.EnumerateObject())
                {
                    string path = Path.Combine(directory, test.Name + ".bin");
                    byte[] bytes = File.ReadAllBytes(path);
                    Require(bytes.Length == test.Value.GetProperty("bytes").GetInt32() &&
                            Sha(bytes) == test.Value.GetProperty("sha256").GetString(), "fixture " + test.Name);
                    inputs.Add(test.Name, bytes);
                    File.Delete(path);
                }
            }
            finally { Directory.Delete(directory); }

            CompareArchivedPayload(inputs["historical"]);
            var charts = new FixtureCharts();
            var restored = new Dictionary<string, CheckpointTransfer>();
            var receipts = new Dictionary<string, Receipt>();
            int cuts = 0;
            foreach (var (name, bytes) in inputs)
            {
                JsonElement baseline = cases.GetProperty(name);
                string source = baseline.GetProperty("sha256").GetString();
                WithPrivateRoot(root =>
                {
                    void ValidateRun(CheckpointTransfer state) =>
                        Require(state.Run == baseline.GetProperty("run").GetUInt32(), "claim run");
                    var receipt = Stage(bytes, source, charts.Bind, root, ValidateRun);
                    string published = Path.Combine(root, Published, StateFile);
                    var stamp = File.GetLastWriteTimeUtc(published);
                    var retry = Stage(bytes, source, charts.Bind, root, ValidateRun);
                    Require(receipt == retry && stamp == File.GetLastWriteTimeUtc(published) &&
                            Sha(File.ReadAllBytes(published)) == receipt.TransferSha256 &&
                            receipt.SourceSha256 == Sha(bytes) && receipt.SourceBytes == bytes.Length,
                            "changed source, result, or retry " + name);
                    var state = Reopen(root, receipt);
                    CheckHistory(name, baseline, state, receipt);
                    restored.Add(name, state);
                    receipts.Add(name, receipt);
                });
                Reject(() => Decode(bytes.AsMemory(0, bytes.Length - 1), charts.Bind), "truncated " + name);
                Reject(() => Decode(bytes.Append((byte)0).ToArray(), charts.Bind), "trailing byte " + name);
                // Ranges in the reference are in expanded coordinates. A
                // terrain archive must instead be cut in the stored stream.
                if (baseline.GetProperty("terrain_archive").GetBoolean())
                {
                    int runEnd = 14 + checked((int)System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(
                        bytes.AsSpan(10)));
                    foreach (int n in new[] { runEnd - 1, runEnd, runEnd + 1, runEnd + 2, (runEnd + bytes.Length) / 2 })
                    {
                        Reject(() => Decode(bytes.AsMemory(0, n), charts.Bind), "truncated terrain " + name);
                        cuts++;
                    }
                }
                else
                    foreach (var field in baseline.GetProperty("ranges").EnumerateObject())
                    {
                        int n = (field.Value[0].GetInt32() + field.Value[1].GetInt32()) / 2;
                        Reject(() => Decode(bytes.AsMemory(0, n), charts.Bind), name + " partial " + field.Name);
                        cuts++;
                    }
            }

            Require(receipts.Values.Select(r => r.SourceVersion).Distinct().OrderBy(x => x)
                    .SequenceEqual(Enumerable.Range(1, 13).Select(i => (uint)i)), "revision coverage");
            CompareVoyage(restored, cases);
            CheckDetails(restored);
            ChangedInputs(cases, inputs, charts);
            DamagedInputs(cases, inputs, charts);
            CheckPublication(inputs, charts);
            Console.WriteLine($"Restore schema {Schema}: {receipts.Count}/20 exact history summaries, v1–13, " +
                $"SHA-256 retry and reopen, {receipts.Values.Max(r => r.TransferBytes)} bytes maximum.");
            Console.WriteLine("Matched both return moments, supported loads, locks, cargo, passenger and historical seats.");
            Console.WriteLine($"Rejected {cuts} internal cuts, damage, publication conflicts and invalid claims. " +
                "Recovered before and after rename.");
            Console.WriteLine($"Banked transfer SHA-256 {receipts["banked"].TransferSha256}");
        }

        private static void CheckHistory(string name, JsonElement expected, CheckpointTransfer s, Receipt r)
        {
            int Mask(Func<Seat, bool> include) => s.Crew.Where(include).Sum(p => 1 << p.Id);
            string grip = s.Cargo.Owner is byte id ? $"{s.Cargo.Grip}({id})" : s.Cargo.Grip.ToString();
            Require(s.Schema == Schema && r.Schema == Schema &&
                r.SourceVersion == expected.GetProperty("version").GetUInt32() &&
                r.Draw == Rules.ParseSeed(expected.GetProperty("draw").GetString()) &&
                r.Seed == s.Seed && s.Seed == Rules.ParseSeed(expected.GetProperty("seed").GetString()) &&
                s.Tick == expected.GetProperty("tick").GetUInt64() &&
                s.Clock == expected.GetProperty("clock").GetUInt32() &&
                s.Run == expected.GetProperty("run").GetUInt32() &&
                Mask(p => p.Online) == expected.GetProperty("online").GetInt32() &&
                Mask(p => p.Participated) == expected.GetProperty("participants").GetInt32() &&
                Mask(p => p.Trophy) == expected.GetProperty("trophies").GetInt32() &&
                grip == expected.GetProperty("grip").GetString() &&
                s.Hold.Count == expected.GetProperty("hold").GetUInt32() &&
                s.Crossing.Station == expected.GetProperty("phase").GetInt32() &&
                (r.SavedSignature != null) == (r.SourceVersion >= 12) &&
                (s.Mechanisms.Rocks.Length > 0) == expected.GetProperty("terrain_archive").GetBoolean(),
                "history comparison " + name);
        }
    }
}
