using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Labyrinth.Contracts;

namespace Labyrinth.Player
{
    // The bootstrap owns verification and activation. The player reports only
    // independently observed facts, and never installs or switches builds.
    internal static class Activation
    {
        static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
        const int Limit = 8192;

        public static string Read(Stream input)
        {
            byte[] header = ReadExact(input, 4);
            int size = header[0] | (header[1] << 8) | (header[2] << 16) | (header[3] << 24);
            if (size < 1 || size > Limit) throw new InvalidDataException();
            return Utf8.GetString(ReadExact(input, size));
        }

        static byte[] ReadExact(Stream input, int size)
        {
            var bytes = new byte[size];
            for (int i = 0; i < size;)
            {
                int n = input.Read(bytes, i, size - i);
                if (n == 0) throw new EndOfStreamException();
                i += n;
            }
            return bytes;
        }

        public static void Write(Stream output, string message)
        {
            byte[] body = Utf8.GetBytes(message);
            if (body.Length < 1 || body.Length > Limit) throw new InvalidDataException();
            output.WriteByte((byte)(body.Length & 255));
            output.WriteByte((byte)(body.Length >> 8));
            output.WriteByte(0);
            output.WriteByte(0);
            output.Write(body, 0, body.Length);
            output.Flush();
        }

        public static bool Hex(string value, int count)
        {
            if (value == null || value.Length != count) return false;
            foreach (char c in value) if (!(c >= 'a' && c <= 'f' || c >= '0' && c <= '9')) return false;
            return true;
        }

        public static bool Matches(PlayBuild actual, PlayBuild expected) =>
            actual.Id > 0 && actual.Id == expected.Id &&
            actual.Revision == expected.Revision && Hex(actual.Revision, 40) &&
            actual.Content == expected.Content && Hex(actual.Content, 64) &&
            actual.Protocol == expected.Protocol && actual.Protocol == Rules.Protocol &&
            actual.Generator == expected.Generator && actual.Generator == Rules.Generator &&
            actual.Schema == expected.Schema && actual.Schema == Rules.Schema;

        // Hash the cloned profile while the original is still untouched. Directory
        // enumeration order is not stable, and the bootstrap sorts slash paths.
        public static string Progress(string root)
        {
            var files = new List<string>();
            void Collect(string directory)
            {
                if ((File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidDataException();
                foreach (string child in Directory.EnumerateDirectories(directory)) Collect(child);
                foreach (string file in Directory.EnumerateFiles(directory))
                {
                    if ((File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0)
                        throw new InvalidDataException();
                    files.Add(Path.GetRelativePath(root, file).Replace(Path.DirectorySeparatorChar, '/'));
                }
            }
            Collect(root);
            files.Sort(StringComparer.Ordinal);
            using var digest = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            using var hash = SHA256.Create();
            foreach (var name in files)
            {
                digest.AppendData(Utf8.GetBytes(name + "\0"));
                using var input = File.OpenRead(Path.Combine(root, name));
                digest.AppendData(hash.ComputeHash(input));
            }
            return BitConverter.ToString(digest.GetHashAndReset()).Replace("-", "").ToLowerInvariant();
        }
    }
}
