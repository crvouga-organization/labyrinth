using System;
using System.IO;
using Labyrinth.Contracts;
using static Labyrinth.Persistence.ArchiveFormat;

namespace Labyrinth.Persistence
{
    // A self-contained room chart. Directory order stays numeric, but the two
    // pages on the wire are in voyage order, including a start at ulong.MaxValue.
    public sealed class ArchivePair
    {
        const string Tag = "LABPR001";
        readonly byte[] bytes;
        public IslandIndex Index { get; }
        public ulong Seed => Index.First;
        public IIsland First { get; }
        public IIsland Second { get; }

        // This is only a dispatch hint. Every selected pair must pass Read.
        public static bool Matches(byte[] bytes)
        {
            if (bytes == null || bytes.Length < Tag.Length) return false;
            for (int i = 0; i < Tag.Length; ++i)
                if (bytes[i] != (byte)Tag[i]) return false;
            return true;
        }

        public static byte[] Write(byte[] indexBytes, Func<ulong, byte[]> readPage)
        {
            if (readPage == null) throw new ArgumentNullException(nameof(readPage));
            var index = IslandIndex.Read(indexBytes);
            if (index.Seeds.Count != 2) throw new InvalidDataException("Room chart must contain exactly two islands.");
            return ArchiveFormat.Encode(Tag, Rules.ChartLimit, w =>
            {
                w.Write(indexBytes.Length);
                w.Write(indexBytes);
                void Page(ulong seed)
                {
                    byte[] data = readPage(seed);
                    index.Mount(data, seed);
                    w.Write(data);
                }
                Page(index.First);
                Page(Rules.Successor(index.First));
            });
        }

        public static ArchivePair Read(byte[] bytes, ulong expectedSeed)
        {
            if (bytes == null || bytes.Length > Rules.ChartLimit || !Matches(bytes))
                throw new InvalidDataException("Expected a bounded room chart.");
            byte[] owned = (byte[])bytes.Clone();
            return Decode(owned, Tag, Rules.ChartLimit, r => new ArchivePair(owned, r, expectedSeed));
        }

        ArchivePair(byte[] owned, BinaryReader reader, ulong expectedSeed)
        {
            bytes = owned;
            int size = Count(reader.ReadInt32(), 1, IslandIndex.Limit);
            Index = IslandIndex.Read(Exact(reader, size));
            if (Index.Seeds.Count != 2 || Index.First != expectedSeed)
                throw new InvalidDataException("Unexpected room identity.");
            IIsland Page(ulong seed) => Index.Mount(Exact(reader, Index.PageSize(seed)), seed);
            First = Page(expectedSeed);
            Second = Page(Rules.Successor(expectedSeed));
        }

        public byte[] Encode() => (byte[])bytes.Clone();
    }
}
