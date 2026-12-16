using System.IO.Compression;
using static Labyrinth.Bootstrap.Wire;

namespace Labyrinth.Bootstrap;

internal sealed record Artifact(VersionKey Key, Guid Directory);
internal readonly record struct Transfer(long Downloaded, long Reused);
internal enum Step { Checking, Downloading, PublishingVersion, Staged, Copying, Starting, Committing, Active, Restoring }

internal sealed class Packages(string root, IVerification verifier, Action<Step> report)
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
            transferred += Fetch(channel, release.Key.Id, i, parts[i]);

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
            using (var input = File.OpenRead(zip))
            {
                Require(package.Archive.Matches(input), "Archive digest mismatch.");
                input.Position = 0;
                Extract(input, app, package);
            }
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

    private long Fetch(IChannel channel, ulong id, int index, Blob part)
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
            using var input = channel.OpenRange(id, Channel.Native, start, part.Bytes - offset);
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

    private static void Copy(Stream source, Stream destination, long length)
    {
        byte[] buffer = new byte[64 * 1024];
        while (length > 0)
        {
            int read = source.Read(buffer, 0, (int)Math.Min(buffer.Length, length));
            if (read == 0) throw new EndOfStreamException("Interrupted transfer.");
            destination.Write(buffer, 0, read);
            length -= read;
        }
        Require(source.ReadByte() == -1, "Extra data after the expected bytes.");
    }

    private static void Extract(Stream input, string app, Package package)
    {
        if (OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        using var zip = new ZipArchive(input, ZipArchiveMode.Read);
        var expected = new Dictionary<string, Entry>(package.Files, StringComparer.Ordinal);
        Require(zip.Entries.Count == expected.Count, "Archive file count mismatch.");
        foreach (var file in zip.Entries)
        {
            Require(expected.Remove(file.FullName, out var entry) && file.Length == entry.File.Bytes &&
                ((file.ExternalAttributes >> 16) & 0xf000) is 0 or 0x8000 &&
                (file.ExternalAttributes & (int)(FileAttributes.Directory | FileAttributes.ReparsePoint)) == 0,
                "Unexpected archive entry, size or link.");
            string path = Path.Combine(app, file.FullName);
            Disk.Create(Path.GetDirectoryName(path)!);
            using var contents = file.Open();
            using var output = Disk.Write(path);
            Copy(contents, output, entry.File.Bytes);
            if (entry.Executable) File.SetUnixFileMode(path, Disk.Runnable);
            output.Flush(true);
        }
    }
}
