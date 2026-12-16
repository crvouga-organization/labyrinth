using System.Diagnostics;
using System.Reflection;
using System.Text;
using System.Text.Json;
using static Labyrinth.Bootstrap.Wire;

namespace Labyrinth.Bootstrap;

// Pins belong to the signed supervisor, never to the update being evaluated.
internal sealed class Production : IVerification
{
    internal const string Trust = "Unavailable: pinned production Sigstore verifier and trust root required.";
    internal const string Apple = "Unavailable: Developer ID, hardened runtime, notarization, stapling and Gatekeeper required.";
    internal const string CosignVersion = "v3.1.6";

    private static string Pin(string key) => typeof(Production).Assembly
        .GetCustomAttributes<AssemblyMetadataAttribute>().Single(a => a.Key == key).Value ?? "";
    private static readonly string CosignHash = Pin("LabyrinthCosignSha256");
    private static readonly string RootHash = Pin("LabyrinthSigstoreRootSha256");
    private static readonly string Team = Pin("LabyrinthAppleTeam");

    internal static string Distribution
    {
        get
        {
            var location = new DirectoryInfo(AppContext.BaseDirectory);
            return OperatingSystem.IsMacOS() ? location.Parent!.Parent!.Parent!.FullName : location.FullName;
        }
    }

    internal static void CheckPins()
    {
        if (!Blob.Hex(CosignHash) || !Blob.Hex(RootHash)) throw new NotSupportedException(Trust);
        string dir = Distribution;
        Require(Environment.ProcessPath == Path.Combine(dir, Channel.Helper), "Run the packaged bootstrap.");
        CheckDigest(Path.Combine(dir, Channel.Cosign), CosignHash);
        CheckDigest(Path.Combine(dir, Channel.TrustRoot), RootHash);
    }

    internal static void CheckDigest(string file, string digest)
    {
        Disk.Check(file);
        using var input = File.OpenRead(file);
        Require(input.Length > 0 && new Blob(input.Length, digest).Matches(input), "Distribution integrity check failed.");
    }

    public void Authenticate(string sha256, string revision, JsonElement bundle)
    {
        CheckPins();
        CheckBundle(bundle, sha256);
        var work = Directory.CreateTempSubdirectory("labyrinth-verify-");
        try
        {
            string path = Path.Combine(work.FullName, "proof.json");
            using (var file = Disk.Write(path)) file.Write(Encoding.UTF8.GetBytes(bundle.GetRawText()));
            Run(Path.Combine(Distribution, Channel.Cosign), work.FullName,
                Arguments(Path.Combine(Distribution, Channel.TrustRoot), path, revision, sha256));
        }
        finally { work.Delete(true); }
    }

    // Require blob bundles with inclusion proofs. A promise alone is
    // insufficient. Cosign and sigstore-go do the cryptographic verification
    // of each proof, signed checkpoint, signature, certificate and timestamp.
    internal static void CheckBundle(JsonElement bundle, string sha256)
    {
        static JsonElement Field(JsonElement value, string name, JsonValueKind expected)
        {
            Require(value.ValueKind == JsonValueKind.Object, "Invalid Sigstore object.");
            Require(value.TryGetProperty(name, out var item) && item.ValueKind == expected,
                "Required Sigstore evidence is missing.");
            return item;
        }
        static JsonElement Object(JsonElement value, string name) => Field(value, name, JsonValueKind.Object);
        static string Text(JsonElement value, string name)
        {
            string str = Field(value, name, JsonValueKind.String).GetString()!;
            Require(!string.IsNullOrWhiteSpace(str), "Empty Sigstore evidence.");
            return str;
        }
        Require(Text(bundle, "mediaType") == "application/vnd.dev.sigstore.bundle.v0.3+json" &&
            !bundle.TryGetProperty("dsseEnvelope", out _), "A Sigstore v0.3 blob bundle is required.");
        var signature = Object(bundle, "messageSignature");
        var digest = Object(signature, "messageDigest");
        Require(Blob.Hex(sha256) && Text(digest, "algorithm") == "SHA2_256" &&
            Text(digest, "digest") == Convert.ToBase64String(Convert.FromHexString(sha256)),
            "Signed blob digest mismatch.");
        Text(signature, "signature");
        var material = Object(bundle, "verificationMaterial");
        var logs = Field(material, "tlogEntries", JsonValueKind.Array);
        Require(logs.GetArrayLength() > 0, "Missing transparency inclusion proof.");
        foreach (var entry in logs.EnumerateArray())
        {
            var inclusion = Object(entry, "inclusionProof");
            Text(inclusion, "rootHash");
            Text(Object(inclusion, "checkpoint"), "envelope");
        }
        Text(Object(material, "certificate"), "rawBytes");
    }

    internal static string[] Arguments(string root, string bundle, string revision, string sha256)
    {
        Require(Blob.Hex(revision, 40) && Blob.Hex(sha256), "Invalid signed identity.");
        // The working directory contains only proof.json. Cosign interprets
        // sha256:<hex> as an artifact digest when no such local file exists.
        return ["verify-blob", "--trusted-root", root, "--bundle", bundle,
            "--certificate-identity", Channel.Workflow, "--certificate-oidc-issuer", Channel.Issuer,
            "--certificate-github-workflow-repository", Channel.Repository,
            "--certificate-github-workflow-ref", Channel.Branch, "--certificate-github-workflow-sha", revision,
            "sha256:" + sha256];
    }

    public void VerifyApplication(string directory, string platform)
    {
        if (platform.StartsWith("macos-", StringComparison.Ordinal))
        {
            if (!OperatingSystem.IsMacOS() || Team.Length != 10 ||
                !Team.All(c => char.IsAsciiLetterUpper(c) || char.IsAsciiDigit(c)))
                throw new NotSupportedException(Apple);
            string app = Path.Combine(directory, "Labyrinth.app");
            string developer = "anchor apple generic and certificate 1[field.1.2.840.113635.100.6.2.6] exists " +
                "and certificate leaf[field.1.2.840.113635.100.6.1.13] exists and certificate leaf[subject.OU] = \"" +
                Team + "\"";
            Run("/usr/bin/codesign", directory, ["--verify", "--strict", "--deep", "--all-architectures",
                "-R=" + developer + " and identifier \"" + Channel.BundleId + "\"", app]);
            foreach (string name in new[] { Channel.Launcher, Channel.Helper, Channel.Player, Channel.Cosign })
            {
                string path = Path.Combine(directory, name);
                Run("/usr/bin/codesign", directory, ["--verify", "--strict", "-R=" + developer, path]);
                string info = Run("/usr/bin/codesign", directory, ["--display", "--verbose=4", path]);
                Require(info.Split('\n').Any(line => line.StartsWith("CodeDirectory ", StringComparison.Ordinal) &&
                    line.Contains("(runtime)", StringComparison.Ordinal)), "Hardened runtime required.");
            }
            string assessment = Run("/usr/sbin/spctl", directory, ["--assess", "--type", "execute", "--verbose=4", app]);
            Require(assessment.Split('\n').Contains("source=Notarized Developer ID"), "Gatekeeper rejected notarization.");
        }
        Require(platform == Channel.Native, "Incorrect native distribution.");
        CheckPins();
    }

    private static string Run(string tool, string working, string[] arguments)
    {
        var start = new ProcessStartInfo(tool)
        {
            WorkingDirectory = working, UseShellExecute = false, RedirectStandardInput = true,
            RedirectStandardOutput = true, RedirectStandardError = true
        };
        start.Environment.Clear();
        start.Environment["LC_ALL"] = "C";
        start.Environment["GOMAXPROCS"] = "2";
        foreach (string argument in arguments) start.ArgumentList.Add(argument);
        using var child = Process.Start(start) ?? throw new IOException("Verification tool unavailable.");
        child.StandardInput.Close();
        var output = child.StandardOutput.BaseStream.CopyToAsync(Stream.Null);
        var errors = Diagnostics(child.StandardError);
        if (!child.WaitForExit(10000))
        {
            child.Kill(entireProcessTree: true);
            child.WaitForExit();
            throw new InvalidDataException("Verification timed out.");
        }
        output.GetAwaiter().GetResult();
        var result = errors.GetAwaiter().GetResult();
        Require(child.ExitCode == 0, "Publisher, transparency or platform verification failed.");
        return result;
    }

    private static async Task<string> Diagnostics(StreamReader input)
    {
        // Inspect only bounded OS diagnostics. Do not relay tool output or
        // untrusted bundle values to the caller, a log or the player.
        var result = new StringBuilder();
        var buffer = new char[1024];
        int n;
        while ((n = await input.ReadAsync(buffer)) != 0)
            if (result.Length < 16384) result.Append(buffer, 0, n);
        return result.ToString();
    }
}
