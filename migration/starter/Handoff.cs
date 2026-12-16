using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;
using static Labyrinth.Migration.Starter.Local;

namespace Labyrinth.Migration.Starter;

// The installer owner must authenticate the complete *current* distribution and
// bind it to the prepared batch. Neither a version path nor a test key is an
// option on any of the three installed command lines.
public sealed record VerifiedInstaller(ulong Build, string ProofSha256, string BatchSha256,
    string Directory, string Executable);

public sealed class Handoff(
    Func<string, ulong, string> verifyTransition,
    Func<string, string, ulong, ulong, string> prepare,
    Func<string, VerifiedInstaller> verifyInstaller,
    Action<ProcessStartInfo, byte[]> runToCompletion,
    Action<ulong, string> verifyExistingChart)
{
    private sealed record Slot(ulong Build, ulong Profile);
    private sealed record State(Slot? Active, Slot? Previous, ulong? Staged, Slot? Testing,
        ulong? Blocked, ulong High, string Digest, ulong Sequence);

    private static readonly JsonSerializerOptions Strict = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase, AllowDuplicateProperties = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, MaxDepth = 3,
        RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true
    };

    private static State Read(string root, byte[] bytes, ulong build, string proof)
    {
        var state = JsonSerializer.Deserialize<State>(bytes, Strict) ?? throw new InvalidDataException();
        Require(state.High == build && build > 0 && Digest(proof) && proof == state.Digest &&
                (state.Blocked == null || state.Blocked > 0 && state.Blocked < build));
        var profiles = new HashSet<ulong>();
        foreach (var slot in new[] { state.Active, state.Previous, state.Testing })
        {
            if (slot == null) continue;
            Require(slot.Build > 0 && slot.Build <= build && slot.Profile > 0 &&
                    slot.Profile <= state.Sequence && profiles.Add(slot.Profile));
            DirectoryTree(Path.Combine(root, "saves", slot.Profile.ToString()));
        }
        if (state.Previous is { } previous)
            Require(state.Active != null && previous.Profile < state.Active.Profile &&
                    previous.Build != state.Active.Build);
        return state;
    }

    // Called in a version's actual bin/launcher, bin/server or bin/client.
    // Only the first runs without the old starter's session lock already held.
    public int Run(string[] args)
    {
        string exe = Environment.ProcessPath ?? throw new InvalidDataException();
        string role = Path.GetFileName(exe);
        var bin = Directory.GetParent(exe)!;
        var version = bin.Parent!;
        Require(role is "launcher" or "server" or "client" &&
                bin.Name == "bin" && version.Parent?.Name == "versions");
        string root = version.Parent!.Parent!.FullName;
        ulong build = Number(version.Name);
        DirectoryTree(root, privateRoot: true);
        DirectoryTree(bin.FullName);

        bool delegated = role == "launcher";
        string session = Path.Combine(root, "session.lock");
        using var lease = Session(session, delegated);
        string statePath = Path.Combine(root, "state.json");
        byte[] bytes = Local.Read(statePath, 4096);
        string stamp = Hash(bytes);
        string CheckProof()
        {
            string digest = verifyTransition(version.FullName, build);
            Require(digest == Hash(Local.Read(Path.Combine(version.FullName, "channel.json"), 2 << 20)));
            return digest;
        }
        string proof = CheckProof();
        var state = Read(root, bytes, build, proof);

        if (!delegated)
        {
            Require(Environment.CurrentDirectory == version.FullName && state.Staged == build &&
                    state.Active?.Build != build && state.Previous?.Build != build);
            if (role == "server" && args is ["--create-world", var digits, var chart])
            {
                Require(state.Testing == null);
                Trial.Survey(root, digits, chart, verifyExistingChart);
                return 0;
            }
            var testing = state.Testing ?? throw new InvalidDataException();
            Require(testing.Build == build && testing.Profile == state.Sequence);
            Absent(Path.Combine(root, "ready"));
            return Trial.Close(role, args, root, testing.Profile, stamp);
        }

        var active = state.Active ?? throw new InvalidDataException();
        Require(active.Build == build && state.Testing == null && state.Staged == null);
        var request = OpenRequest.Parse(args);
        void Recheck()
        {
            SameLock(session, lease);
            Require(Hash(Local.Read(statePath, 4096)) == stamp && CheckProof() == proof);
        }

        string Prepare()
        {
            string manifest = prepare(root, stamp, build, active.Profile);
            Require(Digest(manifest));
            Recheck();
            return manifest;
        }

        string batch = Prepare();
        var current = verifyInstaller(batch);
        Require(current.Build > build && Digest(current.ProofSha256) && current.BatchSha256 == batch);
        Require(Prepare() == batch);
        // A retry can take time. Check the original selection, approved bytes
        // and durable batch again under the same lease before starting a process.
        Require(verifyInstaller(batch) == current);
        var start = request.Command(current, root);
        SameLock(session, lease);
        Require(Hash(Local.Read(statePath, 4096)) == stamp);
        runToCompletion(start, request.DocumentFrame());
        return 0;
    }
}
