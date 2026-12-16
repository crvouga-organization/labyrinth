using System.IO.Compression;
using System.Security.Cryptography;
using static Labyrinth.Bootstrap.Wire;

namespace Labyrinth.Bootstrap;

internal sealed record Artifact(VersionKey Key, Guid Directory);
internal readonly record struct Transfer(long Downloaded, long Reused);
internal enum Step
{
    Checking, Downloading, PublishingVersion, Staged, ReplacingBootstrap, BootstrapReady,
    Copying, Starting, Committing, Active
}

internal sealed class Packages(string root, IVerification verifier, Action<Step> report,
    Action<long, long>? progress = null)
{
    private readonly string versions = Path.Combine(root, "versions");
    private readonly string cache = Path.Combine(root, "chunks");

    private string DirectoryOf(Artifact artifact) => Path.Combine(versions, artifact.Directory.ToString("N"));
    internal string App(Artifact artifact) => Path.Combine(DirectoryOf(artifact), "app");

    internal void DiscardInterruptedStages()
    {
        Disk.Check(versions, true);
        const string prefix = ".stage-";
        foreach (string path in Directory.EnumerateDirectories(versions, prefix + "*"))
        {
            if (!Guid.TryParseExact(Path.GetFileName(path)[prefix.Length..], "N", out _)) continue;
            Disk.Check(path, true);
            Directory.Delete(path, true);
        }
    }

    internal Release Installed(Artifact artifact)
    {
        Disk.Check(versions, true);
        string dir = DirectoryOf(artifact);
        Disk.Check(dir, true);
        byte[] proof = Disk.Read(Path.Combine(dir, "channel.json"), Channel.MaxProof);
        var release = Channel.Verify(proof, verifier);
        Require(release.Key == artifact.Key, "Installed proof changed.");
        Validate(App(artifact), release.Package);
        return release;
    }

    private void Validate(string app, Package package)
    {
        if (OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        var names = Disk.Files(app).ToHashSet(StringComparer.Ordinal);
        Require(names.SetEquals(package.Files.Keys), "Missing or unexpected application files.");
        foreach (var (name, entry) in package.Files)
        {
            string path = Path.Combine(app, name);
            using var file = File.OpenRead(path);
            Require(entry.File.Matches(file) &&
                File.GetUnixFileMode(path) == (entry.Executable ? Disk.Runnable : Disk.Private),
                "Application digest or mode mismatch.");
        }
        verifier.VerifyApplication(app, Channel.Native);
    }

    internal (Artifact, Transfer) Stage(IChannel channel, Release release, byte[] proof)
    {
        var package = release.Package;
        DiscardInterruptedStages();
        Disk.Check(cache, true);
        var parts = package.Chunks.Select((hash, i) =>
            new Blob(Math.Min(Channel.Chunk, package.Archive.Bytes - (long)i * Channel.Chunk), hash)).ToArray();
        Disk.Space(root, package.Archive.Bytes + package.Files.Values.Sum(e => e.File.Bytes) +
            parts.Where(p => !Cached(p)).Sum(p => p.Bytes) + proof.Length);
        report(Step.Downloading);
        long transferred = 0;
        for (int i = 0; i < parts.Length; ++i)
        {
            transferred += Fetch(channel, release.Key.Id, i, parts[i], package.Archive.Bytes);
            progress?.Invoke((long)i * Channel.Chunk + parts[i].Bytes, package.Archive.Bytes);
        }

        var artifact = new Artifact(release.Key, Guid.NewGuid());
        string staging = Path.Combine(versions, $".stage-{artifact.Directory:N}");
        Disk.Create(staging);
        try
        {
            string zip = Path.Combine(staging, "archive");
            using (var output = Disk.Write(zip))
                foreach (var part in parts)
                {
                    using var input = File.OpenRead(Path.Combine(cache, part.Sha256));
                    Copy(input, output, part.Bytes);
                }
            string app = Path.Combine(staging, "app");
            Disk.Create(app);
            using (var input = File.OpenRead(zip)) VerifyArchive(input, package, app);
            File.Delete(zip);
            Validate(app, package);
            Disk.Publish(Path.Combine(staging, "channel.json"), proof);
            Disk.Seal(staging);
            report(Step.PublishingVersion);
            Directory.Move(staging, DirectoryOf(artifact));
            Disk.Sync(versions);
            return (artifact, new Transfer(transferred, package.Archive.Bytes - transferred));
        }
        finally
        {
            if (Directory.Exists(staging)) Directory.Delete(staging, true);
        }
    }

    private bool Cached(Blob part)
    {
        string path = Path.Combine(cache, part.Sha256);
        if (!Disk.Exists(path)) return false;
        using var file = File.OpenRead(path);
        return part.Matches(file);
    }

    private long Fetch(IChannel channel, ulong id, int index, Blob part, long total)
    {
        if (Cached(part)) return 0;
        string path = Path.Combine(cache, part.Sha256);
        string pending = path + ".part";
        long offset = Disk.Exists(pending) ? new FileInfo(pending).Length : 0;
        if (offset > part.Bytes)
        {
            File.Delete(pending);
            offset = 0;
        }
        if (offset < part.Bytes)
        {
            long start = (long)index * Channel.Chunk + offset;
            using var input = channel.OpenRange(id, Channel.Native, start, part.Bytes - offset, total);
            using var output = Disk.Write(pending, FileMode.Append);
            try { Copy(input, output, part.Bytes - offset); }
            finally { output.Flush(true); }
        }
        using (var file = File.OpenRead(pending))
            if (!part.Matches(file))
            {
                File.Delete(pending);
                throw new InvalidDataException("Damaged update chunk.");
            }
        File.Move(pending, path, true);
        Disk.Sync(cache);
        return part.Bytes - offset;
    }

    private static void Copy(Stream source, Stream destination, long length, IncrementalHash? hash = null)
    {
        byte[] buffer = new byte[64 * 1024];
        while (length > 0)
        {
            int read = source.Read(buffer, 0, (int)Math.Min(buffer.Length, length));
            if (read == 0) throw new EndOfStreamException("Interrupted transfer.");
            destination.Write(buffer, 0, read);
            hash?.AppendData(buffer, 0, read);
            length -= read;
        }
        Require(source.ReadByte() == -1, "Extra data after the expected bytes.");
    }

    // The read-only release check and the installer walk the same archive.
    // Do not parse even the ZIP directory before authenticating all bytes.
    internal static void VerifyArchive(Stream input, Package package, string? app = null)
    {
        if (OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        Require(input.Length == package.Archive.Bytes, "Archive size mismatch.");
        using var digest = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        byte[] buffer = new byte[Channel.Chunk];
        foreach (string hash in package.Chunks)
        {
            var block = buffer.AsSpan(0, (int)Math.Min(buffer.Length, input.Length - input.Position));
            input.ReadExactly(block);
            Require(Blob.Hash(block) == hash, "Archive chunk changed.");
            digest.AppendData(block);
        }
        Require(input.Position == input.Length &&
            Convert.ToHexStringLower(digest.GetHashAndReset()) == package.Archive.Sha256, "Archive digest mismatch.");
        input.Position = 0;
        using var zip = new ZipArchive(input, ZipArchiveMode.Read, leaveOpen: true);
        var expected = new Dictionary<string, Entry>(package.Files, StringComparer.Ordinal);
        Require(zip.Entries.Count == expected.Count, "Archive file count mismatch.");
        foreach (var file in zip.Entries)
        {
            int mode = file.ExternalAttributes >>> 16;
            Require(expected.Remove(file.FullName, out var entry) && file.Length == entry.File.Bytes &&
                (entry.Executable ? mode is 0x81ed or 0x81c0 : mode is 0x81a4 or 0x8180) &&
                (file.ExternalAttributes & (int)(FileAttributes.Directory | FileAttributes.ReparsePoint)) == 0,
                "Unexpected archive entry, mode, size or link.");
            using var contents = file.Open();
            if (app == null)
            {
                Copy(contents, Stream.Null, entry.File.Bytes, digest);
                Require(Convert.ToHexStringLower(digest.GetHashAndReset()) == entry.File.Sha256,
                    "Application digest mismatch.");
                continue;
            }
            string path = Path.Combine(app, file.FullName);
            Disk.Create(Path.GetDirectoryName(path)!);
            using var output = Disk.Write(path);
            Copy(contents, output, entry.File.Bytes);
            if (entry.Executable) File.SetUnixFileMode(path, Disk.Runnable);
            output.Flush(true);
        }
    }
}
