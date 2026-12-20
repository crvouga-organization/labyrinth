using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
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
            internal static void Streaming(string root)
            {
                var source = new Source(First);
                var profile = new Profile(source);
                using var store = new FileRoomStore(Path.Combine(root, "stream"));
                using var room = source.Open(store);
                // Join drives the authority while the socket finishes loading.
                // Freeze the lost voyage before any of those steps can run.
                source.Game.Wipe = true;
                using var server = Listen(room);
                using var client = Join(room, server, profile);
                using var stop = new CancellationTokenSource();
                const int count = 4 * RoomDelta.InFlight;
                using var ready = new SemaphoreSlim(count);
                room.Advance();
                Require(client.Frame.Tick == 0 && source.Game.Tick == 0, "lost voyage advanced during admission");
                client.Frame.Bytes[0] ^= 1;
                int issued = 0, received = 0;
                async Task<Command> Next(CancellationToken token)
                {
                    await ready.WaitAsync(token);
                    int i = Interlocked.Increment(ref issued);
                    // A delayed and a repeated retry must both be rejected.
                    return new Command((ulong)(i == 4 ? 2 : i == 5 ? 3 : i), default, 0,
                        action: i == 4 || i == 5 || i == 18 ? Verb.New : Verb.Call, loud: (byte)i);
                }
                void Present(RoomFrame frame)
                {
                    int i = received + 1;
                    int expected = i == 4 || i == 5 ? 3 : i;
                    Require(profile.Frames == i + 1 && profile.Latest.Player(client.Seat).Voice == expected &&
                        frame.Ack == (ulong)expected && frame.Run == (i < 18 ? 0u : 1u) &&
                        (i >= 18 || frame.Tick == 0) && ReferenceEquals(client.Frame.Bytes, frame.Bytes),
                        "a pipelined update was skipped, reordered or delivered before decoding");
                    // Two consecutive repairs exercise frames already buffered
                    // behind the first, and a third crosses a ring boundary.
                    if (i == 1 || i == 32) frame.Bytes[0] ^= 1;
                    Volatile.Write(ref received, i);
                }
                var stream = client.StreamAsync(Next, Present, stop.Token);
                // No authority steps during send. Exactly one window may leave the queue.
                Require(SpinWait.SpinUntil(() => client.PayloadBytes == RoomDelta.InFlight * 30 || stream.IsCompleted,
                    3000) && !stream.IsCompleted && Volatile.Read(ref issued) == RoomDelta.InFlight,
                    "unbounded input or waiting for a reply before sending");
                Throws<InvalidOperationException>(() => client.ExchangeAsync(new Command(999, default, 0))
                    .GetAwaiter().GetResult(), "overlapping reader");
                Until(room, () => Volatile.Read(ref received) == count || stream.IsCompleted);
                if (stream.IsCompleted) stream.GetAwaiter().GetResult();
                Require(source.Game.Accepted == count - 2 && profile.Latest.Accepted == count - 2 &&
                        client.Recoveries == 3 && client.Frame.Ack == count && client.Frame.Run == 1,
                        "a recovery resubmitted or lost an action");
                stop.Cancel();
                Throws<OperationCanceledException>(() => stream.GetAwaiter().GetResult(), "stream cancellation");
                Until(room, () => server.Connections == 0 && source.Game.Online == 0);

                using var again = Join(room, server, profile);
                Require(again.Frame.Ack == count && again.Frame.Run == 1, "stream restart lost the seat");
                var idle = again.StreamAsync(Next, Present);
                again.Dispose();
                Throws<OperationCanceledException>(() => idle.GetAwaiter().GetResult(), "idle stream survived disposal");
                Until(room, () => server.Connections == 0 && source.Game.Online == 0);

                // A failed consumer must interrupt a producer already waiting
                // for more input, fault its task and release the reservation.
                using var last = Join(room, server, profile);
                ready.Release();
                var failed = last.StreamAsync(Next, _ => throw new InvalidDataException("consumer stopped"));
                Until(room, () => failed.IsCompleted);
                Throws<InvalidDataException>(() => failed.GetAwaiter().GetResult(), "lost consumer failure");
                Until(room, () => server.Connections == 0 && source.Game.Online == 0);
                Require(source.Game.Accepted == count - 1, "consumer failure repeated the last action");
                Console.WriteLine($"Stream passed {count} ordered replies, three repairs, repeated ticks, late actions and retry.");
            }

            // Delay bytes in one direction after admission. Each read starts its
            // own timer. Serializing the timers would throttle the link instead
            // of modelling a sustained round trip longer than one server tick.
            sealed class ReturnDelay : IDisposable
            {
                readonly TcpListener listener = new TcpListener(IPAddress.Loopback, 0);
                readonly CancellationTokenSource stop = new CancellationTokenSource();
                readonly Task running;
                internal volatile int Millis;
                internal string Address => "ws://" + listener.LocalEndpoint + "/room";

                internal ReturnDelay(IPEndPoint server)
                {
                    listener.Start(1);
                    running = Run(server, stop.Token);
                }

                async Task Run(IPEndPoint endpoint, CancellationToken token)
                {
                    try
                    {
                        using var guest = await listener.AcceptTcpClientAsync(token);
                        using var host = new TcpClient { NoDelay = true };
                        guest.NoDelay = true;
                        await host.ConnectAsync(endpoint, token);
                        var outgoing = guest.GetStream().CopyToAsync(host.GetStream(), token);
                        var incoming = Delay(host.GetStream(), guest.GetStream(), token);
                        await Task.WhenAny(outgoing, incoming);
                        stop.Cancel();
                        await Task.WhenAll(outgoing, incoming);
                    }
                    catch (OperationCanceledException) when (token.IsCancellationRequested) { }
                    catch (IOException) when (token.IsCancellationRequested) { }
                }

                async Task Delay(NetworkStream input, NetworkStream output, CancellationToken token)
                {
                    static async Task Write(Task prior, Task timer, NetworkStream output, byte[] bytes, CancellationToken token)
                    {
                        await prior;
                        await timer;
                        await output.WriteAsync(bytes, token);
                    }
                    var pending = new Queue<Task>();
                    byte[] buffer = new byte[8192];
                    Task last = Task.CompletedTask;
                    try
                    {
                        while (true)
                        {
                            int size = await input.ReadAsync(buffer, token);
                            if (size == 0) return;
                            last = Write(last, Task.Delay(Millis, token), output, buffer[..size], token);
                            pending.Enqueue(last);
                            if (pending.Count >= 32) await pending.Dequeue();
                        }
                    }
                    finally { await last; }
                }

                public void Dispose()
                {
                    stop.Cancel();
                    listener.Stop();
                    try { running.GetAwaiter().GetResult(); }
                    finally { stop.Dispose(); }
                }
            }

            internal static void Delayed(string root)
            {
                var source = new Source(Second);
                var profile = new Profile(source);
                using var store = new FileRoomStore(Path.Combine(root, "delayed"));
                using var room = source.Open(store);
                using var server = Listen(room);
                using var relay = new ReturnDelay(server.Endpoint);
                using var client = Drive(room, RoomClient.ConnectAsync(relay.Address, profile.Guest));
                using var stop = new CancellationTokenSource();
                using var ready = new SemaphoreSlim(0);
                relay.Millis = 120;
                const int count = 2 * Rules.Hz;
                int issued = 0, received = 0, peak = 0;
                async Task<Command> Next(CancellationToken token)
                {
                    await ready.WaitAsync(token);
                    int i = ++issued;
                    peak = Math.Max(peak, i - Volatile.Read(ref received));
                    return new Command((ulong)i, default, 0, action: Verb.Call, loud: (byte)i);
                }
                void Present(RoomFrame frame)
                {
                    int i = received + 1;
                    Require(frame.Ack == (ulong)i && profile.Latest.Accepted == i &&
                        profile.Latest.Player(client.Seat).Voice == i, "action order changed on a delayed connection");
                    Volatile.Write(ref received, i);
                }
                var stream = client.StreamAsync(Next, Present, stop.Token);
                var clock = Stopwatch.StartNew();
                int delivered = 0;
                for (int tick = 1; tick <= count + RoomDelta.InFlight; ++tick)
                {
                    if (tick <= count) ready.Release();
                    double remaining = tick * 1000.0 / Rules.Hz - clock.Elapsed.TotalMilliseconds;
                    if (remaining > 0) Thread.Sleep((int)Math.Ceiling(remaining));
                    room.Advance();
                    if (stream.IsCompleted) stream.GetAwaiter().GetResult();
                    if (tick == count) delivered = Volatile.Read(ref received);
                    if (Volatile.Read(ref received) == count) break;
                }
                stop.Cancel();
                Throws<OperationCanceledException>(() => stream.GetAwaiter().GetResult(), "delayed stream cancellation");
                Require(delivered >= count - RoomDelta.InFlight && received == count && source.Game.Accepted == count &&
                        peak >= 4 && peak <= RoomDelta.InFlight, "stream throughput below the 30 Hz input cadence");
                Console.WriteLine($"120 ms delayed loopback passed {received}/{count} actions at 30 Hz, peak {peak} outstanding.");
            }
        }
    }
}
