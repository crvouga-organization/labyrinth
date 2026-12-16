using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Labyrinth.Contracts;

namespace Labyrinth.Checks
{
    // The one-way importer owns every old-format dependency. A dynamic pair must
    // already have passed the release's validator and be bound to its trusted hash.
    internal static class Banks
    {
        internal sealed class Source
        {
            public readonly ulong[] Seeds;
            public readonly byte[] Inlet, Town, Commerce, Grove, Husbandry, Valley, Biome, Basin, Tracks, Haven;
            public readonly byte[] Millrace, Lanes;
            public readonly string Digest;
            public readonly ulong First;

            static byte[] Read(string name, string tag)
            {
                string path = Path.Combine("content", "current", name);
                using var receipt = JsonDocument.Parse(File.ReadAllBytes(path + ".json"));
                var root = receipt.RootElement;
                long size = new FileInfo(path + ".pack").Length;
                if (size <= 40 || size > 128 << 20 || size != root.GetProperty("bytes").GetInt64()
                    || root.GetProperty("domain").GetString() != name || root.GetProperty("format").GetString() != tag)
                    throw new InvalidDataException($"Unexpected receipt for {name}.");
                byte[] raw = File.ReadAllBytes(path + ".pack");
                if (Convert.ToHexStringLower(SHA256.HashData(raw)) != root.GetProperty("sha256").GetString()
                    || raw.Length != size || !raw.AsSpan(0, 8).SequenceEqual(Encoding.ASCII.GetBytes(tag)))
                    throw new InvalidDataException($"Damaged {name} bank.");
                return raw;
            }

            public static Source Release()
            {
                var release = new Source(Read, 38, null, 0);
                using var doc = JsonDocument.Parse(File.ReadAllBytes("migration/reference/survey-v1.json"));
                var receipt = doc.RootElement;
                using var sites = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                sites.AppendData(SHA256.HashData(release.Millrace));
                sites.AppendData(SHA256.HashData(release.Lanes));
                if (receipt.GetProperty("schema").GetInt32() != 1 ||
                    receipt.GetProperty("base").GetString() != Program.Base ||
                    receipt.GetProperty("source_sha256").GetString() != release.Digest ||
                    receipt.GetProperty("settlement_sources_sha256").GetString() !=
                        Convert.ToHexStringLower(sites.GetHashAndReset()))
                    throw new InvalidDataException("Survey sources differ from the pinned release.");
                return release;
            }

            public static Source Pair(byte[] bytes, ulong requested, string trustedDigest)
            {
                if (bytes.Length < 52 || bytes.Length > Rules.ChartLimit ||
                    Convert.ToHexStringLower(SHA256.HashData(bytes)) != trustedDigest)
                    throw new InvalidDataException("Chart differs from the independently verified source.");
                var reader = new Cursor(bytes.AsSpan(0, bytes.Length - 32));
                if (!reader.Take(8).SequenceEqual(Encoding.ASCII.GetBytes("MILLc101")) ||
                    reader.U32() != 1 || reader.U64() != requested)
                    throw new InvalidDataException("Wrong room chart revision or identity.");
                const string order = "MILLW001 MILLi002 MILLB201 MILLr102 MILLt002 MILLb004 MILLR001 MILLn003 " +
                    "MILLv008 MILLr010 MILLg002 MILLd002 MILLk002 MILLh004 MILLC101 MILLd102 MILLD202 MILLJ101 " +
                    "MILLf002 MILLE003 MILLq005 MILLm002 MILLU001 MILLW101";
                var banks = new Dictionary<string, byte[]>();
                foreach (string tag in order.Split(' '))
                {
                    uint length = reader.U32();
                    if (length <= 40 || length > reader.Remaining) throw new InvalidDataException("Room bank size.");
                    var data = reader.Take((int)length);
                    if (!data[..8].SequenceEqual(Encoding.ASCII.GetBytes(tag)))
                        throw new InvalidDataException("Wrong room bank order.");
                    banks.Add(tag, data.ToArray());
                }
                if (reader.Remaining != 0) throw new InvalidDataException("Trailing room data.");
                return new Source((_, tag) => banks[tag], 2, trustedDigest, requested);
            }

            Source(Func<string, string, byte[]> read, int count, string digest, ulong requested)
            {
                byte[] worlds = read("worlds", "MILLW001");
                var r = new Cursor(worlds);
                if (r.Remaining != count * 8) throw new InvalidDataException("Unexpected catalogue.");
                Seeds = new ulong[count];
                for (int i = 0; i < count; ++i)
                {
                    Seeds[i] = r.U64();
                    if (i > 0 && Seeds[i] <= Seeds[i - 1]) throw new InvalidDataException("Invalid island order.");
                }
                First = count == 2 ? requested : Seeds[0];
                if (count == 2 && (Array.IndexOf(Seeds, requested) < 0 ||
                    Array.IndexOf(Seeds, Rules.Successor(requested)) < 0))
                    throw new InvalidDataException("Incorrect room succession.");
                Inlet = read("inlet", "MILLi002");
                Town = read("town", "MILLt002");
                Commerce = read("commerce", "MILLC101");
                Grove = read("grove", "MILLg002");
                Husbandry = read("husbandry", "MILLh004");
                Valley = read("valley", "MILLv008");
                Biome = read("biome", "MILLB201");
                Basin = read("basin", "MILLb004");
                Tracks = read("tracks", "MILLr010");
                Haven = read("haven", "MILLn003");
                Millrace = read("millrace", "MILLR001");
                Lanes = read("lanes", "MILLd002");
                if (digest == null)
                {
                    using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                    foreach (var bank in new[] { worlds, Inlet, Town, Commerce, Grove, Husbandry, Valley, Biome,
                                                 Basin, Tracks, Haven })
                        hash.AppendData(SHA256.HashData(bank));
                    digest = Convert.ToHexStringLower(hash.GetHashAndReset());
                }
                Digest = digest;
            }
        }

        internal ref struct Cursor
        {
            private ReadOnlySpan<byte> data;
            public Cursor(byte[] bank) => data = bank.AsSpan(8, bank.Length - 40);
            public Cursor(ReadOnlySpan<byte> page) => data = page;
            public int Remaining => data.Length;
            public ReadOnlySpan<byte> Take(int bytes)
            {
                if ((uint)bytes > data.Length) throw new InvalidDataException("Truncated survey.");
                var part = data[..bytes];
                data = data[bytes..];
                return part;
            }
            public byte Byte() => Take(1)[0];
            public ushort U16() => BinaryPrimitives.ReadUInt16LittleEndian(Take(2));
            public short I16() => BinaryPrimitives.ReadInt16LittleEndian(Take(2));
            public uint U32() => BinaryPrimitives.ReadUInt32LittleEndian(Take(4));
            public ulong U64() => BinaryPrimitives.ReadUInt64LittleEndian(Take(8));
            public float F32() => BinaryPrimitives.ReadSingleLittleEndian(Take(4));
            public Point Point() => new Point(F32(), F32());
        }
    }
}
