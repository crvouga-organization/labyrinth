using System;
using System.IO;
using static System.Buffers.Binary.BinaryPrimitives;

namespace Labyrinth.Session
{
    // One encoder per room, with one bounded scratch buffer and at most one
    // cached pair. Sockets on the same two published snapshots share the patch.
    // The outer tick, acknowledgement and run are always specific to the reply.
    internal sealed class RoomDelta
    {
        internal const int Header = 20;
        const int FullStart = Header + 1 + 8;
        const int DeltaStart = FullStart + 8 + 2 + 2;
        internal const byte Recover = 0x52; // A request has one or two bytes, a command has 30.
        internal const int InFlight = RoomLimits.CommandsInFlight;
        readonly byte[] scratch = new byte[RoomLimits.Message];
        byte[] prior, current;
        int size;

        // A synchronization check, independent of the cryptographic chart and
        // save digests. Never use this fingerprint for admission or identity.
        static ulong Fingerprint(byte[] bytes)
        {
            ulong hash = 14695981039346656037UL;
            foreach (byte b in bytes) hash = unchecked((hash ^ b) * 1099511628211UL);
            return hash;
        }

        static void Stamp(byte[] target, RoomFrame frame)
        {
            WriteUInt64LittleEndian(target, frame.Tick);
            WriteUInt64LittleEndian(target.AsSpan(8), frame.Ack);
            WriteUInt32LittleEndian(target.AsSpan(16), frame.Run);
        }

        internal static byte[] Full(RoomFrame frame)
        {
            var packet = new byte[FullStart + frame.Bytes.Length];
            Stamp(packet, frame);
            WriteUInt64LittleEndian(packet.AsSpan(Header + 1), Fingerprint(frame.Bytes));
            frame.Bytes.CopyTo(packet, FullStart);
            return packet;
        }

        internal byte[] Encode(RoomFrame previous, RoomFrame next)
        {
            if (previous.Run != next.Run) return Full(next);
            lock (scratch)
            {
                if (!ReferenceEquals(prior, previous.Bytes) || !ReferenceEquals(current, next.Bytes))
                {
                    prior = previous.Bytes;
                    current = next.Bytes;
                    WriteUInt64LittleEndian(scratch.AsSpan(Header + 1), Fingerprint(current));
                    size = Pack(prior, current, scratch);
                    if (size == 0)
                    {
                        scratch[Header] = 0;
                        current.CopyTo(scratch, FullStart);
                        size = FullStart + current.Length;
                    }
                }
                byte[] packet = scratch.AsSpan(0, size).ToArray();
                Stamp(packet, next);
                return packet;
            }
        }

        // A varying list of offers or contacts can shift the actors that follow.
        // Pick the single insertion/deletion that preserves the most equal bytes.
        // Any other changes still travel as exact literals.
        static int Pivot(byte[] before, byte[] after)
        {
            if (before.Length == after.Length) return after.Length;
            int common = Math.Min(before.Length, after.Length);
            int left = before.Length - common, right = after.Length - common;
            int best = 0, score = 0, at = 0;
            for (int i = 0; i < common; ++i)
            {
                if (before[i] == after[i]) ++score;
                if (before[i + left] == after[i + right]) --score;
                if (score > best) { best = score; at = i + 1; }
            }
            return at;
        }

        // Each 64-byte span has a mask of changed 8-byte words. Each changed
        // word has a mask of literal bytes. A zero mask skips 1..256 spans.
        // Stop immediately if the patch would cost as much as a full frame.
        static int Pack(byte[] before, byte[] after, byte[] packet)
        {
            int limit = FullStart + after.Length;
            if (limit <= DeltaStart) return 0;
            int pivot = Pivot(before, after);
            int shift = after.Length - before.Length;
            packet[Header] = 1;
            WriteUInt64LittleEndian(packet.AsSpan(FullStart), Fingerprint(before));
            WriteUInt16LittleEndian(packet.AsSpan(FullStart + 8), (ushort)after.Length);
            WriteUInt16LittleEndian(packet.AsSpan(FullStart + 10), (ushort)pivot);
            int outAt = DeltaStart, skip = -1;
            for (int start = 0; start < after.Length; start += 64)
            {
                if (outAt >= limit) return 0;
                int mask = outAt++;
                byte changed = 0;
                int end = Math.Min(start + 64, after.Length);
                for (int word = start; word < end; word += 8)
                {
                    int flags = outAt++;
                    byte values = 0;
                    int last = Math.Min(word + 8, end);
                    for (int i = word; i < last; ++i)
                    {
                        int source = i < pivot ? i : i - shift;
                        byte value = i >= pivot && source < pivot ? (byte)0 : before[source];
                        if (after[i] == value) continue;
                        if (outAt >= limit) return 0;
                        values |= (byte)(1 << (i - word));
                        packet[outAt++] = after[i];
                    }
                    if (values == 0) { --outAt; continue; }
                    changed |= (byte)(1 << ((word - start) / 8));
                    packet[flags] = values;
                }
                if (changed == 0 && skip >= 0 && packet[skip] < 255)
                {
                    ++packet[skip];
                    --outAt;
                    continue;
                }
                packet[mask] = changed;
                skip = -1;
                if (changed == 0)
                {
                    if (outAt >= limit) return 0;
                    skip = outAt++;
                    packet[skip] = 0;
                }
            }
            return outAt < limit ? outAt : 0;
        }

        // Only a receiver that consumes the bytes synchronously can lend
        // these back. Never write over the baseline, even after a rejected
        // delta, nor borrow the initial frame or a full recovery packet.
        internal sealed class DecodeBuffers
        {
            byte[] first, second;

            internal byte[] Other(byte[] basis, int length)
            {
                ref var next = ref (basis == first ? ref second : ref first);
                if (next == null || next.Length != length) next = new byte[length];
                return next;
            }
        }

        internal static bool TryRead(byte[] packet, RoomFrame previous, out RoomFrame frame, bool requireFull = false,
                                     DecodeBuffers buffers = null)
        {
            frame = default;
            if (packet.Length <= FullStart || packet.Length > RoomLimits.Message)
                throw new InvalidDataException("Invalid update size.");
            ulong tick = ReadUInt64LittleEndian(packet);
            ulong ack = ReadUInt64LittleEndian(packet.AsSpan(8));
            uint run = ReadUInt32LittleEndian(packet.AsSpan(16));
            byte[] data;
            if (packet[Header] == 0)
            {
                if (packet.Length - FullStart > RoomLimits.Snapshot) throw new InvalidDataException("Oversize snapshot.");
                data = packet.AsSpan(FullStart).ToArray();
            }
            else
            {
                if (requireFull || packet[Header] != 1 || packet.Length <= DeltaStart)
                    throw new InvalidDataException("Invalid snapshot encoding.");
                byte[] basis = previous.Bytes;
                if (run != previous.Run || basis == null ||
                    ReadUInt64LittleEndian(packet.AsSpan(FullStart)) != Fingerprint(basis)) return false;
                int length = ReadUInt16LittleEndian(packet.AsSpan(FullStart + 8));
                int pivot = ReadUInt16LittleEndian(packet.AsSpan(FullStart + 10));
                if (length == 0 || length > RoomLimits.Snapshot || pivot > Math.Min(basis.Length, length))
                    throw new InvalidDataException("Invalid snapshot alignment.");
                data = buffers?.Other(basis, length) ?? new byte[length];
                int common = Math.Min(basis.Length, length);
                Buffer.BlockCopy(basis, 0, data, 0, pivot);
                // A growing delta describes any inserted bytes relative to zero.
                if (buffers != null && length > common) Array.Clear(data, pivot, length - common);
                Buffer.BlockCopy(basis, basis.Length - common + pivot, data, length - common + pivot, common - pivot);
                Apply(packet, data);
            }
            if (Fingerprint(data) != ReadUInt64LittleEndian(packet.AsSpan(Header + 1))) return false;
            frame = new RoomFrame(tick, ack, run, data);
            return true;
        }

        static void Apply(byte[] packet, byte[] data)
        {
            int at = DeltaStart;
            byte Take() => at < packet.Length ? packet[at++] : throw new InvalidDataException("Truncated snapshot delta.");
            for (int start = 0; start < data.Length; start += 64)
            {
                byte words = Take();
                if (words == 0)
                {
                    start += Take() * 64;
                    if (start >= data.Length) throw new InvalidDataException("Invalid unchanged span.");
                    continue;
                }
                for (int bit = 0; bit < 8; ++bit)
                {
                    if ((words & (1 << bit)) == 0) continue;
                    byte values = Take();
                    if (values == 0) throw new InvalidDataException("Empty changed word.");
                    for (int i = 0; i < 8; ++i)
                    {
                        if ((values & (1 << i)) == 0) continue;
                        int index = start + 8 * bit + i;
                        if (index >= data.Length) throw new InvalidDataException("Invalid snapshot offset.");
                        data[index] = Take();
                    }
                }
            }
            if (at != packet.Length) throw new InvalidDataException("Trailing snapshot data.");
        }
    }
}
