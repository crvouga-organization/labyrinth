using System;
using System.IO;

namespace Labyrinth.Migration.Checkpoints
{
    // Pin the complete opaque file in the external inventory. An authority
    // contains private identities and may include claims beyond the payload.
    // This copy must be recoverable even if no chart or converter is available.
    public sealed record OriginalReceipt(int Bytes, string Sha256);

    public static partial class CheckpointConverter
    {
        internal const string OriginalFile = "original.save";

        public static void Preserve(string privateRoot, ReadOnlyMemory<byte> file, OriginalReceipt expected) =>
            Preserve(privateRoot, file, expected, null);

        internal static void Preserve(string privateRoot, ReadOnlyMemory<byte> file, OriginalReceipt expected,
                                      Action<bool> atRename)
        {
            if (OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
            CheckOriginalPin(expected);
            if (file.Length != expected.Bytes) throw new InvalidDataException("Unexpected original size.");
            var copy = file.ToArray();
            VerifyOriginal(copy, expected);
            string root = PrivateRoot(privateRoot);
            using var writer = Fence(root);
            string ready = Path.Combine(root, OriginalFile);
            if (File.Exists(ready))
            {
                Recover(root, expected);
                Sync(root);
                return;
            }
            if (Directory.Exists(ready) || new FileInfo(ready).LinkTarget != null)
                throw new InvalidDataException("Occupied original destination.");

            string stage = ".original-" + Guid.NewGuid().ToString("N");
            string pending = Path.Combine(root, stage);
            try
            {
                Write(root, stage, copy);
                VerifyOriginal(ReadFile(root, stage, expected.Bytes), expected);
                atRename?.Invoke(false);
                File.Move(pending, ready, overwrite: false);
                atRename?.Invoke(true);
                Sync(root);
            }
            finally
            {
                if (File.Exists(pending)) File.Delete(pending);
            }
        }

        public static byte[] Recover(string privateRoot, OriginalReceipt expected)
        {
            CheckOriginalPin(expected);
            byte[] bytes = ReadFile(PrivateRoot(privateRoot), OriginalFile, expected.Bytes);
            VerifyOriginal(bytes, expected);
            return bytes;
        }

        static void CheckOriginalPin(OriginalReceipt expected)
        {
            if (expected == null || expected.Bytes <= 0 || expected.Bytes > LocalLimit || !Hex(expected.Sha256, 64))
                throw new InvalidDataException("Invalid original receipt.");
        }

        static void VerifyOriginal(byte[] bytes, OriginalReceipt expected)
        {
            if (Digest(bytes) != expected.Sha256) throw new InvalidDataException("Changed original file.");
        }
    }
}
