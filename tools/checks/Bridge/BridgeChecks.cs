using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using Labyrinth.Contracts;
using Labyrinth.Persistence;
using Labyrinth.Session;
using static Labyrinth.Checks.Program;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        static void BridgeChecks(string[] args) => BridgeSuite.Run(args);
    }

    internal static partial class BridgeSuite
    {
        const ulong FirstSeed = 17895034512780741867UL, OtherSeed = 12243864604612221898UL;
        static readonly PlayBuild Installed = Build(51);
        static PlayBuild Build(long id, char revision = 'b') => new PlayBuild(id, new string(revision, 40), Rules.Protocol,
            new string('c', 64), (int)Rules.Generator, Rules.Schema);

        sealed class Reporter : IProgress<PlayProgress>
        {
            internal readonly List<PlayProgress> Steps = new List<PlayProgress>();
            internal Action<PlayProgress> During;
            public void Report(PlayProgress value)
            {
                Require(!string.IsNullOrEmpty(value.Phase) && value.Fraction >= 0 && value.Fraction <= 1 &&
                    (Steps.Count == 0 || value.Fraction >= Steps[Steps.Count-1].Fraction), "invalid launch progress");
                Steps.Add(value);
                During?.Invoke(value);
            }
        }

        static void Denied(Action test, string detail)
        {
            try { test(); }
            catch (PlayException e)
            {
                Require(!e.Message.Contains(Path.DirectorySeparatorChar) && e.InnerException == null, "private diagnostic");
                return;
            }
            throw new InvalidDataException("Accepted " + detail);
        }

        static IPlaySession Open(string root, PlayRequest request, Reporter reporter = null,
                                 CancellationToken token = default) =>
            PlaySession.OpenAsync(root, request, reporter, token).GetAwaiter().GetResult();

        static string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));

        internal static void Run(string[] args)
        {
            string root = Path.Combine(Path.GetTempPath(), "labyrinth-bridge-" + Guid.NewGuid().ToString("N"));
            ulong? selected = null;
            string frames = null, preserved = null;
            (uint run, ulong tick)? window = null;
            bool voyage = false, sweep = false;
            for (int i = 1; i < args.Length; i++)
            {
                if (args[i] == "--seed" && !selected.HasValue && i + 1 < args.Length)
                    selected = Rules.ParseSeed(args[++i]);
                else if (args[i] == "--frames" && frames == null && i + 1 < args.Length) frames = args[++i];
                else if (args[i] == "--window" && window == null && i + 2 < args.Length)
                    window = (checked((uint)Rules.ParseSeed(args[++i])), Rules.ParseSeed(args[++i]));
                else if (args[i] == "--archive" && preserved == null && i + 1 < args.Length) preserved = args[++i];
                else if (args[i] == "--voyage" && !voyage) voyage = true;
                else if (args[i] == "--sweep" && !sweep) sweep = true;
                else throw new ArgumentException("Use bridge [--seed ID] [--archive FILE_OR_DIRECTORY] [--frames PREFIX [--window RUN TICK]] [--voyage | --sweep]");
            }
            Require(preserved == null || selected.HasValue && !voyage && !sweep,
                    "A preserved chart needs its seed and a separate mount check.");
            Require(window == null || frames != null && (voyage || sweep), "A matched window needs a voyage trace.");
            ulong seed = selected ?? FirstSeed;
            Console.WriteLine($"Bridge seed {seed} and successor {Rules.Successor(seed)}. Portable contacts only.");
            try
            {
                var runtime = new SessionRuntime(Installed, Path.Combine(root, "collection"), new string('d', 64),
                    _ => new Journey.SurveyContacts(), true);
                PlaySession.Configure(runtime);
                string solo = Path.Combine(root, "solo");
                if (Directory.Exists(preserved)) preserved = PairFromPages(root, preserved, seed);
                string chart = preserved == null ? Solo(solo, seed) : CheckArchive(preserved, seed);
                if (preserved != null) Collection(root, Path.GetDirectoryName(Path.GetFullPath(preserved)), seed);
                Codec(chart, seed, frames);
                Network(root, runtime, chart, seed);
                if (voyage || sweep) Voyage(chart, seed, frames, window);
                if (sweep)
                    foreach (ulong other in new[] { OtherSeed, ulong.MaxValue })
                    {
                        string path = Solo(Path.Combine(root, other.ToString(CultureInfo.InvariantCulture)), other);
                        Voyage(path, other);
                    }
                Console.WriteLine("Bridge checks passed. No Unity player, solver or hosted service was used.");
            }
            finally
            {
                PlaySession.Configure(null);
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
        }

        static string CheckArchive(string path, ulong seed)
        {
            byte[] source = RoomFiles.Read(path, Rules.ChartLimit);
            Require(ArchivePair.Matches(source), "unknown archive");
            var pair = RoomCharts.Read(seed, source, false);
            Require(pair.First.Seed == seed && pair.Second.Seed == Rules.Successor(seed), "unexpected archive order");
            Reject(() => RoomCharts.Read(Rules.Successor(seed), source), "wrong archive seed");
            Reject(() => RoomCharts.Read(seed, source, true), "arbitrary pair as installed collection");
            source[^1] ^= 1;
            Reject(() => RoomCharts.Read(seed, source), "damaged room chart");
            Console.WriteLine($"Preserved chart {seed} mounted, {source.Length} bytes. Altered seed and data rejected.");
            return path;
        }

        static void Collection(string root, string pages, ulong seed)
        {
            var prior = PlaySession.Runtime;
            string pin = Hash(Path.Combine(pages, "islands.index")).ToLowerInvariant();
            var installed = new SessionRuntime(Installed, pages, pin, prior.Contacts, true);
            Reject(() => RoomCharts.Installed(pages, seed, prior.IndexSha256), "untrusted island index");
            var chosen = RoomCharts.Installed(pages, seed, pin);
            Reject(() => RoomCharts.Read(seed, chosen.Bytes.ToArray(), true, prior.IndexSha256),
                "untrusted guest island index");
            var selected = RoomCharts.Read(chosen.Seed, chosen.Bytes.ToArray(), true, pin);
            var damaged = chosen.Bytes.ToArray();
            damaged[^1] ^= 1;
            Reject(() => RoomCharts.Read(seed, damaged, true, pin), "damaged installed page");
            Require(selected.First is ISettlement && selected.Second is ISettlement &&
                selected.First.Seed == seed && selected.Second.Seed == Rules.Successor(seed), "missing settlement");
            string folder = Path.Combine(root, "unseeded");
            using var store = new FileRoomStore(folder);
            PlayAuthority Mount() => PlayAuthority.OpenAsync(installed, store, null, null, default)
                .GetAwaiter().GetResult();
            byte[] digest;
            ulong first;
            using (var fresh = Mount())
            {
                digest = fresh.Room.Chart.Digest.ToArray();
                first = fresh.Charts.First.Seed;
            }
            using (var restored = Mount())
                Require(restored.Charts.First.Seed == first && restored.Room.Chart.Digest.Span.SequenceEqual(digest) &&
                        store.ReadChart() == null, "unseeded room changed its pages or published a chart");
            Console.WriteLine("Installed settlements and unseeded restart matched.");
            Trial(root, installed);
        }

        static void Trial(string root, SessionRuntime installed)
        {
            var prior = PlaySession.Runtime;
            string data = Path.Combine(root, "first-install");
            string profiles = Path.Combine(data, "profiles");
            IPlaySession Start(Reporter reporter = null, CancellationToken token = default) =>
                PlaySession.TrialAsync(profiles, reporter, token).GetAwaiter().GetResult();
            try
            {
                Denied(() => Start().Dispose(), "trial without an installed collection");
                SessionRuntime WithPin(string pin) => new SessionRuntime(Installed, installed.Collection,
                    pin, installed.Contacts, true);
                Reject(() => WithPin(null), "missing catalogue pin");
                Reject(() => WithPin(new string('D', 64)), "noncanonical catalogue pin");
                PlaySession.Configure(WithPin(prior.IndexSha256));
                Denied(() => Start().Dispose(), "trial with a substituted installed index");
                PlaySession.Configure(installed);
                using var cancel = new CancellationTokenSource();
                var interrupted = new Reporter { During = p => { if (p.Fraction >= 0.92f) cancel.Cancel(); } };
                try { Start(interrupted, cancel.Token).Dispose(); throw new InvalidDataException("Accepted cancelled trial."); }
                catch (OperationCanceledException) when (cancel.IsCancellationRequested) { }

                var progress = new Reporter();
                using (var trial = Start(progress))
                {
                    var frame = trial.Snapshot;
                    Require(!(trial is IProfileSession) && frame.Authority.Equals(Installed) &&
                        frame.Island is ISettlement && frame.Tick == 0 && frame.Crew[frame.Seat].Online &&
                        frame.Crew.Count(s => s.Occupied) == 1 && progress.Steps[^1].Fraction == 1 &&
                        progress.Steps.All(p => !p.Phase.Contains("1/2")), "trial did not seat on the installed island");
                    const ulong ticks = RoomLimits.SaveEveryTicks + 1;
                    for (ulong n = 1; n <= ticks; n++) trial.Advance(new Command(n, default, 0.5f));
                    var after = trial.Snapshot;
                    Require(after.Tick == ticks && after.Crew[frame.Seat].Ack == ticks &&
                        ReferenceEquals(after.Island, frame.Island) && !Directory.Exists(data),
                        "trial checkpoint lost commands or created files");
                }
                using (var again = Start())
                    Require(again.Snapshot.Tick == 0 && again.Snapshot.Crew[again.Snapshot.Seat].Ack == 0,
                        "trial reused the previous room");
                Require(!Directory.Exists(data), "trial wrote a profile, lease, chart or ticket");
                Console.WriteLine("Pinned trial seated, crossed a checkpoint and reopened fresh without creating user data.");
            }
            finally { PlaySession.Configure(prior); }
        }

        static string Solo(string root, ulong seed)
        {
            Require(PlaySession.Profiles(root).Count == 0, "unexpected initial profiles");
            var creation = new Reporter();
            string id;
            var timer = Stopwatch.StartNew();
            using (var session = (IProfileSession)Open(root, PlayRequest.Create(seed), creation))
            {
                id = session.ProfileId;
                Require(Guid.TryParseExact(id, "D", out _) && creation.Steps.Count > 10 &&
                    creation.Steps[^1].Fraction == 1, "missing creation progress or slot");
                var start = session.Snapshot;
                int seat = start.Seat;
                Require(start.Island.Seed == seed && start.Authority.Equals(Installed) &&
                    start.Crew.Count == Rules.Crew && start.Crew[seat].Online && start.Tick == 0 &&
                    new Harbor(start.Island.Port.Landing).OnShip(start.Crew[seat].Position) &&
                    !start.Cargo.Visible && !start.Won && start.EarlierVoyages.Count == 0, "unseated welcome");
                var originalActors = start.Actors.ToArray();
                session.Advance(new Command(1, default, 1.25f, action: Verb.Call));
                var first = session.Snapshot;
                session.Advance(new Command(1, default, -1, action: Verb.Call));
                var second = session.Snapshot;
                Require(first.Tick == 1 && second.Tick == 2 && first.Contacts.Count(e => e.Kind == ContactKind.Voice &&
                    e.Source == seat) == 1 && !second.Contacts.Any(e => e.Tick == 1) &&
                    second.Crew[seat].Yaw == 1.25f && first.Crew[seat].Ack == 1 &&
                    start.Tick == 0 && start.Crew[seat].Ack == 0 && start.Actors.SequenceEqual(originalActors) &&
                    ReferenceEquals(start.Island, first.Island) && ReferenceEquals(start.Island, second.Island),
                    "replayed command, duplicate contact or mutable previous snapshot");
                Denied(() => Open(root, PlayRequest.Continue(id)).Dispose(), "concurrent profile writer");
                for (ulong input = 2; input <= RoomLimits.SaveEveryTicks + 10; input++)
                    session.Advance(new Command(input, default, input * 0.01f));
            }
            string slot = Path.Combine(root, id);
            string chart = Path.Combine(slot, "room.chart"), save = Path.Combine(slot, "room.save");
            string hash = Hash(chart), before = Hash(save);
            string ticket = Directory.GetFiles(slot, "*.ticket").Single();
            string seatHash = Hash(ticket);
            Console.WriteLine($"Solo {seed}, chart {new FileInfo(chart).Length} bytes, SHA256 {hash}, " +
                              $"first {RoomLimits.SaveEveryTicks + 11} ticks and shutdown {timer.ElapsedMilliseconds} ms");

            void Cancel(PlayRequest request, Func<PlayProgress, bool> when)
            {
                using var stop = new CancellationTokenSource();
                var reporter = new Reporter { During = p => { if (when(p)) stop.Cancel(); } };
                try { Open(root, request, reporter, stop.Token).Dispose(); }
                catch (OperationCanceledException) when (stop.IsCancellationRequested) { return; }
                throw new InvalidDataException("Cancellation did not interrupt opening.");
            }
            Cancel(PlayRequest.Create(seed), p => p.Phase.Contains("1/2"));
            Cancel(PlayRequest.Continue(id), p => p.Fraction >= 0.92f);
            Require(Directory.GetDirectories(root).Length == 1 && Hash(save) == before &&
                    Hash(chart) == hash && Hash(ticket) == seatHash, "cancellation changed the saved history");
            Denied(() => Open(root, PlayRequest.Continue("../" + id)).Dispose(), "noncanonical profile");
            Denied(() => Open(root, PlayRequest.Continue(Guid.NewGuid().ToString("D"))).Dispose(), "absent profile");

            void Damage(string path)
            {
                byte[] good = File.ReadAllBytes(path);
                byte[] bad = (byte[])good.Clone();
                bad[^1] ^= 1;
                File.WriteAllBytes(path, bad);
                Denied(() => Open(root, PlayRequest.Continue(id)).Dispose(), "damaged history");
                Require(File.ReadAllBytes(path).SequenceEqual(bad), "damaged file overwritten");
                File.Delete(path);
                Denied(() => Open(root, PlayRequest.Continue(id)).Dispose(), "missing history file");
                Require(!File.Exists(path), "missing file regenerated");
                File.WriteAllBytes(path, good);
            }
            Damage(ticket); Damage(chart); Damage(save);
            Require(Hash(save) == before && Hash(chart) == hash && Hash(ticket) == seatHash, "partial recovery write");

            string clone = root + "-clone";
            Directory.CreateDirectory(Path.Combine(clone, id));
            foreach (string file in Directory.GetFiles(slot))
                File.Copy(file, Path.Combine(clone, id, Path.GetFileName(file)));
            using (var independent = (IProfileSession)Open(clone, PlayRequest.Continue(id)))
            {
                var frame = independent.Snapshot;
                Require(independent.ProfileId == id && frame.Island.Seed == seed &&
                        frame.Tick == RoomLimits.SaveEveryTicks + 11, "cloned profile lost its history");
                independent.Advance(new Command(frame.Crew[frame.Seat].Ack + 1, default, -1));
            }
            Require(Hash(Path.Combine(clone, id, "room.save")) != before && Hash(save) == before &&
                    Hash(ticket) == seatHash, "clone changed the original history");

            string other;
            using (var copy = (IProfileSession)Open(root, PlayRequest.Create(seed))) other = copy.ProfileId;
            Require(other != id && Hash(Path.Combine(root, other, "room.chart")) == hash &&
                    Hash(Path.Combine(root, other, "room.save")) != before, "shared same-seed history");
            var loaded = new Reporter();
            timer.Restart();
            using (var back = (IProfileSession)Open(root, PlayRequest.Continue(id), loaded))
            {
                var frame = back.Snapshot;
                Require(back.ProfileId == id && frame.Tick == RoomLimits.SaveEveryTicks + 11 &&
                    frame.Crew[frame.Seat].Ack == RoomLimits.SaveEveryTicks + 10 &&
                    frame.Crew.Count(p => p.Occupied) == 1 && frame.Island.Seed == seed &&
                    loaded.Steps.All(x => !x.Phase.Contains("1/2")) && loaded.Steps[^1].Fraction == 1,
                    "restored wrong seat, missed queued commands or generated during continue");
            }
            var list = PlaySession.Profiles(root);
            Require(list.Count == 2 && list[0].Id == id && list[0].Seed == seed && list[1].Id == other,
                    "incorrect recency or slot alias");
            Require(Hash(chart) == hash && Hash(ticket) == seatHash, "seat or chart replaced");
            Console.WriteLine($"Continue {timer.ElapsedMilliseconds} ms including final save. Independent slots and damage checks passed.");
            return chart;
        }
    }
}
