using System;
using System.IO;
using System.Text.Json;
using Labyrinth.Contracts;
using Labyrinth.Migration.Checkpoints;

namespace Labyrinth.Migration.Import
{
    public sealed partial class CheckpointImport
    {
        // Caller owns the original bytes and a private directory per source
        // generation. Never change the active generation, seats or accounts.
        public CurrentReceipt Stage(ReadOnlyMemory<byte> source, string originalSha256,
            Func<ulong, CheckpointChart> lookup, string privateRoot, Action<CheckpointTransfer> validate,
            int byteLimit = Rules.SaveLimit, AwardLedger awards = null) =>
            Publish(source, originalSha256, lookup, privateRoot, validate, byteLimit, null, awards);

        internal CurrentReceipt Publish(ReadOnlyMemory<byte> source, string originalSha256,
            Func<ulong, CheckpointChart> lookup, string privateRoot, Action<CheckpointTransfer> validate,
            int byteLimit, Action<bool> atRename, AwardLedger awards = null)
        {
            var receipt = CheckpointConverter.Stage(source, originalSha256, lookup, privateRoot, validate, byteLimit);
            var checkpoint = Compile(CheckpointConverter.Reopen(privateRoot, receipt), lookup, originalSha256, awards);
            var result = CheckpointConverter.PublishCurrent(privateRoot, receipt, RoomSha256, checkpoint, atRename);
            Read(privateRoot, result);
            return result;
        }

        public byte[] Read(string privateRoot, CurrentReceipt expected)
        {
            Require(expected != null && expected.RoomSha256 == RoomSha256, "changed destination chart");
            var state = CheckpointConverter.Reopen(privateRoot, expected.Source);
            Require(state.ChartSha256 == chart, "changed source chart");
            byte[] bytes = CheckpointConverter.ReadCurrent(privateRoot, expected);
            using var game = Open(bytes);
            Require(game.Island.Seed == state.Seed && game.Tick == state.Tick && game.Run == state.Run &&
                    bytes.AsSpan().SequenceEqual(game.Checkpoint()), "mismatched expedition");
            return bytes;
        }
    }
}

namespace Labyrinth.Migration.Checkpoints
{
    // Keep the caller's receipt in a trusted inventory separate from the
    // staged files. Reopen binds the source, exact target and result.
    public sealed record CurrentReceipt(Receipt Source, string RoomSha256, int Bytes, string Sha256);

    public static partial class CheckpointConverter
    {
        public const string CurrentDirectory = "current";
        const string GameFile = "expedition.save";

        internal static Conversion DecodeVerified(ReadOnlyMemory<byte> checkpoint, string expectedSha256,
            Func<ulong, CheckpointChart> lookup, int byteLimit)
        {
            if (!Hex(expectedSha256, 64)) throw new InvalidDataException("Invalid source digest.");
            return Decode(checkpoint, lookup, byteLimit, expectedSha256);
        }

        internal static CurrentReceipt PublishCurrent(string privateRoot, Receipt source, string roomSha256,
                                                     byte[] checkpoint, Action<bool> atRename)
        {
            if (OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
            string root = PrivateRoot(privateRoot);
            string ready = Path.Combine(root, CurrentDirectory);
            var receipt = new CurrentReceipt(source, roomSha256, checkpoint.Length, Digest(checkpoint));
            using var writer = Fence(root);
            Reopen(root, source);
            if (Directory.Exists(ready))
            {
                VerifyCurrent(ready, receipt);
                Sync(root);
                return receipt;
            }
            if (File.Exists(ready) || new DirectoryInfo(ready).LinkTarget != null)
                throw new InvalidDataException("Occupied expedition destination.");
            string stage = Path.Combine(root, ".current-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(stage, OwnerDirectory);
            try
            {
                Write(stage, GameFile, checkpoint);
                Write(stage, ReceiptFile, JsonSerializer.SerializeToUtf8Bytes(receipt, Format));
                VerifyCurrent(stage, receipt);
                Sync(stage);
                atRename?.Invoke(false);
                Directory.Move(stage, ready);
                atRename?.Invoke(true);
                Sync(root);
                return receipt;
            }
            finally
            {
                if (Directory.Exists(stage))
                {
                    File.Delete(Path.Combine(stage, GameFile));
                    File.Delete(Path.Combine(stage, ReceiptFile));
                    Directory.Delete(stage);
                }
            }
        }

        internal static byte[] ReadCurrent(string privateRoot, CurrentReceipt expected) =>
            VerifyCurrent(Path.Combine(PrivateRoot(privateRoot), CurrentDirectory), expected);

        static byte[] VerifyCurrent(string directory, CurrentReceipt expected)
        {
            PrivateRoot(directory);
            if (expected.Bytes <= 0 || expected.Bytes > Rules.SaveLimit || !Hex(expected.Sha256, 64))
                throw new InvalidDataException("Invalid checkpoint size or digest.");
            foreach (string path in Directory.EnumerateFileSystemEntries(directory))
                if (Path.GetFileName(path) is not (ReceiptFile or GameFile))
                    throw new InvalidDataException("Unexpected expedition content.");
            var record = JsonSerializer.SerializeToUtf8Bytes(expected, Format);
            if (!ReadFile(directory, ReceiptFile, record.Length).AsSpan().SequenceEqual(record))
                throw new InvalidDataException("Conflicting expedition receipt.");
            var bytes = ReadFile(directory, GameFile, expected.Bytes);
            if (Digest(bytes) != expected.Sha256) throw new InvalidDataException("Damaged expedition.");
            return bytes;
        }
    }
}
