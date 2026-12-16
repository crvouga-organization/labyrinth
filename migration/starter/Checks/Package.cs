using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Labyrinth.Migration.Starter;
using static Labyrinth.Migration.Starter.Local;

namespace StarterChecks;

// Independent test producer and reader. The fixture key never leaves this
// rehearsal. The public half is outside both the ZIP and the mutable install.
internal sealed record Blob(long bytes, string sha256)
{
    internal static Blob Of(byte[] bytes) => new(bytes.Length, Hash(bytes));
}

internal sealed record Package(Blob archive, Dictionary<string, Blob> files);
internal sealed record Manifest(int format, ulong id, string revision, uint protocol, string content,
    Dictionary<string, Package> platforms);
internal sealed record Envelope(string manifest, byte[] bundle);
internal sealed record Pins(ulong Build, Dictionary<string, Blob> Installer, Blob Chart);
internal sealed record Parcel(byte[] Proof, byte[] Archive);

internal static class Packages
{
    internal const ulong Build = 9_007_199_254_740_993;
    private const string Receipt = "client/assets/transition.json";
    private static readonly string[] Names =
    [
        "bin/server", "bin/client", "bin/launcher", "client/assets/gouache.wgsl", Receipt,
#if DESKTOP_IMPORT
        "client/assets/StarterImportFixture.dll",
#endif
        "client/assets/StarterChecks.dll", "client/assets/StarterChecks.runtimeconfig.json",
        "client/assets/StarterChecks.deps.json", "client/assets/Labyrinth.Migration.Starter.dll"
    ];
    private static readonly string[] CurrentFiles =
        ["InstallerProbe", "InstallerProbe.dll", "InstallerProbe.runtimeconfig.json", "InstallerProbe.deps.json"];
    internal static string Output(string project) =>
        Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", project, "release"));

    internal static Dictionary<string, byte[]> Inputs(string current, byte[] chart)
    {
        var pins = new Dictionary<string, Blob>();
        foreach (string name in CurrentFiles)
        {
            string file = Path.Combine(current, name);
            File.Copy(Path.Combine(Output("Probe"), name), file);
            pins.Add(name, Blob.Of(Read(file, 1 << 20)));
        }
        var files = new Dictionary<string, byte[]>();
        foreach (string name in Names)
            files.Add(name, name switch
            {
                "client/assets/gouache.wgsl" => "Inert recovery receipt. No shader."u8.ToArray(),
                Receipt => JsonSerializer.SerializeToUtf8Bytes(new Pins(Build + 3, pins, Blob.Of(chart))),
                _ => Read(Path.Combine(AppContext.BaseDirectory,
                    name.StartsWith("bin/", StringComparison.Ordinal) ? "role" : Path.GetFileName(name)), 4 << 20)
            });
        return files;
    }

    internal static Parcel Pack(ECDsa key, Dictionary<string, byte[]> files)
    {
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, true))
            foreach (var (name, bytes) in files)
            {
                var entry = zip.CreateEntry(name, CompressionLevel.NoCompression);
                entry.LastWriteTime = DateTimeOffset.UnixEpoch.AddYears(10);
                using var file = entry.Open();
                file.Write(bytes);
            }
        byte[] archive = stream.ToArray();
        var package = new Package(Blob.Of(archive), files.ToDictionary(e => e.Key, e => Blob.Of(e.Value)));
        var manifest = new Manifest(1, Build, new string('a', 40), 13, new string('b', 64),
            new() { [RuntimeInformation.RuntimeIdentifier] = package });
        var raw = JsonSerializer.SerializeToUtf8Bytes(manifest);
        var proof = JsonSerializer.SerializeToUtf8Bytes(new Envelope(Encoding.UTF8.GetString(raw),
            key.SignData(raw, HashAlgorithmName.SHA256)));
        return new(proof, archive);
    }

    private static Package Verify(byte[] proof, ulong id, ECDsa key)
    {
        Require(proof.Length is > 0 and <= 2 << 20);
        var envelope = JsonSerializer.Deserialize<Envelope>(proof)!;
        Require(key.VerifyData(Encoding.UTF8.GetBytes(envelope.manifest), envelope.bundle, HashAlgorithmName.SHA256));
        var m = JsonSerializer.Deserialize<Manifest>(envelope.manifest)!;
        Require(m.format == 1 && m.id == id && id > 0 && m.protocol > 0 && Digest(m.content) &&
                m.revision.Length == 40 && m.revision.All(char.IsAsciiHexDigit));
        var package = m.platforms[RuntimeInformation.RuntimeIdentifier];
        Require(package.archive.bytes is > 0 and <= 768 << 20 &&
                package.files.Count == Names.Length && Names.All(package.files.ContainsKey) &&
                package.files.Values.All(f => f.bytes is > 0 and <= 4 << 20 && Digest(f.sha256)));
        return package;
    }

    internal static void Extract(string version, Parcel parcel, ECDsa key)
    {
        Package p = Verify(parcel.Proof, Build, key);
        Require(p.archive == Blob.Of(parcel.Archive));
        using var zip = new ZipArchive(new MemoryStream(parcel.Archive), ZipArchiveMode.Read);
        Require(zip.Entries.Count == Names.Length);
        var unique = new HashSet<string>();
        foreach (var item in zip.Entries)
        {
            string name = item.FullName;
            Require(p.files.ContainsKey(name) && unique.Add(name) && item.Length == p.files[name].bytes &&
                    (item.ExternalAttributes >> 16 & 0xf000) != 0xa000);
            byte[] bytes = new byte[item.Length];
            using var file = item.Open();
            file.ReadExactly(bytes);
            Require(file.ReadByte() == -1 && Blob.Of(bytes) == p.files[name]);
            string path = Path.Combine(version, name);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            using var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
            output.Write(bytes);
            if (!OperatingSystem.IsWindows() && name.StartsWith("bin/", StringComparison.Ordinal))
                File.SetUnixFileMode(path, (UnixFileMode)0x1ed); // 0755 from desktop/src/package.rs
        }
        File.WriteAllBytes(Path.Combine(version, "channel.json"), parcel.Proof);
    }

    private static void CheckTree(string root, Dictionary<string, Blob> expected, string name = "")
    {
        string dir = Path.Combine(root, name);
        DirectoryTree(dir);
        foreach (string path in Directory.EnumerateFileSystemEntries(dir))
        {
            string relative = Path.Combine(name, Path.GetFileName(path));
            if (expected.ContainsKey(relative))
            {
                Require(expected.Remove(relative, out var blob) && blob == Blob.Of(Read(path, 4 << 20)));
                if (!OperatingSystem.IsWindows() &&
                    (relative.StartsWith("bin/", StringComparison.Ordinal) || relative == "InstallerProbe"))
                    Require(File.GetUnixFileMode(path).HasFlag(UnixFileMode.UserExecute));
            }
            else
            {
                Require(expected.Keys.Any(key => key.StartsWith(relative + "/", StringComparison.Ordinal)));
                CheckTree(root, expected, relative);
            }
        }
    }

    internal static string Installed(string version, ulong id, ECDsa key)
    {
        byte[] proof = Read(Path.Combine(version, "channel.json"), 2 << 20);
        var files = Verify(proof, id, key).files;
        files.Add("channel.json", Blob.Of(proof));
        CheckTree(version, files);
        Require(files.Count == 0);
        return Hash(proof);
    }

    internal static Pins Pinned(string version) =>
        JsonSerializer.Deserialize<Pins>(Read(Path.Combine(version, Receipt), 4096))!;

    internal static VerifiedInstaller Current(string version, string current, string batch)
    {
        var pins = Pinned(version);
        var files = pins.Installer;
        Require(files.Count == CurrentFiles.Length && CurrentFiles.All(files.ContainsKey));
        CheckTree(current, files);
        Require(files.Count == 0);
        return new(pins.Build, Hash(Read(Path.Combine(version, Receipt), 4096)), batch,
            current, Path.Combine(current, "InstallerProbe"));
    }
}
