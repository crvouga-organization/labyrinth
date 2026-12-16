using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Labyrinth.Contracts;
using Labyrinth.Player;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        public static void ControlChecks(string[] args)
        {
            string root = Path.Combine(Path.GetTempPath(), "lab-controls-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                LaunchOptions(root);
                LaunchJobs(root);
                ActivationChecks(root);
                PhotoChecks(root);
                ControlFrames();
                CameraChecks();
                OfferChecks();
                new PrintChecks().Check(args);
                Console.WriteLine("Controls passed: exact seeds, isolated profiles, invites, cancellation, " +
                    "activation framing and digest, photo flush, input, moving supports, camera cuts, survivor, props and confirmed offers/contacts.");
            }
            finally { Directory.Delete(root, true); }
        }

        static void PhotoChecks(string root)
        {
            var roll = new PhotoRoll(root);
            Require(!roll.Pending && roll.Reserve() && roll.Reserve() && !roll.Reserve() && roll.Pending,
                "unbounded or untracked photo readback");
            roll.Failed();
            Require(roll.Result(out bool saved) && !saved && roll.Pending, "failed read cancelled another photo");
            using var release = new ManualResetEventSlim();
            var worker = roll.Save(() => { release.Wait(); return new byte[] { 1, 2, 3 }; });
            bool held = roll.Pending;
            release.Set();
            worker.GetAwaiter().GetResult();
            string[] files = Directory.GetFiles(Path.Combine(root, "photos"));
            Require(held && !roll.Pending && roll.Result(out saved) && saved &&
                files.Length == 1 && files[0].EndsWith(".png") && File.ReadAllBytes(files[0]).Length == 3,
                "exit permitted before the write or unfinished photo");
            Require(roll.Reserve(), "photo capacity not released");
            roll.Save(() => throw new IOException()).GetAwaiter().GetResult();
            Require(!roll.Pending && roll.Result(out saved) && !saved, "failed encoder blocked shutdown");
        }

        static void ActivationChecks(string root)
        {
            var build = new PlayBuild(101, new string('a', 40), 14, new string('b', 64), 2, 1);
            Require(Activation.Matches(build, build) && !Activation.Matches(default, default) &&
                !Activation.Matches(build, new PlayBuild(101, build.Revision, 14, new string('a', 64), 2, 1)) &&
                !Activation.Matches(build, new PlayBuild(102, build.Revision, 14, build.Content, 2, 1)) &&
                !Activation.Matches(build, new PlayBuild(101, build.Revision, 13, build.Content, 2, 1)),
                "unobserved or mismatched build");
            using var wire = new MemoryStream();
            const string message = "harbor · 夜";
            Activation.Write(wire, message);
            Activation.Write(wire, "true");
            wire.Position = 0;
            Require(wire.GetBuffer()[0] == 13 && Activation.Read(wire) == message && Activation.Read(wire) == "true",
                "activation framing does not count UTF8 bytes");
            Reject(() => Activation.Write(wire, ""), "empty outgoing frame");
            Reject(() => Activation.Write(wire, new string('a', 8193)), "oversize outgoing frame");
            foreach (var frame in new[] { new byte[4], new byte[] { 0, 0 }, new byte[] { 1, 32, 0, 0 },
                                           new byte[] { 2, 0, 0, 0, 123 }, new byte[] { 1, 0, 0, 0, 255 } })
                Reject(() => Activation.Read(new MemoryStream(frame)), "malformed activation frame");
            string profile = Path.Combine(root, "candidate");
            Directory.CreateDirectory(Path.Combine(profile, "a"));
            File.WriteAllText(Path.Combine(profile, "z"), "42");
            File.WriteAllText(Path.Combine(profile, "a", "seed"), "18446744073709551615");
            File.WriteAllText(Path.Combine(profile, "B"), "port");
            // Independent SHA-256 fixture, ordinal slash paths and raw per-file digest bytes.
            const string expected = "e2ead416ce1917f0a1c31c71274a15be895723fa9954af6d4821a06a116ef3b5";
            Require(Activation.Progress(profile) == expected, "profile digest differs");
            File.WriteAllText(Path.Combine(profile, "z"), "43");
            Require(Activation.Progress(profile) != expected, "profile mutation went unseen");
        }

        static void LaunchOptions(string root)
        {
            StartOptions Parse(params string[] args) => StartOptions.Parse(args, root);
            foreach (ulong n in new ulong[] { 0, 1, 32, 33, 9007199254740993UL, ulong.MaxValue })
            {
                string digits = StartOptions.Digits(n);
                var options = Parse("player", "-batchmode", "--seed", digits, "--offscreen", "--silent",
                    "--data-root", root, "--review-output", root);
                Require(options.Request.Mode == PlayMode.Create && options.Request.Seed == n &&
                    options.Offscreen && options.Silent && options.Profiles == Path.Combine(root, "profiles") &&
                    options.ReviewOutput == root, "exact seed or isolated root " + digits);
            }
            foreach (string text in new[] { "", "07", "-1", "+2", " 7", "7 ", "7\0", "7.5", "1e9",
                                             "18446744073709551616", "７", "184467440737095516150" })
                Reject(() => Parse("player", "--seed", text), "invalid seed");
            Reject(() => Parse("player", "--seed", "7", "--profile", "7"), "ambiguous launch");
            Reject(() => Parse("player", "--seed", "0", "--seed", "0"), "duplicate launch");
            Reject(() => Parse("player", "--data-root", "relative"), "relative data root");
            Reject(() => Parse("player", "--review-output", "//remote/share"), "nonlocal review folder");
            Reject(() => Parse("player", "--join"), "missing invitation");
            Require(Parse("player", "--profile", "7").Request.ProfileId == "7", "profile treated as seed");
            Require(Parse("player", "--join", "7").Request.Room == "7", "numeric room treated as seed");
            const string local = "ws://127.0.0.1:10457/room";
            Require(StartOptions.Loopback(local), "review endpoint");
            Reject(() => Invitations.Parse(local), "public review endpoint");
            Reject(() => Parse("player", "--join", local), "unisolated validation authority");
            foreach (var invalid in new[] { "ws://127.0.0.1:0/room", "ws://127.0.0.1:65536/room",
                "ws://127.0.0.1:04/room", "ws://localhost:8000/room", "ws://127.0.0.1:443/room/",
                "ws://127.0.0.1:80/room?a", "ws://127.0.0.1:80@site/room" })
                Require(!StartOptions.Loopback(invalid), "accepted noncanonical validation endpoint");
#if LABYRINTH_VALIDATION
            Require(Parse("player", "--join", local, "--data-root", root, "--review-output", root).Request.Room == local,
                "isolated validation endpoint");
#else
            Reject(() => Parse("player", "--join", local, "--data-root", root, "--review-output", root),
                "validation endpoint in ordinary build");
#endif
            foreach (string invitation in new[] { " cove_1-2 ", "labyrinth://join/cove_1-2",
                                                   "https://labyrinth.chrisvouga.dev/#cove_1-2" })
            {
                var join = Invitations.Parse(invitation);
                Require(join.Mode == PlayMode.Join && join.Room == "cove_1-2" && join.Ticket == null, "public invite");
            }
            foreach (string text in new[] { "", "A", "../a", "west/stern", "wss://example.org", "x#y",
                "labyrinth://join/abc?ticket=12", "labyrinth://join/a%2Fb", "https://example.org/#crew",
                "file:///etc/test.labyrinth", new string('a', 33) })
                Reject(() => Invitations.Parse(text), "invalid public invite");

            const string maximum = "340282366920938463463374607431768211455";
            string path = Path.Combine(root, "private seat.labyrinth");
            File.WriteAllText(path, "{\n \"ticket\": \"" + maximum + "\", \"room\": \"crew\" }");
            foreach (var open in new[] { Parse("player", "--ticket-file", path), Parse("player", path),
                                        Parse("player", new Uri(path).AbsoluteUri) })
                Require(open.Request.Room == "crew" && open.Request.Ticket == maximum &&
                        !open.Request.ToString().Contains(maximum), "private seat import");
            Reject(() => Parse("player", "--join", path), "public field importing a file");
            Reject(() => Parse("player", "--ticket-file", "file://elsewhere/home/seat.labyrinth"), "remote file");
            Reject(() => Parse("player", "--ticket-file", new Uri(path).AbsoluteUri + "?q=1"), "file URI query");
            foreach (string json in new[] { "{}", new string(' ', 257),
                "{\"ticket\":\"1\",\"room\":\"crew\",\"extra\":1}",
                "{\"room\":\"crew\",\"ticket\":\"1\",\"ticket\":\"2\"}",
                "{\"room\":\"crew\",\"room\":\"crew\"}", "{\"room\":\"crew\",\"ticket\":42}",
                "{\"room\":\"crew\",\"ticket\":\"0\"}", "{\"room\":\"crew\",\"ticket\":\"01\"}",
                "{\"room\":\"crew\",\"ticket\":\"340282366920938463463374607431768211456\"}",
                "{\"room\":\"crew\",\"ticket\":\"1\"} trailing" })
            {
                File.WriteAllText(path, json);
                Reject(() => Invitations.ReadTicket(path), "malformed private seat");
            }
            var settings = Preferences.Load(root);
            settings.Sensitivity = 137;
            settings.InvertY = true;
            settings.Save(root);
            settings.Volume = 0;
            settings.Save(root);
            var saved = Preferences.Load(root);
            Require(saved.Sensitivity == 137 && saved.InvertY && saved.Volume == 0 &&
                Preferences.Load(Path.Combine(root, "other")).Sensitivity == 100, "settings persistence and isolation");
            File.WriteAllText(Path.Combine(root, "desktop.settings"), "v1 100 200 100 67 1 0");
            Reject(() => Preferences.Load(root), "invalid volume");
        }

        sealed class RecordedPlay : IPlaySession
        {
            public PlaySnapshot Snapshot { get; set; }
            public readonly Queue<PlaySnapshot> Frames = new Queue<PlaySnapshot>();
            public readonly List<Command> Inputs = new List<Command>();
            public int Closed;
            public void Advance(Command input)
            {
                Require(input.Valid, "invalid player command");
                Inputs.Add(input);
                if (Frames.Count > 0) Snapshot = Frames.Dequeue();
            }
            public void Dispose() => ++Closed;
        }

        static void LaunchJobs(string root)
        {
            var profiles = new[] { new PlayProfile("newer", "Cove", 42), new PlayProfile("older", "Cove", 42),
                                   new PlayProfile("archive", "Original", null) };
            var job = new TaskCompletionSource<IPlaySession>();
            int starts = 0;
            PlayRequest opened = null;
            CancellationToken token = default;
            IProgress<PlayProgress> progress = null;
            var flow = new LaunchFlow(root, _ => profiles, (folder, request, receiver, cancellation) =>
            {
                Require(root == folder, "profile store escaped the data root");
                starts++; opened = request; token = cancellation; progress = receiver;
                return job.Task;
            });
            flow.Refresh();
            Require(!flow.Begin(PlayRequest.Continue("42")) && starts == 0, "unknown profile generated");
            var seed = PlayRequest.Create(42);
            Require(flow.Begin(seed) && flow.Busy && !flow.Poll() && !flow.Begin(seed) && starts == 1, "double dispatch");
            progress.Report(new PlayProgress("Coast", 0.4f));
            progress.Report(new PlayProgress("Coast", float.NaN));
            Require(flow.Progress.Fraction == 0.4f && flow.Progress.Phase == "Coast", "phase progress");
            flow.Cancel();
            Require(token.IsCancellationRequested && flow.Cancelling && !flow.Begin(seed), "cancelled before cleanup");
            var late = new RecordedPlay();
            job.SetResult(late);
            Require(flow.Poll() && !flow.Busy && flow.Session == null && late.Closed == 1, "late admission leaked");
            var old = progress;
            job = new TaskCompletionSource<IPlaySession>();
            Require(flow.Begin(PlayRequest.Continue("older")) && opened.ProfileId == "older" &&
                    opened.Mode == PlayMode.Continue, "duplicate seeds mixed up histories");
            old.Report(new PlayProgress("Published", 1));
            Require(flow.Progress.Fraction == 0, "stale progress after cancellation");
            job.SetException(new IOException("internal-path-and-seat"));
            Require(flow.Poll() && flow.Session == null && flow.Retry == opened &&
                !flow.Problem.Contains("internal-path-and-seat"), "failure exposed private data or lost retry");
            var active = new RecordedPlay();
            job = new TaskCompletionSource<IPlaySession>();
            Require(flow.Begin(flow.Retry) && opened.ProfileId == "older", "retry target changed");
            job.SetResult(active);
            Require(flow.Poll() && !flow.Poll() && flow.Session == active && !flow.Begin(seed), "double admission");
            flow.Leave();
            Require(active.Closed == 1 && flow.Session == null && flow.Problem == null, "session shutdown");
            job = new TaskCompletionSource<IPlaySession>();
            Require(flow.Begin(Invitations.Parse("room")) && opened.Mode == PlayMode.Join, "room request");
            flow.Cancel();
            job.SetCanceled();
            Require(flow.Poll() && flow.Problem == null && !flow.Busy, "cooperative cancellation");
            job = new TaskCompletionSource<IPlaySession>();
            var raced = new RecordedPlay();
            Require(flow.Begin(seed), "failed to restart after cancellation");
            job.SetResult(raced);
            flow.Cancel();
            Require(flow.Poll() && raced.Closed == 1 && flow.Session == null, "cancel lost to completion before UI poll");
            var failed = new LaunchFlow(root, _ => profiles, (_, _, _, _) => throw new PlayException("Chart is damaged."));
            failed.Refresh();
            Require(failed.Begin(PlayRequest.Continue("archive")) && failed.Poll() && !failed.Busy &&
                failed.Problem == "Chart is damaged." && failed.Retry.Mode == PlayMode.Continue,
                "synchronous failure lost original continuation");
        }
    }
}
