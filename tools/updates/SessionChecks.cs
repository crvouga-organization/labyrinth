using System.Text;
using Labyrinth.Bootstrap;
using static Labyrinth.Bootstrap.Wire;
using static Rehearsal.Example;
using static Rehearsal.Program;

namespace Rehearsal;

internal static class SessionChecks
{
    private sealed class Pause(Feed feed) : IChannel, IDisposable
    {
        internal readonly ManualResetEventSlim Started = new(), Resume = new();
        public byte[] Pointer() => feed.Pointer();
        public byte[] Proof(ulong id, string platform) => feed.Proof(id, platform);
        public Stream OpenRange(ulong id, string platform, long offset, long length, long total)
        {
            Started.Set();
            if (!Resume.Wait(TimeSpan.FromSeconds(10))) throw new IOException("Test transfer stalled.");
            return feed.OpenRange(id, platform, offset, length, total);
        }
        public void Dispose() { Started.Dispose(); Resume.Dispose(); }
    }

    private static MemoryStream Documents(params string[] values)
    {
        var data = new MemoryStream();
        foreach (string value in values) WriteFrame(data, Encoding.UTF8.GetBytes(value));
        data.Position = 0;
        return data;
    }

    private static void BadDocuments()
    {
        foreach (string text in new[] { "labyrinth://join/harbor?ticket=bad", "https://other.invalid/#harbor",
            "https://labyrinth.chrisvouga.dev/#harbor?seat=bad", "https://bad@labyrinth.chrisvouga.dev/#room",
            "https://labyrinth.chrisvouga.dev/?ticket=bad#room", "labyrinth://join/a/b", "labyrinth://join/UPPER",
            "hello.labyrinth", "file:///tmp/a.labyrinth", "//tmp/name.labyrinth", "/tmp/../bad.labyrinth",
            "/bad\nname.labyrinth", "/tmp/other.file", "--join" })
        {
            using var source = Documents(text);
            using var target = new MemoryStream();
            Reject<InvalidDataException>(() => DesktopLaunch.Forward(source, target, default));
            Check(target.Length == 0, "No malformed document forwarded");
        }
        Reject<DecoderFallbackException>(() =>
            DesktopLaunch.Forward(new MemoryStream([1, 0, 0, 0, 255]), Stream.Null, default));
        Reject<InvalidDataException>(() =>
            DesktopLaunch.Forward(new MemoryStream([1, 32, 0, 0]), Stream.Null, default));
        Reject<EndOfStreamException>(() =>
            DesktopLaunch.Forward(new MemoryStream([40, 0, 0, 0, 32]), Stream.Null, default));
    }

    private static void AwaitStage(Func<Status> snapshot, Func<State> reopen, ulong expected)
    {
        // Verification and durable publication continue after the last range arrives.
        bool finished = SpinWait.SpinUntil(() => snapshot().State is not ("checking" or "downloading"),
            TimeSpan.FromSeconds(10));
        var status = snapshot();
        Check(finished && status.State == "staged" && status.Id == expected,
            $"Expected stage {expected}, got {(finished ? "terminal" : "timeout")} {status.State} " +
            $"{status.Id} at {status.Downloaded}/{status.Total} bytes");
        var state = reopen();
        Check(state.Eligible(Selection.Update)?.Key.Id == expected && state.High?.Id == expected,
            $"Expected durable stage {expected}, got {state.Staged?.Key.Id.ToString() ?? "none"}, blocked={state.Blocked}");
    }

    internal static void Retry(Client client, Feed feed, ulong expected)
    {
        var active = client.Active;
        client.Mode("commands");
        Store(client.Fixture("commands"), new Script([], [new("retry", ""), new("status", "")]));
        using var player = client.Open().Launch(Selection.Current);
        using var control = new SessionControl(client.Open(), player, feed);
        Check(client.State.Blocked && control.Next() == Decision.Continue, "Explicit player retry requested");
        AwaitStage(() => control.Snapshot, () => client.Open().Read(), expected);
        Check(control.Next() == Decision.Continue && control.Next() == Decision.Closed && player.Wait() == 0,
            "Retry kept the player running until normal exit");
        Check(Load<Reply[]>(client.Fixture("replies")) is
            [{ Command: "retry", Accepted: true }, { Command: "status", State: "staged", Accepted: true } status] &&
            status.Id == expected && !client.State.Blocked && client.Active == active, "Retry left activation to the next launch");
        client.Mode("exit");
    }

    internal static void Run(string root, Payload a, Payload b, Verifier verifier, Feed feed)
    {
        BadDocuments();
        var client = new Client(Path.Combine(root, "controls"), verifier, 4);
        var install = client.Install;
        feed.Publish(a);
        install.Stage(feed);
        string first = Guid.NewGuid().ToString("D"), second = Guid.NewGuid().ToString("D");
        string[] links = [Client.Invite, "https://labyrinth.chrisvouga.dev/#harbor", Path.Combine(root, "quiet bay.labyrinth")];
        Request[] script = [new("join", ""), new("join", "stale"), new("previous", ""),
            new("profile", "", "../escape"), new("profile", "", first), new("profile", "", first),
            new("join", ""), new("status", ""), new("join", ""), new("retry", ""),
            new("status", ""), new("profile", "", second), new("status", ""), new("unsupported", "")];
        Check(DesktopLaunch.CheckInvitation(links[1]) == Client.Invite, "Canonical public invitation");
        Store(client.Fixture("commands"), new Script([Client.Invite, Client.Invite, links[2]], script));
        client.Mode("commands");
        using (var stream = Documents(links))
        using (var player = install.Launch(Selection.Update, documents: stream))
        using (var pause = new Pause(feed))
        using (var control = new SessionControl(install, player, pause))
        {
            string fresh = Path.Combine(client.Profile, "fresh");
            void Next() => Check(control.Next() == Decision.Continue, "Command completed without closing the player");
            Next(); Next(); Next(); Next(); Next();
            Check(client.Active.Fresh && File.Exists(fresh), "Unpublished profile and stale messages left receipt intact");
            Store(Path.Combine(client.Data, first, "room.save"), a.Build.Schema);
            Next();
            Check(!client.Active.Fresh && !File.Exists(fresh) && client.Active.Profile.ToString("D") == first,
                "First real profile became durable after publish");
            feed.Offline = true;
            Next(); Next();
            feed.Publish(b);
            Next();
            Check(pause.Started.Wait(5000), "Stale join triggered background download");
            Next(); Next();
            Store(Path.Combine(client.Data, second, "room.save"), a.Build.Schema);
            Next();
            pause.Resume.Set();
            AwaitStage(() => control.Snapshot, () => client.Open().Read(), b.Build.Id);
            Next(); Next();
            Check(control.Next() == Decision.Closed && player.Wait() == 0, "Normal supervised player exit");
            var replies = Load<Reply[]>(client.Fixture("replies"));
            Check(replies.Select(r => r.Accepted).SequenceEqual(
                [true, false, false, false, false, true, false, true, false, false, true, true, true, false]),
                "Fresh, stale, offline, busy and unknown command admission");
            Check(replies[7].State == "offline" && replies[10].State == "downloading" &&
                replies[12] == new Reply("status", true, "staged", b.Build.Id, b.Archive.Length, b.Archive.Length),
                "Status tracks actual verified ranges and signed identity");
            Check(client.Active.Profile.ToString("D") == second && client.Active.App.Key.Id == a.Build.Id,
                "Selection during background transfer survived staging");
        }
        client.Mode("normal");
        using (var updated = install.Launch(Selection.Update))
        using (var check = new SessionControl(install, updated, feed))
        {
            Check(client.Active.Profile.ToString("D") == second && client.State.Previous?.Profile == client.Active.Profile,
                "Candidate inherited the chosen GUID");
            check.Start(TimeSpan.FromMilliseconds(80));
            Check(SpinWait.SpinUntil(() => check.Snapshot.State == "current", TimeSpan.FromSeconds(5)), "Launch check");
            feed.Offline = true;
            Check(SpinWait.SpinUntil(() => check.Snapshot.State == "offline", TimeSpan.FromSeconds(5)), "Periodic check");
            Check(client.Active.App.Key.Id == b.Build.Id && updated.OwnsLease, "Offline check left solo play intact");
        }
        feed.Publish(a);
        var interrupted = new Client(Path.Combine(root, "unselected"), verifier, 5);
        interrupted.Install.Stage(feed);
        using (interrupted.Install.Launch(Selection.Update)) { }
        var original = interrupted.Active;
        string marker = Path.Combine(interrupted.Profile, "fresh");
        File.Delete(marker);
        Reject<FileNotFoundException>(() => interrupted.Open().Recover());
        File.WriteAllText(marker, first);
        Reject<InvalidDataException>(() => interrupted.Open().Recover(), "receipt");
        File.WriteAllText(marker, original.Profile.ToString("D"));
        foreach (string id in new[] { first, second }) Store(Path.Combine(interrupted.Data, id, "room.save"), a.Build.Schema);
        Reject<InvalidDataException>(() => interrupted.Open().Recover(), "ambiguous");
        Check(interrupted.Active == original, "No implicit selection from missing or ambiguous progress");
        File.Delete(Path.Combine(client.Profile, "room.save"));
        Reject<FileNotFoundException>(() => client.Open().Launch(Selection.Current));
        Check(!client.Active.Fresh, "Missing published history never becomes a new game");
    }
}
