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

        internal static bool ProfileId(string id) =>
            Guid.TryParseExact(id, "D", out var profile) && profile != Guid.Empty && profile.ToString("D") == id;

        // A rollback selects a different set of solo profiles. A remote seat
        // belongs to its room, so each installed build must see the latest ticket.
        internal static string HostedRoot(string data, string lease)
        {
            string root = Path.GetDirectoryName(lease);
            string generation = Path.GetFileName(data);
            if (string.IsNullOrEmpty(root) || Path.GetFileName(lease) != "player.lock" ||
                Path.GetDirectoryName(data) != Path.Combine(root, "profiles") ||
                !Guid.TryParseExact(generation, "N", out var id) || id == Guid.Empty || generation != id.ToString("N"))
                throw new InvalidDataException();
            Check(root, true);
            string path = Path.Combine(root, "private");
            Directory.CreateDirectory(path);
            Check(path, true);
            return path;
        }

        static void Check(string path, bool directory)
        {
            const FileAttributes type = FileAttributes.Directory | FileAttributes.Device | FileAttributes.ReparsePoint;
            if (!(directory ? Directory.Exists(path) : File.Exists(path)) ||
                (File.GetAttributes(path) & type) != (directory ? FileAttributes.Directory : 0))
                throw new InvalidDataException();
        }

        internal static void CheckSave(string root, string id)
        {
            if (!ProfileId(id)) throw new InvalidDataException();
            string slot = Path.Combine(root, id);
            Check(slot, true);
            string checkpoint = Path.Combine(slot, "room.save");
            Check(checkpoint, false);
            if (new FileInfo(checkpoint).Length <= 0) throw new InvalidDataException();
        }

        // Only the bootstrap can declare an empty installation. A missing
        // checkpoint in an existing one must fail, never start a replacement.
        internal static bool Fresh(string root, string id)
        {
            if (!ProfileId(id)) throw new InvalidDataException();
            Check(root, true);
            string slot = Path.Combine(root, id);
            Check(slot, true);
            string marker = Path.Combine(slot, "fresh");
            bool fresh = false;
            int entries = 0;
            foreach (string path in Directory.EnumerateFileSystemEntries(slot))
            {
                ++entries;
                if (path == marker) fresh = true;
            }
            if (!fresh)
            {
                CheckSave(root, id);
                return false;
            }
            if (entries != 1) throw new InvalidDataException();
            foreach (string path in Directory.EnumerateDirectories(root))
                if (path != slot && Guid.TryParse(Path.GetFileName(path), out _)) throw new InvalidDataException();
            Check(marker, false);
            if (new FileInfo(marker).Length != id.Length) throw new InvalidDataException();
            using var file = File.OpenRead(marker);
            foreach (char c in id) if (file.ReadByte() != c) throw new InvalidDataException();
            if (file.ReadByte() != -1) throw new InvalidDataException();
            return true;
        }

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
