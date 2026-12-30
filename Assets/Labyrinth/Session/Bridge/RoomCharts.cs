using System;
using System.Buffers.Binary;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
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

        static void VerifyIndex(byte[] bytes, string indexSha256)
        {
            if (!string.Equals(RoomBytes.Key(RoomBytes.Hash(bytes)), indexSha256, StringComparison.Ordinal))
                throw new InvalidDataException("The installed island index differs from this build.");
        }

        internal static RoomChart Installed(string directory, ulong? savedSeed, string indexSha256)
        {
            var bytes = RoomFiles.Read(Path.Combine(directory, "islands.index"), IslandIndex.Limit);
            VerifyIndex(bytes, indexSha256);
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

        internal static RoomCharts Read(ulong seed, byte[] bytes, bool? installed = null, string indexSha256 = null)
        {
            var pair = Published(seed, bytes, installed, indexSha256);
            if (pair != null) return pair;
            var (first, next) = Surveyor.Islands(bytes, seed);
            return new RoomCharts(first, next);
        }

        internal static async Task<RoomCharts> ReadAsync(ulong seed, byte[] bytes, string indexSha256, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var pair = Published(seed, bytes, null, indexSha256);
            if (pair != null) return pair;
            var (first, next) = await Surveyor.IslandsAsync(bytes, seed, token);
            return new RoomCharts(first, next);
        }

        // Only the current survey format needs the full bank reader.
        static RoomCharts Published(ulong seed, byte[] bytes, bool? installed, string indexSha256)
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
                return null;
            }

            using var reader = RoomWire.Reader(bytes);
            reader.ReadUInt32();
            int length = reader.ReadInt32();
            if (length < 1 || length > IslandIndex.Limit) throw new InvalidDataException("Invalid island index size.");
            var catalogue = reader.Take(length);
            if (indexSha256 != null) VerifyIndex(catalogue, indexSha256);
            var index = IslandIndex.Read(catalogue);
            ulong second = index.Next(seed, 0);
            IIsland Page(ulong id) => index.Mount(reader.Take(index.PageSize(id)), id);
            var pair = new RoomCharts(Page(seed), Page(second));
            reader.End();
            return pair;
        }
    }
}
