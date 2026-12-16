using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using static Labyrinth.Migration.Starter.Local;
using static StarterChecks.Packages;

namespace StarterChecks;

internal sealed partial class Suite
{
    private string[] Events => File.Exists(site.Trace) ? File.ReadAllLines(site.Trace) : [];

    // Source-derived caller for the active path. This process is C#, not the
    // installed starter. The child's argv is unchanged and its cwd is inherited
    // from the caller fixture instead of being the selected version.
    private Child Delegate(params string[] args)
    {
        Require(args.Length <= 1);
        using (OldOwner())
        {
            using var state = JsonDocument.Parse(Read(site.State, 4096));
            ulong id = state.RootElement.GetProperty("active").GetProperty("build").GetUInt64();
            Require(Installed(site.Version, id, key) == proof);
            Require(!Read(Path.Combine(AppContext.BaseDirectory, "StarterChecks"), 1 << 20)
                .SequenceEqual(Read(Launcher, 1 << 20)));
        }
        return new Child(Role(Launcher, args), site.Home);
    }

    private void Interruptions()
    {
        foreach (string stage in new[] { "before publication", "after publication" })
        {
            var snapshot = Snapshot();
            File.WriteAllText(site.Control, stage);
            using (var running = Delegate())
            {
                Require(running.Line() == stage);
                using var contended = Session(site.Lock, delegated: false);
                Refused(Role(Launcher));
            } // Kill the blocked process. No unwinding of its finally blocks.
            File.Delete(site.Control);
            using (OldOwner()) { }
            Require(Snapshot() == snapshot);
            Require(File.Exists(site.Artifact) == (stage == "after publication"));
            Require(!Events.Contains("dispatch"));
#if DESKTOP_IMPORT
            Require(Directory.EnumerateDirectories(site.Prepared, ".batch-*").Count() == 1);
#else
            Require(Directory.EnumerateFiles(site.Prepared, ".partial-*").Count() == 1);
#endif
        }
        Console.WriteLine("Killed the lease holder before and after fixture publication. A second owner was refused.");
    }

    private void Dispatch()
    {
        var batch = Hash(Read(site.Artifact, 4096));
        var first = File.GetLastWriteTimeUtc(site.Artifact);
        string doc = Path.Combine(site.Home, "unopened private document.labyrinth");
        var inputs = new (string[] Args, string? Invitation, string? Document)[]
        {
            ([], null, null),
            (["labyrinth://join/crew_7"], "labyrinth://join/crew_7", null),
            (["https://labyrinth.chrisvouga.dev/#crew-7"], "labyrinth://join/crew-7", null),
            (["18446744073709551615"], "labyrinth://join/18446744073709551615", null),
            (["--install"], "labyrinth://join/--install", null), // Valid old room, never a switch.
            ([doc], null, Hash(Encoding.UTF8.GetBytes(doc))),
            ([new Uri(doc).AbsoluteUri], null, Hash(Encoding.UTF8.GetBytes(doc)))
        };
        foreach (var (args, invitation, document) in inputs)
        {
            File.Delete(site.Trace);
            using var launcher = Delegate(args);
            launcher.EndInput();
            var answer = JsonSerializer.Deserialize<Observation>(launcher.Finish())!;
            Require(answer.Child != launcher.Id && answer.Batch == batch &&
                    answer.Invitation == invitation && answer.Document == document);
            Require(Events.SequenceEqual(["prepare", "verify installer", "prepare", "verify installer", "dispatch"]));
            Require(Hash(Read(site.Artifact, 4096)) == batch && File.GetLastWriteTimeUtc(site.Artifact) == first);
            Absent(Ready);
            Absent(doc);
        }
        Console.WriteLine($"{inputs.Length} delegated installer probe observations reused one unchanged fixture manifest.");
    }

    [DllImport("libc")]
    private static extern int link(string path, string alias);

    private void NegativeCases()
    {
        int count = 0;
        void Block(params string[] args)
        {
            File.Delete(site.Trace);
            Refused(Role(Launcher, args));
            Require(!Events.Contains("dispatch"));
            count++;
        }
        using (OldOwner()) Block();
        foreach (string bad in new[] { "--install=1", "file://remote.example/return.labyrinth", "labyrinth://join/a?t=1",
                     "https://other.example/#room", "../return.labyrinth", "/tmp/../a.labyrinth", "//host/s.labyrinth" })
            Block(bad);
        Block("two", "rooms");
        foreach (string reason in new[] { "incomplete", "invalid digest", "drift", "wrong batch",
                     "older installer", "changed installer" })
        {
            File.WriteAllText(site.Control, reason);
            Block();
            File.Delete(site.Control);
        }

        // The state replacement is semantically equivalent JSON. A lease
        // replacement has identical bytes but a distinct file identity.
        foreach (string path in new[] { site.State, site.Lock })
        {
            File.Delete(site.Trace);
            File.WriteAllText(site.Control, "during prepare");
            using var moving = Delegate();
            Require(moving.Line() == "during prepare");
            File.Move(path, path + ".held");
            File.WriteAllText(path, path == site.State ? File.ReadAllText(path + ".held") + "\n" : "");
            moving.EndInput("continue\n"u8.ToArray());
            Require(moving.Finish(74, "Starter probe refused").Length == 0 && Events.SequenceEqual(["prepare"]));
            File.Move(path + ".held", path, overwrite: true);
            File.Delete(site.Control);
            count++;
        }

        var original = File.ReadAllText(site.State);
        foreach (string invalid in new[]
        {
            original.Replace("\"profile\":7", "\"profile\":11"),
            original.Replace("\"sequence\":11", "\"sequence\":10"),
            original.Replace("\"sequence\":11", "\"sequence\":11,\"sequence\":11"),
            original.Replace("\"blocked\":null", $"\"blocked\":{Build}"),
            original.Replace("\"staged\":null", "\"staged\":20"),
            original.Replace(proof, new string('0', 64)),
            original.Replace("\"profile\":7", "\"profile\":8"),
            original + new string(' ', 4097)
        })
        {
            Require(invalid != original);
            File.WriteAllText(site.State, invalid);
            Block();
            Require(Events.Length == 0 && File.ReadAllText(site.State) == invalid);
        }
        File.WriteAllText(site.State, original);
        var alias = site.State + ".alias";
        Require(link(site.State, alias) == 0);
        Block();
        File.Delete(alias);
        File.Move(site.State, alias);
        File.CreateSymbolicLink(site.State, alias);
        Block();
        File.Delete(site.State);
        File.Move(alias, site.State);
        foreach (string path in new[] { site.Artifact, Path.Combine(site.Current, "InstallerProbe.dll"),
                     Path.Combine(site.Version, "client/assets/gouache.wgsl") })
        {
            var bytes = File.ReadAllBytes(path);
            File.WriteAllText(path, "damaged fixture");
            Block();
            Require(File.ReadAllText(path) == "damaged fixture");
            File.WriteAllBytes(path, bytes);
        }
        Console.WriteLine($"{count} active-path refusal checks prevented dispatch.");
    }
}
