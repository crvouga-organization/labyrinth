using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Labyrinth.Contracts;

namespace Labyrinth.Persistence
{
    internal static class ArchiveFormat
    {
        const int HashLength = 32;

        internal static string Digest(byte[] bytes)
        {
            using var sha = SHA256.Create();
            return Hex(sha.ComputeHash(bytes));
        }

        static string Hex(byte[] bytes) => BitConverter.ToString(bytes).Replace("-", "").ToLowerInvariant();

        internal static void PutHash(BinaryWriter writer, string hash)
        {
            if (hash == null || hash.Length != 64) throw new InvalidDataException("Invalid survey hash.");
            int Digit(char c) => c >= '0' && c <= '9' ? c - '0' :
                c >= 'a' && c <= 'f' ? c - 'a' + 10 : throw new InvalidDataException("Invalid hash digit.");
            for (int i = 0; i < hash.Length; i += 2)
                writer.Write((byte)(Digit(hash[i]) * 16 + Digit(hash[i + 1])));
        }

        internal static string GetHash(BinaryReader reader) => Hex(Exact(reader, HashLength));

        internal static byte[] Encode(string tag, int limit, Action<BinaryWriter> write)
        {
            using var stream = new MemoryStream();
            using var writer = new BinaryWriter(stream);
            writer.Write(Encoding.ASCII.GetBytes(tag));
            write(writer);
            if (stream.Length + HashLength > limit) throw new InvalidDataException("Archive exceeds its limit.");
            using var sha = SHA256.Create();
            writer.Write(sha.ComputeHash(stream.GetBuffer(), 0, (int)stream.Length));
            return stream.ToArray();
        }

        internal static T Decode<T>(byte[] bytes, string tag, int limit, Func<BinaryReader, T> read)
        {
            if (bytes == null || bytes.Length < tag.Length + HashLength || bytes.Length > limit)
                throw new InvalidDataException("Unexpected archive length.");
            int count = bytes.Length - HashLength;
            using var sha = SHA256.Create();
            byte[] hash = sha.ComputeHash(bytes, 0, count);
            for (int i = 0; i < hash.Length; ++i)
                if (bytes[count + i] != hash[i]) throw new InvalidDataException("Damaged archive.");
            using var stream = new MemoryStream(bytes, 0, count, false);
            using var reader = new BinaryReader(stream);
            foreach (char c in tag)
                if (reader.ReadByte() != (byte)c) throw new InvalidDataException("Unsupported archive revision.");
            try
            {
                T result = read(reader);
                if (stream.Position != count) throw new InvalidDataException("Trailing archive data.");
                return result;
            }
            catch (Exception ex) when (ex is EndOfStreamException || ex is ArgumentException || ex is OverflowException)
            {
                throw new InvalidDataException("Malformed archive.", ex);
            }
        }

        internal static byte[] Exact(BinaryReader reader, int count)
        {
            byte[] result = reader.ReadBytes(count);
            if (result.Length != count) throw new EndOfStreamException();
            return result;
        }

        internal static bool Flag(BinaryReader input)
        {
            byte value = input.ReadByte();
            if (value > 1) throw new InvalidDataException("Invalid archive flag.");
            return value == 1;
        }

        internal static int Count(int n, int min, int max)
        {
            if (n < min || n > max) throw new InvalidDataException("Invalid archive count.");
            return n;
        }

        internal static void Place(BinaryWriter writer, Point q)
        {
            writer.Write(q.X);
            writer.Write(q.Z);
        }

        internal static Point Place(BinaryReader reader)
        {
            Point p = new Point(reader.ReadSingle(), reader.ReadSingle());
            if (!(MathF.Abs(p.X) <= 4096 && MathF.Abs(p.Z) <= 4096))
                throw new InvalidDataException("Point outside the survey.");
            return p;
        }
    }
}
