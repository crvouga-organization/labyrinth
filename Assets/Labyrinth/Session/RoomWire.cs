using System;
using System.IO;
using System.Text;
using Labyrinth.Contracts;
using static System.Buffers.Binary.BinaryPrimitives;

namespace Labyrinth.Session
{
    // Fixed-width little endian. The version word, denial, input, chart offer
    // prefix, transfer chunks and windows follow the Worker exchange.
    // Protocol 16 names the edition of a run. Protocol 15 carries a run. Protocol 14 bound the guest to the authority's complete chart and history.
    internal static class RoomWire
    {
        internal const uint Welcome = 0, Denied = 1, Chart = 2, Proposed = 3;
        const int HelloLength = 4 + 2 + 4 + 32;

        static bool Hex(string value, int length)
        {
            if (value == null || value.Length != length) return false;
            foreach (char c in value)
                if (!(c >= '0' && c <= '9' || c >= 'a' && c <= 'f')) return false;
            return true;
        }

        // Only the verified server build supplies these fields. The client
        // never sends a build ID, revision or channel pointer to be echoed.
        internal static void ValidateBuild(PlayBuild build, byte[] content)
        {
            if (build.Equals(default(PlayBuild))) return;
            if (build.Id <= 0 || !Hex(build.Revision, 40) || !Hex(build.Content, 64) ||
                build.Protocol != Rules.Protocol || build.Schema != Rules.Schema || build.Generator != Rules.Generator ||
                (content != null && build.Content != RoomBytes.Key(content)))
                throw new InvalidDataException("Invalid or incompatible server build.");
        }
        internal static byte[] Packet(Action<BinaryWriter> encode)
        {
            using var stream = new MemoryStream();
            using var writer = new BinaryWriter(stream);
            encode(writer);
            return stream.ToArray();
        }

        internal static BinaryReader Reader(byte[] bytes) => new BinaryReader(new MemoryStream(bytes, false));

        internal static byte[] Hello(byte[] content) => Packet(w =>
        {
            w.Write((uint)Rules.Protocol);
            w.Write(Rules.Schema);
            w.Write(Rules.Generator);
            w.Write(content);
        });

        internal static void CheckHello(byte[] bytes, byte[] content)
        {
            if (!bytes.AsSpan().SequenceEqual(Hello(content))) throw new RoomDeniedException(RoomDenial.Update);
        }

        internal static byte[] Deny(RoomDenial reason) => Packet(w =>
        {
            byte[] description = Encoding.UTF8.GetBytes(RoomDeniedException.Description(reason));
            w.Write(Denied);
            w.Write((ulong)description.Length);
            w.Write(description);
        });

        internal static void Expect(BinaryReader r, uint expected)
        {
            uint tag = r.ReadUInt32();
            if (tag == expected) return;
            if (tag != Denied) throw new InvalidDataException("Unexpected room message.");
            ulong length = r.ReadUInt64();
            if (length > 128) throw new InvalidDataException("Invalid room denial.");
            string text = Encoding.UTF8.GetString(r.Take((int)length));
            r.End();
            // Never display arbitrary socket text, invitations or ticket bytes.
            foreach (RoomDenial reason in Enum.GetValues(typeof(RoomDenial)))
                if (text == RoomDeniedException.Description(reason)) throw new RoomDeniedException(reason);
            throw new RoomDeniedException(RoomDenial.Unavailable);
        }

        internal static byte[] Offer(RoomAuthority room) => Packet(w =>
        {
            w.Write(Chart);
            w.Write(room.Chart.Hash);
            w.Write(Rules.Generator);
            w.Write(room.Chart.Seed);
            w.Write(room.Chart.Data.Length);
            w.Write(room.History.ToByteArray());
            w.Write(Hello(room.Content));
            PlayBuild b = room.Authority;
            w.Write(b.Id);
            if (b.Id == 0) return;
            w.Write(Encoding.ASCII.GetBytes(b.Revision));
            w.Write(b.Protocol);
            w.Write(Encoding.ASCII.GetBytes(b.Content));
            w.Write(b.Generator);
            w.Write(b.Schema);
        });

        internal static (ulong seed, byte[] digest, int length, Guid history, PlayBuild build)
            ReadOffer(byte[] bytes, byte[] content)
        {
            using var r = Reader(bytes);
            Expect(r, Chart);
            byte[] digest = r.Take(32);
            if (r.ReadUInt32() != Rules.Generator) throw new RoomDeniedException(RoomDenial.Update);
            ulong seed = r.ReadUInt64();
            int length = r.ReadInt32();
            Guid history = new Guid(r.Take(16));
            if (length <= 0 || length > Rules.ChartLimit || history == Guid.Empty)
                throw new InvalidDataException("Invalid chart offer.");
            CheckHello(r.Take(HelloLength), content);
            long id = r.ReadInt64();
            PlayBuild build = id == 0 ? default : new PlayBuild(id, Encoding.ASCII.GetString(r.Take(40)),
                r.ReadInt32(), Encoding.ASCII.GetString(r.Take(64)), r.ReadInt32(), r.ReadInt32());
            ValidateBuild(build, Array.Exists(content, b => b != 0) ? content : null);
            r.End();
            return (seed, digest, length, history, build);
        }

        internal static byte[] Ready(RoomChart chart, RoomGuest.Admission admission) => Packet(w =>
        {
            w.Write(chart.Hash);
            w.Write(admission.Ticket.ToByteArray());
            w.Write(admission.Pending);
        });

        internal static RoomAuthority.Peer Reserve(byte[] bytes, RoomAuthority room)
        {
            using var r = Reader(bytes);
            if (!r.Take(32).AsSpan().SequenceEqual(room.Chart.Hash)) throw new RoomDeniedException(RoomDenial.Update);
            Guid ticket = new Guid(r.Take(16));
            byte pending = r.ReadByte();
            r.End();
            if (pending > 1 || (pending == 1 && ticket == Guid.Empty))
                throw new InvalidDataException("Invalid ticket state.");
            return room.Reserve(ticket, pending != 0, true);
        }

        internal static byte[] Seat(uint kind, RoomAuthority.Peer peer, RoomFrame frame = default) => Packet(w =>
        {
            w.Write(kind);
            w.Write((byte)peer.Seat);
            w.Write(peer.Ticket.ToByteArray());
            if (kind == Welcome) WriteFrame(w, frame);
        });

        internal static (int seat, Guid ticket) ReadSeat(BinaryReader r, uint kind)
        {
            Expect(r, kind);
            int seat = r.ReadByte();
            Guid ticket = new Guid(r.Take(16));
            if (seat >= Rules.Crew || ticket == Guid.Empty) throw new InvalidDataException("Invalid room seat.");
            return (seat, ticket);
        }

        internal static byte[] Input(Command c)
        {
            if (!c.Valid) throw new ArgumentException("Invalid player input.");
            // One packet per local tick. The socket may keep it, so give it
            // its own bytes without a temporary stream, writer or copy.
            var packet = new byte[30];
            WriteUInt64LittleEndian(packet, c.Sequence);
            WriteInt32LittleEndian(packet.AsSpan(8), BitConverter.SingleToInt32Bits(c.Walk.X));
            WriteInt32LittleEndian(packet.AsSpan(12), BitConverter.SingleToInt32Bits(c.Walk.Z));
            WriteInt32LittleEndian(packet.AsSpan(16), BitConverter.SingleToInt32Bits(c.Yaw));
            WriteInt32LittleEndian(packet.AsSpan(20), BitConverter.SingleToInt32Bits(c.Pitch));
            WriteUInt32LittleEndian(packet.AsSpan(24), (uint)c.Action);
            packet[28] = c.Slot;
            packet[29] = c.Loud;
            return packet;
        }

        internal static Command ReadInput(byte[] bytes)
        {
            using var r = Reader(bytes);
            ulong sequence = r.ReadUInt64();
            var walk = new Point(r.ReadSingle(), r.ReadSingle());
            float yaw = r.ReadSingle(), pitch = r.ReadSingle();
            uint action = r.ReadUInt32();
            if (action > (uint)Verb.Lamp) throw new InvalidDataException("Unknown player action.");
            var command = new Command(sequence, walk, yaw, pitch, (Verb)action, r.ReadByte(), r.ReadByte());
            r.End();
            if (!command.Valid) throw new InvalidDataException("Invalid player input.");
            return command;
        }

        internal static void WriteFrame(BinaryWriter w, RoomFrame frame)
        {
            w.Write(frame.Tick);
            w.Write(frame.Ack);
            w.Write(frame.Run);
            w.Write(frame.Bytes);
        }

        internal static RoomFrame ReadFrame(BinaryReader r)
        {
            ulong tick = r.ReadUInt64(), ack = r.ReadUInt64();
            uint run = r.ReadUInt32();
            return new RoomFrame(tick, ack, run, r.Take((int)(r.BaseStream.Length - r.BaseStream.Position)));
        }
    }
}
