using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Labyrinth.Bootstrap;
using static Labyrinth.Bootstrap.Wire;

namespace Rehearsal;

// An ephemeral identity for one private test run. Only this assembly knows
// how to read its test bundle. No certificates, key files or machine stores.
internal sealed record Publisher(string Issuer, string Workflow, bool TransparencyVerified);
internal sealed class Verifier(ECDsa publicKey, Publisher? simulated = null) : IVerification
{
    // Pin the observed policy independently of the code under test. These
    // simulated claims exercise the policy comparison, never real inclusion.
    internal static readonly Publisher Fixture = new("https://token.actions.githubusercontent.com",
        "https://github.com/crvouga-organization/labyrinth/.github/workflows/deploy.yml@refs/heads/main", true);
    public void Authenticate(string sha256, string revision, JsonElement bundle)
    {
        Require(bundle.ValueKind == JsonValueKind.Object && bundle.TryGetProperty("fixture", out _),
            "Missing test signature.");
        byte[] signature = bundle.GetProperty("fixture").GetBytesFromBase64();
        Require(publicKey.VerifyHash(Convert.FromHexString(sha256), signature), "Bad test signature.");
        Require((simulated ?? Fixture) == new Publisher(Channel.Issuer, Channel.Workflow, true) &&
            bundle.GetProperty("revision").GetString() == revision, "Unexpected test publisher.");
    }

    public void VerifyApplication(string directory, string platform)
    {
        Require(platform == Channel.Native && File.Exists(Path.Combine(directory, Channel.Player)),
            "Missing fixture player.");
    }
}

internal sealed record Payload(Manifest Manifest, byte[] Proof, byte[] Archive)
{
    internal Package Package => Manifest.Platforms[Channel.Native];
    internal Build Build => new(Manifest.Id, Manifest.Revision, Manifest.Protocol, Manifest.Content,
        Manifest.Generator, Manifest.Schema);
}

internal sealed class PublisherFixture : IDisposable
{
    private readonly ECDsa signer = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    internal byte[] PublicKey => signer.ExportSubjectPublicKeyInfo();

    private JsonElement SignHash(string revision, byte[] hash) =>
        JsonSerializer.SerializeToElement(new { fixture = signer.SignHash(hash), revision });

    internal byte[] Sign(Manifest manifest, byte[]? bytes = null)
    {
        bytes ??= Encode(manifest);
        var bundle = SignHash(manifest.Revision, SHA256.HashData(bytes));
        string archive = manifest.Platforms.Values.First().Archive.Sha256;
        return Encode(new Envelope(Encoding.UTF8.GetString(bytes), bundle,
            SignHash(manifest.Revision, Convert.FromHexString(archive))));
    }

    private static string Output(string project) => Path.GetFullPath(
        Path.Combine(AppContext.BaseDirectory, "..", "..", project, "release"));

    internal static string Bootstrap => Path.Combine(Output("Bootstrap"), "Labyrinth.Bootstrap");

    internal Payload Create(ulong id, ushort schema)
    {
        var revision = new string(schema == 1 ? 'a' : 'b', 40);
        var build = new Build(id, revision, 14, Example.Hash(Encode(id)), 2, schema);
        var files = new Dictionary<string, (byte[] Bytes, bool Executable)>();
        var shared = new byte[Channel.Chunk * 2];
        new Random(71).NextBytes(shared);
        files.Add("Data/common.bank", (shared, false));
        foreach (var (project, destination) in new[] { ("Probe", Channel.Player), ("Rehearsal", Channel.Helper) })
        {
            foreach (var suffix in new[] { "", ".dll", ".deps.json", ".runtimeconfig.json" })
            {
                string name = (project == "Probe" ? "Labyrinth" : "Labyrinth.Bootstrap.Tests") + suffix;
                string path = suffix == "" ? destination : Path.Combine(Path.GetDirectoryName(destination)!, name);
                files.Add(path, (File.ReadAllBytes(Path.Combine(Output(project), name)), suffix == ""));
            }
        }
        files.Add(Channel.Helper + ".dll", (File.ReadAllBytes(Bootstrap + ".dll"), false));
        files.Add(Path.Combine(Path.GetDirectoryName(Channel.Player)!, "build.json"), (Encode(build), false));
        // Inert entries exercise layout and mode checks only. They are never
        // used as a verifier or a trust root by this rehearsal.
        files.Add(Channel.Cosign, ("fixture only"u8.ToArray(), true));
        files.Add(Channel.TrustRoot, ("fixture only"u8.ToArray(), false));
        if (OperatingSystem.IsMacOS()) files.Add(Channel.Launcher, ("fixture only"u8.ToArray(), true));
        byte[] changes = new byte[Channel.Chunk + 1234];
        new Random((int)id).NextBytes(changes);
        files.Add("Data/changed.bank", (changes, false));

        using var archive = new MemoryStream();
        var entries = new Dictionary<string, Entry>();
        using (var zip = new ZipArchive(archive, ZipArchiveMode.Create, true))
            foreach (var (name, file) in files)
            {
                var entry = zip.CreateEntry(name, CompressionLevel.NoCompression);
                entry.ExternalAttributes = (file.Executable ? 0x81ed : 0x81a4) << 16;
                entry.LastWriteTime = new DateTimeOffset(1980, 1, 1, 0, 0, 0, TimeSpan.Zero);
                using var output = entry.Open();
                output.Write(file.Bytes);
                entries.Add(name, new Entry(new Blob(file.Bytes.Length, Example.Hash(file.Bytes)), file.Executable));
            }
        return Pack(build, entries, archive.ToArray());
    }

    internal Payload Pack(Build build, Dictionary<string, Entry> files, byte[] archive)
    {
        var hashes = archive.Chunk(Channel.Chunk).Select(Example.Hash).ToArray();
        var package = new Package(OperatingSystem.IsMacOS() ? "13.0" : "1.0",
            new Blob(archive.Length, Example.Hash(archive)), hashes, files);
        var manifest = new Manifest(2, build.Id, build.Revision, build.Protocol, build.Content,
            build.Generator, build.Schema, new() { [Channel.Native] = package });
        return new Payload(manifest, Sign(manifest), archive);
    }

    public void Dispose() => signer.Dispose();
}

// Local files stand in for the same numeric pointer and immutable assets.
// The byte counter observes reads at the source, independently of the updater.
internal sealed class Feed(string directory) : IChannel
{
    private string Disconnected => Path.Combine(directory, "offline");
    internal bool Offline
    {
        get => File.Exists(Disconnected);
        set
        {
            if (value) File.WriteAllText(Disconnected, "");
            else File.Delete(Disconnected);
        }
    }
    internal int? CutAfter;
    internal long Bytes;
    internal string Current => Path.Combine(directory, "current.json");
    internal string ChannelFile(ulong id) => Path.Combine(directory, $"channel-{id}-{Channel.Native}.json");
    internal string Archive(ulong id) => Path.Combine(directory, $"game-{id}-{Channel.Native}.zip");
    internal readonly List<(long Offset, long Length)> Ranges = [];

    internal void Publish(Payload payload)
    {
        Directory.CreateDirectory(directory);
        File.WriteAllBytes(Archive(payload.Manifest.Id), payload.Archive);
        File.WriteAllBytes(ChannelFile(payload.Manifest.Id), payload.Proof);
        Example.Store(Current, new Pointer(payload.Manifest.Id));
        Bytes = 0;
        Ranges.Clear();
        CutAfter = null;
        Offline = false;
    }

    public byte[] Pointer() => Offline ? throw new ChannelUnavailable() : File.ReadAllBytes(Current);

    public byte[] Proof(ulong id, string platform)
    {
        if (Offline) throw new ChannelUnavailable();
        Require(platform == Channel.Native, "Wrong proof request.");
        return File.ReadAllBytes(ChannelFile(id));
    }

    public Stream OpenRange(ulong id, string platform, long offset, long length, long total)
    {
        if (Offline) throw new ChannelUnavailable();
        Require(platform == Channel.Native && offset >= 0 && length is > 0 and <= Channel.Chunk,
            "Invalid archive range.");
        using var source = File.OpenRead(Archive(id));
        Require(total == source.Length, "Incorrect archive length.");
        source.Position = offset;
        byte[] bytes = new byte[Math.Min(CutAfter ?? int.MaxValue, length)];
        source.ReadExactly(bytes);
        CutAfter = null;
        Bytes += bytes.Length;
        Ranges.Add((offset, bytes.Length));
        return new MemoryStream(bytes, false);
    }
}
