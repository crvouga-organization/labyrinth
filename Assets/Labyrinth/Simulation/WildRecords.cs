using System;
using System.IO;
using Labyrinth.Contracts;

namespace Labyrinth.Simulation
{
    // Both the checkpoint and the public snapshot carry exactly the
    // resolved exceptions. Keep the pre-existing layout in their absence.
    public static class WildRecords
    {
        internal const int Limit = 96, Memory = 24, Advance = 2 * Rules.Hz * WildEncounter.Unit;
        internal const int Back = -28, Fast = 96;
        const byte Version = 1;

        public static void Write(BinaryWriter writer, ReadOnlySpan<WildEncounter> records)
        {
            writer.Write(Version);
            writer.Write(checked((byte)records.Length));
            foreach (var e in records)
            {
                writer.Write(e.Range); writer.Write(e.Slot); writer.Write(e.Delay);
                writer.Write(e.Rate); writer.Write(e.Turn); writer.Write(e.Lift); writer.Write(e.Hold);
            }
        }

        public static WildEncounter[] Read(BinaryReader reader, IIsland island)
        {
            int version = reader.ReadByte(), count = reader.ReadByte();
            if (version != Version || count < 1 || count > Limit ||
                reader.BaseStream.Length - reader.BaseStream.Position < count * 12)
                throw new InvalidDataException("Invalid wildlife record.");
            var ranges = WildlifeRoutes.For(island).Ranges;
            var result = new WildEncounter[count];
            int last = -1;
            for (int i = 0; i < count; ++i)
            {
                var e = new WildEncounter(reader.ReadUInt16(), reader.ReadUInt16(), reader.ReadInt32(),
                    reader.ReadSByte(), reader.ReadSByte(), reader.ReadByte(), reader.ReadByte());
                if (e.Range >= ranges.Count || !ranges[e.Range].Walking || e.Slot >= ranges[e.Range].Slots ||
                    e.Key <= last || e.Quiet || e.Delay < -Advance || e.Delay >= WildEncounter.Day ||
                    e.Rate < Back || e.Rate > Fast || e.Turn < -31 || e.Turn > 31 || e.Lift > 31 || e.Hold > Memory)
                    throw new InvalidDataException("Invalid wildlife passage.");
                result[i] = e;
                last = e.Key;
            }
            return result;
        }
    }
}
