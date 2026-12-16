using System;
using System.Collections.Concurrent;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Labyrinth.Contracts;
using Labyrinth.Player;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        const string SlotId = "a43861cf-a527-4a23-90b9-f4d26737c02e";
        const string OtherSlot = "08c55e7a-02f9-4493-a2ec-835267269823";
        static readonly string LaunchNonce = new string('e', 64);
        static readonly PlayBuild InstalledBuild = new PlayBuild(101, new string('a', 40), Rules.Protocol,
            new string('b', 64), checked((int)Rules.Generator), Rules.Schema);

        // No player process, OS handles, installed state or network. The
        // supervisor owns each reply until the test elects to deliver it.
        sealed class Supervisor
        {
            internal readonly LauncherController Control;
            internal TaskCompletionSource<string> Reply;
            internal string Request;
            internal int Count;

            internal Supervisor(bool active = true)
            {
                Control = new LauncherController(0, request =>
                {
                    Require(Reply == null || Reply.Task.IsCompleted, "concurrent launcher requests");
                    ++Count;
                    Request = request;
                    Reply = new TaskCompletionSource<string>();
                    return Reply.Task;
                });
                if (active) Control.Confirm(LaunchNonce, "true");
            }

            internal void Expect(string command, string profile = null)
            {
                string extra = profile == null ? "" : ",\"profile\":\"" + profile + "\"";
                Require(Request == "{\"command\":\"" + command + "\",\"nonce\":\"" + LaunchNonce + "\"" + extra + "}",
                    "wrong request or information outside the launcher contract");
            }

            internal void Answer(string command, bool approved = true)
            {
                Reply.SetResult("{\"command\":\"" + command + "\",\"nonce\":\"" + LaunchNonce +
                    "\",\"accepted\":" + (approved ? "true" : "false") + "}");
            }
        }

        static string StatusReply(string state, string downloaded = "10", string total = "20") =>
            "{\"command\":\"status\",\"nonce\":\"" + LaunchNonce + "\",\"accepted\":true,\"state\":\"" + state +
            "\",\"id\":102,\"downloaded\":" + downloaded + ",\"total\":" + total + "}";

        static void CheckRoomStorage(string root)
        {
            string install = Path.Combine(root, "room-storage");
            string lease = Path.Combine(install, "player.lock");
            string first = Path.Combine(install, "profiles", Guid.NewGuid().ToString("N"));
            string second = Path.Combine(install, "profiles", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(first);
            Directory.CreateDirectory(second);
            File.WriteAllText(lease, "");
            var before = Activation.Progress(first);
            string separate = Activation.HostedRoot(first, lease);
            string record = Path.Combine(separate, "rooms", "seat");
            Directory.CreateDirectory(Path.GetDirectoryName(record));
            File.WriteAllText(record, "first");
            Require(Activation.HostedRoot(second, lease) == separate, "update changed guest storage");
            File.WriteAllText(record, "second");
            Require(File.ReadAllText(Path.Combine(Activation.HostedRoot(first, lease), "rooms", "seat")) == "second" &&
                Activation.Progress(first) == before && Activation.Progress(second) == before,
                "rollback changed a guest reservation or a profile digest");
            Reject(() => Activation.HostedRoot(separate, lease), "room data in the profile slot");
            Reject(() => Activation.HostedRoot(first, Path.Combine(root, "player.lock")), "unrelated player lease");
            Reject(() => Activation.HostedRoot(first, Path.Combine(install, "writer.lock")), "wrong lease");
        }

        static void InstalledChecks(string root)
        {
            CheckRoomStorage(root);
            string data = Path.Combine(root, "generation");
            string slot = Path.Combine(data, SlotId);
            Directory.CreateDirectory(slot);
            string marker = Path.Combine(slot, "fresh");
            string save = Path.Combine(slot, "room.save");
            Reject(() => Activation.Fresh(data, SlotId), "missing history treated as fresh");
            Reject(() => Activation.Fresh(data, SlotId.ToUpperInvariant()), "noncanonical slot");
            foreach (string text in new[] { "", SlotId + "\n", "\uFEFF" + SlotId, OtherSlot, SlotId.ToUpperInvariant() })
            {
                File.WriteAllText(marker, text);
                Reject(() => Activation.Fresh(data, SlotId), "invalid fresh marker");
            }
            File.WriteAllText(marker, SlotId);
            Require(Activation.Fresh(data, SlotId), "explicit first installation rejected");
            File.WriteAllText(save, "published");
            Reject(() => Activation.Fresh(data, SlotId), "fresh with a checkpoint");
            File.Delete(save);
            Directory.CreateDirectory(Path.Combine(data, OtherSlot));
            Reject(() => Activation.Fresh(data, SlotId), "ambiguous history");
            Directory.Delete(Path.Combine(data, OtherSlot));
            string extra = Path.Combine(slot, "room.chart");
            File.WriteAllText(extra, "interrupted");
            Reject(() => Activation.Fresh(data, SlotId), "interrupted history treated as fresh");
            File.Delete(extra);

            var flow = new LaunchFlow(data, _ => Array.Empty<PlayProfile>(),
                (_, _, _, _) => throw new InvalidOperationException());
            flow.Refresh();
            var trial = new RecordedPlay();
            var seat = new TaskCompletionSource<IPlaySession>();
            Require(flow.Trial((_, _, _) => seat.Task) && flow.Pending == null && !flow.Poll() &&
                    !flow.Begin(PlayRequest.Create(9)) && !flow.Trial((_, _, _) => seat.Task),
                "fresh trial admitted another opening");
            seat.SetResult(trial);
            Require(flow.Poll() && flow.Session == trial && flow.Retry == null, "fresh trial lost its seated view");
            flow.Leave();
            Require(trial.Closed == 1 && !File.Exists(save) && Activation.Fresh(data, SlotId),
                "fresh trial created a history or left a seat open");
            File.Delete(marker);
            File.WriteAllText(save, "");
            Reject(() => Activation.Fresh(data, SlotId), "empty checkpoint");
            File.WriteAllText(save, "published");
            Require(!Activation.Fresh(data, SlotId), "a published slot was treated as fresh");
            var bound = new LaunchFlow(data, _ => new[] { new PlayProfile(SlotId, "Existing", null) },
                (_, _, _, _) => throw new InvalidOperationException());
            bound.Refresh();
            Require(!bound.Trial((_, _, _) => seat.Task) && !bound.Begin(PlayRequest.Continue(OtherSlot)),
                "existing progress was bypassed");
            LauncherRequests();
            LauncherFailures();
            InstalledAdmission(data);
        }

        static void LauncherRequests()
        {
            var record = System.Text.Json.JsonSerializer.Serialize(new
            {
                build = new { id = InstalledBuild.Id, revision = InstalledBuild.Revision, protocol = Rules.Protocol,
                    content = InstalledBuild.Content, generator = Rules.Generator, schema = Rules.Schema },
                nonce = LaunchNonce, profile = SlotId, data = "/船/crew, \"a\"/data",
                lease = "/船/crew, \"a\"/player.lock", hosted = false
            });
            new LauncherRecord(record).CheckChallenge();
            foreach (string broken in new[] { record + "!", record.Replace(",\"hosted\":false", ""),
                record.Replace("false", "\"false\""), record.Replace("false", "false,\"extra\":true"),
                record.Replace("false", "false,\"hosted\":true"), record.Replace("\"id\":", "\"id\":0,\"id\":"),
                record.Replace("\"lease\":", "\"unknown\":"), record.Replace("\"id\":101", "\"id\":101.0"),
                record.Replace("player.lock", "invalid\\k"), record.Replace("player.lock", "invalid\n") })
                Reject(() => new LauncherRecord(broken).CheckChallenge(), "invalid challenge shape");

            var supervisor = new Supervisor(false);
            var client = supervisor.Control;
            client.Poll(44);
            Require(!client.Active && !client.Available && !client.Previous().Result && supervisor.Count == 0,
                "request before activation");
            Reject(() => client.Confirm(LaunchNonce, "true\n"), "unframed or ambiguous commit");
            Reject(() => client.Confirm(new string('g', 64), "true"), "bad challenge");
            var wrongThread = Task.Factory.StartNew(() =>
            {
                try { client.Confirm(LaunchNonce, "true"); }
                catch (InvalidOperationException) { return true; }
                return false;
            }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
            Require(wrongThread.Wait(5000) && wrongThread.Result && !client.Active, "activation off the main thread");
            client.Confirm(LaunchNonce, "true");
            Reject(() => client.Confirm(LaunchNonce, "true"), "duplicate commit");
            client.Poll(44);
            supervisor.Expect("status");
            var retry = client.Retry();
            client.Poll(44.1);
            Require(!retry.IsCompleted && !client.Previous().Result && supervisor.Count == 1,
                "interactive request interleaved with status");
            supervisor.Reply.SetResult(StatusReply("downloading"));
            client.Poll(44.2);
            supervisor.Expect("retry");
            Require(client.Status.Contains("102") && client.Status.Contains("50%"), "wrong update progress");
            supervisor.Answer("retry");
            client.Poll(45.99);
            Require(retry.IsCompletedSuccessfully && retry.Result && supervisor.Count == 2, "retry or status cadence");
            client.Poll(46);
            supervisor.Expect("status");
            supervisor.Answer("status", false);
            client.Poll(46.1);
            Require(client.Available, "negative status broke the channel");
            var previous = client.Previous();
            client.Poll(46.2);
            supervisor.Expect("previous");
            supervisor.Answer("previous", false);
            client.Poll(46.3);
            Require(previous.IsCompletedSuccessfully && !previous.Result && client.Available, "a refusal allowed recovery");
            previous = client.Previous();
            client.Poll(46.4);
            supervisor.Answer("previous");
            client.Poll(46.5);
            client.Poll(50);
            Require(previous.IsCompletedSuccessfully && previous.Result && !client.Available && supervisor.Count == 5,
                "another command followed an accepted recovery");
            foreach (var state in new[] { "checking", "current", "downloading", "staged", "blocked", "offline", "failed" })
                Require(LauncherReply.Read(StatusReply(state), "status", LaunchNonce).Status.Length > 0, "empty update status");
        }

        static void LauncherFailures()
        {
            var expired = new Supervisor(false).Control;
            bool timedOut = false;
            try { expired.Poll(45); } catch (TimeoutException) { timedOut = true; }
            Require(timedOut && !expired.Active, "an expired trial was admitted");
            Reject(() => expired.Confirm(LaunchNonce, "true"), "late trial acknowledgement");
            foreach (string command in new[] { "status", "retry", "profile", "join", "previous" })
            {
                var harness = new Supervisor();
                var client = harness.Control;
                Task<bool> result = command switch
                {
                    "join" => client.Join(default),
                    "previous" => client.Previous(),
                    "retry" => client.Retry(),
                    "profile" => client.Profile(SlotId),
                    _ => null
                };
                int seconds = command == "join" || command == "previous" ? 30 : 5;
                client.Poll(0);
                harness.Expect(command, command == "profile" ? SlotId : null);
                client.Poll(seconds - 0.001);
                Require(client.Connected && result?.IsCompleted != true, "launcher timed out early");
                client.Poll(seconds);
                harness.Answer(command);
                client.Poll(seconds + 1);
                Require(client.Active && !client.Connected && (result == null || result.IsCompletedSuccessfully && !result.Result)
                    && !client.Join(default).Result && !client.Previous().Result && harness.Count == 1,
                    "late reply authorized another operation or interrupted local play");
            }
            string valid = StatusReply("staged");
            foreach (var malformed in new[] { null, "", "{}", valid.Replace("status", "join"),
                valid.Replace(LaunchNonce, new string('d', 64)), valid.Replace("true", "\"true\""),
                valid.Replace("true", "true,\"accepted\":true"), valid.Replace("true", "true,\"extra\":0"),
                valid.Replace("\"id\":102,", ""), valid + "{}", StatusReply("unknown"), StatusReply("current", "21"),
                StatusReply("offline", "-1"), StatusReply("failed", "01"), StatusReply("checking", "0", "9223372036854775808"),
                StatusReply("checking", "0", "18446744073709551616") })
            {
                var harness = new Supervisor();
                harness.Control.Poll(0);
                var queued = harness.Control.Join(default);
                if (malformed == null) harness.Reply.SetException(new EndOfStreamException("hidden details"));
                else harness.Reply.SetResult(malformed);
                harness.Control.Poll(1);
                Require(queued.IsCompletedSuccessfully && !queued.Result && !harness.Control.Connected &&
                        !harness.Control.Status.Contains("hidden") && harness.Count == 1,
                    "a failed channel admitted a queued join");
            }
        }

        // Pump only continuations posted by the admission under test. This
        // keeps the real async boundaries without a Unity or network substitute.
        sealed class PanelContext : SynchronizationContext, IDisposable
        {
            readonly SynchronizationContext original = Current;
            readonly BlockingCollection<Action> jobs = new BlockingCollection<Action>();
            internal PanelContext() => SetSynchronizationContext(this);
            public override void Post(SendOrPostCallback callback, object state) => jobs.Add(() => callback(state));

            internal void Until(Func<bool> done)
            {
                var clock = System.Diagnostics.Stopwatch.StartNew();
                while (!done())
                {
                    Require(clock.ElapsedMilliseconds < 5000, "admission continuation stalled");
                    if (jobs.TryTake(out var next, 10)) next();
                }
            }

            public void Dispose()
            {
                SetSynchronizationContext(original);
                jobs.Dispose();
            }
        }

        sealed class LocalSeat : RecordedPlay, IProfileSession
        {
            public string ProfileId => SlotId;
        }

        static void InstalledAdmission(string root)
        {
            using var context = new PanelContext();
            var harness = new Supervisor(false);
            var launcher = harness.Control;
            int opens = 0, owner = Environment.CurrentManagedThreadId;
            var snapshot = OnDeck(new ControlIsland(), 10);
            snapshot.Authority = InstalledBuild;
            RecordedPlay seat = null;
            var flow = new LaunchFlow(root, _ => new[] { new PlayProfile(SlotId, "Local", null) },
                (path, request, progress, token) => launcher.Admit(path, request, InstalledBuild, progress, token, () =>
                {
                    Require(Environment.CurrentManagedThreadId == owner, "session opened away from the panel thread");
                    ++opens;
                    seat = request.Mode == PlayMode.Join ? new RecordedPlay() : new LocalSeat();
                    seat.Snapshot = snapshot;
                    return Task.FromResult<IPlaySession>(seat);
                }));
            flow.Refresh();
            var continuation = PlayRequest.Continue(SlotId);
            Require(flow.Begin(continuation) && flow.Poll() && flow.Session == seat && harness.Count == 0,
                "initial local trial sent a post-commit request");
            flow.Leave();
            launcher.Confirm(LaunchNonce, "true");
            var ticket = PlayRequest.Join("cove", "456");
            Require(flow.Begin(ticket) && !flow.Poll() && opens == 1, "joined before a fresh check");
            launcher.Poll(1, false);
            harness.Expect("join");
            flow.Cancel();
            launcher.Poll(2, false);
            context.Until(flow.Poll);
            Require(flow.Session == null && flow.Problem == null && opens == 1, "cancelled join opened a seat");
            Require(flow.Begin(ticket), "could not retry after cancelling");
            launcher.Poll(3, false);
            Require(harness.Count == 1, "second join sent before cancelled reply");
            harness.Answer("join");
            launcher.Poll(4, false);
            Require(harness.Count == 2 && !flow.Poll() && opens == 1, "late permission reused");
            harness.Answer("join", false);
            launcher.Poll(5, false);
            context.Until(flow.Poll);
            Require(flow.Session == null && flow.Retry == ticket && opens == 1, "denied join admitted a seat");
            Require(flow.Begin(flow.Retry), "retry not accepted");
            launcher.Poll(6, false);
            harness.Expect("join");
            harness.Answer("join");
            launcher.Poll(7, false);
            context.Until(flow.Poll);
            Require(flow.Session == seat && opens == 2 && harness.Count == 3, "fresh admission failed");
            flow.Leave();
            snapshot.Authority = default;
            Require(flow.Begin(ticket), "missing authority test");
            launcher.Poll(8, false);
            harness.Answer("join");
            launcher.Poll(9, false);
            context.Until(flow.Poll);
            Require(flow.Session == null && seat.Closed == 1 && opens == 3, "unverified authority entered play");
            snapshot.Authority = InstalledBuild;

            foreach (var local in new[] { PlayRequest.Create(0), continuation })
            {
                int count = harness.Count;
                Require(flow.Begin(local), "local profile request");
                context.Until(() => { launcher.Poll(10, false); return harness.Count > count; });
                harness.Expect("profile", SlotId);
                harness.Answer("profile", local == continuation);
                launcher.Poll(11, false);
                context.Until(flow.Poll);
                Require(flow.Session == seat && flow.Retry == null && launcher.ProfileUnconfirmed == (local != continuation),
                    "profile acknowledgement lost or duplicated the voyage");
                flow.Leave();
            }
            File.Delete(Path.Combine(root, SlotId, "room.save"));
            int earlier = harness.Count;
            Require(flow.Begin(continuation), "missing publication test");
            context.Until(flow.Poll);
            Require(launcher.ProfileUnconfirmed && harness.Count == earlier, "profile registered without a checkpoint");
            flow.Leave();
        }
    }
}
