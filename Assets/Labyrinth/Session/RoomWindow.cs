using System;
using System.Collections.Generic;
using System.Threading;
using Labyrinth.Contracts;

namespace Labyrinth.Session
{
    // Single-threaded rooms poll once per display frame. The input producer
    // must check credit before numbering a command or consuming a button edge.
    // After each accepted reply, let the display retain its immutable
    // snapshot before another reply replaces it in the same poll.
    public interface IPacedRoom : IPlaySession
    {
        void PollFrame(Action afterReply);
        bool CanAdvance { get; }
    }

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
            readonly RoomDelta.DecodeBuffers buffers;
            readonly Queue<Command> sent = new Queue<Command>();
            readonly Queue<byte[]> buffered = new Queue<byte[]>();
            Command? waiting;
            byte[] damaged;
            bool requested, draining;

            internal RoomWindow(RoomClient client, Func<byte[], bool> send, Func<byte[]> poll,
                                Action<RoomFrame> accepted, RoomDelta.DecodeBuffers buffers = null)
            {
                this.client = client;
                this.send = send;
                this.poll = poll;
                this.accepted = accepted;
                this.buffers = buffers;
                client.Begin();
            }

            internal bool Pending => waiting.HasValue || sent.Count != 0;
            internal bool CanAdvance => !draining && !waiting.HasValue && damaged == null;

            internal void Submit(Command input)
            {
                if (!input.Valid) throw new ArgumentException("Invalid room input.");
                if (!CanAdvance) throw new InvalidOperationException("Room input window is full.");
                // Only a packet refused by the socket can remain unsent. Keep
                // that exact input until writable, without sampling another.
                waiting = input;
                Flush();
            }

            void Flush()
            {
                if (!waiting.HasValue || !Send(RoomWire.Input(waiting.Value))) return;
                sent.Enqueue(waiting.Value);
                waiting = null;
                if (sent.Count == RoomDelta.InFlight) draining = true;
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

            internal void Pump(Action afterReply = null)
            {
                // Keep expensive snapshot decoding bounded on a single
                // display frame, including the first frame after a freeze.
                int budget = RoomDelta.InFlight / 2;
                while (sent.Count > 0 && budget-- > 0)
                {
                    RoomFrame next;
                    if (damaged == null)
                    {
                        byte[] packet = buffered.Count == 0 ? Read() : buffered.Dequeue();
                        if (packet == null) break;
                        if (!RoomDelta.TryRead(packet, client.Frame, out next, buffers: buffers))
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
                    afterReply?.Invoke();
                    // Once full, let the backlog fall before producing fresh
                    // movement. One reply per tick otherwise keeps it full.
                    if (sent.Count <= RoomDelta.InFlight / 2) draining = false;
                }
                if (damaged == null) Flush();
            }
        }
    }
}
