using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using Labyrinth.Contracts;
using Labyrinth.Session;
using Labyrinth.Simulation;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        static void RoomChecks(string[] args)
        {
            var temp = Directory.CreateTempSubdirectory("labyrinth-room-");
            try
            {
                if (args.Length > 1)
                {
                    if (args.Length == 2 && args[1] == "--browser")
                    {
                        RoomEvidence.RoomContract();
                        RoomEvidence.Browser(temp.FullName);
                    }
                    else if (args.Length == 2 && args[1] == "--measure")
                        RoomEvidence.Measure(temp.FullName, null);
                    else if (args.Length == 2 && args[1] == "--latency")
                        RoomEvidence.Latency();
                    else if (args.Length == 2 && args[1] == "--mount")
                        RoomEvidence.SlowMount(temp.FullName);
                    else if (args.Length == 2 && args[1] == "--checkpoints")
                    {
                        RoomEvidence.Periodic(temp.FullName);
                        RoomEvidence.Solo(temp.FullName);
                    }
                    else if ((args.Length == 3 || args.Length == 4) && (args[1] == "--frames" || args[1] == "--codec"))
                        RoomEvidence.Measure(temp.FullName, args[2], args.Length == 4 ?
                            int.Parse(args[3], System.Globalization.CultureInfo.InvariantCulture) : Rules.Crew,
                            args[1] == "--codec");
                    else throw new ArgumentException("Expected room, room --browser, room --latency, room --mount, room --checkpoints, room --measure or room --frames|--codec FILE [clients].");
                    return;
                }
                RoomEvidence.RoomContract();
                RoomEvidence.Browser(temp.FullName);
                RoomEvidence.CatchUp();
                RoomEvidence.Periodic(temp.FullName);
                RoomEvidence.BinaryBounds();
                RoomEvidence.DeltaRoundTrips();
                RoomEvidence.Damage(temp.FullName);
                RoomEvidence.Histories(temp.FullName);
                RoomEvidence.Loopback(temp.FullName);
                RoomEvidence.FrozenAndLease(temp.FullName);
                RoomEvidence.Solo(temp.FullName);
                RoomEvidence.InterruptedAdmission(temp.FullName);
                RoomEvidence.ConcurrentClients(temp.FullName);
                RoomEvidence.Streaming(temp.FullName);
                RoomEvidence.Delayed(temp.FullName);
                RoomEvidence.Claims();
                RoomEvidence.Unseeded();
            }
            finally { temp.Delete(true); }
        }

        static partial class RoomEvidence
        {
            const ulong First = 8271763574591022428UL, Second = 17268595752576991152UL;
            static readonly PlayBuild Build = new PlayBuild(101, new string('b', 40), Rules.Protocol,
                new string('7', 64), (int)Rules.Generator, Rules.Schema);

            static T Throws<T>(Action call, string what) where T : Exception
            {
                try { call(); }
                catch (T expected) { return expected; }
                throw new InvalidDataException("Accepted " + what);
            }

            static void Denied(Action call, RoomDenial reason) =>
                Require(Throws<RoomDeniedException>(call, reason.ToString()).Reason == reason, "wrong denial");

            internal static void RoomContract()
            {
                using var json = ReadFixture("room-v1.json");
                var fixture = json.RootElement;
                var host = fixture.GetProperty("host");
                int Value(string name) => host.GetProperty(name).GetInt32();
                Require(fixture.GetProperty("schema").GetInt32() == 1 &&
                    host.GetProperty("origin").GetString() == "https://" + RoomLimits.Host &&
                    host.GetProperty("store").GetString() == WorkerRoomStore.Origin &&
                    Value("maximumSeats") == Rules.Crew && Value("idleSeconds") == RoomLimits.IdleSeconds &&
                    Value("containerPort") == RoomLimits.Port && Value("defaultStartSeconds") == RoomLimits.StartSeconds &&
                    Value("seededStartSeconds") == RoomLimits.SeededStartSeconds &&
                    Value("checkpointBytes") == Rules.SaveLimit && Value("chartBytes") == Rules.ChartLimit &&
                    Value("storagePartBytes") == Rules.StoragePart && Value("inboundMessageBytes") == Rules.InputLimit &&
                    Value("outboundMessageBytes") == RoomLimits.Message && Value("transferChunkBytes") == RoomLimits.Chunk &&
                    Value("acknowledgeEveryChunks") == RoomLimits.Window &&
                    Rules.ParseSeed(host.GetProperty("maxGeneration").GetString()) == RoomLimits.LastGeneration,
                    "Worker contract drift");
                Require(Rules.Protocol == 16 && Rules.Generator == 2 && Rules.Schema == 1, "unexpected v1 contract");
                foreach (string id in new[] { "original_7", new string('a', 32) })
                {
                    string target = "wss://" + RoomLimits.Host + "/rooms/" + id + "/join";
                    foreach (string input in new[] { id, "#" + id, "https://" + RoomLimits.Host + "/#" + id,
                                                      "labyrinth://join/" + id, "/rooms/" + id + "/join", target })
                        Require(RoomClient.Resolve(input).AbsoluteUri == target, "changed invitation");
                }
                foreach (string invalid in new[] { "A", "", new string('x', 33), "https://other.test/#room",
                    "wss://other.test/rooms/west/join", "ws://other.test/room", "west?ticket=42",
                    "/rooms//join", "/rooms/../join", "/rooms/west/join?ticket=42", "/rooms/west/join/other",
                    "labyrinth://join/../west", "west%2fjoin", "ws://127.0.0.1:4000/room?q=1" })
                    Reject(() => RoomClient.Resolve(invalid), "invalid invitation");
                var inputBytes = RoomWire.Input(new Command(1, default, 0));
                Require(inputBytes.Length == 30 && inputBytes[0] == 1 && inputBytes.Skip(1).All(x => x == 0),
                        "Worker input layout");
            }

            // A disposable opaque checkpoint/snapshot probe. The real contract
            // Crew owns input admission and voice. Tests supply outcome changes,
            // never a parallel simulation, world compiler or rule for banking.
            class Probe : IRoomGame
            {
                readonly Crew crew = new Crew(new Harbor(new Point(74, -420)));
                readonly bool[] participated = new bool[Rules.Crew];
                public ulong Tick { get; private set; }
                public uint Run { get; private set; }
                public bool Won { get; private set; }
                public bool Wipe { get; set; }
                public bool BankNext { get; set; }
                public bool SailNext { get; set; }
                public int Accepted { get; private set; }
                internal Command LastInput { get; private set; }
                public int Online => Enumerable.Range(0, Rules.Crew).Count(i => Player(i).Online);
                public Sailor Player(int seat) => crew[seat];
                public bool Participated(int seat) => participated[seat];
                public void Join(int seat) { crew.Join(seat); participated[seat] |= !Won; }
                public void Leave(int seat) => crew.Leave(seat);
                public void Forget(int seat) { crew.Mutable(seat) = default; participated[seat] = false; }

                public void Step(ReadOnlySpan<Command> commands)
                {
                    Require(crew.Observe(commands), "empty room advanced");
                    LastInput = commands[0];
                    for (int i = 0; i < Rules.Crew; ++i)
                    {
                        if (commands[i].Sequence == 0) continue;
                        Require(crew.Intent(i).Sequence == commands[i].Sequence, "stale input sent to game");
                        ++Accepted;
                        if (Wipe && commands[i].Action == Verb.New) SailNext = true;
                    }
                    if (!Wipe) ++Tick;
                    if (BankNext) { Won = true; BankNext = false; }
                    if (SailNext)
                    {
                        ++Run;
                        Tick = 0;
                        Won = Wipe = SailNext = false;
                        for (int i = 0; i < Rules.Crew; ++i) participated[i] = crew[i].Online;
                    }
                }

                internal byte[] Published { get; set; }
                public byte[] Snapshot() => Published ?? Checkpoint();
                public byte[] Checkpoint()
                {
                    using var stream = new MemoryStream();
                    using var w = new BinaryWriter(stream);
                    w.Write(0x00ff0042);
                    w.Write(Tick);
                    w.Write(Run);
                    w.Write(Won);
                    w.Write(Wipe);
                    w.Write(Accepted);
                    for (int i = 0; i < Rules.Crew; ++i)
                    {
                        var seat = crew[i];
                        w.Write(seat.Occupied);
                        w.Write(seat.Online);
                        w.Write(seat.Ack);
                        w.Write(seat.Voice);
                        w.Write(seat.Selected);
                        w.Write(participated[i]);
                    }
                    return stream.ToArray();
                }

                public Probe(byte[] bytes = null)
                {
                    if (bytes == null) return;
                    using var r = new BinaryReader(new MemoryStream(bytes, false));
                    Require(r.ReadInt32() == 0x00ff0042, "wrong opaque save");
                    Tick = r.ReadUInt64();
                    Run = r.ReadUInt32();
                    Won = r.ReadBoolean();
                    Wipe = r.ReadBoolean();
                    Accepted = r.ReadInt32();
                    for (int i = 0; i < Rules.Crew; ++i)
                    {
                        ref Sailor player = ref crew.Mutable(i);
                        player.Occupied = r.ReadBoolean();
                        player.Online = r.ReadBoolean();
                        player.Ack = r.ReadUInt64();
                        player.Voice = r.ReadByte();
                        player.Selected = r.ReadByte();
                        participated[i] = r.ReadBoolean();
                    }
                    Require(r.BaseStream.Position == bytes.Length, "changed checkpoint bytes");
                }
            }

            sealed class Source
            {
                internal readonly ulong Seed;
                internal readonly byte[] Bytes;
                internal int Creates, Verifications;
                internal Probe Game;
                internal ulong Now = 4000;
                internal Source(ulong seed, int length = 512)
                {
                    Seed = seed;
                    Bytes = new byte[length];
                    new Random(82).NextBytes(Bytes);
                    BinaryPrimitives.WriteUInt64LittleEndian(Bytes, seed);
                }
                internal byte[] Create(ulong seed)
                {
                    Require(seed == Seed && Creates++ == 0, "unexpected generation or regeneration");
                    return Bytes;
                }
                internal void Verify(ulong seed, byte[] bytes)
                {
                    Require(seed == Seed && Bytes.AsSpan().SequenceEqual(bytes), "chart bytes or seed changed");
                    Interlocked.Increment(ref Verifications);
                }
                internal IRoomGame Mount(RoomChart chart, byte[] bytes)
                {
                    Require(chart.Seed == Seed && chart.Bytes.Span.SequenceEqual(Bytes), "wrong chart mounted");
                    return Game = new Probe(bytes);
                }
                internal RoomAuthority Open(IRoomStore store, PlayBuild build = default) =>
                    RoomAuthority.Open(store, Seed, Create, Verify, Mount, clock: () => Now, build: build);
            }

            sealed class Profile
            {
                internal readonly Dictionary<string, byte[]> Files = new Dictionary<string, byte[]>();
                internal readonly RoomGuest Guest;
                internal Probe Latest;
                internal Action<byte[]> BeforeWrite { get; set; }
                internal Action<byte[]> AfterWrite { get; set; }
                internal int Frames;
                internal Profile(Source source, string cache = null, Action<PlayBuild> check = null)
                {
                    Guest = new RoomGuest(source.Verify, frame =>
                    {
                        Latest = new Probe(frame.Bytes);
                        Require(Latest.Tick == frame.Tick && Latest.Run == frame.Run, "unrelated snapshot payload");
                        ++Frames;
                    }, cache, loadTicket: k => Files.GetValueOrDefault(k),
                       saveTicket: (k, bytes) => { BeforeWrite?.Invoke(bytes); Files[k] = bytes; AfterWrite?.Invoke(bytes); },
                       verifyAuthority: check);
                }
            }

            static RoomServer Listen(RoomAuthority room) => RoomServer.Start(room, new IPEndPoint(IPAddress.Loopback, 0));
            static string Address(RoomServer server) => "ws://" + server.Endpoint + "/room";
            static void Until(RoomAuthority room, Func<bool> completed)
            {
                var timer = Stopwatch.StartNew();
                while (!completed())
                {
                    if (timer.ElapsedMilliseconds > 8000) throw new TimeoutException("Loopback room did not respond.");
                    room.Advance();
                    Thread.Sleep(1); // Accelerated test clock, one owner. Never used in production.
                }
            }
            static T Drive<T>(RoomAuthority room, Task<T> task)
            {
                Until(room, () => task.IsCompleted);
                return task.GetAwaiter().GetResult();
            }
            static RoomClient Join(RoomAuthority room, RoomServer server, Profile profile) =>
                Drive(room, RoomClient.ConnectAsync(Address(server), profile.Guest));

            // Wait on a real socket clock. Every browser is silent for longer
            // than an ordinary command deadline. One guest has not sent an input
            // yet and is still drawing its first frame. In another room the
            // guest was playing until a new expedition replaced its island.
            internal static void SlowMount(string root)
            {
                var source = new Source(First);
                using var store = new FileRoomStore(Path.Combine(root, "mount"));
                using var room = source.Open(store, Build);
                using var server = Listen(room);
                var captain = new Profile(source);
                using var active = Join(room, server, captain);
                using var loading = Join(room, server, new Profile(source));
                var command = new Command(1, default, 0, action: Verb.Call);
                Require(Drive(room, active.ExchangeAsync(command)).Ack == 1, "captain did not enter");
                var again = new Source(Second);
                using var shelf = new FileRoomStore(Path.Combine(root, "restart"));
                using var ended = again.Open(shelf, Build);
                using var host = Listen(ended);
                using var restarting = Join(ended, host, new Profile(again));
                Require(Drive(ended, restarting.ExchangeAsync(command)).Run == 0, "restarted before the wipe");
                again.Game.Wipe = true;
                Require(Drive(ended, restarting.ExchangeAsync(new Command(2, default, 0, action: Verb.New))).Run == 1,
                    "a wiped crew did not restart");
                var clock = Stopwatch.StartNew();
                void WaitUntil(int seconds)
                {
                    while (clock.Elapsed < TimeSpan.FromSeconds(seconds))
                    {
                        room.Advance();
                        ended.Advance();
                        Thread.Sleep(33);
                    }
                }
                WaitUntil(22);
                Require(server.Connections == 1 && !source.Game.Player(active.Seat).Online &&
                    source.Game.Player(loading.Seat).Online, "idle play must still expire during another guest's mount");
                // A real software-rendered browser lost its seat 63 s after Welcome.
                WaitUntil(65);
                Require(host.Connections == 1 && Drive(ended, restarting.ExchangeAsync(
                    new Command(3, default, 0, action: Verb.Call))).Ack == 3, "restarting lost the seat while mounting");
                Require(server.Connections == 1 && !source.Game.Player(active.Seat).Online &&
                    source.Game.Player(loading.Seat).Online, "mount grace must apply only before the first input");
                Require(Drive(room, loading.ExchangeAsync(command)).Ack == 1, "lost the delayed first input");
                using var returned = Join(room, server, captain);
                Require(returned.Seat == active.Seat && returned.Frame.Ack == 1 && source.Game.Accepted == 2,
                    "failed to recover the idle seat");
                Console.WriteLine("Delayed first and restarted mounts kept their seats. " +
                    "Idle play expired and rejoined exactly once.");
            }

            internal static void Solo(string root)
            {
                var source = new Source(0);
                var player = new Profile(source);
                using var store = new FileRoomStore(Path.Combine(root, "solo"));
                using var room = source.Open(store, Build);
                using var client = RoomClient.ConnectLocal(room, player.Guest);
                Require(client.Authority.Equals(Build) && player.Frames == 1, "local welcome");
                for (ulong i = 1; i <= RoomLimits.SaveEveryTicks; ++i)
                {
                    var frame = client.ExchangeLocal(new Command(i, default, 0, action: Verb.Use));
                    Require(frame.Tick == i && frame.Ack == i && player.Latest.Tick == i &&
                        player.Frames == (int)i + 1, "local catch-up lost a frame");
                }
                Require(room.Generation == 3 && source.Game.Accepted == RoomLimits.SaveEveryTicks,
                        "active 150-tick checkpoint cadence");
                var duplicate = client.ExchangeLocal(new Command(150, default, 0, action: Verb.New));
                Require(duplicate.Tick == 151 && duplicate.Ack == 150 && source.Game.Accepted == 150,
                        "duplicate local action");
                var queued = client.ExchangeAsync(new Command(151, default, 0));
                Throws<InvalidOperationException>(() => client.ExchangeLocal(default), "concurrent local step");
                room.Advance();
                Require(queued.GetAwaiter().GetResult().Tick == 152 && player.Latest.Tick == 152,
                        "synchronous and queued local paths diverged");
                Console.WriteLine("Solo passed with synchronous catch-up, duplicate rejection and 150-tick save.");
            }

            internal static void FrozenAndLease(string root)
            {
                var source = new Source(Second);
                string directory = Path.Combine(root, "recovery");
                string lease = Path.Combine(root, "locks", "recovery.lease");
                using var store = new FileRoomStore(directory, lease);
                Throws<IOException>(() => new FileRoomStore(directory, lease).Dispose(), "duplicate room lease");
                using var room = source.Open(store);
                using var server = Listen(room);
                using var peer = Join(room, server, new Profile(source));
                Throws<InvalidOperationException>(() => peer.ExchangeLocal(default), "remote synchronous step");
                Require(peer.Authority.Id == 0, "development build reported a release");
                foreach (string file in Directory.GetFiles(directory))
                    Require(File.ReadAllBytes(file).Length > 0, "unreadable profile file");
                Require(!File.Exists(Path.Combine(directory, "room.lease")), "lease was stored in hashed profile");
                source.Game.Wipe = true;
                RoomFrame Send(ulong seq, Verb action = Verb.None) => Drive(room,
                    peer.ExchangeAsync(new Command(seq, default, 0, action: action)));
                var first = Send(10);
                var delayed = Send(9, Verb.New);
                var duplicate = Send(10, Verb.New);
                var frozen = Send(11);
                Require(first.Tick == delayed.Tick && first.Tick == duplicate.Tick && first.Tick == frozen.Tick &&
                    first.Bytes.AsSpan().SequenceEqual(delayed.Bytes) && duplicate.Ack == 10 && frozen.Ack == 11 &&
                    source.Game.Accepted == 2 && frozen.Run == 0, "frozen room replayed or reordered inputs");
                var retry = Send(12, Verb.New);
                Require(retry.Ack == 12 && retry.Run == 1 && retry.Tick == 0 &&
                    Send(12, Verb.New).Run == 1 && source.Game.Accepted == 3, "retry skipped an expedition");
                var input = new Command(13, default, 0);
                Reject(() => RoomClient.CheckOrder(frozen, first, input), "reversed ack at frozen tick");
                Reject(() => RoomClient.CheckOrder(retry, frozen, input), "older voyage");
                Reject(() => RoomClient.CheckOrder(peer.Frame, retry, input), "older tick");
                Console.WriteLine("Wipe, repeated snapshot, ordered retry and external profile lease passed.");
            }

            internal static void Loopback(string root)
            {
                var source = new Source(First, RoomLimits.Window * RoomLimits.Chunk + 457);
                string directory = Path.Combine(root, "east");
                string cache = Path.Combine(root, "charts");
                var players = Enumerable.Range(0, Rules.Crew).Select(_ => new Profile(source, cache,
                    b => Require(b.Equals(Build), "wrong build passed to bootstrap"))).ToArray();
                var sockets = new RoomClient[Rules.Crew];
                Guid history;
                ulong stoppedAt;
                using (var store = new FileRoomStore(directory))
                using (var room = source.Open(store, Build))
                using (var server = Listen(room))
                {
                    history = room.History;
                    InterruptedWindow(room, server);
                    for (int i = 0; i < Rules.Crew; ++i)
                    {
                        var client = sockets[i] = Join(room, server, players[i]);
                        Require(client.Seat == i && client.Authority.Equals(Build) &&
                                client.Chart.Bytes.Span.SequenceEqual(source.Bytes), "wrong admitted seat or chart");
                        if (i == 0) Require(client.Frame.Tick == 0, "welcome skipped the initial room state");
                    }
                    Require(source.Game.Online == Rules.Crew && server.Connections == Rules.Crew, "incomplete crew");
                    Denied(() => Join(room, server, new Profile(source)), RoomDenial.Full);
                    var commands = sockets.Select((p, i) => p.ExchangeAsync(
                        new Command((ulong)i + 7, default, 0, action: Verb.Call, slot: (byte)i, loud: (byte)(96 + 2 * i))));
                    var frames = Drive(room, Task.WhenAll(commands));
                    Require(source.Game.Accepted == 4, "missing command");
                    for (int i = 0; i < Rules.Crew; ++i) Require(frames[i].Ack == (ulong)i + 7, "wrong ack");
                    var stale = sockets.Select((p, i) => p.ExchangeAsync(
                        new Command((ulong)i + (i % 2 == 0 ? 7UL : 1UL), default, 0, action: Verb.New)));
                    Drive(room, Task.WhenAll(stale));
                    foreach (var client in sockets)
                        Require(client.PayloadBytes < 2 * (30 + 20 + client.Frame.Bytes.Length) &&
                            client.PayloadBytes * Rules.Hz <= 2 * 16 * 1024, "application payload above fixture budget");
                    Require(source.Game.Accepted == 4 && players.All(p => p.Latest.Online == 4 &&
                        p.Latest.Player(3).Voice == 100 && p.Latest.Player(3).Selected == 3 && p.Latest.Accepted == 4),
                        "late input replayed or independent views disagree");
                    sockets[2].Dispose();
                    Until(room, () => server.Connections == 3 && source.Game.Online == 3);
                    Denied(() => Join(room, server, new Profile(source)), RoomDenial.Full);
                    Until(room, () => server.Connections == 3);
                    sockets[2] = Join(room, server, players[2]);
                    Require(sockets[2].Seat == 2 && sockets[2].Frame.Ack == 9, "disconnect lost the seat");
                    foreach (var client in sockets) client.Dispose();
                    Until(room, () => server.Connections == 0 && source.Game.Online == 0);
                    ulong tick = source.Game.Tick;
                    stoppedAt = tick;
                    room.Advance();
                    Require(tick == source.Game.Tick && RoomSave.Decode(store.ReadCheckpoint()).Payload.AsSpan()
                        .SequenceEqual(source.Game.Checkpoint()), "empty step or checkpoint changed");
                }
                using (var store = new FileRoomStore(directory))
                using (var room = source.Open(store, Build))
                using (var server = Listen(room))
                {
                    Require(room.History == history && source.Creates == 1 && source.Game.Online == 0,
                            "restart regenerated or moved the crew");
                    using var returned = Join(room, server, players[2]);
                    Require(returned.Seat == 2 && returned.Frame.Ack == 9 && returned.Frame.Tick == stoppedAt,
                            "restart lost the ticket or advanced before welcome");
                    Drive(room, returned.ExchangeAsync(new Command(9, default, 0, action: Verb.Use)));
                    Require(source.Game.Accepted == 4, "restart accepted a duplicate");
                    returned.Frame.Bytes[0] ^= 1; // Lose the local baseline after delivery.
                    var recovered = Drive(room, returned.ExchangeAsync(new Command(10, default, 0, action: Verb.Use)));
                    Require(returned.Recoveries == 1 && recovered.Ack == 10 && source.Game.Accepted == 5 &&
                            players[2].Latest.Accepted == 5, "missing baseline repeated or lost an action");
                    Drive(room, returned.ExchangeAsync(new Command(11, default, 0, action: Verb.Call)));
                    Require(returned.Recoveries == 1 && source.Game.Accepted == 6, "recovery did not reset the baseline");
                }
                Console.WriteLine($"Loopback {First} passed with four clients, fifth denied, disconnect, restart, " +
                                  "delta recovery, voice and late command rejection.");
            }
        }
    }
}
