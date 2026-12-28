using System;
using System.Collections.Generic;
using System.IO;
using Labyrinth.Contracts;
using Labyrinth.Session;
using Labyrinth.Player;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        static partial class RoomEvidence
        {
            // Independent guest and authority, identical initial probe. Only
            // the transport is simulated. A browser frame can poll zero or
            // one packet here, even when all sixteen replies have arrived.
            internal static void Browser(string root)
            {
                var source = new Source(First);
                var profile = new Profile(source);
                using var clientFiles = new FileRoomStore(Path.Combine(root, "browser-guest"));
                using var local = source.Open(clientFiles);
                using var client = RoomClient.ConnectLocal(local, profile.Guest);
                var remote = new Source(First);
                using var hostFiles = new FileRoomStore(Path.Combine(root, "browser-host"));
                using var host = remote.Open(hostFiles);
                using var peer = host.Reserve(Guid.Empty, false, remote: true);
                var joined = peer.Request(default, true);
                host.Advance();
                RoomFrame previous = joined.GetAwaiter().GetResult();
                Require(client.Frame.Bytes.AsSpan().SequenceEqual(previous.Bytes), "browser welcome differs");
                var history = new List<RoomFrame>();
                var packets = new Queue<byte[]>();
                var encoder = new RoomDelta();
                int presented = 0, read = 0, repairs = 0, available = 0;
                long traffic = 0;
                bool writable = false, rejectOnce = true;
                int preparing = 0;
                const int total = 4 * RoomDelta.InFlight;
                remote.Game.Wipe = true;

                bool Send(byte[] bytes)
                {
                    if (!writable) return false;
                    if (bytes.Length == 2 && rejectOnce)
                    {
                        rejectOnce = false;
                        return false;
                    }
                    traffic += bytes.Length;
                    if (bytes.Length == 2)
                    {
                        int age = bytes[1];
                        Require(bytes[0] == RoomDelta.Recover && age < available && history.Count - age == presented + 1,
                            "wrong browser repair age");
                        packets.Enqueue(RoomDelta.Full(history[history.Count - age - 1]));
                        available = age;
                        repairs++;
                        return true;
                    }
                    var input = RoomWire.ReadInput(bytes);
                    var reply = peer.Request(input);
                    host.Advance();
                    var next = reply.GetAwaiter().GetResult();
                    byte[] packet = encoder.Encode(previous, next);
                    history.Add(next);
                    previous = next;
                    available = Math.Min(RoomDelta.InFlight, available + 1);
                    if (history.Count == 1 || history.Count == 2 || history.Count == 18 || history.Count == 33)
                        packet[RoomDelta.Header + 1] ^= 1;
                    packets.Enqueue(packet);
                    return true;
                }

                byte[] Read()
                {
                    if (read == 0 || packets.Count == 0) return null;
                    read--;
                    var data = packets.Dequeue();
                    traffic += data.Length;
                    return data;
                }

                void Present(RoomFrame frame)
                {
                    RoomFrame next = history[presented++];
                    Require(frame.Bytes.AsSpan().SequenceEqual(next.Bytes) && frame.Ack == next.Ack &&
                        frame.Tick == next.Tick && frame.Run == next.Run && frame.Run == (presented < 18 ? 0u : 1u) &&
                        profile.Frames == presented + 1 && profile.Latest.Player(0).Ack == frame.Ack,
                        "browser reordered or skipped a public frame");
                }

                // The first frame on the next island needed a repair.
                // Hold it across three polls while later replies queue.
                bool PrepareRun(RoomFrame next)
                {
                    Require(presented == 17 && client.Frame.Run == 0 && next.Run == 1 &&
                        next.Bytes.AsSpan().SequenceEqual(history[17].Bytes) && client.Recoveries == 3,
                        "browser began the next run with the wrong reply");
                    return ++preparing == 4;
                }
                var window = new RoomClient.RoomWindow(client, Send, Read, Present, new RoomDelta.DecodeBuffers(), PrepareRun);
                int issued = 0;
                void Fill()
                {
                    while (issued < total && window.CanAdvance)
                    {
                        int i = ++issued;
                        window.Submit(new Command((ulong)(i == 4 ? 2 : i == 5 ? 3 : i), default, 0,
                            action: i == 4 || i == 5 || i == 18 ? Verb.New : Verb.Call, loud: (byte)i));
                    }
                }
                Fill();
                Require(history.Count == 0 && issued == 1 && window.WaitingForSocket, "browser lost backpressure");
                writable = true;
                window.Pump();
                Fill();
                Require(history.Count == RoomDelta.InFlight && presented == 0, "unbounded browser window");
                Throws<InvalidOperationException>(() => window.Submit(default), "browser production without credit");
                for (int tick = 0; window.Pending && tick < total * 3; ++tick)
                {
                    read = 1;
                    window.Pump();
                    if (preparing > 0 && preparing < 4)
                        Require(window.Pending && !window.WaitingForSocket && !window.CanAdvance &&
                            client.Frame.Run == 0 && presented == 17,
                            "browser advanced the room before the island was ready");
                    else Require(window.WaitingForSocket == window.Pending, "browser stopped checking the socket");
                    Fill();
                }
                Require(!window.Pending && packets.Count == 0 && history.Count == total && presented == total &&
                    remote.Game.Accepted == total - 2 && client.Recoveries == 4 && repairs == 4 && preparing == 4 &&
                    client.PayloadBytes == traffic && client.Frame.Ack == total, "lost or replayed a browser command");

                peer.Dispose();
                host.Advance();
                using var again = host.Reserve(peer.Ticket, false, remote: true);
                var welcome = again.Request(default, true);
                host.Advance();
                Require(again.Seat == peer.Seat && welcome.GetAwaiter().GetResult().Ack == total,
                    "browser rejoin lost its seat or acknowledgement");
                Console.WriteLine($"Browser window passed {presented} ordered replies, {repairs} repairs and a rejoin.");
                BrowserCadence();
            }

            sealed class DisplayRoom : IPacedRoom
            {
                internal RoomClient.RoomWindow Window;
                public PlaySnapshot Snapshot { get; set; }
                public bool CanAdvance => Window.CanAdvance;
                public void PollFrame(Action afterReply) => Window.Pump(afterReply);
                public void Advance(Command input) => Window.Submit(input);
                public void Dispose() { }
            }

            static void BrowserCadence()
            {
                var local = new CheckpointStore();
                var remote = new CheckpointStore();
                using var guest = local.Source.Open(local);
                using var client = RoomClient.ConnectLocal(guest, new Profile(local.Source).Guest);
                using var host = remote.Source.Open(remote);
                using var peer = host.Reserve(Guid.Empty, false, remote: true);
                var joined = peer.Request(default, true);
                host.Advance();
                var previous = joined.GetAwaiter().GetResult();
                var packets = new Queue<byte[]>();
                var commands = new List<Command>();
                var encoder = new RoomDelta();
                var room = new DisplayRoom();
                var island = new ControlIsland();
                int reads = 0, received = 0, peak = 0;
                void Display(RoomFrame next)
                {
                    var view = OnDeck(island, next.Tick);
                    ((Sailor[])view.Crew)[0].Ack = next.Ack;
                    room.Snapshot = view;
                }
                Display(previous);
                bool Send(byte[] bytes)
                {
                    var input = RoomWire.ReadInput(bytes);
                    Require(input.Sequence == (ulong)commands.Count + 1, "browser input gap");
                    commands.Add(input);
                    peak = Math.Max(peak, commands.Count - received);
                    var reply = peer.Request(input);
                    host.Advance();
                    var next = reply.GetAwaiter().GetResult();
                    packets.Enqueue(encoder.Encode(previous, next));
                    previous = next;
                    return true;
                }
                byte[] Read()
                {
                    if (reads == 0 || packets.Count == 0) return null;
                    --reads;
                    return packets.Dequeue();
                }
                room.Window = new RoomClient.RoomWindow(client, Send, Read, frame =>
                {
                    Require(frame.Ack == (ulong)++received, "lost browser receipt");
                    Display(frame);
                });
                var voyage = new Player.Voyage(room);
                var settings = new Preferences();
                voyage.Controls.Sample(true, Buttons.None, 0, 0, settings);
                void Frame(double elapsed, Buttons held, int replies)
                {
                    reads = replies;
                    int before = received;
                    voyage.Controls.Sample(true, held, 0, 0, settings);
                    var frame = voyage.Update(elapsed, settings);
                    Require(received - before <= RoomDelta.InFlight / 2, "unbounded display decode");
                    // This host answers every tick. A line of replies in one
                    // frame must still play each bend in the confirmed path.
                    Require(frame.Current.Tick - frame.Previous.Tick <= 1,
                        $"display skipped confirmed positions from {frame.Previous.Tick} to {frame.Current.Tick}");
                }

                // Fill the window, then keep rendering with no replies for
                // longer than four seconds. Edges must wait for credit, but
                // the old held direction must not be replayed on recovery.
                for (int i = 0; i < 3; ++i) Frame(.2, Buttons.W, 0);
                int full = commands.Count;
                Frame(.2, Buttons.W | Buttons.E | Buttons.Two, 0);
                Frame(.2, Buttons.W | Buttons.Q | Buttons.Three, 0);
                for (int i = 0; i < 25; ++i) Frame(.2, Buttons.None, 0);
                Require(full == RoomDelta.InFlight && commands.Count == full, "input sampled past full window");
                Frame(7, Buttons.None, full);
                Require(commands.Count == full + 1 && received == full / 2 && commands[full].Action == Verb.Use &&
                    commands[full].Slot == 1 && commands[full].Walk.Length == 0, "stale movement after browser freeze");
                Frame(1d / Rules.Hz, Buttons.None, full);
                Require(commands.Count == full + 2 && commands[full + 1].Action == Verb.Drop &&
                    commands[full + 1].Slot == 2 && commands[full + 1].Walk.Length == 0, "lost delayed button");

                // Sustained 5/10/15 Hz display with a guest that can only
                // consume three replies per frame. No replay on idle frames.
                int calls = 0, actions = 0;
                for (int i = 0; i < 1200; ++i)
                {
                    bool call = i % 73 == 0;
                    if (call) ++calls;
                    Frame(1d / (5 + (i % 3) * 5), call ? Buttons.F : Buttons.None, 3);
                }
                for (int i = 0; i < 3 && room.Window.Pending; ++i) Frame(0, Buttons.None, full);
                foreach (var input in commands) if (input.Action != Verb.None) ++actions;
                Require(!room.Window.Pending && actions == calls + 2 && commands.Count == received && commands.Count > 3443 &&
                    peak == full && packets.Count == 0 && remote.Source.Game.Accepted == received,
                    "browser long run lost input, acknowledgement or bound");
                // On a software renderer two busy harbors can take 300-400 ms
                // per frame. Crossing the eight-tick budget must not turn a
                // held walk into a single step, or repeat the Use edge.
                int at = commands.Count;
                Frame(.3, Buttons.W | Buttons.E, full);
                Frame(.4, Buttons.W, full);
                Require(commands.Count == at + 16, "slow Web frames collapsed held movement");
                for (int i = at; i < commands.Count; ++i)
                    Require(commands[i].Walk.Length > .99f &&
                        commands[i].Action == (i == at ? Verb.Use : Verb.None), "replayed a slow frame edge");
                Frame(7, Buttons.None, full);
                Require(commands.Count == at + 17 && commands[at + 16].Walk.Length == 0,
                    "browser resumed with a burst of stale movement");
                Frame(0, Buttons.None, full);
                Require(!room.Window.Pending && commands.Count == received, "late browser command missing");
                ++actions;
                // In the two-browser crossing, consecutive rendered frames
                // took about 0.7 s. A single hitch must still be a single
                // input. A continuing held key can use the next send budget.
                at = commands.Count;
                Frame(.67, Buttons.W, full);
                Require(commands.Count == at + 1, "walk backdated across a hitch");
                Frame(.78, Buttons.W | Buttons.F, full);
                Frame(.69, Buttons.W, full);
                Require(commands.Count == at + 1 + full, "walk collapsed during consecutive long frames");
                for (int i = at; i < commands.Count; ++i)
                    Require(commands[i].Walk.Length > .99f &&
                        commands[i].Action == (i == at + 1 ? Verb.Call : Verb.None), "repeated held action");
                ++actions;
                at = commands.Count;
                Frame(.72, Buttons.S, full);
                Frame(.76, Buttons.None, full);
                Require(commands.Count == at + 2 && commands[at].Walk.Z < -.99f &&
                    commands[at + 1].Walk.Length == 0, "replayed movement on direction change or release");
                at = commands.Count;
                Frame(.8, Buttons.W, full);
                Frame(7, Buttons.W, full);
                Frame(.65, Buttons.W, full);
                Require(commands.Count == at + 3, "replayed a held walk across suspension");
                voyage.Controls.Release();
                Frame(.75, Buttons.W | Buttons.E, full);
                Require(commands.Count == at + 4 && commands[at + 3].Walk.Length == 0 &&
                    commands[at + 3].Action == Verb.None, "focus return replayed input");
                Frame(0, Buttons.None, full);
                Require(!room.Window.Pending && commands.Count == received && peak == full,
                    "long-frame recovery lost the window bound");
                at = commands.Count;
                Frame(.8, Buttons.W | Buttons.S, full);
                Frame(.8, Buttons.W | Buttons.S, full);
                Frame(0, Buttons.None, full);
                Require(commands.Count == at + 2 && commands.Count == received &&
                    commands[at].Walk.Length == 0 && commands[at + 1].Walk.Length == 0,
                    "opposing keys counted as a continuing walk");
                Console.WriteLine($"Browser cadence passed {received} commands, {actions} actions, peak {peak} outstanding.");
            }
        }
    }
}
