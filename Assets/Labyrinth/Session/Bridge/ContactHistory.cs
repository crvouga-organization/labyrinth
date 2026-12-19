using System;
using System.Collections.Generic;
using System.IO;
using Labyrinth.Contracts;

namespace Labyrinth.Session
{
    // Keep recent contacts in fixed slots. An arrival changes one slot and
    // the cursor, so an earlier step does not move when a later one expires.
    internal sealed class ContactHistory
    {
        internal const int Limit = 512, Ticks = 6;
        const int Slots = 16, Bytes = 20;
        readonly PlayContact[] records = new PlayContact[Limit];
        int next, count;

        internal void Clear()
        {
            next = count = 0;
            Array.Clear(records, 0, records.Length);
        }

        internal void Expire(ulong tick)
        {
            while (count > 0 && tick - records[(next + Limit - count) % Limit].Tick >= Ticks) count--;
        }

        internal void Add(PlayContact cue)
        {
            records[next] = cue;
            next = (next + 1) % Limit;
            if (count < Limit) count++;
        }

        // Within this short window a six-bit tick and the ten-bit sequence
        // within that tick reconstruct both complete IDs. Keep strength,
        // position and elevation at the full precision reported by the solver.
        internal void Write(BinaryWriter writer)
        {
            int cursor = next % Slots;
            writer.Write((ushort)count);
            writer.Write((byte)cursor);
            for (int i = 0; i < Math.Max(Slots, count); i++)
            {
                int back = i < Slots ? (cursor + Slots - 1 - i) % Slots : i;
                var cue = records[(next + Limit - 1 - back) % Limit];
                writer.Write(unchecked((ushort)cue.Sequence));
                writer.Write((byte)cue.Kind);
                writer.Write(checked((byte)(cue.Source + 1)));
                writer.Write(cue.At.X); writer.Write(cue.At.Z); writer.Write(cue.Y); writer.Write(cue.Loudness);
            }
        }

        internal static IReadOnlyList<PlayContact> Read(BinaryReader reader, ulong tick)
        {
            int count = reader.ReadUInt16(), cursor = reader.ReadByte();
            var data = reader.BaseStream;
            long start = data.Position;
            if (count > Limit || cursor >= Slots || data.Length - start != Math.Max(Slots, count) * Bytes)
                throw new InvalidDataException("Invalid contact window.");
            if (count == 0) return Array.Empty<PlayContact>();
            var cues = new PlayContact[count];
            for (int i = 0; i < count; i++)
            {
                int back = count - 1 - i;
                int slot = back < Slots ? (cursor + Slots - 1 - back) % Slots : back;
                data.Position = start + slot * Bytes;
                uint stamp = reader.ReadUInt16();
                ulong age = ((tick & 63) + 64 - (stamp >> 10)) & 63;
                if (age >= Ticks || age > tick) throw new InvalidDataException("Expired contact.");
                ulong when = tick - age;
                ulong sequence = (when << 10) | (stamp & 1023);
                var kind = (ContactKind)reader.ReadByte();
                int source = reader.ReadByte() - 1;
                var at = new Point(reader.ReadSingle(), reader.ReadSingle());
                float y = reader.ReadSingle(), level = reader.ReadSingle();
                if (sequence == 0 || i > 0 && sequence <= cues[i - 1].Sequence || kind > ContactKind.Thrust ||
                    kind == ContactKind.Thrust && (uint)source >= Rules.Crew ||
                    !(MathF.Abs(at.X) <= 1e6f && MathF.Abs(at.Z) <= 1e6f && MathF.Abs(y) <= 4096 &&
                      level >= 0 && level <= 1))
                    throw new InvalidDataException("Invalid contact.");
                cues[i] = new PlayContact(when, sequence, kind, source, at, y, level);
            }
            return Array.AsReadOnly(cues);
        }
    }
}
