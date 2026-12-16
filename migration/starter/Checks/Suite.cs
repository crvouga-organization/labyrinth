using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Labyrinth.Migration.Starter;
using static Labyrinth.Migration.Starter.Local;
using static StarterChecks.Packages;

namespace StarterChecks;

internal sealed partial class Suite(Site site, ECDsa key)
{
    private sealed record Slot(ulong build, ulong profile);
    private static readonly Slot Old = new(20, 7), Transition = new(Build, 11);
    private readonly byte[] chart = "Synthetic chart bytes for one immutable cached survey only."u8.ToArray();
    private string proof = "";
    private string Ready => Path.Combine(site.Original, "ready");
    private string Server => Path.Combine(site.Version, "bin", "server");
    private string Client => Path.Combine(site.Version, "bin", "client");
    private string Launcher => Path.Combine(site.Version, "bin", "launcher");
    private FileStream OldOwner() => new(site.Lock, FileMode.Open, FileAccess.Write, FileShare.None);

    private void Setup()
    {
        if (!OperatingSystem.IsLinux()) throw new PlatformNotSupportedException();
        DirectoryTree(site.Home, privateRoot: true);
        foreach (string directory in new[] { site.Original, site.Current, site.Prepared, site.Chart })
            Directory.CreateDirectory(directory, (UnixFileMode)0x1c0);
        File.WriteAllText(site.Owner, Environment.ProcessId.ToString());
        File.WriteAllBytes(site.Anchor, key.ExportSubjectPublicKeyInfo());
        File.WriteAllBytes(site.Lock, []);
        File.WriteAllBytes(Path.Combine(site.Chart, "island.pack"), chart);
#if DESKTOP_IMPORT
        Labyrinth.Checks.Program.WriteHistories(site.Original);
#else
        // Every byte is synthetic, including the non-credential placeholders.
        foreach (int profile in new[] { 1, 3, 7, 9, 11 })
        {
            string folder = Path.Combine(site.Original, "saves", profile.ToString());
            foreach (var sub in new[] { "", "islands/0", $"islands/{ulong.MaxValue}" })
            {
                string path = Path.Combine(folder, sub);
                Directory.CreateDirectory(path);
                foreach (string file in new[] { "island.save", "solo.ticket", "chart.digest", ".interrupted-write" })
                    File.WriteAllText(Path.Combine(path, file), $"fixture only/{profile}/{sub}/{file}");
            }
        }
#endif
        File.WriteAllText(Path.Combine(site.Original, "dormant-copy"), "opaque unclassified history");
        File.WriteAllText(Path.Combine(site.Prepared, "prior-selection"), "unchanged");
        var files = Inputs(site.Current, chart);
        var parcel = Pack(key, files);
        var damaged = parcel.Archive.ToArray();
        damaged[^1] ^= 1;
        Reject(() => Extract(site.Version, parcel with { Archive = damaged }, key));
        using var wrong = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        Reject(() => Extract(site.Version, parcel, wrong));
        Reject(() => Extract(site.Version, Pack(key, new(files) { ["../bin/other"] = [1] }), key));
        Reject(() => Extract(site.Version, Pack(key, new(files) { ["client/assets/gouache.wgsl"] = [] }), key));
        files.Remove("bin/server");
        Reject(() => Extract(site.Version, Pack(key, files), key));
        Require(!Directory.Exists(site.Version));
        Extract(site.Version, parcel, key);
        proof = Installed(site.Version, Build, key);
        Require(proof == Hash(parcel.Proof));
        Reject(() => Installed(site.Version, Build + 1, key));
        Console.WriteLine($"Format-1 fixture extracted {files.Count + 1} files, {parcel.Archive.Length} ZIP bytes.");
    }

    private static void Reject(Action action)
    {
        try { action(); }
        catch (InvalidDataException) { return; }
        throw new InvalidOperationException("Invalid fixture accepted.");
    }

    private void State(bool staged = false, bool testing = false)
    {
        File.WriteAllBytes(site.State, JsonSerializer.SerializeToUtf8Bytes(new
        {
            active = staged ? Old : Transition, previous = staged ? new Slot(19, 3) : Old,
            staged = staged ? Build : (ulong?)null, testing = testing ? Transition : null,
            blocked = (ulong?)null, high = Build, digest = proof, sequence = testing || !staged ? 11 : 9
        }));
    }

    // Independent whole-fixture invariant, including all old versions, tickets,
    // dormant and partially written histories. This runs only in the test parent.
    private string Snapshot()
    {
        Require(File.ReadAllText(Path.Combine(site.Prepared, "prior-selection")) == "unchanged");
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (string path in Directory.EnumerateFileSystemEntries(site.Original, "*", SearchOption.AllDirectories)
                     .Order(StringComparer.Ordinal))
        {
            hash.AppendData(Encoding.UTF8.GetBytes(Path.GetRelativePath(site.Original, path) + "\0"));
            if (!Directory.Exists(path)) hash.AppendData(SHA256.HashData(File.ReadAllBytes(path)));
        }
        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }

    private void BootstrapPolicy()
    {
        string path = Path.Combine(Output("Bootstrap"), "Labyrinth.Bootstrap");
        using var process = new Child(Child.Command(path, site.Home, "--policy"), site.Home);
        process.EndInput();
        var policy = process.Finish(1, "Installed activation is disabled.");
        Require(policy.Contains("https://labyrinth.chrisvouga.dev/desktop/current.json", StringComparison.Ordinal) &&
                policy.Contains("deploy.yml@refs/heads/main", StringComparison.Ordinal));
        Console.WriteLine("Current Bootstrap --policy refused activation. No installed updater ran.");
    }

    private ProcessStartInfo Role(string program, params string[] args) =>
        Child.Command(program, program == Launcher ? Environment.CurrentDirectory : site.Version, args);

    private void Refused(ProcessStartInfo start)
    {
        using var process = new Child(start, site.Home);
        process.EndInput();
        Require(process.Finish(74, "Starter probe refused").Length == 0);
    }

    internal void Run()
    {
        Setup();
        BootstrapPolicy();
#if DESKTOP_IMPORT
        ImportChecks();
#else
        TrialCases();
        State();
        var original = Snapshot();
        Interruptions();
        Dispatch();
        NegativeCases();
        Require(original == Snapshot());
#endif
        Console.WriteLine("Original snapshot unchanged across interruption, restart and refusal. No readiness or game.");
    }
}
