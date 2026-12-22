#if !UNITY_WEBGL || UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Threading;
using System.Threading.Tasks;
using Labyrinth.Contracts;

namespace Labyrinth.Session
{
    // The Container receives GET /room on port 8080. The Worker has already
    // selected the room. Never derive a store, seed or writer from this request.
    public sealed class RoomServer : IDisposable
    {
        readonly RoomAuthority room;
        readonly RoomDelta updates = new RoomDelta();
        readonly Lazy<byte[]> compressed;
        readonly TcpListener listener;
        readonly CancellationTokenSource stop = new CancellationTokenSource();
        readonly object gate = new object();
        readonly Stopwatch empty = Stopwatch.StartNew();
        int connections;
        bool disposed;
        public IPEndPoint Endpoint { get; }
        public Task Completion { get; }
        public int Connections { get { lock (gate) return connections; } }
        public bool IdleExpired { get { lock (gate) return connections == 0 &&
            empty.Elapsed >= TimeSpan.FromSeconds(RoomLimits.IdleSeconds); } }

        public static RoomServer Start(RoomAuthority room, IPEndPoint endpoint) => new RoomServer(room, endpoint);

        RoomServer(RoomAuthority room, IPEndPoint endpoint)
        {
            this.room = room ?? throw new ArgumentNullException(nameof(room));
            compressed = new Lazy<byte[]>(() => RoomTransfer.Compress(room.Chart));
            listener = new TcpListener(endpoint);
            listener.Start(Rules.Crew);
            Endpoint = (IPEndPoint)listener.LocalEndpoint;
            Completion = AcceptLoop(stop.Token);
        }

        async Task AcceptLoop(CancellationToken token)
        {
            var sessions = new List<Task>();
            try
            {
                while (!token.IsCancellationRequested)
                {
                    var tcp = await listener.AcceptTcpClientAsync().ConfigureAwait(false);
                    for (int i = sessions.Count - 1; i >= 0; --i)
                    {
                        if (!sessions[i].IsCompleted) continue;
                        await sessions[i].ConfigureAwait(false);
                        sessions.RemoveAt(i);
                    }
                    // At most four handshakes or players plus a single socket
                    // receiving 409. No queue of partial upgrades.
                    bool full;
                    lock (gate)
                    {
                        full = connections == Rules.Crew;
                        if (sessions.Count >= Rules.Crew + 1) { tcp.Dispose(); continue; }
                        if (!full) { ++connections; empty.Reset(); }
                    }
                    sessions.Add(Serve(tcp, full, token));
                }
            }
            catch (Exception e) when (token.IsCancellationRequested &&
                                      (e is ObjectDisposedException || e is SocketException)) { }
            finally
            {
                listener.Stop();
                stop.Cancel();
                await Task.WhenAll(sessions).ConfigureAwait(false);
            }
        }

        async Task Serve(TcpClient tcp, bool full, CancellationToken token)
        {
            using (tcp)
            using (token.Register(tcp.Dispose))
            try
            {
                using var socket = await RoomSocket.Accept(tcp, full, token).ConfigureAwait(false);
                if (socket == null) return;
                try
                {
                    RoomWire.CheckHello(await socket.Receive(token).ConfigureAwait(false), room.Content);
                    await socket.Send(RoomWire.Offer(room), token).ConfigureAwait(false);
                    await RoomTransfer.Send(socket, compressed, token).ConfigureAwait(false);
                    using var peer = RoomWire.Reserve(await socket.Receive(token).ConfigureAwait(false), room);
                    using var cancel = token.Register(peer.Dispose);
                    await socket.Send(RoomWire.Seat(RoomWire.Proposed, peer), token).ConfigureAwait(false);
                    byte[] confirmation = await socket.Receive(token).ConfigureAwait(false);
                    if (!confirmation.AsSpan().SequenceEqual(peer.Ticket.ToByteArray()))
                        throw new InvalidDataException("Unconfirmed seat.");
                    RoomFrame initial = await peer.Request(default, true).ConfigureAwait(false);
                    await socket.Send(RoomWire.Seat(RoomWire.Welcome, peer, initial), token).ConfigureAwait(false);
                    await Stream(socket, peer, initial, token).ConfigureAwait(false);
                }
                catch (RoomDeniedException denied)
                {
                    await socket.Send(RoomWire.Deny(denied.Reason), token).ConfigureAwait(false);
                    await socket.Close(token).ConfigureAwait(false);
                }
            }
            catch (Exception e) when (e is IOException || e is InvalidDataException || e is WebSocketException ||
                                      e is SocketException || e is OperationCanceledException || e is ObjectDisposedException)
            {
                // A broken connection releases only its own reservation. No
                // remote body, ticket or invitation belongs in a diagnostic.
            }
            finally
            {
                if (!full) lock (gate) { if (--connections == 0) empty.Restart(); }
            }
        }

        async Task Stream(RoomSocket socket, RoomAuthority.Peer peer, RoomFrame initial, CancellationToken token)
        {
            // The confirmed seat precedes the first rendered frame. WebGL
            // assembles the island on the same thread that sends commands.
            // Grant one bounded mount interval after Welcome, and another each
            // time the expedition moves to a new island. Incomplete admissions
            // and every other command keep their usual deadline.
            bool first = true;
            Task<byte[]> Receive(CancellationToken cancel)
            {
                var result = socket.Receive(cancel, deferClose: true, mounting: first);
                first = false;
                return result;
            }
            try
            {
                await Exchange(peer, initial, updates, Receive, socket.Send, token, socket.Mounting)
                    .ConfigureAwait(false);
            }
            catch (EndOfStreamException)
            {
                // No concurrent data writer can race the WebSocket close frame.
                await socket.Close(token).ConfigureAwait(false);
            }
        }

        // One reader and one writer per connection. A checkpoint, a sequence
        // of adjacent fixed steps or a slow send must not leave the next
        // command sitting unread while the authority advances.
        internal static async Task Exchange(RoomAuthority.Peer peer, RoomFrame initial, RoomDelta updates,
            Func<CancellationToken, Task<byte[]>> receive, Func<byte[], CancellationToken, Task> send,
            CancellationToken token, Action mounting = null)
        {
            const int window = RoomDelta.InFlight;
            var pending = new (Task<RoomFrame> reply, int age)[window];
            using var free = new SemaphoreSlim(window, window);
            using var ready = new SemaphoreSlim(0, window);
            using var stop = CancellationTokenSource.CreateLinkedTokenSource(token);

            async Task Read()
            {
                int tail = 0, available = 0;
                while (true)
                {
                    byte[] request = await receive(stop.Token).ConfigureAwait(false);
                    if (!free.Wait(0)) throw new InvalidDataException("Too many pending room inputs.");
                    if ((request.Length == 1 || request.Length == 2) && request[0] == RoomDelta.Recover)
                    {
                        // Age is relative to preceding commands, including
                        // those still awaiting a tick. Reject an invalid repair
                        // before reading any more commands from this peer.
                        int age = request.Length == 1 ? 0 : request[1];
                        if (age >= available) throw new InvalidDataException("Unknown snapshot.");
                        available = age;
                        pending[tail] = (null, age);
                    }
                    else
                    {
                        pending[tail] = (peer.Request(RoomWire.ReadInput(request)), 0);
                        available = Math.Min(available + 1, window);
                    }
                    tail = (tail + 1) % window;
                    ready.Release();
                }
            }

            async Task Write()
            {
                var history = new RoomFrame[window];
                RoomFrame delivered = initial;
                int head = 0, cursor = 0;
                while (true)
                {
                    await ready.WaitAsync(stop.Token).ConfigureAwait(false);
                    var (reply, age) = pending[head];
                    byte[] packet;
                    if (reply == null)
                    {
                        // Repair in wire order without replacing the latest baseline.
                        int index = (cursor + window - 1 - age) % window;
                        packet = RoomDelta.Full(history[index]);
                    }
                    else
                    {
                        RoomFrame frame = await reply.ConfigureAwait(false);
                        packet = updates.Encode(delivered, frame);
                        if (frame.Run != delivered.Run) mounting?.Invoke();
                        history[cursor] = delivered = frame;
                        cursor = (cursor + 1) % window;
                    }
                    // The immutable reply now belongs to the sole writer. A
                    // client may receive it and submit a replacement before
                    // the send continuation runs. Return its slot first.
                    pending[head] = default;
                    head = (head + 1) % window;
                    free.Release();
                    await send(packet, stop.Token).ConfigureAwait(false);
                }
            }

            Task writer = Write(), reader = Read();
            await Task.WhenAny(reader, writer).ConfigureAwait(false);
            stop.Cancel();
            peer.Dispose(); // Release a writer still waiting for the next game tick.
            await Task.WhenAll(reader, writer).ConfigureAwait(false);
        }

        // Stop transport before closing the authority on its simulation thread.
        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            stop.Cancel();
            listener.Stop();
            try { Completion.GetAwaiter().GetResult(); }
            finally { stop.Dispose(); }
        }
    }
}
#endif
