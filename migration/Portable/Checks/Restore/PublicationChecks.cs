using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using Labyrinth.Contracts;
using Labyrinth.Migration.Checkpoints;
using static Labyrinth.Migration.Checkpoints.CheckpointConverter;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // Isolated child path. Exit without finally/disposal exactly at the
        // requested boundary. Only the frozen stowing fixture is admissible.
        private static void InterruptCheckpoint(string root, bool after)
        {
            Require(Path.GetDirectoryName(root) == Path.TrimEndingDirectorySeparator(Path.GetTempPath()) &&
                Path.GetFileName(root).StartsWith("labyrinth-restore-", StringComparison.Ordinal) &&
                !Directory.EnumerateFileSystemEntries(root).Any(), "interruption sandbox");
            using var doc = JsonDocument.Parse(File.ReadAllBytes(History));
            var test = doc.RootElement.GetProperty("cases").GetProperty("stowing");
            byte[] bytes = new byte[test.GetProperty("bytes").GetInt32()];
            Console.OpenStandardInput().ReadExactly(bytes);
            Publish(bytes, test.GetProperty("sha256").GetString(), new FixtureCharts().Bind, root,
                t => Require(!t.Cargo.Won, "already banked"), Rules.SaveLimit,
                renamed => { if (renamed == after) Environment.Exit(73); });
            throw new InvalidDataException("Interruption point never reached.");
        }

        private static void CheckPublication(Dictionary<string, byte[]> inputs, FixtureCharts charts)
        {
            var sample = inputs["stowing"];
            string source = Sha(sample);
            void NoPayout(CheckpointTransfer t) => Require(t.Run == 0 && !t.Cargo.Won, "award state");
            Receipt ConvertTo(string root) => Stage(sample, source, charts.Bind, root, NoPayout);
            var state = Decode(sample, charts.Bind, sample.Length).Transfer;
            var large = state.Layout with { Blocks = Enumerable.Repeat(state.Layout.Blocks[0], 20000).ToArray() };
            Reject(() => Encode(state with { Layout = large }), "oversized destination");
            WithPrivateRoot(root =>
            {
                if (OperatingSystem.IsWindows()) return;
                UnixFileMode mode = File.GetUnixFileMode(root);
                File.SetUnixFileMode(root, mode | UnixFileMode.GroupRead);
                Reject(() => ConvertTo(root), "shared staging directory");
                File.SetUnixFileMode(root, mode);
                string link = Path.Combine(root, "linked");
                Directory.CreateSymbolicLink(link, root);
                Reject(() => ConvertTo(link), "linked staging directory");
                Directory.Delete(link);
                string fence = Path.Combine(root, ".checkpoint-writer");
                File.CreateSymbolicLink(fence, Path.Combine(root, "absent"));
                Reject(() => ConvertTo(root), "linked writer fence");
                File.Delete(fence);
                Require(!Directory.EnumerateFileSystemEntries(root).Any(), "unexpected staging write");
            });
            WithPrivateRoot(root =>
            {
                // An external validator receives a separate decoded projection.
                var receipt = Stage(sample, source, charts.Bind, root, s => s.Crew[0] = null);
                Require(receipt.TransferSha256 == Sha(Encode(state)) &&
                    Reopen(root, receipt).Crew[0]?.Ack == state.Crew[0].Ack, "validator rewrote committed data");
                Reject(() => Reopen(root, receipt with { Run = receipt.Run + 1 }), "untrusted run");
                Reject(() => Reopen(root, receipt with { TransferBytes = Rules.SaveLimit + 1 }), "oversized receipt");
            });
            foreach (bool after in new[] { false, true })
                WithPrivateRoot(root =>
                {
                    var info = new ProcessStartInfo(Environment.ProcessPath) {
                        RedirectStandardInput = true, UseShellExecute = false
                    };
                    if (Path.GetFileNameWithoutExtension(Environment.ProcessPath) == "dotnet")
                        info.ArgumentList.Add(Assembly.GetEntryAssembly().Location);
                    info.ArgumentList.Add("restore");
                    info.ArgumentList.Add(after ? "--after-rename" : "--before-rename");
                    info.ArgumentList.Add(root);
                    using var proc = Process.Start(info);
                    proc.StandardInput.BaseStream.Write(sample);
                    proc.StandardInput.Close();
                    if (!proc.WaitForExit(30000))
                    {
                        proc.Kill(entireProcessTree: true);
                        proc.WaitForExit();
                        throw new InvalidDataException("Checkpoint child timed out.");
                    }
                    string ready = Path.Combine(root, Published);
                    Require(proc.ExitCode == 73 && Directory.Exists(ready) == after &&
                        Directory.EnumerateDirectories(root, ".partial-*").Count() == (after ? 0 : 1),
                        "atomic publication boundary");
                    var receipt = ConvertTo(root);
                    var resumed = Reopen(root, receipt);
                    Require(resumed.Cargo == new Cargo(Grip.Stowing, 0, true, false) &&
                        resumed.Hold.Count == 0 && receipt == ConvertTo(root), "interrupted retry");
                });

            WithPrivateRoot(root =>
            {
                Reject(() => Stage(sample, new string('0', 64), charts.Bind, root, NoPayout), "wrong input digest");
                Reject(() => Stage(sample, source, charts.Bind, root,
                    t => Require(1 <= t.Run, "future claim")), "future claim");
                Require(!Directory.EnumerateFileSystemEntries(root).Any(), "publication before validation");
                var receipt = ConvertTo(root);
                Reject(() => Stage(sample, source, charts.Bind, root,
                    t => Require(1 <= t.Run, "future claim")), "skipped validation on retry");
                Reject(() => Stage(inputs["banked"], Sha(inputs["banked"]), charts.Bind, root, _ => { }),
                    "different generation over successful stage");
                Require(Reopen(root, receipt).Tick == 13585, "first publication replaced");
                string dir = Path.Combine(root, Published);
                string extra = Path.Combine(dir, "extra");
                File.WriteAllBytes(extra, new byte[] { 0 });
                Reject(() => Reopen(root, receipt), "unreceipted content");
                Reject(() => ConvertTo(root), "unexpected content on retry");
                File.Delete(extra);
                foreach (string name in new[] { StateFile, ReceiptFile })
                {
                    string path = Path.Combine(dir, name);
                    byte[] data = File.ReadAllBytes(path);
                    byte[] broken = data.ToArray();
                    broken[^2] ^= 1;
                    File.WriteAllBytes(path, broken);
                    Reject(() => Reopen(root, receipt), "damaged " + name);
                    Reject(() => ConvertTo(root), "overwrite damaged " + name);
                    Require(File.ReadAllBytes(path).SequenceEqual(broken), "rewrote conflicting stage");
                    File.WriteAllBytes(path, data);
                }
                string statePath = Path.Combine(dir, StateFile);
                File.Move(statePath, Path.Combine(root, "original"));
                File.CreateSymbolicLink(statePath, Path.Combine(root, "original"));
                Reject(() => ConvertTo(root), "linked state");
            });
            WithPrivateRoot(root =>
            {
                using var lockFile = new FileStream(Path.Combine(root, ".checkpoint-writer"), new FileStreamOptions {
                    Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None
                });
                if (!OperatingSystem.IsWindows())
                    File.SetUnixFileMode(lockFile.Name, UnixFileMode.UserRead | UnixFileMode.UserWrite);
                try { ConvertTo(root); }
                catch (IOException) { Require(!Directory.Exists(Path.Combine(root, Published)), "second writer"); return; }
                throw new InvalidDataException("Writer fence ignored.");
            });
        }
    }
}
