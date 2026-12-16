using System;
using System.Collections.Generic;
using System.IO;
using Labyrinth.Contracts;
using static Labyrinth.Persistence.ArchiveFormat;

namespace Labyrinth.Persistence
{
    // A small catalogue pins the immutable pages by ID, size and SHA-256. First
    // identifies the requested voyage even when the next island wraps to zero.
    public sealed class IslandIndex
    {
        const string Tag = "LABIDX02";
        const int MaxPages = 128;
        public const int Limit = 2 * 1024 * 1024;
        readonly ulong[] ids;
        readonly string[] hashes;
        readonly int[] sizes;
        readonly SettlementRecord[] settlements;
        public IReadOnlyList<ulong> Seeds { get; }
        public ulong First { get; }
        public uint SurveyRevision { get; }
        public string SourceSha256 { get; }

        public static IslandIndex Read(byte[] bytes) => Decode(bytes, Tag, Limit, reader => new IslandIndex(reader));

        IslandIndex(BinaryReader reader)
        {
            First = reader.ReadUInt64();
            SurveyRevision = reader.ReadUInt32();
            if (SurveyRevision == 0) throw new InvalidDataException("Unversioned survey.");
            SourceSha256 = GetHash(reader);
            int count = Count(reader.ReadInt32(), 2, MaxPages);
            ids = new ulong[count];
            hashes = new string[count];
            sizes = new int[count];
            for (int i = 0; i < count; ++i)
            {
                ids[i] = reader.ReadUInt64();
                if (i > 0 && ids[i] <= ids[i - 1]) throw new InvalidDataException("Unordered island index.");
                sizes[i] = Count(reader.ReadInt32(), 1, IslandArchive.PageLimit);
                hashes[i] = GetHash(reader);
            }
            Find(First);
            if (count == 2) Find(Rules.Successor(First));
            settlements = new SettlementRecord[count];
            for (int i = 0; i < count; ++i)
                settlements[i] = new SettlementRecord(reader);
            Seeds = Array.AsReadOnly(ids);
        }

        int Find(ulong seed)
        {
            int i = Array.BinarySearch(ids, seed);
            if (i < 0) throw new InvalidDataException($"Island {seed} is absent from this archive.");
            return i;
        }

        public bool Contains(ulong seed) => Array.BinarySearch(ids, seed) >= 0;
        public string PageSha256(ulong seed) => hashes[Find(seed)];
        public int PageSize(ulong seed) => sizes[Find(seed)];

        public IIsland Mount(byte[] bytes, ulong seed)
        {
            int i = Find(seed);
            if (bytes == null || bytes.Length != sizes[i] || Digest(bytes) != hashes[i])
                throw new InvalidDataException("Island differs from the selected archive.");
            var island = (IArchivedSurvey)IslandArchive.Read(bytes, seed);
            if (island.SurveyRevision != SurveyRevision || island.SourceSha256 != SourceSha256)
                throw new InvalidDataException("Incompatible island provenance.");
            return settlements[i].Bind(island, this);
        }

        // Uniform draw from every other installed page. Compute the upper half
        // of a 64-by-small-integer product without requiring 128-bit arithmetic.
        public ulong Next(ulong previous, ulong run)
        {
            int skip = Find(previous);
            ulong toss = Rules.Stream(previous, unchecked(run + 99));
            ulong n = (ulong)(ids.Length - 1);
            ulong carry = ((toss & 0xffffffffUL) * n) >> 32;
            int index = (int)((((toss >> 32) * n) + carry) >> 32);
            return ids[index >= skip ? index + 1 : index];
        }

        public sealed class Builder
        {
            readonly ulong first;
            readonly List<ulong> ids = new List<ulong>();
            readonly List<string> hashes = new List<string>();
            readonly List<int> sizes = new List<int>();
            readonly List<byte[]> settlements = new List<byte[]>();
            uint revision;
            string source;

            public Builder(ulong first) => this.first = first;

            public IArchivedSurvey Add(byte[] bytes, ulong seed, ISettlement settlement)
            {
                if (ids.Count == MaxPages || (ids.Count > 0 && ids[ids.Count - 1] >= seed))
                    throw new InvalidDataException("Invalid catalogue order or size.");
                var island = (IArchivedSurvey)IslandArchive.Read(bytes, seed);
                if (settlement == null || settlement.Seed != seed)
                    throw new InvalidDataException("Wrong settlement identity.");
                byte[] record = SettlementRecord.Encode(settlement);
                using var reader = new BinaryReader(new MemoryStream(record, false));
                var occupied = new SettlementRecord(reader).Bind(island);
                if (ids.Count == 0)
                {
                    revision = island.SurveyRevision;
                    source = island.SourceSha256;
                }
                else if (island.SurveyRevision != revision || island.SourceSha256 != source)
                    throw new InvalidDataException("Mixed survey sources in one catalogue.");
                ids.Add(seed);
                hashes.Add(Digest(bytes));
                sizes.Add(bytes.Length);
                settlements.Add(record);
                return occupied;
            }

            public byte[] Write()
            {
                if (!ids.Contains(first) || ids.Count < 2 ||
                    (ids.Count == 2 && !ids.Contains(Rules.Successor(first))))
                    throw new InvalidDataException("Incomplete catalogue.");
                return Encode(Tag, Limit, w =>
                {
                    w.Write(first);
                    w.Write(revision);
                    PutHash(w, source);
                    w.Write(ids.Count);
                    for (int i = 0; i < ids.Count; ++i)
                    {
                        w.Write(ids[i]); w.Write(sizes[i]); PutHash(w, hashes[i]);
                    }
                    foreach (byte[] record in settlements) w.Write(record);
                });
            }
        }
    }
}
