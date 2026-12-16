using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

// Independent non-graphical installer witness. It has no reference to the
// starter, importer, Unity, or Bootstrap and cannot activate an installation.
static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

try
{
    string parent = Directory.GetParent(Environment.CurrentDirectory)!.FullName;
    if (!Path.GetFileName(parent).StartsWith("lab-starter-rehearsal-", StringComparison.Ordinal) ||
        Environment.ProcessPath != Path.Combine(parent, "current installer", "InstallerProbe") ||
        Environment.GetEnvironmentVariables().Keys.Cast<string>().Any(k =>
            k.StartsWith("LAB_", StringComparison.Ordinal) || k.StartsWith("LABYRINTH_", StringComparison.Ordinal)))
        return 2;
    string batch = Path.Combine(parent, "prepared batch");
    string fixture = Path.Combine(batch, "fixture.json");
    string verified = Path.Combine(batch, "verified-v1", "manifest.json");
    if (File.Exists(fixture) == File.Exists(verified)) return 2;
    bool converted = File.Exists(verified);
    using var file = File.OpenRead(converted ? verified : fixture);
    if (file.Length is <= 0 or > 1 << 20) return 2;
    byte[] manifest = new byte[file.Length];
    file.ReadExactly(manifest);
    using var json = JsonDocument.Parse(manifest);
    if (converted)
    {
        if (json.RootElement.GetProperty("schema").GetInt32() != 1 ||
            json.RootElement.GetProperty("histories").GetArrayLength() != 3) return 2;
    }
    else if (json.RootElement.GetProperty("Format").GetString() != "probe-only/v1") return 2;

    string? invitation = null, document = null;
    using var input = Console.OpenStandardInput();
    switch (args)
    {
        case []: break;
        case ["--join", var value] when value.StartsWith("labyrinth://join/", StringComparison.Ordinal):
            invitation = value;
            break;
        case ["--open-stream"]:
            byte[] prefix = new byte[4];
            input.ReadExactly(prefix);
            int length = BinaryPrimitives.ReadInt32LittleEndian(prefix);
            if (length is < 1 or > 8192) return 2;
            byte[] path = new byte[length];
            input.ReadExactly(path);
            if (!new UTF8Encoding(false, true).GetString(path).EndsWith(".labyrinth", StringComparison.Ordinal))
                return 2;
            document = Hash(path); // Never open a document.
            break;
        default: return 2;
    }
    if (input.ReadByte() != -1) return 2;
    Console.WriteLine(JsonSerializer.Serialize(new
    {
        Child = Environment.ProcessId, Batch = Hash(manifest), Invitation = invitation, Document = document
    }));
    return 0;
}
catch (Exception)
{
    return 2;
}
