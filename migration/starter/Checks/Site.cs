using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using Labyrinth.Migration.Starter;
using static Labyrinth.Migration.Starter.Local;

namespace StarterChecks;

internal sealed record Observation(int Child, string Batch, string? Invitation, string? Document);

internal sealed class Site(string home)
{
    internal string Home => home;
    internal string Original => Path.Combine(home, "legacy profiles");
    internal string Version => Path.Combine(Original, "versions", Packages.Build.ToString());
    internal string Current => Path.Combine(home, "current installer");
    internal string Prepared => Path.Combine(home, "prepared batch");
#if DESKTOP_IMPORT
    internal string Artifact => Path.Combine(Prepared, "verified-v1", "manifest.json");
    internal string Frozen => Path.Combine(home, "frozen-installer-state");
#else
    internal string Artifact => Path.Combine(Prepared, "fixture.json");
#endif
    internal string State => Path.Combine(Original, "state.json");
    internal string Lock => Path.Combine(Original, "session.lock");
    internal string Chart => Path.Combine(Original, "islands", ulong.MaxValue.ToString(), "cartography");
    internal string Profile => Path.Combine(Original, "saves", "11");
    internal string Trace => Path.Combine(home, "events");
    internal string Control => Path.Combine(home, "interrupt");
    internal string Anchor => Path.Combine(home, "fixture-public.der");
    internal string Owner => Path.Combine(home, "rehearsal-owner");
    private string? expectedBatch;
    private int calls;

    private void Event(string name)
    {
        using var busy = Session(Lock, delegated: false);
        File.AppendAllText(Trace, name + "\n");
    }

    private bool Fault(string name) => File.Exists(Control) && File.ReadAllText(Control) == name;

    private void Barrier(string name)
    {
        if (!Fault(name)) return;
        Console.WriteLine(name);
        Console.Out.Flush();
        // Parent either interrupts this lease holder or changes one source
        // fact and releases the barrier to exercise the recheck.
        Require(Console.ReadLine() == "continue");
    }

#if DESKTOP_IMPORT
    private Labyrinth.Migration.Import.DesktopRehearsal? coordinator;

    private string Prepare(string original, string state, ulong build, ulong profile)
    {
        Event("prepare");
        Require(original == Original && state == Hash(Read(Frozen, 4096)) && build == Packages.Build && profile == 11);
        coordinator ??= Labyrinth.Checks.Program.Coordinator(Prepared, Read(Frozen, 4096), build);
        Func<string, string, ulong, ulong, string> prepare = coordinator.Prepare;
        // Exercise the real public method on every ordinary call. The two
        // controlled crash cases alone use the owner's internal test hook.
        if (File.Exists(Control))
            prepare = (root, seal, id, slot) => coordinator.Prepare(root, seal, id, slot, stage =>
                Barrier(stage == Labyrinth.Migration.Checkpoints.BatchBoundary.BeforeRename
                    ? "before publication" : "after publication"));
        expectedBatch = prepare(original, state, build, profile);
        calls++;
        return expectedBatch;
    }
#else
    [DllImport("libc")]
    private static extern int fsync(int fd);
    [DllImport("libc")]
    private static extern int open(string path, int flags);
    [DllImport("libc")]
    private static extern int close(int fd);

    // This is an opaque, disposable stand-in for the import owner's Prepare
    // method. No save reader, converter, ticket handling or production receipt.
    private string Prepare(string original, string state, ulong build, ulong profile)
    {
        Event("prepare");
        Require(original == Original && state == Hash(Read(State, 4096)) && build == Packages.Build && profile == 11);
        if (Fault("incomplete")) throw new InvalidDataException();
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(new
        {
            Format = "probe-only/v1", State = state, Build = build, Profile = profile
        });
        if (!File.Exists(Artifact))
        {
            string draft = Path.Combine(Prepared, $".partial-{Guid.NewGuid():N}");
            using (var file = new FileStream(draft, FileMode.CreateNew, FileAccess.Write))
            {
                file.Write(bytes);
                file.Flush(true);
            }
            Barrier("before publication");
            File.Move(draft, Artifact);
            int fd = open(Prepared, 0);
            Require(fd >= 0);
            try { Require(fsync(fd) == 0); }
            finally { close(fd); }
            Barrier("after publication");
        }
        Require(Read(Artifact, 4096).SequenceEqual(bytes));
        expectedBatch = Hash(bytes);
        calls++;
        if (calls == 1) Barrier("during prepare");
        if (Fault("drift") && calls == 2) return Hash("changed"u8.ToArray());
        return Fault("invalid digest") ? expectedBatch.ToUpperInvariant() : expectedBatch;
    }
#endif

    private VerifiedInstaller VerifyCurrent(string digest)
    {
        Event("verify installer");
        Require(digest == expectedBatch && digest == Hash(Read(Artifact, 1 << 20)));
#if DESKTOP_IMPORT
        Labyrinth.Checks.Program.CheckHistories(Prepared, digest, Hash(Read(Frozen, 4096)), Packages.Build);
#endif
        var installer = Packages.Current(Version, Current, digest);
        if (Fault("wrong batch")) return installer with { BatchSha256 = Hash([]) };
        if (Fault("older installer")) return installer with { Build = Packages.Build - 1 };
        if (Fault("changed installer") && calls == 2) return installer with { Build = installer.Build + 1 };
        return installer;
    }

    private void TakeOver(ProcessStartInfo start, byte[] frame)
    {
        Event("dispatch");
        Require(calls == 2 && start.Environment.Count == 0 && start.UseShellExecute == false);
        using var probe = new Child(start, home);
        probe.EndInput(frame);
        string line = probe.Finish();
        var observed = JsonSerializer.Deserialize<Observation>(line)!;
        Require(observed.Child == probe.Id && observed.Batch == expectedBatch);
        Console.Write(line);
    }

    private void Existing(ulong seed, string path)
    {
        Require(seed == ulong.MaxValue && path == Chart &&
            Blob.Of(Read(Path.Combine(Chart, "island.pack"), 4096)) == Packages.Pinned(Version).Chart);
    }

    internal static int Role(string[] args)
    {
        try
        {
            string home = Environment.GetEnvironmentVariable("HOME")!;
            var site = new Site(home);
            Require(Path.GetFileName(home).StartsWith("lab-starter-rehearsal-", StringComparison.Ordinal) &&
                    Environment.GetEnvironmentVariable("TMPDIR") == home &&
                    Path.GetDirectoryName(Environment.ProcessPath) == Path.Combine(site.Version, "bin"));
            DirectoryTree(home, privateRoot: true);
            Require(File.ReadAllText(site.Owner) == getppid().ToString());
            using var key = ECDsa.Create();
            key.ImportSubjectPublicKeyInfo(Read(site.Anchor, 256), out _);
            var handoff = new Handoff((path, id) => Packages.Installed(path, id, key),
                site.Prepare, site.VerifyCurrent, site.TakeOver, site.Existing);
            return handoff.Run(args);
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"Starter probe refused ({e.GetType().Name}).");
            return 74;
        }
    }
}
