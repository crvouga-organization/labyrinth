using System;
using System.Collections.Generic;
using System.Threading;
using Labyrinth.Contracts;

namespace Labyrinth.Session
{
    public sealed partial class RoomClient
    {
        // The browser has one game thread. A frame may submit new inputs, take
        // several queued replies or make no progress. Never wait on a writer.
        internal sealed class RoomWindow
        {
            readonly RoomClient client;
            readonly Func<byte[], bool> send;
            readonly Func<byte[]> poll;
            readonly Action<RoomFrame> accepted;
            readonly Queue<Command> waiting = new Queue<Command>();
            readonly Queue<Command> sent = new Queue<Command>();
            readonly Queue<byte[]> buffered = new Queue<byte[]>();
            byte[] damaged;
            bool requested;

            internal RoomWindow(RoomClient client, Func<byte[], bool> send, Func<byte[]> poll,
                                Action<RoomFrame> accepted)
            {
                this.client = client;
                this.send = send;
                this.poll = poll;
                this.accepted = accepted;
                client.Begin();
            }

            internal bool Pending => waiting.Count != 0 || sent.Count != 0;

            internal void Submit(Command input)
            {
                if (!input.Valid) throw new ArgumentException("Invalid room input.");
                if (waiting.Count >= 4 * Rules.Hz)
                    throw new PlayException("The room is too far behind. Rejoin to resume.");
                waiting.Enqueue(input);
            }

            bool Send(byte[] packet)
            {
                if (!send(packet)) return false;
                Interlocked.Add(ref client.payloadBytes, packet.Length);
                return true;
            }

            byte[] Read()
            {
                byte[] packet = poll();
                if (packet != null) Interlocked.Add(ref client.payloadBytes, packet.Length);
                return packet;
            }

            internal void Pump()
            {
                while (sent.Count > 0)
                {
                    RoomFrame next;
                    if (damaged == null)
                    {
                        byte[] packet = buffered.Count == 0 ? Read() : buffered.Dequeue();
                        if (packet == null) break;
                        if (!RoomDelta.TryRead(packet, client.Frame, out next))
                        {
                            damaged = packet;
                            continue;
                        }
                    }
                    else
                    {
                        // No new sends until the matching repair arrives. Keep
                        // later replies ordered, including a second damaged one.
                        int later = sent.Count - 1;
                        if (!requested)
                        {
                            if (!Send(new byte[] { RoomDelta.Recover, (byte)later })) return;
                            requested = true;
                        }
                        while (buffered.Count < later)
                        {
                            byte[] packet = Read();
                            if (packet == null) return;
                            buffered.Enqueue(packet);
                        }
                        byte[] full = Read();
                        if (full == null) return;
                        next = client.Restore(damaged, full);
                        damaged = null;
                        requested = false;
                    }
                    accepted(client.Accept(next, sent.Dequeue()));
                }
                while (waiting.Count != 0 && sent.Count < RoomDelta.InFlight)
                {
                    if (!Send(RoomWire.Input(waiting.Peek()))) return;
                    sent.Enqueue(waiting.Dequeue());
                }
            }
        }
    }
}
