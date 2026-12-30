using System;
using System.Buffers.Binary;
using System.IO;
using System.Linq;
using System.Net.WebSockets;
using System.Threading;
using System.Threading.Tasks;
using Labyrinth.Contracts;
using Labyrinth.Session;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        static partial class RoomEvidence
        {
            // Use the platform client independently of our upgrade and framing.
            sealed class WireGuest : IDisposable
            {
                readonly ClientWebSocket socket = new ClientWebSocket();
                readonly CancellationTokenSource stop = new CancellationTokenSource(TimeSpan.FromSeconds(6));

                internal WireGuest(RoomServer server)
                {
                    socket.Options.Proxy = null;
                    socket.ConnectAsync(new Uri(Address(server)), stop.Token).GetAwaiter().GetResult();
                }

                internal void Send(byte[] message, bool final = true, WebSocketMessageType type = WebSocketMessageType.Binary)
                    => socket.SendAsync(new ArraySegment<byte>(message), type, final, stop.Token).GetAwaiter().GetResult();

                internal async Task<byte[]> Receive()
                {
                    var bytes = new byte[RoomLimits.Message];
                    int position = 0;
                    while (true)
                    {
                        var result = await socket.ReceiveAsync(new ArraySegment<byte>(bytes, position,
                            bytes.Length - position), stop.Token);
                        Require(result.MessageType == WebSocketMessageType.Binary, "expected binary room response");
                        position += result.Count;
                        if (result.EndOfMessage) return bytes[..position];
                    }
                }

                internal byte[] Offer()
                {
                    byte[] hello = new byte[42];
                    BinaryPrimitives.WriteUInt32LittleEndian(hello, Rules.Protocol);
                    BinaryPrimitives.WriteUInt16LittleEndian(hello.AsSpan(4), Rules.Schema);
                    BinaryPrimitives.WriteUInt32LittleEndian(hello.AsSpan(6), Rules.Generator);
                    Send(hello[..7], false);
                    Send(hello[7..]);
                    byte[] offer = Receive().GetAwaiter().GetResult();
                    Require(BinaryPrimitives.ReadUInt32LittleEndian(offer) == 2, "no chart offer");
                    return offer[4..36];
                }

                internal byte[] Propose(bool corrupt)
                {
                    var ready = new byte[49];
                    Offer().CopyTo(ready, 0);
                    if (corrupt) ready[3] ^= 1;
                    Send(new byte[] { 0 });
                    Send(ready);
                    var proposal = Receive().GetAwaiter().GetResult();
                    Require(BinaryPrimitives.ReadUInt32LittleEndian(proposal) == (corrupt ? 1U : 3U),
                        "chart digest admission");
                    return proposal;
                }

                public void Dispose() { socket.Dispose(); stop.Dispose(); }
            }

            static void InterruptedWindow(RoomAuthority room, RoomServer server)
            {
                using var raw = new WireGuest(server);
                raw.Offer();
                raw.Send(new byte[] { 1 });
                int length = BinaryPrimitives.ReadInt32LittleEndian(raw.Receive().GetAwaiter().GetResult());
                Require(length > RoomLimits.Chunk * RoomLimits.Window, "fixture did not cross the window");
                for (int i = 0; i < RoomLimits.Window; ++i)
                {
                    byte[] bytes = raw.Receive().GetAwaiter().GetResult();
                    Require(bytes.Length == RoomLimits.Chunk + 8 &&
                        BinaryPrimitives.ReadUInt64LittleEndian(bytes) == RoomLimits.Chunk, "unexpected chart chunk");
                }
                raw.Send(new byte[4]);
                Until(room, () => server.Connections == 0);
                Require(room.Generation == 1, "incorrect window acknowledgement consumed a seat");
            }

            internal static void ConcurrentClients(string root)
            {
                var source = new Source(1);
                using var store = new FileRoomStore(Path.Combine(root, "parallel"));
                using var room = source.Open(store);
                using var server = Listen(room);
                string cache = Path.Combine(root, "parallel-cache");
                var guests = Enumerable.Range(0, Rules.Crew).Select(_ => new Profile(source, cache)).ToArray();
                var connecting = guests.Select(g => RoomClient.ConnectAsync(Address(server), g.Guest));
                var clients = Drive(room, Task.WhenAll(connecting));
                try
                {
                    Require(clients.Select(p => p.Seat).Order().SequenceEqual(Enumerable.Range(0, Rules.Crew)) &&
                        Directory.GetFiles(cache).Length == 1, "parallel joins or cache publication diverged");
                    Require(!server.IdleExpired && source.Game.Online == Rules.Crew, "live connections marked idle");
                    var commands = clients.Select(c => c.ExchangeAsync(new Command(1, default, 0)));
                    Drive(room, Task.WhenAll(commands));
                    Require(source.Game.Accepted == 4, "concurrent commands lost");
                    clients[0].Dispose();
                    Until(room, () => server.Connections == 3 && source.Game.Online == 3);
                    using var partial = new WireGuest(server);
                    partial.Offer();
                    server.Dispose();
                    Require(server.Completion.IsCompletedSuccessfully && server.Connections == 0,
                            "shutdown left a task behind");
                    room.Advance();
                    Require(source.Game.Online == 0, "shutdown did not release all players");
                }
                finally { foreach (var client in clients) client.Dispose(); }
                Console.WriteLine("Four simultaneous joins, cache publication and shutdown with an unfinished guest passed.");
            }

            internal static void InterruptedAdmission(string root)
            {
                var source = new Source(ulong.MaxValue);
                using var store = new FileRoomStore(Path.Combine(root, "partial"));
                using var room = source.Open(store, Build);
                using var server = Listen(room);
                void Released()
                {
                    Until(room, () => server.Connections == 0);
                    room.Advance();
                    Require(source.Game.Online == 0 && room.Generation == 1 &&
                        RoomSave.Decode(store.ReadCheckpoint()).Accounts.All(a => a.Ticket == Guid.Empty),
                        "interrupted join allocated a seat");
                }

                var pending = Enumerable.Range(0, Rules.Crew).Select(_ => new WireGuest(server)).ToArray();
                try
                {
                    Require(server.Connections == Rules.Crew && source.Game.Online == 0, "partial upgrade count");
                    Denied(() => Join(room, server, new Profile(source)), RoomDenial.Full);
                }
                finally { foreach (var socket in pending) socket.Dispose(); }
                Released();
                // Vary the protocol alone, then repeat at the observed padded length.
                // Both attempts must release the pending connection without seating anyone.
                using var fixture = ReadFixture("room-v1.json");
                var rejected = fixture.RootElement.GetProperty("rejectedGreeting");
                uint protocol = rejected.GetProperty("protocol").GetUInt32();
                int length = rejected.GetProperty("bytes").GetInt32();
                Require(protocol == 13 && length == 108, "unexpected rejection sample");
                byte[] hello = RoomWire.Hello(room.Content);
                BinaryPrimitives.WriteUInt32LittleEndian(hello, protocol);
                foreach (int size in new[] { hello.Length, length })
                {
                    using var stale = new WireGuest(server);
                    Array.Resize(ref hello, size);
                    stale.Send(hello);
                    byte[] denial = stale.Receive().GetAwaiter().GetResult();
                    Require(BinaryPrimitives.ReadUInt32LittleEndian(denial) == 1 &&
                        System.Text.Encoding.ASCII.GetString(denial, 12, denial.Length - 12) == "incompatible protocol",
                        "wrong denial for incompatible greeting");
                    Released();
                }
                using (var text = new WireGuest(server))
                {
                    text.Send(new byte[] { 65 }, true, WebSocketMessageType.Text);
                    Released();
                }
                using (var oversized = new WireGuest(server))
                {
                    oversized.Send(new byte[Rules.InputLimit], false);
                    oversized.Send(new byte[1]);
                    Released();
                }
                using (var receiving = new WireGuest(server))
                {
                    receiving.Offer();
                    receiving.Send(new byte[] { 1 });
                    Require(receiving.Receive().GetAwaiter().GetResult().Length == 4, "chart byte length");
                }
                Released();
                using (var mismatch = new WireGuest(server)) mismatch.Propose(true);
                Released();
                using (var staged = new WireGuest(server)) staged.Propose(false);
                Released();
                using (var unconfirmed = new WireGuest(server))
                {
                    unconfirmed.Propose(false);
                    unconfirmed.Send(new byte[16]);
                    Released();
                }

                var staleContent = new RoomGuest(source.Verify, _ => { }, contentId: Enumerable.Repeat((byte)1, 32).ToArray());
                Denied(() => Drive(room, RoomClient.ConnectAsync(Address(server), staleContent)), RoomDenial.Update);
                var decline = new Profile(source, check: b => throw new InvalidDataException("stale installed trial"));
                Reject(() => Join(room, server, decline), "build verification failure");
                var wrongWorld = new RoomGuest((_, _) => throw new InvalidDataException("semantic chart error"), _ => { });
                Reject(() => Drive(room, RoomClient.ConnectAsync(Address(server), wrongWorld)), "semantic chart error");
                Released();

                var unverified = new Profile(source);
                bool checkedChart = false;
                unverified.Guest.ReadChart = async (seed, bytes, token) =>
                {
                    await Task.Yield();
                    token.ThrowIfCancellationRequested();
                    source.Verify(seed, bytes);
                    checkedChart = true;
                    throw new InvalidDataException("late bank failure");
                };
                Reject(() => Join(room, server, unverified), "failure after yielding inside a chart");
                Released();
                Require(checkedChart && unverified.Files.Count == 0, "asked for a ticket before finishing the chart");

                var interrupted = new Profile(source) { BeforeWrite = _ => throw new IOException("private profile full") };
                Throws<IOException>(() => Join(room, server, interrupted), "unwritable private ticket");
                Released();
                using var interruption = new CancellationTokenSource();
                interrupted.BeforeWrite = null;
                interrupted.AfterWrite = _ => interruption.Cancel();
                Throws<OperationCanceledException>(() => Drive(room, RoomClient.ConnectAsync(Address(server),
                    interrupted.Guest, interruption.Token)), "cancelled proposal");
                Released();
                var unused = interrupted.Files.Single().Value;
                interrupted.AfterWrite = null;
                interrupted.BeforeWrite = bytes =>
                {
                    if (bytes[64] == 0) throw new IOException("simulated loss after welcome");
                };
                Throws<IOException>(() => Join(room, server, interrupted), "interrupted ticket activation");
                Until(room, () => server.Connections == 0 && source.Game.Online == 0);
                var original = interrupted.Files.Single().Value;
                Require(original[64] == 1 && room.Generation > 1 &&
                    !unused.AsSpan(48, 16).SequenceEqual(original.AsSpan(48, 16)),
                    "unconfirmed proposal was mistaken for a saved seat");
                interrupted.BeforeWrite = null;
                // An admission can be cancelled between two passes over
                // the island after the seat was welcomed. Keep it pending
                // until the complete first reply has actually been read.
                using var opening = new CancellationTokenSource();
                interrupted.Guest.ReadWelcome = async (frame, token) =>
                {
                    await Task.Yield();
                    opening.Cancel();
                };
                Throws<OperationCanceledException>(() => Drive(room, RoomClient.ConnectAsync(Address(server),
                    interrupted.Guest, opening.Token)), "cancelled while opening the first frame");
                Until(room, () => server.Connections == 0 && source.Game.Online == 0);
                Require(interrupted.Files.Single().Value.AsSpan().SequenceEqual(original),
                    "cancelled welcome committed the private ticket");
                interrupted.Guest.ReadWelcome = null;
                using var rejoined = Join(room, server, interrupted);
                Require(rejoined.Seat == 0 && interrupted.Files.Single().Value[64] == 0 &&
                    original.AsSpan(48, 16).SequenceEqual(interrupted.Files.Single().Value.AsSpan(48, 16)),
                    "lost private ticket after activation failure");
                Denied(() => Join(room, server, interrupted), RoomDenial.AlreadyConnected);
                Console.WriteLine("Independent WebSocket passed pending upgrades, fragmented hello, protocol 13 denial, " +
                                  "binary bounds, pre-seat failures and interrupted ticket activation.");
            }
        }
    }
}
