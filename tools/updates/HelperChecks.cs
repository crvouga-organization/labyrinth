using System.Security.Cryptography;
using Labyrinth.Bootstrap;
using static Labyrinth.Bootstrap.Wire;
using static Rehearsal.Example;
using static Rehearsal.Program;

namespace Rehearsal;

internal static class HelperChecks
{
    // This is the rehearsal assembly's entry point in a throwaway package.
    // Production has no way to read these fixture keys or invoke this code.
    internal static int Worker()
    {
        try
        {
            var app = new DirectoryInfo(Environment.CurrentDirectory);
            var root = app.Parent!.Parent!.Parent!;
            var sandbox = root.Parent!;
            Require(sandbox.Parent?.FullName == Path.TrimEndingDirectorySeparator(Path.GetTempPath()) &&
                sandbox.Name.StartsWith("lab-ota-case-", StringComparison.Ordinal) && app.Name == "app" &&
                app.Parent!.Parent!.Name == "versions" && File.Exists(Path.Combine(root.FullName, "fixture", "mode")),
                "No private rehearsal sandbox.");
            using var key = ECDsa.Create();
            key.ImportSubjectPublicKeyInfo(Disk.Read(Path.Combine(root.FullName, "fixture", "public"), 256), out _);
            var install = Installed.Open(root.FullName, new Verifier(key), initialize: false);
            return Handoff.Serve(install, new Feed(Path.Combine(sandbox.FullName, "feed")));
        }
        catch (Exception e) when (e is IOException or InvalidDataException or OperationCanceledException)
        {
            return 18;
        }
    }

    private static void Entry(string root, Verifier verifier)
    {
        Check(Startup.Parse([]) == new Startup(false, null, false) &&
            Startup.Parse(["--open-stream", "--join", Client.Invite]) == new Startup(true, Client.Invite, false) &&
            Startup.Parse(["--join", "https://labyrinth.chrisvouga.dev/#harbor"]).Invitation ==
                "https://labyrinth.chrisvouga.dev/#harbor",
            "Supervisor accepts documented starts");
        foreach (string[] args in new string[][] {
            ["--join", Client.Invite + "?seat=bad"], ["--open-stream", "--install"], ["--session", "--join", Client.Invite],
            ["--root", root], ["--verify-channel"], ["--open-stream", "--open-stream"], ["/tmp/file.labyrinth"] })
            Reject<InvalidDataException>(() => Startup.Parse(args));
        string empty = Path.Combine(root, "first", "install");
        Reject<DirectoryNotFoundException>(() => Installed.Open(empty, verifier, initialize: false));
        Check(!Path.Exists(empty), "A helper cannot create a fresh installation.");
        var fresh = Installed.Open(empty, verifier, initialize: true);
        Check(fresh.Read().Active == null, "Explicit first initialization.");
        using (fresh.Supervise()) Reject<IOException>(() => fresh.Supervise());
        string path = Path.Combine(empty, "state.json");
        File.Delete(path);
        Reject<FileNotFoundException>(() => Installed.Open(empty, verifier, initialize: true));
        Check(!Path.Exists(path), "A missing active pointer never reinitializes the installation.");
        string ambiguous = Path.Combine(root, "empty");
        Disk.Create(ambiguous);
        Reject<FileNotFoundException>(() => Installed.Open(ambiguous, verifier, initialize: true));
        Check(!Directory.EnumerateFileSystemEntries(ambiguous).Any(), "An existing empty directory stays untouched.");
        string untrusted = Path.Combine(root, "work", "path");
        Directory.CreateDirectory(untrusted);
        File.WriteAllText(Path.Combine(root, "work", ".git"), "checkout");
        string rejected = Path.Combine(untrusted, "another", "install");
        Reject<InvalidDataException>(() => Installed.Open(rejected, verifier, true));
        Check(!Directory.Exists(Path.GetDirectoryName(rejected)), "Refuse a worktree before creating any private path.");
    }

    internal static void Run(string root, Payload a, Payload b, Verifier verifier, Feed feed, byte[] key)
    {
        Entry(root, verifier);
        var client = new Client(Path.Combine(root, "helper"), verifier, 8);
        File.WriteAllBytes(client.Fixture("public"), key);
        var local = Startup.Parse([]);
        var hosted = Startup.Parse(["--join", Client.Invite]);
        int Start(Startup start) => Installed.Run(client.Open(), feed, start);
        client.Mode("exit");
        feed.Publish(a);
        var first = Restart.At(client, key, Step.ReplacingBootstrap);
        Check(first.Active == null && first.Blocked && first.Pending == null, "Interrupted initial helper stayed blocked.");
        Reject<InvalidDataException>(() => Start(local), "blocked");
        Check(Start(Startup.Parse(["--install"])) == 0 && client.Active.App.Key.Id == a.Build.Id,
            "Explicit first-install retry launched the signed helper and committed A.");
        byte[] bytes = RandomNumberGenerator.GetBytes(1024);
        var save = new Save(a.Build.Schema, 817, Hash(bytes), 1, 98, 19, 1);
        client.AddProgress(save, bytes);
        var active = client.Active;
        string original = Disk.Fingerprint(client.Data);
        var prior = client.State;
        Restart.Documents(client);
        Check(client.State == prior && Disk.Fingerprint(client.Data) == original, "Document delivery preserved the active pair.");
        var proof = Decode<Envelope>(b.Proof);
        feed.Publish(b with { Proof = Encode(proof with { ArchiveBundle = proof.Bundle }) });
        Reject<InvalidDataException>(() => Start(hosted), "signature");
        Check(Start(local) == 0 && feed.Bytes == 0 && client.State == prior && Disk.Fingerprint(client.Data) == original,
            "Untrusted signatures cannot replace a valid high-water mark or prevent verified solo play.");
        feed.Publish(a);
        // Change only the channel after the selected helper proved its
        // identity. Hosted admission must be repeated inside that helper.
        var changing = client.Open(step =>
        {
            if (step == Step.BootstrapReady) feed.Publish(b);
        });
        File.Delete(client.Fixture("observed"));
        Reject<InvalidDataException>(() => Installed.Run(changing, feed, hosted), "failed");
        Check(client.State.High?.Id == b.Build.Id && client.Active == active && client.State.Pending == null &&
            !File.Exists(client.Fixture("observed")), "A late promotion stopped stale admission before launch.");
        client.Open().Stage(feed);

        using (client.Install.Supervise())
        {
            var (pending, _) = client.Install.Reserve(Selection.Update, false, false, active.Generation);
            var offer = new Offer(pending, Environment.ProcessId, null);
            var identity = Handoff.Message(offer, "ready");
            Handoff.Confirm(identity, offer, "ready");
            foreach (var mismatch in new[] { identity with { Nonce = new string('0', 64) },
                identity with { Key = active.App.Key }, identity with { Child = identity.Child + 1 },
                identity with { Phase = "closed" }, identity with { Generation = active.Generation } })
                Reject<InvalidDataException>(() => Handoff.Confirm(mismatch, offer, "ready"), "different launch");
            Reject<InvalidDataException>(() => client.Open().Claim(offer), "unowned");
            Reject<InvalidDataException>(() => client.Open().Launch(Selection.Update), "unowned");
            Reject<InvalidDataException>(() => client.Open().Stage(feed), "recover");
        }
        Check(client.Open().Recover().Blocked && client.Active == active, "Rejected handoff blocked B only.");
        client.Open().Stage(feed, retry: true);

        foreach (var step in new[] { Step.ReplacingBootstrap, Step.BootstrapReady })
        {
            var state = Restart.At(client, key, step);
            Check(state.Active == active && state.Pending == null && state.Blocked && state.Trial == null &&
                Disk.Fingerprint(client.Data) == original, "Interrupted helper handoff before launch.");
            Check(Start(local) == 0 && client.Active == active, "A remains usable after interrupted replacement.");
            client.Open().Stage(feed, retry: true);
        }
        client.Mode("candidate-exit");
        Check(Start(local) == 0 && client.Active == active && client.State.Blocked,
            "A verified helper recovers locally when B fails its trial.");
        client.CheckProgress(save);
        SessionChecks.Retry(client, feed, b.Build.Id);
        Check(Start(local) == 0 && client.Active.App.Key.Id == b.Build.Id && client.State.Previous == active,
            "A complete helper and profile switch committed B.");
        client.CheckProgress(save with { Schema = b.Build.Schema });
        string host = Path.Combine(root, "host");
        Store(Path.Combine(host, "room"), new Room("harbor", 14, save, [new Seat(client.Seat, Hash(client.Ticket))]));
        Store(Path.Combine(host, "build"), b.Build);
        Check(Start(hosted) == 0 && Load<Witness>(client.Fixture("observed")).Seat == client.Seat,
            "Fresh hosted dispatch admitted the matching seat.");
        feed.Offline = true;
        Reject<ChannelUnavailable>(() => Start(hosted));
        Check(Start(local) == 0, "Verified local play without admission.");
        feed.Offline = false;
        var updated = client.Active;
        client.Mode("previous-crash");
        Reject<InvalidDataException>(() => Start(local), "failed");
        Check(client.Active == updated, "An abnormal exit cannot authorize rollback.");
        client.Mode("previous-write");
        Reject<InvalidDataException>(() => Start(local), "failed");
        Check(client.Active == updated && client.State.Previous == active &&
            Disk.Fingerprint(client.Install.Profile(active)) == original,
            "Interrupted rollback writes cannot touch the preserved generation.");
        client.Mode("previous-close");
        Check(Start(local) == 0 && client.Active.App == active.App && client.Active.Profile == active.Profile &&
            client.Active.Generation != active.Generation && client.State.Blocked &&
            client.State.Previous == updated && Disk.Fingerprint(client.Data) == original,
            "Acknowledged previous request launched the exact A helper after clean closure.");
        Reject<InvalidDataException>(() => Start(hosted), "blocked");
    }
}
