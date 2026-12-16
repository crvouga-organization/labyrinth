using System.Diagnostics;
using Labyrinth.Bootstrap;
using static Rehearsal.Example;
using static Rehearsal.Program;

namespace Rehearsal;

internal static class Recovery
{
    internal static void Resume(Client client, Feed feed, Payload a, Payload b, PublisherFixture signer, Save save)
    {
        var active = client.Active;
        string oldApp = Disk.Fingerprint(client.App(active.App));
        string oldData = Disk.Fingerprint(client.Data);
        feed.Offline = true;
        Reject<IOException>(() => client.Install.Launch(Selection.Current, feed, Client.Invite), "unavailable");
        using (client.Install.Launch(Selection.Current))
        {
            Reject<IOException>(() => client.Open().Recover());
            Reject<IOException>(() => client.Open().Launch(Selection.Current));
            feed.Publish(b);
            const int partial = 123457;
            feed.CutAfter = partial;
            Reject<EndOfStreamException>(() => client.Open().Stage(feed));
            Check(feed.Bytes == partial && client.State.Staged == null && client.State.High?.Id == b.Manifest.Id,
                "Interrupted range pinned signed B without publication");
            feed.Publish(a);
            Reject<InvalidDataException>(() => client.Open().Stage(feed), "older");
            var conflicting = b.Manifest with { Generator = b.Manifest.Generator + 1 };
            feed.Publish(b with { Proof = signer.Sign(conflicting) });
            Reject<InvalidDataException>(() => client.Open().Stage(feed), "conflicting");
            feed.Publish(b);
            var watch = Stopwatch.StartNew();
            var stats = client.Open().Stage(feed);
            Check(feed.Ranges[0].Offset == 2L * Channel.Chunk + partial &&
                stats.Downloaded == feed.Bytes && stats.Reused == 2L * Channel.Chunk + partial &&
                feed.Bytes + stats.Reused == b.Archive.Length, "Reused signed chunks and resumed prefix");
            Reject<IOException>(() => client.Open().Launch(Selection.Update));
            Check(client.Active == active && Disk.Fingerprint(client.App(active.App)) == oldApp &&
                Disk.Fingerprint(client.Data) == oldData, "Background stage leaves running A and profile untouched");
            Console.WriteLine($"B  {b.Archive.Length} bytes = {partial} before cut + {stats.Downloaded} resumed + " +
                $"{stats.Reused - partial} reused from A. Resume and stage {watch.Elapsed.TotalMilliseconds:F0} ms.");
        }
        Reject<InvalidDataException>(() => client.Open().Launch(Selection.Current, feed, Client.Invite), "update required");
        var activation = Stopwatch.StartNew();
        using (client.Open().Launch(Selection.Update))
        {
            Console.WriteLine($"B  {activation.Elapsed.TotalMilliseconds:F0} ms from closed player to acknowledged test session.");
            Check(client.Active.Profile == active.Profile && client.Active.Generation != active.Generation &&
                client.State.Previous == active && client.State.Trial == null, "One pointer pairs app and private generation");
            client.CheckProgress(save with { Schema = 2 });
            client.CheckProgress(save.Other() with { Schema = 2 });
            Check(Disk.Fingerprint(client.Install.Profile(active)) == oldData, "Old generation remained byte-identical");
        }
        // The simulated host still runs A, even though the channel now says B.
        Reject<InvalidDataException>(() => client.Open().Launch(Selection.Current, feed, Client.Invite), "authority");
        Reject<InvalidDataException>(() => client.Open().Launch(Selection.Current, feed,
            Client.Invite + "?ticket=bad"), "invitation");
        Check(client.State.Active?.App.Key.Id == b.Manifest.Id, "Failed join does not switch builds");
    }

    internal static void Damaged(Client client, Feed feed, Payload b, byte[] publicKey)
    {
        var old = client.Active;
        string bank = Path.Combine(client.Root, "chunks");
        string changed = b.Package.Chunks[2];
        string partial = Path.Combine(bank, changed + ".part");
        var state = Restart.At(client, publicKey, Step.Downloading, true);
        Check(state.Active == old && state.Staged == null && new FileInfo(partial).Length == 65536,
            "Actual failed file write preserved A and a bounded prefix");
        Reject<IOException>(() => Disk.Space(client.Root, long.MaxValue), "space");

        // A damaged prefix cannot poison a successful resume or the cache.
        Corrupt(partial);
        Reject<InvalidDataException>(() => client.Open().Stage(feed), "damaged update chunk");
        Check(!File.Exists(partial) && client.Active == old, "Removed bad partial only");
        string archive = feed.Archive(b.Manifest.Id);
        var original = File.ReadAllBytes(archive);
        Corrupt(archive, 2 * Channel.Chunk);
        Reject<InvalidDataException>(() => client.Open().Stage(feed), "damaged update chunk");
        File.WriteAllBytes(archive, original);
        state = Restart.At(client, publicKey, Step.PublishingVersion);
        Check(state.Active == old && state.Staged == null &&
            !Directory.EnumerateDirectories(Path.Combine(client.Root, "versions"), ".stage-*").Any(),
            "Interrupted helper publication keeps old pair and releases stage space");
        string cached = Path.Combine(bank, b.Package.Chunks[0]);
        Corrupt(cached);
        feed.Bytes = 0;
        var repaired = client.Open().Stage(feed);
        Check(repaired.Downloaded == Channel.Chunk && feed.Bytes == repaired.Downloaded &&
            client.Active == old, "Only damaged cache part redownloaded");

        string Staged() => client.App(client.State.Staged!);
        string helper = Path.Combine(Staged(), Channel.Helper);
        Corrupt(helper);
        Reject<InvalidDataException>(() => client.Open().Launch(Selection.Update), "application digest");
        Check(client.Open().Stage(feed).Downloaded == 0, "Helper repaired from verified cached chunks");
        File.Delete(Path.Combine(Staged(), Channel.Player));
        Reject<InvalidDataException>(() => client.Open().Launch(Selection.Update), "missing");
        client.Open().Stage(feed);
        File.CreateSymbolicLink(Path.Combine(Staged(), "link"), Path.Combine(client.Root, "fixture", "mode"));
        Reject<InvalidDataException>(() => client.Open().Launch(Selection.Update), "link");
        client.Open().Stage(feed);
        string privateLink = Path.Combine(client.Profile, "link");
        File.CreateSymbolicLink(privateLink, Path.Combine(client.Root, "private", "return"));
        Reject<InvalidDataException>(() => client.Open().Launch(Selection.Update), "link");
        File.Delete(privateLink);
        Check(client.State.Trial == null && client.Active == old, "Link never copied into a launch");
    }

    internal static void Trials(Client client, Feed feed, Payload b, byte[] publicKey, Save save)
    {
        var old = client.Active;
        string before = Disk.Fingerprint(client.Data);
        foreach (var step in new[] { Step.Starting, Step.Committing })
        {
            State state = Restart.At(client, publicKey, step);
            Check(state.Active == old && state.Trial == null && state.Blocked, "Uncommitted trial blocked on restart");
            Reject<InvalidDataException>(() => client.Open().Stage(feed), "blocked");
            client.Open().Stage(feed, retry: true);
        }
        File.WriteAllBytes(client.Fixture("public"), publicKey);
        client.Mode("candidate-exit");
        Check(Installed.Run(client.Open(), feed, Startup.Parse([])) == 0 && client.Active == old &&
            client.State.Blocked, "Automatic local recovery from a failed update");
        client.CheckProgress(save);
        client.Open().Stage(feed, retry: true);
        foreach (string mode in new[] { "conversion", "crash", "disconnect", "frame", "absent", "stale", "unreadable",
            "digest", "nonce", "profile", "build", "scope", "oversize", "lease" })
        {
            client.Mode(mode);
            void Trial() { using var child = client.Open().Launch(Selection.Update); }
            if (mode is "conversion" or "crash") Reject<EndOfStreamException>(Trial);
            else if (mode == "disconnect") Reject<IOException>(Trial);
            else Reject<InvalidDataException>(Trial, mode switch
            {
                "frame" => "rendered frame",
                "absent" or "stale" => "authority",
                "unreadable" or "digest" => "progress",
                "lease" => "lease",
                "oversize" => "message size",
                _ => "stale trial"
            });
            client.Mode("normal");
            Check(client.State.Blocked && client.State.Trial == null && client.Active == old &&
                Disk.Fingerprint(client.Data) == before, "Trial failure retains old app/profile: " + mode);
            Reject<InvalidDataException>(() => client.Open().Stage(feed), "blocked");
            Reject<InvalidDataException>(Trial, "eligible");
            if (mode == "crash")
            {
                // An unsuccessful retry is still blocked, including after restart.
                using (client.Open().Launch(Selection.Current)) client.CheckProgress(save);
                Corrupt(Path.Combine(client.App(client.State.Staged!), Channel.Player));
                File.Delete(Path.Combine(client.Root, "chunks", b.Package.Chunks[2]));
                feed.CutAfter = 17;
                Reject<EndOfStreamException>(() => client.Open().Stage(feed, retry: true));
                Check(client.Open().Recover().Blocked, "Interrupted manual repair stayed blocked");
            }
            client.Open().Stage(feed, retry: true);
        }
        var committed = Restart.At(client, publicKey, Step.Active);
        Check(committed.Active?.App.Key.Id == b.Manifest.Id && !committed.Blocked &&
            committed.Trial == null && committed.Previous == old, "Durably published pair survives process interruption");
        using (client.Open().Launch(Selection.Current)) client.CheckProgress(save with { Schema = 2 });
        Check(Disk.Fingerprint(client.Install.Profile(old)) == before, "All failed trials preserved old progress");
    }

    private static void Corrupt(string path, int? offset = null)
    {
        byte[] bytes = File.ReadAllBytes(path);
        bytes[offset ?? bytes.Length / 2] ^= 1;
        File.WriteAllBytes(path, bytes);
    }

    internal static void Previous(Client client, Feed feed, Save save)
    {
        Player? Handle(Player player)
        {
            using var control = new SessionControl(client.Open(), player, feed);
            return control.Next() == Decision.Previous
                ? client.Open().Launch(Selection.Previous) : null;
        }
        var updated = client.Active;
        var previous = client.State.Previous;
        string original = Disk.Fingerprint(client.Data);
        var unchanged = client.State;
        Check(client.Open().Stage(feed) == default && client.State == unchanged,
            "An already active signed build never recopies progress");
        client.Mode("exit");
        using (var player = client.Open().Launch(Selection.Current))
            Check(Handle(player) == null && client.State == unchanged, "Normal exit");
        string app = Path.Combine(client.App(previous!.App), Channel.Player);
        byte[] intact = File.ReadAllBytes(app);
        Corrupt(app);
        client.Mode("previous");
        using (var player = client.Open().Launch(Selection.Current))
            Check(Handle(player) == null, "Refused damaged previous app");
        Check(!Load<bool>(client.Fixture("ack")) && client.Active == updated, "No closure for an unsafe rollback");
        File.WriteAllBytes(app, intact);
        foreach (var (mode, ack) in new[] { ("previous-stale", false), ("previous-crash", true), ("previous", true) })
        {
            File.Delete(client.Fixture("ack"));
            client.Mode(mode);
            using (var player = client.Open().Launch(Selection.Current))
            using (var fallback = Handle(player))
            {
                Check((fallback != null) == (mode == "previous"), "Only an acknowledged clean exit can roll back");
                Check(mode == "previous" ? client.Active.App == previous.App && client.Active.Profile == previous.Profile &&
                    client.Active.Generation != previous.Generation : client.Active == updated, "Rollback binding");
            }
            Check(Load<bool>(client.Fixture("ack")) == ack, "Matching IPC acknowledgement");
        }
        client.Mode("normal");
        Check(client.State.Blocked && client.State.Previous == updated &&
            Disk.Fingerprint(client.Install.Profile(updated)) == original, "Preserved newer profile after restoring A");
        client.CheckProgress(save);
        Reject<InvalidDataException>(() => client.Open().Stage(feed), "blocked");
        Reject<InvalidDataException>(() => client.Open().Launch(Selection.Current, feed, Client.Invite), "update required");
        Reject<InvalidDataException>(() => client.Open().Launch(Selection.Previous), "eligible");
        feed.Offline = true;
        using (client.Open().Launch(Selection.Current)) client.CheckProgress(save);
        feed.Offline = false;
    }
}
