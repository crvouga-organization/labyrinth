using System;
using System.Buffers.Binary;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Labyrinth.Contracts;

namespace Labyrinth.Checks
{

// This reader belongs to the one-way import tool. It never ships in a player.
internal static class Banks
{
    internal static byte[] Read(string name, string tag)
    {
        string path = Path.Combine("content", "current", name);
        using var receipt = JsonDocument.Parse(File.ReadAllBytes(path + ".json"));
        var root = receipt.RootElement;
        long size = new FileInfo(path + ".pack").Length;
        if (size <= 40 || size > 128 << 20 || size != root.GetProperty("bytes").GetInt64()
            || root.GetProperty("domain").GetString() != name
            || root.GetProperty("format").GetString() != tag)
            throw new InvalidDataException($"Unexpected receipt for {name}.");
        byte[] raw = File.ReadAllBytes(path + ".pack");
        if (Convert.ToHexStringLower(SHA256.HashData(raw)) != root.GetProperty("sha256").GetString()
            || raw.Length != size || !raw.AsSpan(0, 8).SequenceEqual(Encoding.ASCII.GetBytes(tag)))
            throw new InvalidDataException($"Damaged {name} bank.");
        return raw;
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
