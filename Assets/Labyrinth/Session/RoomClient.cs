using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Labyrinth.Contracts;

namespace Labyrinth.Session
{
    public sealed partial class RoomClient : IDisposable
    {
        readonly RoomAuthority.Peer local;
        readonly RoomSocket socket;
        readonly RoomGuest guest;
        readonly CancellationTokenSource lifetime = new CancellationTokenSource();
        int busy, closed;
        long payloadBytes;
        public RoomChart Chart { get; }
        public PlayBuild Authority { get; }
        public int Seat { get; }
        public RoomFrame Frame { get; private set; }
        // Actual bidirectional application bytes, excluding setup and framing.
        public long PayloadBytes => Interlocked.Read(ref payloadBytes);
        public int Recoveries { get; private set; }

        RoomClient(RoomGuest guest, RoomChart chart, int seat, RoomFrame initial,
                   RoomGuest.Admission admission, RoomAuthority.Peer local, RoomSocket socket, PlayBuild authority)
        {
            this.guest = guest;
            this.local = local;
            this.socket = socket;
            Seat = seat;
            Chart = chart;
            Authority = authority;
            Frame = initial;
            admission.Commit();
        }

        // Use a room code, the lobby fragment, the legacy labyrinth:// scheme or the
        // hosted WebSocket invitation. Only loopback may use ws.
        public static Uri Resolve(string invitation)
        {
            string value = invitation?.Trim() ?? "";
            const string path = "/rooms/";
            const string host = "wss://" + RoomLimits.Host + path;
            if (value.StartsWith(path, StringComparison.Ordinal)) value = "wss://" + RoomLimits.Host + value;
            if (value.StartsWith("ws://", StringComparison.Ordinal))
            {
                if (Uri.TryCreate(value, UriKind.Absolute, out var local) &&
                    (local.Host == "127.0.0.1" || local.Host == "[::1]") && local.Port > 0 &&
                    value == "ws://" + local.Authority + "/room") return local;
                throw new FormatException("Expected a loopback room.");
            }
            if (value.StartsWith(host, StringComparison.Ordinal) && value.EndsWith("/join", StringComparison.Ordinal) &&
                value.Length > host.Length + 5)
                value = value.Substring(host.Length, value.Length - host.Length - 5);
            else
                foreach (string prefix in new[] { "#", "labyrinth://join/", "https://" + RoomLimits.Host + "/#" })
                    if (value.StartsWith(prefix, StringComparison.Ordinal)) { value = value.Substring(prefix.Length); break; }
            if (value.Length < 1 || value.Length > 32) throw new FormatException("Invalid invitation.");
            foreach (char c in value)
                if (!(c >= 'a' && c <= 'z' || c >= '0' && c <= '9' || c == '-' || c == '_'))
                    throw new FormatException("Invalid invitation.");
            return new Uri(host + value + "/join");
        }

        // Solo shares the exact same reservation, ticket, input, save, claim
        // and snapshot rules. Advance on the simulation thread after queuing.
        public static RoomClient ConnectLocal(RoomAuthority room, RoomGuest guest)
        {
            if (!guest.Content.AsSpan().SequenceEqual(room.Content)) throw new RoomDeniedException(RoomDenial.Update);
            guest.VerifyAuthority?.Invoke(room.Authority);
            using var admission = new RoomGuest.Admission(guest, null, room.History);
            guest.Verify(room.Chart);
            var peer = room.Reserve(admission.Ticket, admission.Pending);
            try
            {
                admission.Stage(peer.Ticket);
                var frame = room.JoinLocal(peer);
                guest.Read(frame);
                return new RoomClient(guest, room.Chart, peer.Seat, frame, admission, peer, null, room.Authority);
            }
            catch { peer.Dispose(); throw; }
        }

        public static async Task<RoomClient> ConnectAsync(string address, RoomGuest guest, CancellationToken token = default,
                                                          IProgress<PlayProgress> progress = null)
        {
            if (guest == null) throw new ArgumentNullException(nameof(guest));
            token.ThrowIfCancellationRequested();
            Uri uri = Resolve(address);
            var socket = await RoomSocket.Connect(uri, token).ConfigureAwait(RoomSocket.CaptureContext);
            try
            {
                await socket.Send(RoomWire.Hello(guest.Content), token).ConfigureAwait(RoomSocket.CaptureContext);
#if UNITY_WEBGL && !UNITY_EDITOR
                progress?.Report(new PlayProgress("Waiting for room details", 0.12f));
#endif
                var offer = RoomWire.ReadOffer(await socket.Receive(token).ConfigureAwait(RoomSocket.CaptureContext), guest.Content);
                guest.VerifyAuthority?.Invoke(offer.build);
                progress?.Report(new PlayProgress("Opening the room chart", 0.20f));
                using var admission = new RoomGuest.Admission(guest, RoomGuest.Scope(uri), offer.history);
#if UNITY_WEBGL && !UNITY_EDITOR
                socket.Interruption = "The room chart did not finish loading.";
#endif
                RoomChart chart = await RoomTransfer.Receive(socket, guest, offer.seed, offer.digest, offer.length,
                                                             token, progress).ConfigureAwait(RoomSocket.CaptureContext);
                token.ThrowIfCancellationRequested();
#if UNITY_WEBGL && !UNITY_EDITOR
                socket.Interruption = "The connection stopped before you joined the crew.";
#endif
                await socket.Send(RoomWire.Ready(chart, admission), token).ConfigureAwait(RoomSocket.CaptureContext);
                using var proposal = RoomWire.Reader(await socket.Receive(token).ConfigureAwait(RoomSocket.CaptureContext));
                var expected = RoomWire.ReadSeat(proposal, RoomWire.Proposed);
                proposal.End();
                token.ThrowIfCancellationRequested();
                admission.Stage(expected.ticket);
                token.ThrowIfCancellationRequested();
                await socket.Send(expected.ticket.ToByteArray(), token).ConfigureAwait(RoomSocket.CaptureContext);
                using var welcome = RoomWire.Reader(await socket.Receive(token).ConfigureAwait(RoomSocket.CaptureContext));
                if (RoomWire.ReadSeat(welcome, RoomWire.Welcome) != expected)
                    throw new InvalidDataException("Room changed the confirmed seat.");
                var initial = RoomWire.ReadFrame(welcome);
                if (guest.ReadWelcome == null) guest.Read(initial);
                else
                {
                    await guest.ReadWelcome(initial, token).ConfigureAwait(RoomSocket.CaptureContext);
                    token.ThrowIfCancellationRequested();
                }
                return new RoomClient(guest, chart, expected.seat, initial, admission, null, socket, offer.build);
            }
            catch { socket.Dispose(); throw; }
        }

        void Begin()
        {
            if (Volatile.Read(ref closed) != 0) throw new ObjectDisposedException(nameof(RoomClient));
            if (Interlocked.Exchange(ref busy, 1) != 0) throw new InvalidOperationException("Input already pending.");
        }

        RoomFrame Accept(RoomFrame next, Command input)
        {
            CheckOrder(Frame, next, input);
            guest.Read(next);
            return Frame = next;
        }

        // Drives one whole solo tick on the simulation thread. Do not also
        // call Advance for this tick. Snapshot decoding completes before return.
        public RoomFrame ExchangeLocal(Command input)
        {
            if (local == null) throw new InvalidOperationException("A remote client cannot advance the room.");
            if (!input.Valid) throw new ArgumentException("Invalid room input.");
            Begin();
            try { return Accept(local.ExchangeLocal(input), input); }
            catch { Dispose(); throw; }
            finally { Volatile.Write(ref busy, 0); }
        }

        // Single exchange for callers that require the result before sending
        // another input. Interactive remote play uses StreamAsync.
        public async Task<RoomFrame> ExchangeAsync(Command input, CancellationToken token = default)
        {
            token.ThrowIfCancellationRequested();
            if (!input.Valid) throw new ArgumentException("Invalid room input.");
            Begin();
            try
            {
                RoomFrame next;
                if (local != null)
                {
                    using var cancel = token.Register(local.Dispose);
                    next = await local.Request(input).ConfigureAwait(RoomSocket.CaptureContext);
                }
                else
                {
                    byte[] request = RoomWire.Input(input);
                    await socket.Send(request, token).ConfigureAwait(RoomSocket.CaptureContext);
                    byte[] response = await socket.Receive(token).ConfigureAwait(RoomSocket.CaptureContext);
                    Interlocked.Add(ref payloadBytes, request.Length + response.Length);
                    if (!RoomDelta.TryRead(response, Frame, out next))
                    {
                        await socket.Send(new byte[] { RoomDelta.Recover }, token).ConfigureAwait(RoomSocket.CaptureContext);
                        byte[] full = await socket.Receive(token).ConfigureAwait(RoomSocket.CaptureContext);
                        Interlocked.Add(ref payloadBytes, 1 + full.Length);
                        next = Restore(response, full);
                    }
                }
                return Accept(next, input);
            }
            catch { Dispose(); throw; }
            finally { Volatile.Write(ref busy, 0); }
        }

        RoomFrame Restore(byte[] response, byte[] full)
        {
            if (!RoomDelta.TryRead(full, Frame, out var next, true) ||
                !response.AsSpan(0, RoomDelta.Header).SequenceEqual(full.AsSpan(0, RoomDelta.Header)))
                throw new InvalidDataException("Snapshot recovery did not match the reply.");
            ++Recoveries;
            return next;
        }

        internal static void CheckOrder(RoomFrame previous, RoomFrame next, Command input)
        {
            // A wiped expedition stays on one tick until Retry. Even while
            // time is stopped, a delayed frame cannot roll back a seat's ack.
            if (next.Run < previous.Run || (next.Run == previous.Run && next.Tick < previous.Tick) ||
                next.Ack < previous.Ack || next.Ack > Math.Max(previous.Ack, input.Sequence))
                throw new InvalidDataException("Invalid snapshot sequence.");
        }

        public async Task CloseAsync(CancellationToken token = default)
        {
            if (Volatile.Read(ref closed) != 0) return;
            try
            {
                if (socket != null && Interlocked.Exchange(ref busy, 1) == 0)
                    await socket.Close(token, true).ConfigureAwait(RoomSocket.CaptureContext);
            }
            finally { Dispose(); }
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref closed, 1) != 0) return;
            try { lifetime.Cancel(); }
            finally
            {
                local?.Dispose();
                socket?.Dispose();
                lifetime.Dispose();
            }
        }
    }
}
