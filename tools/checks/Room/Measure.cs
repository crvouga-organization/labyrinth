using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using Labyrinth.Contracts;
using Labyrinth.Session;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        static partial class RoomEvidence
        {
            // Only public snapshots. Each record starts with its little-endian
            // 32-bit length. An input trace never contains tickets or saves.
            static byte[][] LoadFrames(string path)
            {
                using var file = File.OpenRead(path);
                Require(file.Length > 0 && file.Length <= Rules.ChartLimit, "frame trace size");
                Console.WriteLine("Public frame SHA-256 " + Convert.ToHexStringLower(SHA256.HashData(file)));
                file.Position = 0;
                using var r = new BinaryReader(file);
                var frames = new List<byte[]>();
                while (file.Position < file.Length)
                {
                    int bytes = r.ReadInt32();
                    Require(bytes > 0 && bytes <= RoomLimits.Snapshot && file.Length - file.Position >= bytes &&
                        frames.Count <= 3600, "invalid public frame record");
                    frames.Add(r.ReadBytes(bytes));
                }
                Require(frames.Count > Rules.Hz, "need at least one second of public frame changes");
                return frames.ToArray();
            }

            static byte[][] SyntheticFrames()
            {
                var frames = new byte[91][];
                var changes = new Random(47);
                var state = new byte[2832];
                changes.NextBytes(state);
                var indices = Enumerable.Range(0, state.Length).ToArray();
                frames[0] = (byte[])state.Clone();
                for (int i = 1; i < frames.Length; ++i)
                {
                    for (int n = 0; n < 170; ++n)
                    {
                        int other = changes.Next(n, indices.Length);
                        (indices[n], indices[other]) = (indices[other], indices[n]);
                        state[indices[n]] ^= (byte)changes.Next(1, 256);
                    }
                    frames[i] = (byte[])state.Clone();
                    if (i % Rules.Hz == 0)
                    {
                        var contacts = new byte[170];
                        changes.NextBytes(contacts);
                        frames[i] = state[..312].Concat(contacts).Concat(state[312..]).ToArray();
                    }
                }
                return frames;
            }

            static double Milliseconds(long ticks) => ticks * 1000.0 / Stopwatch.Frequency;

            // Public LVW traces carry the voyage at offset four. Attribute
            // the full update on a voyage change to the correct 30-tick window.
            // The production transport treats the entire payload as opaque.
            static uint TraceRun(byte[] data) => data.Length >= 8 &&
                data[0] == 'L' && data[1] == 'V' && data[2] == 'W'
                ? BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(4)) : 0;
            static string Percentiles(double[] samples)
            {
                Array.Sort(samples);
                double At(double p) => samples[(int)Math.Ceiling(samples.Length * p) - 1];
                return FormattableString.Invariant($"{At(0.5):F4}/{At(0.95):F4}/{At(0.99):F4} ms");
            }

            // Each seat has a distinct envelope and decoder. Run them on one
            // thread to separate the shared codec cost from the game and I/O.
            static void Codec(byte[][] frames, int connections)
            {
                var codec = new RoomDelta();
                int count = frames.Length - 1;
                var samples = new double[count * 8];
                var costs = new int[count];
                long allocated = 0, peak = 0;
                int full = 0;
                for (int k = -64; k < samples.Length; ++k)
                {
                    int i = 1 + Math.Abs(k) % count;
                    long before = GC.GetAllocatedBytesForCurrentThread();
                    long start = Stopwatch.GetTimestamp();
                    for (int seat = 0; seat < connections; ++seat)
                    {
                        var from = new RoomFrame((ulong)i - 1, (uint)(i + seat - 1), TraceRun(frames[i - 1]), frames[i - 1]);
                        var to = new RoomFrame((ulong)i, (uint)(i + seat), TraceRun(frames[i]), frames[i]);
                        byte[] message = codec.Encode(from, to);
                        if (seat == 0 && k >= 0 && k < count)
                        {
                            costs[k] = message.Length + 30;
                            if (message[RoomDelta.Header] == 0) ++full;
                        }
                        Require(RoomDelta.TryRead(message, from, out var copy) &&
                            copy.Bytes.AsSpan().SequenceEqual(to.Bytes) && copy.Ack == to.Ack &&
                            copy.Tick == to.Tick && copy.Run == to.Run,
                            "lossy public frame");
                    }
                    if (k < 0) continue;
                    samples[k] = Milliseconds(Stopwatch.GetTimestamp() - start);
                    long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
                    allocated += bytes;
                    peak = Math.Max(peak, bytes);
                }
                Console.WriteLine($"Codec only, {connections} encodes and decodes, 64 warm-up ticks, {samples.Length} samples, " +
                    $"p50/p95/p99 {Percentiles(samples)}, {allocated / samples.Length} B/tick allocated, peak {peak} B, " +
                    $"{full}/{count} full replies per client.");
                int window = 0, highest = 0, end = 0;
                for (int k = 0; k < costs.Length; ++k)
                {
                    window += costs[k];
                    if (k >= Rules.Hz) window -= costs[k - Rules.Hz];
                    if (window > highest) { highest = window; end = k + 1; }
                }
                Console.WriteLine($"Including a 30 B command per reply, {costs.Average() * Rules.Hz:F1} B/s, " +
                    $"peak {highest} B ending at update {end}, largest exchange {costs.Max()} B.");
            }

            // Drive the same remote stream used during play. These two
            // single-item channels are part of the measured test overhead.
            sealed class Playback : IDisposable
            {
                readonly Channel<Command> outgoing = Channel.CreateBounded<Command>(1);
                readonly Channel<RoomFrame> incoming = Channel.CreateBounded<RoomFrame>(1);
                readonly CancellationTokenSource stop = new CancellationTokenSource();
                readonly Task stream;
                internal readonly RoomClient Client;

                internal Playback(RoomClient client)
                {
                    Client = client;
                    stream = Run();
                }

                async Task Run()
                {
                    try
                    {
                        await Client.StreamAsync(token => outgoing.Reader.ReadAsync(token).AsTask(),
                            frame => Require(incoming.Writer.TryWrite(frame), "out-of-order measurement"), stop.Token);
                    }
                    catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
                    catch (Exception error) { incoming.Writer.TryComplete(error); throw; }
                }

                internal Task<RoomFrame> Exchange(Command input)
                {
                    Require(outgoing.Writer.TryWrite(input), "measurement input already pending");
                    return incoming.Reader.ReadAsync(stop.Token).AsTask();
                }

                public void Dispose()
                {
                    stop.Cancel();
                    try { stream.GetAwaiter().GetResult(); }
                    finally { Client.Dispose(); stop.Dispose(); }
                }
            }

            internal static void Measure(string directory, string path, int connections = Rules.Crew, bool codecOnly = false)
            {
                Require(connections > 0 && connections <= Rules.Crew, "invalid client count");
                var frames = path == null ? SyntheticFrames() : LoadFrames(path);
                Codec(frames, connections);
                if (codecOnly) return;
                var source = new Source(First);
                using var store = new FileRoomStore(directory);
                using var room = source.Open(store);
                using var server = Listen(room);
                source.Game.Published = frames[0];
                var clients = new Playback[connections];
                try
                {
                    for (int i = 0; i < clients.Length; ++i)
                        clients[i] = new Playback(Drive(room,
                            RoomClient.ConnectAsync(Address(server), new RoomGuest(source.Verify, _ => { }))));
                    int count = frames.Length - 1;
                    const int warmup = 15;
                    var samples = new double[count];
                    var packets = new int[connections, count];
                    var replies = new Task<RoomFrame>[connections];
                    var previous = new long[connections];
                    using var process = Process.GetCurrentProcess();
                    long started = 0, allocated = 0, epoch = Stopwatch.GetTimestamp();
                    TimeSpan cpu = default;
                    int extra = 0;
                    for (int k = -warmup; k < count; ++k)
                    {
                        if (k == 0)
                        {
                            cpu = process.TotalProcessorTime;
                            allocated = GC.GetTotalAllocatedBytes(true);
                            started = epoch = Stopwatch.GetTimestamp();
                        }
                        byte[] target = frames[k < 0 ? -k - 1 : k + 1];
                        source.Game.SailNext = k >= 0 && TraceRun(target) != TraceRun(frames[k]);
                        source.Game.Published = target;
                        for (int i = 0; i < clients.Length; ++i)
                        {
                            previous[i] = clients[i].Client.PayloadBytes;
                            replies[i] = clients[i].Exchange(new Command((ulong)(k + warmup + 1), default, 0,
                                action: k == Rules.Hz ? Verb.Call : default, slot: (byte)i, loud: (byte)(40 + i)));
                        }
                        var complete = Task.WhenAll(replies);
                        long due = epoch + (k < 0 ? warmup + k + 1L : k + 1L) * Stopwatch.Frequency / Rules.Hz;
                        double wait = Milliseconds(due - Stopwatch.GetTimestamp());
                        if (wait > 0) Thread.Sleep((int)Math.Ceiling(wait));
                        long begin = Stopwatch.GetTimestamp();
                        room.Advance();
                        if (k >= 0) samples[k] = Milliseconds(Stopwatch.GetTimestamp() - begin);
                        if (!complete.Wait(50)) { ++extra; Drive(room, complete); }
                        for (int i = 0; i < clients.Length; ++i)
                        {
                            var reply = replies[i].GetAwaiter().GetResult();
                            Require(reply.Bytes.AsSpan().SequenceEqual(target) && reply.Ack == (ulong)(k + warmup + 1) &&
                                clients[i].Client.Recoveries == 0, "replayed frame or ack differs");
                            if (k >= 0) packets[i, k] = checked((int)(clients[i].Client.PayloadBytes - previous[i]));
                        }
                    }
                    double wall = Milliseconds(Stopwatch.GetTimestamp() - started);
                    allocated = GC.GetTotalAllocatedBytes(true) - allocated;
                    cpu = process.TotalProcessorTime - cpu;
                    Console.WriteLine($"{(path == null ? "Synthetic bytes" : "Captured public bytes")}, {connections} loopback sockets, " +
                        $"synthetic authority, {warmup} warm-up and {count} measured ticks at {Rules.Hz} Hz in {wall:F1} ms, " +
                        $"{extra} late exchanges. Application bytes exclude setup, WebSocket framing and media.");
                    double average = frames.Skip(1).Average(f => f.Length);
                    Console.WriteLine($"Source mean {average:F1} B, max {frames.Max(f => f.Length)} B. " +
                        $"Uncompressed with commands and tick/ack/run {(average + 50) * Rules.Hz:F0} B/s per player.");
                    int worst = 0;
                    for (int i = 0; i < clients.Length; ++i)
                    {
                        int sum = 0, rolling = 0, peak = 0, max = 0;
                        for (int k = 0; k < count; ++k)
                        {
                            int bytes = packets[i, k];
                            sum += bytes;
                            max = Math.Max(max, bytes);
                            rolling += bytes;
                            if (k >= Rules.Hz) rolling -= packets[i, k - Rules.Hz];
                            peak = Math.Max(peak, rolling);
                        }
                        worst = Math.Max(worst, peak);
                        Console.WriteLine($"Seat {i} mean {sum * (double)Rules.Hz / count:F1} B/s, " +
                                          $"peak 30 ticks {peak} B, largest exchange {max} B.");
                    }
                    Console.WriteLine($"Process CPU {cpu.TotalMilliseconds / count:F3} ms/tick, " +
                        $"{allocated / count} B/tick allocated including harness, server and {connections} clients. " +
                        $"Advance wall p50/p95/p99 {Percentiles(samples)}.");
                    Require(worst <= 16 * 1024, "steady-state network budget missed");
                }
                finally { foreach (var client in clients) client?.Dispose(); }
            }
        }
    }
}
