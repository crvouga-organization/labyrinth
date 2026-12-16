#if !UNITY_WEBGL || UNITY_EDITOR
using System;
using System.Threading;
using System.Threading.Tasks;
using Labyrinth.Contracts;

namespace Labyrinth.Session
{
    public sealed partial class RoomClient
    {
        // One remote session. Dequeue must honor the supplied cancellation
        // token. Accepted runs synchronously after decoding and updating Frame,
        // before the next decoder call. Cancellation or failure ends the session.
        public async Task StreamAsync(Func<CancellationToken, Task<Command>> dequeue, Action<RoomFrame> accepted,
                                      CancellationToken token = default)
        {
            if (socket == null) throw new InvalidOperationException("A local client must advance its authority.");
            if (dequeue == null || accepted == null) throw new ArgumentNullException();
            token.ThrowIfCancellationRequested();
            Begin();
            try
            {
                using var stop = CancellationTokenSource.CreateLinkedTokenSource(token, lifetime.Token);
                using var stream = new CommandStream(this);
                Task sender = stream.Send(dequeue, stop.Token);
                Task receiver = stream.Receive(accepted, stop.Token);
                await Task.WhenAny(sender, receiver).ConfigureAwait(false);
                stop.Cancel();
                await Task.WhenAll(sender, receiver).ConfigureAwait(false);
            }
            finally { Dispose(); }
        }

        // The WebSocket permits one writer and one reader. Apply backpressure
        // before fetching more input, so no unsent action leaves the caller's
        // queue while the full window is pending.
        sealed class CommandStream : IDisposable
        {
            readonly RoomClient client;
            readonly Command[] inputs = new Command[RoomDelta.InFlight];
            readonly byte[][] buffered = new byte[RoomDelta.InFlight][];
            readonly SemaphoreSlim free = new SemaphoreSlim(RoomDelta.InFlight, RoomDelta.InFlight);
            readonly SemaphoreSlim sent = new SemaphoreSlim(0, RoomDelta.InFlight);
            readonly SemaphoreSlim writer = new SemaphoreSlim(1, 1);

            internal CommandStream(RoomClient client) => this.client = client;

            internal async Task Send(Func<CancellationToken, Task<Command>> dequeue, CancellationToken token)
            {
                int tail = 0;
                while (true)
                {
                    await free.WaitAsync(token).ConfigureAwait(false);
                    Command input = await dequeue(token).ConfigureAwait(false);
                    if (!input.Valid) throw new ArgumentException("Invalid room input.");
                    byte[] bytes = RoomWire.Input(input);
                    await writer.WaitAsync(token).ConfigureAwait(false);
                    try
                    {
                        await client.socket.Send(bytes, token).ConfigureAwait(false);
                        Interlocked.Add(ref client.payloadBytes, bytes.Length);
                        inputs[tail] = input;
                        tail = (tail + 1) % inputs.Length;
                        sent.Release();
                    }
                    finally { writer.Release(); }
                }
            }

            async Task<byte[]> Read(CancellationToken token)
            {
                byte[] reply = await client.socket.Receive(token).ConfigureAwait(false);
                Interlocked.Add(ref client.payloadBytes, reply.Length);
                return reply;
            }

            internal async Task Receive(Action<RoomFrame> accepted, CancellationToken token)
            {
                int head = 0;
                while (true)
                {
                    await sent.WaitAsync(token).ConfigureAwait(false);
                    byte[] response = buffered[head] ?? await Read(token).ConfigureAwait(false);
                    buffered[head] = null;
                    if (!RoomDelta.TryRead(response, client.Frame, out var next))
                        next = await Recover(head, response, token).ConfigureAwait(false);
                    accepted(client.Accept(next, inputs[head]));
                    head = (head + 1) % inputs.Length;
                    free.Release();
                }
            }

            async Task<RoomFrame> Recover(int head, byte[] response, CancellationToken token)
            {
                // Pause the writer at a message boundary. The number of later
                // commands now equals the age of the missing reply on the
                // server. Keep their replies in order while awaiting the repair.
                await writer.WaitAsync(token).ConfigureAwait(false);
                try
                {
                    int later = sent.CurrentCount;
                    byte[] request = { RoomDelta.Recover, (byte)later };
                    await client.socket.Send(request, token).ConfigureAwait(false);
                    Interlocked.Add(ref client.payloadBytes, request.Length);
                    for (int i = 1; i <= later; ++i)
                    {
                        int slot = (head + i) % inputs.Length;
                        buffered[slot] ??= await Read(token).ConfigureAwait(false);
                    }
                    return client.Restore(response, await Read(token).ConfigureAwait(false));
                }
                finally { writer.Release(); }
            }

            public void Dispose()
            {
                free.Dispose();
                sent.Dispose();
                writer.Dispose();
            }
        }
    }
}
#endif
