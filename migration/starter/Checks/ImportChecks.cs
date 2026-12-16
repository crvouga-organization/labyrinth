#if DESKTOP_IMPORT
using System.Text.Json;
using static Labyrinth.Migration.Starter.Local;
using static StarterChecks.Packages;

namespace StarterChecks;

internal sealed partial class Suite
{
    private void ImportChecks()
    {
        State();
        File.Copy(site.State, site.Frozen);
        string original = Snapshot();
        string state = Hash(Read(site.Frozen, 4096));
        string dormant = Path.Combine(site.Original, "saves", "3");

        void Hold()
        {
            string before = Snapshot();
            File.Delete(site.Trace);
            Refused(Role(Launcher));
            Require(before == Snapshot() && Events.SequenceEqual(["prepare"]));
        }

        string unfinished = Path.Combine(dormant, ".interrupted-write");
        File.WriteAllText(unfinished, "unresolved");
        Hold();
        Absent(site.Artifact);
        File.Delete(unfinished);
        Interruptions();
        var digest = Hash(Read(site.Artifact, 1 << 20));
        var write = File.GetLastWriteTimeUtc(site.Artifact);
        foreach (var args in new[] { Array.Empty<string>(), new[] { "crew-7" } })
        {
            File.Delete(site.Trace);
            using var launcher = Delegate(args);
            launcher.EndInput();
            var report = JsonSerializer.Deserialize<Observation>(launcher.Finish())!;
            Require(report.Child != launcher.Id && report.Batch == digest &&
                    report.Invitation == (args.Length == 0 ? null : "labyrinth://join/crew-7"));
            Require(Events.SequenceEqual(["prepare", "verify installer", "prepare", "verify installer", "dispatch"]));
            Require(write == File.GetLastWriteTimeUtc(site.Artifact) && original == Snapshot());
            // A separate process reads back every candidate independently.
            Labyrinth.Checks.Program.CheckHistories(site.Prepared, digest, state, Build);
        }
        string unreviewed = Path.Combine(site.Original, "saves", "03");
        Directory.CreateDirectory(unreviewed);
        Hold();
        Directory.Delete(unreviewed);
        string save = Path.Combine(dormant, "island.save");
        byte[] frozen = File.ReadAllBytes(save);
        File.WriteAllText(save, "changed dormant authority");
        Hold();
        File.WriteAllBytes(save, frozen);
        Require(write == File.GetLastWriteTimeUtc(site.Artifact) && original == Snapshot());
        Labyrinth.Checks.Program.CheckHistories(site.Prepared, digest, state, Build);
        Console.WriteLine("Real Prepare and ReopenBatch preserved active, previous and dormant histories at generation 42.");
        Console.WriteLine("Original displays 7 and 12, two personal trophies, no pending claims. Two installer probe launches.");
    }
}
#endif
