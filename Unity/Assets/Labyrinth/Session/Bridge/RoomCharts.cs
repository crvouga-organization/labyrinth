using System;
using System.Buffers.Binary;
using System.Globalization;
using System.IO;
using Labyrinth.Contracts;
using Labyrinth.Persistence;
using Labyrinth.World;

namespace Labyrinth.Session
{
    // Keep the two mounted islands alive across all frames. Guest admission never
    // resolves a seed locally, even for a room drawn from the installed collection.
    internal sealed class RoomCharts
    {
        const uint Collection = 0x3143424c; // LBC1. Index followed by the two exact pages.
        internal readonly IIsland First, Second;

        RoomCharts(IIsland first, IIsland second)
        {
            First = first;
            Second = second;
            if (first.Seed == second.Seed) throw new InvalidDataException("Duplicate landfall.");
        }

        internal IIsland Island(uint run) => (run & 1) == 0 ? First : Second;

        internal static RoomChart Installed(string directory, ulong? savedSeed)
        {
            var bytes = RoomFiles.Read(Path.Combine(directory, "islands.index"), IslandIndex.Limit);
            var index = IslandIndex.Read(bytes);
            ulong seed = savedSeed ?? index.Seeds[(int)(Rules.DrawSeed() % (ulong)index.Seeds.Count)];
            ulong second = index.Next(seed, 0);
            byte[] Page(ulong id)
            {
                int size = index.PageSize(id);
                string path = Path.Combine(directory, id.ToString(CultureInfo.InvariantCulture) + ".island");
                byte[] data = RoomFiles.Read(path, size);
                if (data.Length != size) throw new InvalidDataException("Incomplete installed island.");
                return data;
            }

            // The index binds sizes, digests, IDs and provenance. Verify both
            // pages on the same mount path as a network guest before publication.
            using var stream = new MemoryStream(8 + bytes.Length + index.PageSize(seed) + index.PageSize(second));
            using var writer = new BinaryWriter(stream);
            writer.Write(Collection);
            writer.Write(bytes.Length);
            writer.Write(bytes);
            writer.Write(Page(seed));
            writer.Write(Page(second));
            return new RoomChart(seed, stream.GetBuffer());
        }

        internal static RoomCharts Read(ulong seed, byte[] bytes, bool? installed = null)
        {
            if (bytes == null || bytes.Length < 8 || bytes.Length > Rules.ChartLimit)
                throw new InvalidDataException("Invalid voyage chart length.");
            bool collection = BinaryPrimitives.ReadUInt32LittleEndian(bytes) == Collection;
            if (installed.HasValue && installed.Value != collection)
                throw new InvalidDataException("The room uses a different chart format.");
            if (!collection)
            {
                if (ArchivePair.Matches(bytes))
                {
                    var archive = ArchivePair.Read(bytes, seed);
                    return new RoomCharts(archive.First, archive.Second);
                }
                var chart = Surveyor.Read(bytes, seed);
                return new RoomCharts(chart.First, chart.Second);
            }

            using var reader = RoomWire.Reader(bytes);
            reader.ReadUInt32();
            int length = reader.ReadInt32();
            if (length < 1 || length > IslandIndex.Limit) throw new InvalidDataException("Invalid island index size.");
            var index = IslandIndex.Read(reader.Take(length));
            ulong second = index.Next(seed, 0);
            IIsland Page(ulong id) => index.Mount(reader.Take(index.PageSize(id)), id);
            var pair = new RoomCharts(Page(seed), Page(second));
            reader.End();
            return pair;
        }
    }
}
