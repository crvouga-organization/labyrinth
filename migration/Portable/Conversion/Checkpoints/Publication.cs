using System;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text.Json;
using System.Text.Json.Serialization;
using Labyrinth.Contracts;

namespace Labyrinth.Migration.Checkpoints
{
    public sealed record Receipt(int Schema, uint SourceVersion, ulong Draw, ulong Seed, uint Run,
        string SavedSignature, string ChartSha256, int SourceBytes, string SourceSha256,
        int TransferBytes, string TransferSha256);

    public static partial class CheckpointConverter
    {
        public const string Published = "checkpoint-v1";
        public const string StateFile = "expedition.json", ReceiptFile = "receipt.json";

        private sealed class Unsigned : JsonConverter<ulong>
        {
            public override ulong Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
                => Rules.ParseSeed(reader.GetString());
            public override void Write(Utf8JsonWriter writer, ulong value, JsonSerializerOptions options)
                => writer.WriteStringValue(value.ToString(CultureInfo.InvariantCulture));
        }

        private static readonly JsonSerializerOptions Format = new JsonSerializerOptions {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            RespectRequiredConstructorParameters = true,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
            Converters = { new Unsigned(), new JsonStringEnumConverter(allowIntegerValues: false) }
        };

        // Bound the JSON expansion while serializing, including unusually
        // large layouts whose decimal projection exceeds the binary input.
        private sealed class TransferBuffer : MemoryStream
        {
            private void Reserve(int count)
            {
                if (count > Rules.SaveLimit - Position)
                    throw new InvalidDataException("Transfer exceeds the staging budget.");
            }
            public override void Write(byte[] buffer, int offset, int count)
            {
                Reserve(count);
                base.Write(buffer, offset, count);
            }
            public override void Write(ReadOnlySpan<byte> buffer)
            {
                Reserve(buffer.Length);
                base.Write(buffer);
            }
        }

        internal static byte[] Encode(CheckpointTransfer state)
        {
            using var buffer = new TransferBuffer();
            JsonSerializer.Serialize(buffer, state, Format);
            return buffer.ToArray();
        }

        // Provide the trusted input digest from the inventory and a dedicated
        // private root for ONE fenced room/profile generation. The callback
        // checks external invariants (e.g. ValidateClaimRuns(state.Run)).
        // It may fail and must be side-effect free, including on retries.
        public static Receipt Stage(ReadOnlyMemory<byte> checkpoint, string expectedSourceSha256,
            Func<ulong, CheckpointChart> chart, string privateRoot, Action<CheckpointTransfer> validate,
            int byteLimit = Rules.SaveLimit) =>
            Publish(checkpoint, expectedSourceSha256, chart, privateRoot, validate, byteLimit, null);

        internal static Receipt Publish(ReadOnlyMemory<byte> checkpoint, string expectedSourceSha256,
            Func<ulong, CheckpointChart> chart, string privateRoot, Action<CheckpointTransfer> validate,
            int byteLimit, Action<bool> atRename)
        {
            if (OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
            ArgumentNullException.ThrowIfNull(validate);
            ArgumentNullException.ThrowIfNull(expectedSourceSha256);
            var result = Decode(checkpoint, chart, byteLimit, expectedSourceSha256);
            var state = result.Transfer;
            byte[] data = Encode(state);
            var receipt = new Receipt(Schema, result.SourceVersion, result.Draw, state.Seed, state.Run,
                result.SavedSignature, state.ChartSha256, checkpoint.Length, result.SourceSha256, data.Length, Digest(data));
            // Test the actual destination projection, not just in-memory inputs.
            // A validator cannot rewrite the data we commit.
            validate(Projection(data, receipt));
            byte[] record = JsonSerializer.SerializeToUtf8Bytes(receipt, Format);
            string root = PrivateRoot(privateRoot);
            string ready = Path.Combine(root, Published);
            using var writer = Fence(root);
            if (Directory.Exists(ready))
            {
                VerifyDirectory(ready, receipt, record);
                Sync(root);
                return receipt;
            }
            if (File.Exists(ready) || new DirectoryInfo(ready).LinkTarget != null)
                throw new InvalidDataException("Occupied checkpoint destination.");

            string stage = Path.Combine(root, ".partial-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(stage, OwnerDirectory);
            try
            {
                Write(stage, StateFile, data);
                Write(stage, ReceiptFile, record);
                VerifyDirectory(stage, receipt, record);
                Sync(stage);
                atRename?.Invoke(false);
                Directory.Move(stage, ready);
                atRename?.Invoke(true);
                Sync(root);
                return receipt;
            }
            finally
            {
                // A process killed here leaves an unpublished random name.
                // Never resume, overwrite, or recursively delete another stage.
                if (Directory.Exists(stage))
                {
                    File.Delete(Path.Combine(stage, StateFile));
                    File.Delete(Path.Combine(stage, ReceiptFile));
                    Directory.Delete(stage);
                }
            }
        }

        // The recipient pins the returned receipt outside the staging area.
        // Do not take the expected digests from an untrusted receipt on disk.
        public static CheckpointTransfer Reopen(string privateRoot, Receipt expected)
        {
            ArgumentNullException.ThrowIfNull(expected);
            if (expected.Schema != Schema || expected.TransferBytes <= 0 || expected.TransferBytes > Rules.SaveLimit ||
                expected.SourceBytes <= 0 || expected.SourceBytes > LocalLimit ||
                !Hex(expected.SourceSha256, 64) || !Hex(expected.TransferSha256, 64) ||
                !Hex(expected.ChartSha256, 64) || expected.SavedSignature != null && !Hex(expected.SavedSignature, 176))
                throw new InvalidDataException("Invalid transfer receipt.");
            return VerifyDirectory(Path.Combine(PrivateRoot(privateRoot), Published), expected,
                JsonSerializer.SerializeToUtf8Bytes(expected, Format));
        }

        private static CheckpointTransfer Projection(byte[] bytes, Receipt receipt)
        {
            if (Digest(bytes) != receipt.TransferSha256) throw new InvalidDataException("Damaged expedition.");
            var state = JsonSerializer.Deserialize<CheckpointTransfer>(bytes, Format);
            if (state == null || state.Schema != Schema || state.Seed != receipt.Seed || state.Run != receipt.Run ||
                state.ChartSha256 != receipt.ChartSha256 ||
                !bytes.AsSpan().SequenceEqual(Encode(state)))
                throw new InvalidDataException("Invalid transfer projection.");
            return state;
        }

        private static CheckpointTransfer VerifyDirectory(string dir, Receipt expected, byte[] receipt)
        {
            PrivateRoot(dir);
            foreach (string path in Directory.EnumerateFileSystemEntries(dir))
                if (Path.GetFileName(path) is not (ReceiptFile or StateFile))
                    throw new InvalidDataException("Unexpected checkpoint content.");
            if (!ReadFile(dir, ReceiptFile, receipt.Length).AsSpan().SequenceEqual(receipt))
                throw new InvalidDataException("Conflicting checkpoint receipt.");
            return Projection(ReadFile(dir, StateFile, expected.TransferBytes), expected);
        }

        private const UnixFileMode OwnerFile = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        private const UnixFileMode OwnerDirectory = OwnerFile | UnixFileMode.UserExecute;

        private static string PrivateRoot(string directory)
        {
            if (!OperatingSystem.IsLinux() && !OperatingSystem.IsMacOS())
                throw new PlatformNotSupportedException("Private checkpoint staging requires Linux or macOS.");
            var root = new DirectoryInfo(directory);
            if (!root.Exists || root.LinkTarget != null || root.UnixFileMode != OwnerDirectory)
                throw new InvalidDataException("Expected a private staging directory (0700).");
            return root.FullName;
        }

        [UnsupportedOSPlatform("windows")]
        private static FileStream Fence(string root)
        {
            string path = Path.Combine(root, ".checkpoint-writer");
            var info = new FileInfo(path);
            if (info.LinkTarget != null || (info.Exists && (info.UnixFileMode != OwnerFile || info.Length != 0)))
                throw new InvalidDataException("Unexpected writer fence.");
            return new FileStream(path, new FileStreamOptions {
                Mode = FileMode.OpenOrCreate, Access = FileAccess.Write, Share = FileShare.None,
                UnixCreateMode = OwnerFile
            });
        }

        [UnsupportedOSPlatform("windows")]
        private static void Write(string dir, string name, byte[] data)
        {
            using var stream = new FileStream(Path.Combine(dir, name), new FileStreamOptions {
                Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None,
                UnixCreateMode = OwnerFile
            });
            stream.Write(data);
            stream.Flush(flushToDisk: true);
        }

        private static byte[] ReadFile(string dir, string name, int length)
        {
            var file = new FileInfo(Path.Combine(dir, name));
            if (!file.Exists || file.LinkTarget != null || file.UnixFileMode != OwnerFile || file.Length != length)
                throw new InvalidDataException("Missing or unexpected staging file.");
            using var stream = file.OpenRead();
            var bytes = new byte[length];
            stream.ReadExactly(bytes);
            if (stream.ReadByte() != -1) throw new InvalidDataException("Trailing staging bytes.");
            return bytes;
        }

        // Flush the containing directory as well as both files so a crash
        // cannot leave a successful receipt pointing at an uncommitted name.
        [DllImport("libc", EntryPoint = "open", SetLastError = true)]
        private static extern int OpenDirectory(string path, int flags);
        [DllImport("libc", EntryPoint = "fsync", SetLastError = true)]
        private static extern int FlushDirectory(int fd);
        [DllImport("libc", EntryPoint = "close")]
        private static extern int CloseDirectory(int fd);
        private static void Sync(string path)
        {
            int fd = OpenDirectory(path, 0);
            if (fd < 0) throw new IOException("Cannot open staging directory for sync.");
            try
            {
                if (FlushDirectory(fd) != 0) throw new IOException("Cannot flush staging directory.");
            }
            finally { CloseDirectory(fd); }
        }
    }
}
