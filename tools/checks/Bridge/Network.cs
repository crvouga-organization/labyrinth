using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using Labyrinth.Contracts;
using Labyrinth.Session;
using static Labyrinth.Checks.Program;

namespace Labyrinth.Checks
{
    internal static partial class BridgeSuite
    {
        // Branch from the banked room, before the captain chooses to depart.
        // Damage only this guest's public delta baseline on both sides of the
        // crossing. The server must repair those replies without another action.
        static void RecoverDeparture(string crew, byte[] banked, byte[] chart, ulong seed, SessionRuntime runtime)
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            using var store = new FileRoomStore(Path.Combine(crew, "departure"));
            store.PublishChart(chart);
            store.WriteCheckpoint(banked);
            using var host = PlayAuthority.OpenAsync(runtime, store, seed, null, timeout.Token).GetAwaiter().GetResult();
            using var server = RoomServer.Start(host.Room, new IPEndPoint(IPAddress.Loopback, 0));
            var screen = new SessionViews();
            var guest = new RoomGuest((id, bytes) => screen.Charts = RoomCharts.Read(id, bytes),
                screen.Read, profile: "crew0", loadTicket: key => Tickets.Load(crew, key),
                saveTicket: (_, _) => throw new InvalidDataException("replaced returning passenger"),
                contentId: runtime.Content, verifyAuthority: runtime.VerifyAuthority);
            int welcomed = 0;
            guest.ReadWelcome = async (frame, token) =>
            {
                await screen.ReadWelcome(frame, token);
                welcomed++;
            };
            void Pump(Func<bool> done)
            {
                while (!done())
                {
                    timeout.Token.ThrowIfCancellationRequested();
                    host.Room.Advance();
                    Thread.Sleep(2);
                }
            }
            var joining = RoomClient.ConnectAsync($"ws://{server.Endpoint}/room", guest, timeout.Token);
            Pump(() => joining.IsCompleted);
            using var client = joining.GetAwaiter().GetResult();
            Require(welcomed == 1, "the returning Web guest did not finish the welcome frame");
            screen.Publish(screen.Take(client));
            using var session = new RemoteSession(client, screen);
            var start = session.Snapshot;
            Require(start.Won && start.Seat == 0 && start.Crew[0].Trophies == 1 && start.Island.Seed == seed,
                    "lost the banked crew on the transfer branch");
            ulong ack = start.Crew[0].Ack;
            PlaySnapshot Step(Verb action, bool lose)
            {
                if (lose) client.Frame.Bytes[^1] ^= 1;
                session.Advance(new Command(++ack, default, 0, action: action));
                Pump(() => session.Snapshot.Crew[0].Ack == ack);
                return session.Snapshot;
            }
            var first = Step(Verb.None, true);
            Require(client.Recoveries == 1 && first.Won && first.Run == 0 &&
                first.Crew[0].Trophies == 1 && first.Crew[1].Trophies == 1, "pre-departure frame repair");
            var departure = Step(Verb.New, false);
            Require(departure.Run == 1 && departure.Tick == 0 && !departure.Won &&
                departure.Island.Seed == Rules.Successor(seed) && client.Recoveries == 1, "missing transfer cut");
            var second = Step(Verb.None, true);
            Require(client.Recoveries == 2 && second.Run == 1 && !second.Won && second.Crew[0].Trophies == 1 &&
                second.Crew[1].Trophies == 1 && second.EarlierVoyages.Single() == seed &&
                ReferenceEquals(departure.Island, second.Island) && ReferenceEquals(first.Island, start.Island),
                "post-departure repair changed crew or display");
            Console.WriteLine("Two streamed baseline repairs around departure preserved both crew accounts.");
        }

        static void Network(string root, SessionRuntime runtime, string chart, ulong seed)
        {
            string data = Path.Combine(root, "host"), ready = Path.Combine(root, "listening"), stop = Path.Combine(root, "stop");
            string[] options = { "--listen", "127.0.0.1:0", "--data-root", data, "--seed",
                                 seed.ToString(CultureInfo.InvariantCulture), "--ready-output", ready, "--stop-file", stop };
            var config = new DedicatedOptions(options, false, true);
            Reject(() => new DedicatedOptions(options, true, true), "hosted local override");
            Reject(() => new DedicatedOptions(options, false, false), "loopback in release");
            Reject(() => new DedicatedOptions(options.Concat(new[] { "--seed", "0" }).ToArray(), false, true),
                   "duplicate seed");
            Reject(() => new DedicatedOptions(options[..^1].Append(ready).ToArray(), false, true),
                   "one signal for both ready and stop");
            Reject(() => new DedicatedOptions(options[..^1].Append(Path.Combine(data, "room.save")).ToArray(),
                   false, true), "room data as stop signal");
            Reject(() => new DedicatedOptions(new[] { "--listen", "0.0.0.0:0", "--data-root", data }, false, true),
                   "public file-backed server");
            using (var store = new FileRoomStore(data)) store.PublishChart(RoomFiles.Read(chart, Rules.ChartLimit));
            var serverBuild = Installed;
            SessionRuntime Client(PlayBuild build) =>
                new SessionRuntime(build, runtime.Collection, runtime.IndexSha256, runtime.Contacts, true);
            var serverRuntime = Client(serverBuild);
            var homes = Enumerable.Range(0, Rules.Crew).Select(i => Path.Combine(root, "client" + i)).ToArray();
            var crew = new List<IPlaySession>();
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(40));

            void Pump(DedicatedRoom room, Func<bool> done)
            {
                while (!done())
                {
                    timeout.Token.ThrowIfCancellationRequested();
                    room.Advance();
                    Thread.Sleep(3);
                }
            }

            IPlaySession Seat(DedicatedRoom room, int i, bool cached = false)
            {
                string endpoint = File.ReadAllText(ready);
                Require(endpoint == room.Endpoint.ToString() && IPAddress.IsLoopback(room.Endpoint.Address),
                    "ready file did not publish the bound loopback endpoint");
                var join = PlayRequest.Join("ws://" + endpoint + "/room");
                var progress = new Reporter();
                Task<IPlaySession> pending = PlaySession.OpenAsync(homes[i], join, progress, timeout.Token);
                Pump(room, () => pending.IsCompleted);
                var session = pending.GetAwaiter().GetResult();
                Require(progress.Steps.Any(s => s.Phase == "Opening the room chart") &&
                        progress.Steps.Any(s => s.Phase == "Receiving the room chart" && Math.Abs(s.Fraction - .65f) < .001f) == !cached &&
                        progress.Steps.Last().Fraction == 1, "room chart progress disagrees with transfer");
                var frame = session.Snapshot;
                Require(frame.Authority.Equals(serverBuild) && frame.Crew[frame.Seat].Online &&
                        frame.Island.Seed == seed && !(session is IProfileSession), "wrong hosted identity");
                return session;
            }

            int expectedSeat;
            using (var server = DedicatedRoom.StartAsync(serverRuntime, config, timeout.Token).GetAwaiter().GetResult())
            {
                try
                {
                    try
                    {
                        foreach (var mismatch in new[] { Build(52), Build(51, 'a') })
                        {
                            PlaySession.Configure(Client(mismatch));
                            try { Seat(server, 0).Dispose(); }
                            catch (PlayException e) when (e.Message.StartsWith("Update", StringComparison.Ordinal))
                            {
                                Require(!Directory.EnumerateFiles(homes[0], "*", SearchOption.AllDirectories).Any(),
                                    "received a chart or a ticket before verifying the room build");
                                continue;
                            }
                            throw new InvalidDataException("Accepted a different installed build or revision.");
                        }
                        // Validation still observes the actual room identity.
                        var validation = Client(Build(0, 'a'));
                        validation.VerifyAuthority(default);
                        PlaySession.Configure(validation);
                        crew.Add(Seat(server, 0));
                    }
                    finally { PlaySession.Configure(runtime); }
                    for (int i = 1; i < Rules.Crew; i++) crew.Add(Seat(server, i));
                    Require(crew.Select(c => c.Snapshot.Seat).Distinct().Count() == Rules.Crew, "shared seat");
                    expectedSeat = crew[0].Snapshot.Seat;
                    Denied(() => Open(homes[0], PlayRequest.Join("ws://" + server.Endpoint + "/room", "123")).Dispose(),
                           "document import into loopback");
                    var before = crew[0].Snapshot;
                    for (ulong n = 1; n <= 12; n++)
                        foreach (var sailor in crew)
                            sailor.Advance(new Command(n, default, n / 10f, action: n == 12 && sailor == crew[0]
                                ? Verb.Call : Verb.None));
                    Require(ReferenceEquals(before, crew[0].Snapshot), "blocked for a round trip or predicted input");
                    Pump(server, () => crew.All(c => c.Snapshot.Crew[c.Snapshot.Seat].Ack == 12));
                    var current = crew[0].Snapshot;
                    Require(current.Crew.All(p => p.Online) && current.Crew[expectedSeat].Yaw == 1.2f &&
                        ReferenceEquals(current.Island, before.Island) && before.Crew[expectedSeat].Ack == 0 &&
                        current.Contacts.Any(e => e.Kind == ContactKind.Voice && e.Source == expectedSeat),
                        "ordered exchange or shared call");
                    foreach (var session in crew)
                    {
                        string cache = Directory.GetFiles(Path.Combine(homes[crew.IndexOf(session)], "charts")).Single();
                        Require(Hash(cache) == Hash(chart), "guest substituted a chart");
                    }
                    File.WriteAllText(stop, "");
                    Require(config.Stopping, "missing stop signal");
                    // Close first with all four sockets still connected, as
                    // the launcher's stop signal does on a live server.
                    server.Dispose();
                }
                finally { foreach (var session in crew) session.Dispose(); }
            }

            File.Delete(ready);
            File.Delete(stop);
            string island = Directory.GetFiles(Path.Combine(homes[0], "charts")).Single();
            File.WriteAllBytes(island, new byte[] { 1, 2, 3 });
            using (var restarted = DedicatedRoom.StartAsync(serverRuntime, config, timeout.Token).GetAwaiter().GetResult())
            using (var guest = Seat(restarted, 0))
            {
                var frame = guest.Snapshot;
                Require(frame.Seat == expectedSeat && frame.Crew[expectedSeat].Ack == 12 &&
                    frame.Crew.Count(s => s.Online) == 1 && Hash(island) == Hash(chart),
                    "lost seat or wrong chart after restart");
                guest.Advance(new Command(13, default, -0.5f));
                Pump(restarted, () => guest.Snapshot.Crew[expectedSeat].Ack == 13);
                using var returning = Seat(restarted, 1, cached: true);
                Require(returning.Snapshot.Crew[returning.Snapshot.Seat].Ack == 12, "lost second seat on a cache hit");
            }
            Console.WriteLine("Exact build and revision admission, four loopback seats, ordered input, signals, restart and cache repair passed.");
        }
    }
}
