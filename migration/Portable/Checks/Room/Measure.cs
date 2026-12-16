using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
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
                long allocated = 0, peak = 0;
                int full = 0;
                for (int k = -64; k < samples.Length; ++k)
                {
                    int i = 1 + Math.Abs(k) % count;
                    long before = GC.GetAllocatedBytesForCurrentThread();
                    long start = Stopwatch.GetTimestamp();
                    for (int seat = 0; seat < connections; ++seat)
                    {
                        var from = new RoomFrame((ulong)i - 1, (uint)(i + seat - 1), 0, frames[i - 1]);
                        var to = new RoomFrame((ulong)i, (uint)(i + seat), 0, frames[i]);
                        byte[] message = codec.Encode(from, to);
                        if (seat == 0 && k >= 0 && k < count && message[RoomDelta.Header] == 0) ++full;
                        Require(RoomDelta.TryRead(message, from, out var copy) &&
                            copy.Bytes.AsSpan().SequenceEqual(to.Bytes) && copy.Ack == to.Ack && copy.Tick == to.Tick,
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
            }

            internal static void Measure(string directory, string path, int connections = Rules.Crew)
            {
                Require(connections > 0 && connections <= Rules.Crew, "invalid client count");
                var frames = path == null ? SyntheticFrames() : LoadFrames(path);
                Codec(frames, connections);
                var source = new Source(First);
                using var store = new FileRoomStore(directory);
                using var room = source.Open(store);
                using var server = Listen(room);
                source.Game.Published = frames[0];
                var clients = new RoomClient[connections];
                try
                {
                    for (int i = 0; i < clients.Length; ++i)
                        clients[i] = Drive(room, RoomClient.ConnectAsync(Address(server), new RoomGuest(source.Verify, _ => { })));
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
                        source.Game.Published = target;
                        for (int i = 0; i < clients.Length; ++i)
                        {
                            previous[i] = clients[i].PayloadBytes;
                            replies[i] = clients[i].ExchangeAsync(new Command((ulong)(k + warmup + 1), default, 0,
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
                                clients[i].Recoveries == 0, "replayed frame or ack differs");
                            if (k >= 0) packets[i, k] = checked((int)(clients[i].PayloadBytes - previous[i]));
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
