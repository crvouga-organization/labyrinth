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
                    RoomFrame delivered = initial;
                    // Retain only a client's outstanding window. A later input
                    // can already be on the wire when a delta needs repair.
                    var history = new RoomFrame[RoomDelta.InFlight];
                    int cursor = 0, available = 0;
                    while (!token.IsCancellationRequested)
                    {
                        byte[] request = await socket.Receive(token).ConfigureAwait(false);
                        if ((request.Length == 1 || request.Length == 2) && request[0] == RoomDelta.Recover)
                        {
                            int age = request.Length == 1 ? 0 : request[1];
                            if (age >= available) throw new InvalidDataException("Unknown snapshot.");
                            int index = (cursor + history.Length - 1 - age) % history.Length;
                            // Each reply can be repaired once in delivery order.
                            // Do not change the current baseline or repeat input.
                            available = age;
                            await socket.Send(RoomDelta.Full(history[index]), token).ConfigureAwait(false);
                            continue;
                        }
                        Command command = RoomWire.ReadInput(request);
                        RoomFrame frame = await peer.Request(command).ConfigureAwait(false);
                        await socket.Send(updates.Encode(delivered, frame), token).ConfigureAwait(false);
                        history[cursor] = delivered = frame;
                        cursor = (cursor + 1) % history.Length;
                        available = Math.Min(available + 1, history.Length);
                    }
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
