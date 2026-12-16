using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using static Labyrinth.Bootstrap.Wire;

namespace Labyrinth.Bootstrap;

internal sealed record Blob(long Bytes, string Sha256)
{
    internal static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
    internal static bool Hex(string? text, int length = 64) =>
        text?.Length == length && text.All(char.IsAsciiHexDigitLower);

    internal bool Matches(Stream file) =>
        file.Length == Bytes && Convert.ToHexStringLower(SHA256.HashData(file)) == Sha256;
}

internal sealed record Entry(Blob File, bool Executable);
internal sealed record Package(string MinimumOs, Blob Archive, string[] Chunks, Dictionary<string, Entry> Files);
internal sealed record Manifest(int Format, ulong Id, string Revision, ushort Protocol, string Content,
    uint Generator, ushort Schema, Dictionary<string, Package> Platforms);
internal sealed record Envelope(string Manifest, JsonElement Bundle, JsonElement ArchiveBundle);
internal sealed record Pointer(ulong Id);
internal sealed record VersionKey(ulong Id, string Digest);
internal sealed record Release(VersionKey Key, Build Build, Package Package);

// Both independent blob signatures must satisfy the same pinned identity and
// commit. No publisher claims from the network are accepted as evidence.
internal interface IVerification
{
    void Authenticate(string sha256, string revision, JsonElement bundle);
    void VerifyApplication(string directory, string platform);
}

internal interface IChannel
{
    byte[] Pointer();
    byte[] Proof(ulong id, string platform);
    Stream OpenRange(ulong id, string platform, long offset, long length, long total);
}

internal static class Channel
{
    internal const string Current = "https://labyrinth.chrisvouga.dev/desktop/current.json";
    internal const string Archives = "https://github.com/crvouga-organization/labyrinth/releases/download/desktop";
    internal const string Issuer = "https://token.actions.githubusercontent.com";
    internal const string Repository = "crvouga-organization/labyrinth";
    internal const string Branch = "refs/heads/main";
    internal const string Workflow = "https://github.com/" + Repository + "/.github/workflows/deploy.yml@" + Branch;
    internal const string BundleId = "dev.chrisvouga.labyrinth";
    internal const int MaxProof = 2 << 20, Chunk = 1 << 20, MaxArchive = 768 << 20, MaxFiles = 4096;
    internal const long MaxExpanded = 2L << 30;

    internal static string Native => (OperatingSystem.IsMacOS(), OperatingSystem.IsLinux(),
        RuntimeInformation.ProcessArchitecture) switch
    {
        (true, _, Architecture.Arm64) => "macos-arm64",
        (true, _, Architecture.X64) => "macos-x64",
        (_, true, Architecture.X64) => "linux-x64",
        (_, true, Architecture.Arm64) => "linux-arm64",
        _ => throw new PlatformNotSupportedException("Native delivery is unavailable for this platform.")
    };

    internal static string Player => OperatingSystem.IsMacOS() ? "Labyrinth.app/Contents/MacOS/Labyrinth" : "Labyrinth";
    internal static string Helper => OperatingSystem.IsMacOS() ? "Labyrinth.app/Contents/Helpers/Labyrinth.Bootstrap" : "Labyrinth.Bootstrap";
    internal static string Cosign => OperatingSystem.IsMacOS() ? "Labyrinth.app/Contents/Helpers/cosign" : "cosign";
    internal static string TrustRoot => OperatingSystem.IsMacOS() ? "Labyrinth.app/Contents/Resources/trusted_root.json" : "trusted_root.json";
    internal const string Launcher = "Labyrinth.app/Contents/MacOS/Launcher";

    internal static (Release Release, byte[] Proof) Read(IChannel source, IVerification verifier)
    {
        var pointer = source.Pointer();
        Require(pointer.Length is > 0 and <= 1024, "Invalid channel pointer.");
        ulong id = Decode<Pointer>(pointer).Id;
        Require(id is > 0 and <= long.MaxValue, "Invalid build ID.");
        var proof = source.Proof(id, Native);
        var release = Verify(proof, verifier);
        Require(release.Key.Id == id, "Channel pointer mismatch.");
        return (release, proof);
    }

    internal static Release Verify(byte[] proof, IVerification verifier)
    {
        Require(proof.Length is > 0 and <= MaxProof, "Invalid proof length.");
        var envelope = Decode<Envelope>(proof);
        var bytes = Encoding.UTF8.GetBytes(envelope.Manifest);
        // Until the verifier succeeds only use the claimed revision to narrow
        // the required certificate identity. Never use it to choose a key.
        var header = Decode<JsonElement>(bytes);
        Require(header.ValueKind == JsonValueKind.Object, "Invalid release header.");
        Require(header.TryGetProperty("revision", out var revision) && revision.ValueKind == JsonValueKind.String &&
            Blob.Hex(revision.GetString(), 40), "Incomplete release identity.");
        verifier.Authenticate(Blob.Hash(bytes), revision.GetString()!, envelope.Bundle);
        var m = Decode<Manifest>(bytes);
        Require(m.Format == 2, "Unsupported package format.");
        Require(m.Id is > 0 and <= long.MaxValue && m.Protocol > 0 && m.Generator is > 0 and <= int.MaxValue && m.Schema > 0 &&
            Blob.Hex(m.Revision, 40) && Blob.Hex(m.Content), "Incomplete release identity.");
        Require(m.Platforms.Count == 1 && m.Platforms.ContainsKey(Native), "Wrong desktop platform.");
        var package = m.Platforms[Native];
        Require(package != null && Version.TryParse(package.MinimumOs, out var minimum) &&
            minimum.ToString() == package.MinimumOs && Environment.OSVersion.Version >= minimum &&
            (!OperatingSystem.IsMacOS() || minimum >= new Version(13, 0)),
            "Unsupported operating system.");
        var archive = package.Archive;
        Require(archive.Bytes is > 0 and <= MaxArchive && Blob.Hex(archive.Sha256) &&
            package.Chunks.Length == (archive.Bytes + Chunk - 1) / Chunk &&
            package.Chunks.All(x => Blob.Hex(x)), "Invalid archive or chunk plan.");
        Require(package.Files.Count is > 0 and <= MaxFiles, "Invalid file count.");
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long remaining = MaxExpanded;
        foreach (var (name, entry) in package.Files)
        {
            Require(SafeName(name) && names.Add(name), "Unsafe or duplicate bundle path.");
            Require(entry != null && entry.File.Bytes > 0 && entry.File.Bytes <= remaining &&
                Blob.Hex(entry.File.Sha256), "Invalid file size or digest.");
            remaining -= entry.File.Bytes;
        }
        foreach (string name in names)
            for (int end = name.IndexOf('/'); end != -1; end = name.IndexOf('/', end + 1))
                Require(!names.Contains(name[..end]), "File and directory paths overlap.");
        foreach (string required in new[] { Player, Helper, Cosign })
            Require(package.Files.TryGetValue(required, out var file) && file.Executable,
                "Required application or bootstrap is absent.");
        Require(package.Files.TryGetValue(TrustRoot, out var root) && !root.Executable,
            "Missing offline trust root.");
        if (OperatingSystem.IsMacOS())
            Require(package.Files.TryGetValue(Launcher, out var launcher) && launcher.Executable,
                "Missing desktop launcher.");
        // Verify the signature over the full ZIP before pinning the release.
        // Stage independently hashes the reconstructed bytes before extraction.
        verifier.Authenticate(archive.Sha256, m.Revision, envelope.ArchiveBundle);
        var build = new Build(m.Id, m.Revision, m.Protocol, m.Content, m.Generator, m.Schema);
        return new Release(new VersionKey(m.Id, Blob.Hash(proof)), build, package);
    }

    internal static bool SafeName(string name) =>
        name.Length is > 0 and <= 512 && name.Split('/').All(part =>
            part.Length is > 0 and <= 255 && part[0] is not ('.' or ' ') && part[^1] is not ('.' or ' ') &&
            part.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_' or ' ' or '+'));
}
