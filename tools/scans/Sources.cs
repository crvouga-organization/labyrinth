using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;

namespace Labyrinth.Scanning
{
    // Every outside file is pinned by size and SHA-256 before anything reads
    // it. The cache lies outside Git. Nothing here runs in the game.
    static class Sources
    {
        const long Largest = 256L << 20;
        internal sealed record Pin(string Path, string Url, long Bytes, string Sha256);

        static readonly HttpClient Web = Client();
        static HttpClient Client()
        {
            var web = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
            web.DefaultRequestHeaders.UserAgent.ParseAdd("scan-importer/1");
            return web;
        }

        internal static Dictionary<string, Pin> Pins(string file)
        {
            var pins = new Dictionary<string, Pin>(StringComparer.Ordinal);
            if (!File.Exists(file)) return pins;
            foreach (string line in File.ReadLines(file))
            {
                if (line.Length == 0 || line[0] == '#') continue;
                var f = line.Split('\t');
                pins.Add(f[0], new Pin(f[0], f[3], long.Parse(f[1]), f[2]));
            }
            return pins;
        }

        internal static void Save(string file, IEnumerable<Pin> pins) => File.WriteAllLines(file,
            new[] { "# path in the cache, bytes, SHA-256 and source of every pinned download (CC0 1.0)" }
            .Concat(pins.OrderBy(p => p.Path, StringComparer.Ordinal)
                .Select(p => $"{p.Path}\t{p.Bytes}\t{p.Sha256}\t{p.Url}")));

        static string Digest(string file)
        {
            using var input = File.OpenRead(file);
            return Convert.ToHexStringLower(SHA256.HashData(input));
        }

        static void Download(string url, string target)
        {
            if (!url.StartsWith("https://", StringComparison.Ordinal)) throw new ArgumentException(url);
            Directory.CreateDirectory(Path.GetDirectoryName(target));
            using var reply = Web.Send(new HttpRequestMessage(HttpMethod.Get, url), HttpCompletionOption.ResponseHeadersRead);
            reply.EnsureSuccessStatusCode();
            string part = target + ".part";
            using (var from = reply.Content.ReadAsStream())
            using (var to = File.Create(part))
            {
                var page = new byte[1 << 16];
                long total = 0;
                for (int n; (n = from.Read(page)) > 0;)
                {
                    if ((total += n) > Largest) throw new InvalidDataException("Too large " + url);
                    to.Write(page, 0, n);
                }
            }
            File.Move(part, target, true);
        }

        // Check what is there and fetch what is missing. A wrong digest stops the import.
        internal static void Fetch(string cache, IEnumerable<Pin> pins)
        {
            foreach (var pin in pins)
            {
                string file = Path.Combine(cache, pin.Path);
                if (!File.Exists(file)) Download(pin.Url, file);
                if (new FileInfo(file).Length != pin.Bytes || Digest(file) != pin.Sha256)
                    throw new InvalidDataException("Unexpected bytes in " + pin.Path);
            }
        }

        // Maintainer only: ask the publisher what a chosen model consists of
        // and record the answer. The import itself never asks.
        internal static List<Pin> Choose(string cache, IEnumerable<(string Asset, string Size)> wanted)
        {
            var pins = new List<Pin>();
            foreach (var (asset, size) in wanted)
            {
                string json = Web.GetStringAsync("https://api.polyhaven.com/files/" + asset).Result;
                using var reply = JsonDocument.Parse(json);
                var root = reply.RootElement;
                var model = root.GetProperty("gltf").GetProperty(size).GetProperty("gltf");
                void Add(string name, string url)
                {
                    string path = asset + "/" + name, file = Path.Combine(cache, path);
                    if (!File.Exists(file)) Download(url, file);
                    pins.Add(new Pin(path, url, new FileInfo(file).Length, Digest(file)));
                }
                Add(asset + ".gltf", model.GetProperty("url").GetString());
                foreach (var part in model.GetProperty("include").EnumerateObject())
                    Add(part.Name, part.Value.GetProperty("url").GetString());
                foreach (var map in root.EnumerateObject())
                    if (map.Name.EndsWith("lpha", StringComparison.Ordinal))
                        Add("textures/" + asset + "_" + map.Name.ToLowerInvariant() + ".png",
                            map.Value.GetProperty(size).GetProperty("png").GetProperty("url").GetString());
                Console.Error.WriteLine("pinned " + asset);
            }
            return pins;
        }

        // FFmpeg only turns a pinned JPEG or PNG into samples.
        internal static Image Decode(string file, bool linear)
        {
            var probe = Run("ffprobe", $"-v error -select_streams v:0 -show_entries stream=width,height -of csv=p=0 \"{file}\"");
            var size = System.Text.Encoding.ASCII.GetString(probe).Trim().Split(',');
            int w = int.Parse(size[0]), h = int.Parse(size[1]);
            if (w < 1 || h < 1 || w > 4096 || h > 4096) throw new InvalidDataException(file);
            var raw = Run("ffmpeg", $"-v error -threads 1 -bitexact -i \"{file}\" -frames:v 1 -sws_flags bitexact+accurate_rnd+full_chroma_int -pix_fmt rgb24 -f rawvideo -");
            if (raw.Length != w * h * 3) throw new InvalidDataException(file);
            return new Image(w, h, raw, linear);
        }

        internal static byte[] Run(string tool, string arguments, byte[] input = null)
        {
            using var job = Process.Start(new ProcessStartInfo(tool, arguments)
            { RedirectStandardOutput = true, RedirectStandardInput = input != null, UseShellExecute = false });
            if (input != null)
                System.Threading.Tasks.Task.Run(() => { job.StandardInput.BaseStream.Write(input); job.StandardInput.Close(); });
            using var bytes = new MemoryStream();
            job.StandardOutput.BaseStream.CopyTo(bytes);
            job.WaitForExit();
            if (job.ExitCode != 0) throw new InvalidOperationException(tool + " failed: " + arguments);
            return bytes.ToArray();
        }
    }

    // Three channels, first row at the top as decoded. Samples wrap.
    sealed class Image
    {
        internal readonly int Width, Height;
        internal readonly byte[] Rgb;
        readonly bool linear;
        internal static readonly float[] ToLinear = Table();

        static float[] Table()
        {
            var t = new float[256];
            for (int i = 0; i < 256; i++)
            {
                double c = i / 255.0;
                t[i] = (float)(c <= .04045 ? c / 12.92 : Math.Pow((c + .055) / 1.055, 2.4));
            }
            return t;
        }

        internal static byte ToGamma(float value)
        {
            double c = Math.Clamp(value, 0, 1);
            c = c <= .0031308 ? 12.92 * c : 1.055 * Math.Pow(c, 1 / 2.4) - .055;
            return (byte)(c * 255 + .5);
        }

        internal Image(int width, int height, byte[] rgb, bool linear)
        {
            Width = width; Height = height; Rgb = rgb; this.linear = linear;
        }

        internal System.Numerics.Vector3 At(float u, float v)
        {
            float x = u * Width - .5f, y = v * Height - .5f;
            int x0 = (int)MathF.Floor(x), y0 = (int)MathF.Floor(y);
            float fx = x - x0, fy = y - y0;
            return (Texel(x0, y0) * (1 - fx) + Texel(x0 + 1, y0) * fx) * (1 - fy) +
                   (Texel(x0, y0 + 1) * (1 - fx) + Texel(x0 + 1, y0 + 1) * fx) * fy;
        }

        System.Numerics.Vector3 Texel(int x, int y)
        {
            x %= Width; if (x < 0) x += Width;
            y %= Height; if (y < 0) y += Height;
            int i = 3 * (y * Width + x);
            return linear
                ? new System.Numerics.Vector3(Rgb[i], Rgb[i + 1], Rgb[i + 2]) / 255f
                : new System.Numerics.Vector3(ToLinear[Rgb[i]], ToLinear[Rgb[i + 1]], ToLinear[Rgb[i + 2]]);
        }
    }
}
