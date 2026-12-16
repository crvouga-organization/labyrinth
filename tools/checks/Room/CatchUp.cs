using System;
using System.Diagnostics;
using System.Linq;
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
            sealed class CheckpointStore : IRoomStore
            {
                internal readonly Source Source = new Source(First);
                internal Action DuringSave;
                byte[] chart, saved;
                public byte[] ReadChart() => chart;
                public byte[] ReadCheckpoint() => saved;
                public void PublishChart(byte[] bytes) => chart = bytes;
                public void WriteCheckpoint(byte[] bytes)
                {
                    if (Source.Game.Tick == RoomLimits.SaveEveryTicks) DuringSave?.Invoke();
                    saved = bytes;
                }
            }

            internal static void CatchUp()
            {
                var store = new CheckpointStore();
                using var room = store.Source.Open(store);
                var game = store.Source.Game;
                using var peer = room.Reserve(Guid.Empty, false, remote: true);
                var welcome = peer.Request(default, true);
                room.Advance();
                Require(welcome.IsCompletedSuccessfully, "missing catch-up welcome");
                while (game.Tick < RoomLimits.SaveEveryTicks - 1) room.Advance();

                // A full window arrives while the calling thread still owns
                // the checkpoint. Include a stale retry before the valid one.
                const int count = RoomDelta.InFlight;
                var inputs = Enumerable.Range(1, count).Select(i =>
                    new Command((ulong)(i == 4 ? 3 : i), new Point(i * .02f, .25f), i * .03f,
                        action: i == 4 || i == 5 ? Verb.New : Verb.Call, loud: (byte)i)).ToArray();
                var replies = new Task<RoomFrame>[count];
                replies[0] = peer.Request(inputs[0]);
                store.DuringSave = () =>
                {
                    var read = Task.Run(() =>
                    {
                        for (int i = 1; i < count; ++i) replies[i] = peer.Request(inputs[i]);
                        Throws<InvalidOperationException>(() => peer.Request(default), "input beyond the room window");
                    });
                    Require(read.Wait(3000), "the checkpoint blocked the input reader");
                };
                for (int i = 0; i < count; ++i)
                {
                    if (i == 3) game.Wipe = true;
                    room.Advance();
                    Require(replies[i].IsCompletedSuccessfully && replies.Skip(i + 1).All(reply => !reply.IsCompleted),
                        "fixed step lost or consumed multiple commands");
                    var frame = replies[i].Result;
                    Require(frame.Ack == inputs[i].Sequence && frame.Run == (i < 4 ? 0u : 1u) &&
                        game.LastInput.Equals(i == 3 ? default : inputs[i]) &&
                        game.Accepted == (i < 3 ? i + 1 : i), "changed action, movement, sequence or retry");
                }
                Require(game.Tick == count - 5, "catch-up inserted a simulation tick");

                var abandoned = Enumerable.Range(count + 1, count).Select(i =>
                    peer.Request(new Command((ulong)i, new Point(.3f, 0), 0, action: Verb.Call))).ToArray();
                peer.Dispose();
                room.Advance();
                Require(abandoned.All(t => t.IsCanceled) && game.Online == 0, "orphaned queued input");
                using var returned = room.Reserve(peer.Ticket, false, remote: true);
                var rejoined = returned.Request(default, true);
                room.Advance();
                Require(rejoined.IsCompletedSuccessfully && rejoined.Result.Ack == count &&
                    returned.Seat == peer.Seat && game.Accepted == count - 1, "reconnect replayed queued input");
                var interrupted = returned.Request(new Command(count + 1, default, 0));
                room.Dispose();
                Require(interrupted.IsCanceled, "shutdown left a pending command");
                CheckSocketLimit(badRepair: false);
                CheckSocketLimit(badRepair: true);
                ReplacementDuringSend(repair: false);
                ReplacementDuringSend(repair: true);
                Console.WriteLine("Checkpoint catch-up, ordered retry, bounded socket and reconnect passed.");
            }

            // Sending a frame can wake its receiver before the sender resumes.
            // Fill the entire window, then hold the first send's continuation
            // until a replacement command or repair has reached the reader.
            static void ReplacementDuringSend(bool repair)
            {
                var store = new CheckpointStore();
                using var room = store.Source.Open(store);
                using var peer = room.Reserve(Guid.Empty, false, remote: true);
                var welcome = peer.Request(default, true);
                room.Advance();
                var previous = welcome.GetAwaiter().GetResult();
                const int window = RoomDelta.InFlight;
                int reads = 0, writes = 0;
                byte[] first = null;
                const TaskCreationOptions defer = TaskCreationOptions.RunContinuationsAsynchronously;
                var replacement = new TaskCompletionSource<byte[]>(defer);
                var admitted = new TaskCompletionSource<bool>(defer);
                var resume = new TaskCompletionSource<bool>(defer);
                var delivered = new TaskCompletionSource<bool>(defer);
                using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(8));

                byte[] Input(int i) => RoomWire.Input(new Command((ulong)i, default, 0, action: Verb.Call));
                async Task<byte[]> Receive(CancellationToken token)
                {
                    if (++reads <= window) return Input(reads);
                    if (reads == window + 1) return await replacement.Task.WaitAsync(token);
                    admitted.SetResult(true);
                    await Task.Delay(Timeout.Infinite, token);
                    throw new InvalidOperationException();
                }

                async Task Send(byte[] packet, CancellationToken token)
                {
                    if (++writes == window + 1 && repair)
                        Require(packet.AsSpan().SequenceEqual(first), "repair changed across a full window");
                    else
                    {
                        Require(RoomDelta.TryRead(packet, previous, out var next) && next.Ack == (ulong)writes,
                                "reply reordered while sending");
                        previous = next;
                    }
                    if (writes == 1)
                    {
                        first = RoomDelta.Full(previous);
                        replacement.SetResult(repair ? new byte[] { RoomDelta.Recover, window - 1 } : Input(window + 1));
                        await resume.Task.WaitAsync(token);
                    }
                    if (writes == window + 1) delivered.SetResult(true);
                }

                var stream = RoomServer.Exchange(peer, previous, new RoomDelta(), Receive, Send, stop.Token);
                void WaitFor(Task expected)
                {
                    int which = Task.WaitAny(new[] { expected, stream }, 3000);
                    if (which == 1) stream.GetAwaiter().GetResult();
                    Require(which == 0, "a full reply window blocked the next request");
                }
                Require(reads == window + 1 && writes == 0, "incomplete initial window");
                room.Advance();
                WaitFor(admitted.Task);
                int commands = repair ? window : window + 1;
                for (int i = 1; i < commands; ++i) room.Advance();
                Require(writes == 1 && store.Source.Game.Accepted == commands, "lost a command behind the writer");
                resume.SetResult(true);
                WaitFor(delivered.Task);
                stop.Cancel();
                Throws<OperationCanceledException>(() => stream.GetAwaiter().GetResult(), "stream survived cancellation");
            }

            static void CheckSocketLimit(bool badRepair)
            {
                var store = new CheckpointStore();
                using var room = store.Source.Open(store);
                using var server = Listen(room);
                using var wire = new WireGuest(server);
                var proposal = wire.Propose(false);
                wire.Send(proposal[5..]);
                Drive(room, wire.Receive());
                // No simulation step can answer these requests. The reader
                // must reject an overflow or unknown repair even with the
                // writer awaiting a tick.
                int count = badRepair ? 1 : RoomDelta.InFlight + 1;
                for (int i = 1; i <= count; i++)
                    wire.Send(RoomWire.Input(new Command((ulong)i, default, 0)));
                if (badRepair) wire.Send(new byte[] { RoomDelta.Recover, 1 });
                Require(SpinWait.SpinUntil(() => server.Connections == 0, 3000), "invalid room window survived");
                room.Advance();
                Require(store.Source.Game.Online == 0 && store.Source.Game.Accepted == 0,
                    "invalid window left a reservation or executed an abandoned action");
            }

            // Optional wall-clock observation. The same 30 commands per second
            // arrive individually or bunched by a slow or uneven display.
            // The deterministic check above owns the ordering and queue limits.
            internal static void Latency()
            {
                foreach (int[] cadence in new[] { new[] { 1 }, new[] { 3 }, new[] { 1, 3, 2 } })
                    foreach (int delay in new[] { 0, 120 }) ObserveLatency(cadence, delay);
            }

            static void ObserveLatency(int[] cadence, int delay)
            {
                const int count = 84, stall = 260;
                var store = new CheckpointStore();
                var source = store.Source;
                var profile = new Profile(source);
                using var room = source.Open(store);
                using var server = Listen(room);
                using var relay = new ReturnDelay(server.Endpoint);
                using var client = Drive(room, RoomClient.ConnectAsync(relay.Address, profile.Guest));
                while (source.Game.Tick < RoomLimits.SaveEveryTicks - Rules.Hz) room.Advance();
                ulong first = source.Game.Tick;
                int stalls = 0;
                store.DuringSave = () => { stalls++; Thread.Sleep(stall); };
                relay.Millis = delay;
                using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(8));
                var clock = new Stopwatch();
                var start = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                var times = new double[count];
                var later = new int[count];
                int issued = 0, received = 0, batch = 0, next = 0;
                double due = 0;
                async Task<Command> Next(CancellationToken token)
                {
                    await start.Task;
                    int i = issued;
                    if (i == count) await Task.Delay(Timeout.Infinite, token);
                    if (i == next)
                    {
                        due = i * 1000d / Rules.Hz;
                        next += cadence[batch++ % cadence.Length];
                    }
                    while (clock.Elapsed.TotalMilliseconds < due)
                        await Task.Delay(Math.Max(1, (int)(due - clock.Elapsed.TotalMilliseconds)), token);
                    times[i] = clock.Elapsed.TotalMilliseconds;
                    Volatile.Write(ref issued, i + 1);
                    return new Command((ulong)i + 1, new Point(.3f, 0), 0, action: Verb.Call, loud: (byte)(i + 1));
                }
                void Present(RoomFrame frame)
                {
                    int i = received;
                    times[i] = clock.Elapsed.TotalMilliseconds - times[i];
                    later[i] = Volatile.Read(ref issued) - i - 1;
                    Require(frame.Ack == (ulong)i + 1 && profile.Latest.Accepted == i + 1 &&
                        profile.Latest.Player(client.Seat).Voice == i + 1, "out-of-order catch-up response");
                    Volatile.Write(ref received, i + 1);
                }

                var stream = client.StreamAsync(Next, Present, stop.Token);
                clock.Start();
                start.SetResult(true);
                for (int step = 0; step < count + 40 && Volatile.Read(ref received) < count; step++)
                {
                    double wait = 18 + step * 1000d / Rules.Hz - clock.Elapsed.TotalMilliseconds;
                    if (wait > 0) Thread.Sleep((int)Math.Ceiling(wait));
                    room.Advance();
                    if (stream.IsCompleted) stream.GetAwaiter().GetResult();
                }
                stop.Cancel();
                Throws<OperationCanceledException>(() => stream.GetAwaiter().GetResult(), "latency stream stop");
                Require(received == count && source.Game.Accepted == count && stalls == 1, "missing action or stall");
                string Median(int at, int n)
                {
                    var ms = times.Skip(at).Take(n).OrderBy(t => t).ToArray();
                    var queued = later.Skip(at).Take(n).OrderBy(t => t).ToArray();
                    int left = (n - 1) / 2, right = n / 2;
                    return $"{(ms[left] + ms[right]) / 2:F1} ms ({(queued[left] + queued[right]) / 2d:0.#} later inputs)";
                }
                Console.WriteLine($"Batch {string.Join("/", cadence)}, {delay} ms return delay, {stall} ms checkpoint. " +
                    $"Median before {Median(6, 18)}, after {Median(54, 24)}. " +
                    $"{count} commands, {client.Frame.Tick - first - count} ticks without input, " +
                    $"{client.PayloadBytes} B combined before WebSocket framing.");
            }
        }
    }
}
