using System;
using System.Collections.Generic;
using System.IO;
using Labyrinth.Contracts;
using Labyrinth.Session;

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
                    if (history.Count == 1 || history.Count == 2 || history.Count == 33)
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

                var window = new RoomClient.RoomWindow(client, Send, Read, Present);
                for (int i = 1; i <= total; i++)
                    window.Submit(new Command((ulong)(i == 4 ? 2 : i == 5 ? 3 : i), default, 0,
                        action: i == 4 || i == 5 || i == 18 ? Verb.New : Verb.Call, loud: (byte)i));
                window.Pump();
                Require(history.Count == 0 && window.Pending, "browser lost backpressure");
                writable = true;
                window.Pump();
                window.Pump();
                Require(history.Count == RoomDelta.InFlight && presented == 0, "unbounded browser window");
                for (int tick = 0; window.Pending && tick < total * 3; ++tick)
                {
                    read = 1;
                    window.Pump();
                }
                Require(!window.Pending && packets.Count == 0 && history.Count == total && presented == total &&
                    remote.Game.Accepted == total - 2 && client.Recoveries == 3 && repairs == 3 &&
                    client.PayloadBytes == traffic && client.Frame.Ack == total, "lost or replayed a browser command");

                peer.Dispose();
                host.Advance();
                using var again = host.Reserve(peer.Ticket, false, remote: true);
                var welcome = again.Request(default, true);
                host.Advance();
                Require(again.Seat == peer.Seat && welcome.GetAwaiter().GetResult().Ack == total,
                    "browser rejoin lost its seat or acknowledgement");
                for (int i = 0; i < 4 * Rules.Hz; ++i) window.Submit(default);
                Throws<PlayException>(() => window.Submit(default), "unbounded browser input queue");
                Console.WriteLine($"Browser window passed {presented} ordered replies, {repairs} repairs and a rejoin.");
            }
        }
    }
}
