#:property PublishAot=false
// Optional, offline conversion of the CC0 material inputs in README.md.
// No network, archive extraction, model loader or native library in the bake.
using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;

if (args.Length != 2) throw new ArgumentException("Expected archive and new output directories.");
string output = Path.GetFullPath(args[1]);
if (Directory.Exists(output)) throw new IOException("Choose a new output directory.");
Directory.CreateDirectory(output);

const int n = 256, plane = n * n;
foreach (var (asset, digest) in new[] {
    ("Bark007", "a376a5208e7e9cb20475805042aee6c7d9fd1d5bcd8f80f38f75bea6e063c6f4"),
    ("Grass001", "902f447a64171c8099589642d5bf2d1d6e52c40e94d957eb78eae722084b0cfb"),
    ("Ground074", "f8013685a870ff56ee8fba669294df43fd5aa816661e3f0676f8d038ec72e59c"),
    ("Metal015", "76fec89bb8e04d97b90bbf9b47caf27476b7d226645e81bff9d8c8087f27f0db"),
    ("PaintedPlaster006", "fd622afe5f601f3f31eb5c1ab1484dba99b698b857d70b7820a31d7275f74ded"),
    ("Rock051", "036c5c18beb3c63cca9411c898d3a42a6a0dd923b5672ee35b021cd81b888aa9"),
    ("Rock057", "2a1da623c7acfb56060b961bb0a4792ffb519466b3195a2a9f269032db58215c"),
    ("Wood049", "74ec51bcf5ddfc2e9af6205dc5cbcc90ad51c22117e013ff8b1c7258f8ecbc69")
})
{
    string stem = asset + "_1K-JPG";
    using var source = File.OpenRead(Path.Combine(args[0], stem + ".zip"));
    if (source.Length > 16 << 20 || Convert.ToHexStringLower(SHA256.HashData(source)) != digest)
        throw new InvalidDataException("Unexpected archive " + stem);
    source.Position = 0;
    using var zip = new ZipArchive(source);
    async Task<byte[]> Map(string name)
    {
        string path = stem + "_" + name + ".jpg";
        var entry = zip.GetEntry(path);
        if (entry == null || entry.Length > 4 << 20) throw new InvalidDataException(path);
        using var jpg = entry.Open();
        return await Decode(jpg, path);
    }
    byte[] rgb = await Map("Color"), normal = await Map("NormalGL"), rough = await Map("Roughness");
    byte[]? ao = asset is "Wood049" or "Metal015" ? null : await Map("AmbientOcclusion");
    // Separate planes keep the two chroma residuals small and compressible.
    // One code step on normal XY corresponds to 0.45 degrees near the pole.
    var fields = new byte[7 * plane];
    for (int i = 0; i < plane; ++i)
    {
        int k = i * 3;
        fields[i] = rgb[k + 1];
        fields[plane + i] = unchecked((byte)(rgb[k] - rgb[k + 1]));
        fields[2 * plane + i] = unchecked((byte)(rgb[k + 2] - rgb[k + 1]));
        fields[3 * plane + i] = normal[k];
        fields[4 * plane + i] = normal[k + 1];
        fields[5 * plane + i] = rough[k];
        fields[6 * plane + i] = ao?[k] ?? 255;
    }
    Write(asset, fields);
}

// Keep only height. The resident owns the colour of their skin.
const string pattern = "Human_skin_001_DISP.jpg";
using (var source = File.OpenRead(Path.Combine(args[0], pattern)))
{
    if (source.Length > 2 << 20 || Convert.ToHexStringLower(SHA256.HashData(source)) !=
        "78063a6913b0bafe1f691b246e73d834605251ebf4c8d5a22d204d7994439fdc")
        throw new InvalidDataException(pattern);
    source.Position = 0;
    byte[] rgb = await Decode(source, pattern), heights = new byte[plane];
    for (int i = 0; i < plane; ++i) heights[i] = rgb[i * 3];
    Write("HumanSkin001", heights);
}

static async Task<byte[]> Decode(Stream jpg, string name)
{
    using var decoder = Process.Start(new ProcessStartInfo("ffmpeg",
        "-loglevel error -cpuflags 0 -threads 1 -f mjpeg -i pipe:0 -frames:v 1 " +
        "-vf scale=256:256:flags=area+bitexact,vflip -pix_fmt rgb24 -f rawvideo pipe:1")
    {
        UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true
    }) ?? throw new IOException("Missing ffmpeg.");
    byte[] bytes = new byte[3 * plane];
    Stream pixels = decoder.StandardOutput.BaseStream;
    var read = pixels.ReadExactlyAsync(bytes.AsMemory());
    await jpg.CopyToAsync(decoder.StandardInput.BaseStream);
    decoder.StandardInput.Close();
    await read;
    if (pixels.ReadByte() != -1) throw new InvalidDataException(name);
    decoder.WaitForExit();
    if (decoder.ExitCode != 0) throw new InvalidDataException(name);
    return bytes;
}

void Write(string asset, byte[] fields)
{
    string file = Path.Combine(output, asset + ".swatch");
    using (var destination = File.Create(file))
    using (var compressed = new BrotliStream(destination, CompressionLevel.SmallestSize))
        compressed.Write(fields);
    using var result = File.OpenRead(file);
    Console.WriteLine($"{Convert.ToHexStringLower(SHA256.HashData(result))}  {Path.GetFileName(file)}");
}
