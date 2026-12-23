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
        // Metres an animal goes aside at most, and how much higher or lower that can be.
        internal const float Aside = 2.2f, Climb = 1.6f;
        // The second layout adds where they stand beside their lanes, and is only used while one does.
        const byte Version = 1, Beside = 2;

        public static void Write(BinaryWriter writer, ReadOnlySpan<WildEncounter> records)
        {
            byte version = Version;
            foreach (var e in records) if (e.Push != 0 || e.Aside) version = Beside;
            writer.Write(version);
            writer.Write(checked((byte)records.Length));
            foreach (var e in records)
            {
                writer.Write(e.Range); writer.Write(e.Slot); writer.Write(e.Delay);
                writer.Write(e.Rate); writer.Write(e.Turn); writer.Write(e.Lift); writer.Write(e.Hold);
                if (version != Beside) continue;
                writer.Write(e.X); writer.Write(e.Z); writer.Write(e.Rise); writer.Write(e.Push); writer.Write(e.Step);
            }
        }

        public static WildEncounter[] Read(BinaryReader reader, IIsland island)
        {
            int version = reader.ReadByte(), count = reader.ReadByte();
            bool beside = version == Beside;
            if (version != Version && !beside || count < 1 || count > Limit ||
                reader.BaseStream.Length - reader.BaseStream.Position < count * (beside ? 20 : 12))
                throw new InvalidDataException("Invalid wildlife record.");
            var ranges = WildlifeRoutes.For(island).Ranges;
            var result = new WildEncounter[count];
            int last = -1, off = 0;
            for (int i = 0; i < count; ++i)
            {
                int range = reader.ReadUInt16(), slot = reader.ReadUInt16(), delay = reader.ReadInt32();
                int rate = reader.ReadSByte(), turn = reader.ReadSByte(), lift = reader.ReadByte(), hold = reader.ReadByte();
                var e = beside ? new WildEncounter(range, slot, delay, rate, turn, lift, hold, reader.ReadInt16(), reader.ReadInt16(),
                    reader.ReadInt16(), reader.ReadByte(), reader.ReadByte()) : new WildEncounter(range, slot, delay, rate, turn, lift, hold);
                if (e.Range >= ranges.Count || !ranges[e.Range].Walking || e.Slot >= ranges[e.Range].Slots ||
                    e.Key <= last || e.Quiet || e.Delay < -Advance || e.Delay >= WildEncounter.Day ||
                    e.Rate < Back || e.Rate > Fast || e.Turn < -31 || e.Turn > 31 || e.Lift > 31 || e.Hold > Memory ||
                    e.Push > WildEncounter.Most || e.Shift.Squared > (Aside + .01f) * (Aside + .01f) ||
                    Math.Abs((int)e.Rise) > Climb * WildEncounter.Metre + 1 || e.Step > 2 * WildEncounter.Pace ||
                    !e.Aside && (e.Rise != 0 || e.Step != 0) || e.Aside && e.Push < WildEncounter.Patience)
                    throw new InvalidDataException("Invalid wildlife passage.");
                result[i] = e;
                last = e.Key;
                if (e.Push != 0 || e.Aside) off++;
            }
            if (beside && off == 0) throw new InvalidDataException("Invalid wildlife layout.");
            return result;
        }
    }
}
