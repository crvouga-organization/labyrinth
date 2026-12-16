using System;
using System.Buffers;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Labyrinth.Persistence;

namespace Labyrinth.Catalogue
{
    // Only current-format data enters this project. No simulation, conversion
    // utilities, game process, Editor or network resolution is needed.
    internal static partial class Program
    {
        const string IndexName = "islands.index";
        static readonly string Root = Path.GetFullPath("migration/catalogue");

        static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidDataException(message);
        }

        static string Digest(byte[] data) => Convert.ToHexStringLower(SHA256.HashData(data));

        static string Pin(string value)
        {
            Require(value.Length == 64 && value.All(c => c >= '0' && c <= '9' || c >= 'a' && c <= 'f'),
                    "Expected a lowercase SHA-256 identity.");
            return value;
        }

        static string TrustedId()
        {
            byte[] content = Read(Path.Combine(Root, "islands.sha256"), 65);
            Require(content.Length == 65 && content[64] == 10, "Unexpected pin length.");
            return Pin(Encoding.ASCII.GetString(content, 0, 64));
        }

        static byte[] Read(string path, int limit)
        {
            Require((File.GetAttributes(path) & (FileAttributes.ReparsePoint | FileAttributes.Directory)) == 0,
                $"Expected an ordinary file at {path}.");
            using var file = File.OpenRead(path);
            Require(file.Length > 0 && file.Length <= limit, $"Unexpected length at {path}.");
            var result = new byte[(int)file.Length];
            file.ReadExactly(result);
            Require(file.ReadByte() == -1, $"Changing file at {path}.");
            return result;
        }

        static byte[] Compress(byte[] bytes)
        {
            byte[] buffer = new byte[BrotliEncoder.GetMaxCompressedLength(bytes.Length)];
            Require(BrotliEncoder.TryCompress(bytes, buffer, out int size, quality: 5, window: 22),
                "Unable to encode island.");
            return buffer[..size];
        }

        static byte[] Expand(byte[] packed, int length)
        {
            Require(length > 0 && length <= IslandArchive.PageLimit, "Invalid page length.");
            var raw = new byte[length];
            using var decoder = new BrotliDecoder();
            OperationStatus result = decoder.Decompress(packed, raw, out int used, out int written);
            Require(result == OperationStatus.Done && used == packed.Length && written == raw.Length,
                "Truncated, trailing or oversized compressed island.");
            return raw;
        }

        static void WriteNew(string path, byte[] bytes)
        {
            using var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            output.Write(bytes);
            output.Flush(true);
        }

        // A complete directory is the unit of publication. Never reuse, remove or
        // overwrite an existing destination, including after an interrupted build.
        static void Publish(string destination, Action<string> populate)
        {
            Require(Path.IsPathFullyQualified(destination), "Use an absolute destination.");
            Require(!Directory.Exists(destination) && !File.Exists(destination),
                $"Refusing to replace {destination}.");
            string parent = Path.GetDirectoryName(destination);
            Directory.CreateDirectory(parent);
            Require((File.GetAttributes(parent) & FileAttributes.ReparsePoint) == 0,
                "Staging parent must be a real directory.");
            string pending = Path.Combine(parent, ".pending-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(pending);
            try
            {
                populate(pending);
                Directory.Move(pending, destination);
            }
            finally
            {
                if (Directory.Exists(pending)) Directory.Delete(pending, true);
            }
        }

        enum Job { Pack, Stage, Check }

        static void Process(Job job, string source, string id, string target)
        {
            bool packing = job == Job.Pack;
            Require((File.GetAttributes(source) & FileAttributes.ReparsePoint) == 0, "Unexpected dataset link.");
            byte[] header = Read(Path.Combine(source, IndexName), IslandIndex.Limit);
            Require(Digest(header) == id, "Index differs from the trusted identity.");
            IslandIndex index = IslandIndex.Read(header);
            Require(index.Seeds.Count == 38, "This build requires the complete 38-island collection.");
            long total = 0, compressed = 0;
            foreach (ulong seed in index.Seeds)
            {
                string page = seed.ToString(CultureInfo.InvariantCulture) + ".island";
                int expected = index.PageSize(seed);
                byte[] raw, packed;
                if (packing)
                {
                    raw = Read(Path.Combine(source, page), expected);
                    var island = index.Mount(raw, seed);
                    Require(IslandArchive.Write(island).AsSpan().SequenceEqual(raw),
                        $"Noncanonical page {seed}.");
                    packed = Compress(raw);
                    Require(Expand(packed, expected).AsSpan().SequenceEqual(raw), $"Compression changed island {seed}.");
                }
                else
                {
                    packed = Read(Path.Combine(source, page + ".br"), BrotliEncoder.GetMaxCompressedLength(expected));
                    raw = Expand(packed, expected);
                    index.Mount(raw, seed);
                }
                if (job != Job.Check)
                {
                    string name = Path.Combine(target, packing ? page + ".br" : page);
                    byte[] bytes = packing ? packed : raw;
                    WriteNew(name, bytes);
                    Require(Read(name, bytes.Length).AsSpan().SequenceEqual(bytes), $"Failed write at {name}.");
                }
                total += raw.Length;
                compressed += packed.Length;
            }
            if (job != Job.Check)
            {
                string name = Path.Combine(target, IndexName);
                WriteNew(name, header);
                Require(Digest(Read(name, IslandIndex.Limit)) == id, "Failed index write.");
            }
            Console.WriteLine($"{id} verified {index.Seeds.Count} islands, {total} expanded bytes, " +
                              $"{compressed} Brotli bytes, {header.Length} index bytes.");
        }

        static void Stage(string source, string id, string streamingAssets)
        {
            Require(Path.IsPathFullyQualified(streamingAssets), "Use an absolute StreamingAssets path.");
            Require(!Directory.Exists(streamingAssets) || !Directory.EnumerateFileSystemEntries(streamingAssets).Any(),
                "StreamingAssets must be empty.");
            Publish(Path.Combine(streamingAssets, "Labyrinth"), pending => Process(Job.Stage, source, id, pending));
        }

        static int Main(string[] args)
        {
            try
            {
                if (args.Length == 3 && args[0] == "pack")
                {
                    string source = Path.TrimEndingDirectorySeparator(args[1]);
                    Require(Path.IsPathFullyQualified(source), "Use an absolute source directory.");
                    string id = Pin(Path.GetFileName(source));
                    Publish(Path.Combine(args[2], id), pending => Process(Job.Pack, source, id, pending));
                    return 0;
                }
                string trusted = TrustedId();
                string data = Path.GetFullPath(Path.Combine("content", "islands", trusted));
                if (args.Length == 2 && args[0] == "stage") Stage(data, trusted, args[1]);
                else if (args.Length == 1 && args[0] == "verify") Process(Job.Check, data, trusted, null);
                else if (args.Length == 1 && args[0] == "test") Test(data, trusted);
                else throw new ArgumentException("Expected verify, test, stage <StreamingAssets> or pack <survey> <data>.");
                return 0;
            }
            catch (Exception error)
            {
                Console.Error.WriteLine(error.Message);
                return 1;
            }
        }
    }
}
