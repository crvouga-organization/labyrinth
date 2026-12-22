using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;

namespace Labyrinth.Materials
{
    // One pinned download and how it is fitted to the coast. See materials.json.
    internal sealed class Source
    {
        public string Name, Site, Asset, Author, Page;
        public float Metres, Mean, Saturation, Flatten, Relief, Contrast;
        public int Kilobytes;
        public float[] Tint;
        public (string map, string sha)[] Files;

        public static Source[] Read(string table)
        {
            using var json = JsonDocument.Parse(File.ReadAllText(table));
            return json.RootElement.EnumerateArray().Select(row =>
            {
                float Number(string key, float otherwise) =>
                    row.TryGetProperty(key, out var v) ? v.GetSingle() : otherwise;
                return new Source
                {
                    Name = row.TryGetProperty("name", out var called) ? called.GetString() : null, Site = row.GetProperty("source").GetString(),
                    Asset = row.GetProperty("asset").GetString(), Author = row.GetProperty("author").GetString(),
                    Page = row.GetProperty("page").GetString(), Metres = Number("metres", 0),
                    Mean = Number("mean", 0), Saturation = Number("saturation", 1), Flatten = Number("flatten", .5f),
                    Kilobytes = (int)Number("kilobytes", 0),
                    Relief = Number("relief", 1), Contrast = Number("contrast", 1),
                    Tint = row.TryGetProperty("tint", out var t) ? t.EnumerateArray().Select(x => x.GetSingle()).ToArray()
                                                                 : new[] { 1f, 1f, 1f },
                    Files = row.GetProperty("files").EnumerateArray().Select(f =>
                        (f.GetProperty("map").GetString(), f.GetProperty("sha256").GetString())).ToArray()
                };
            }).ToArray();
        }

        static byte[] Pinned(string path, string sha)
        {
            var bytes = File.ReadAllBytes(path);
            if (Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant() != sha)
                throw new InvalidDataException("Unexpected source " + Path.GetFileName(path));
            return bytes;
        }

        // The maps of one asset as 8-bit RGB at twice the shipped size.
        public Dictionary<string, byte[]> Maps(string folder, int size)
        {
            var maps = new Dictionary<string, byte[]>();
            if (Files[0].map != "zip")
            {
                foreach (var (map, sha) in Files)
                    maps[map] = Decode(Pinned(Path.Combine(folder, Asset + "_" + map + ".jpg"), sha), size);
                return maps;
            }
            using var zip = new ZipArchive(new MemoryStream(Pinned(Path.Combine(folder, Asset + ".zip"), Files[0].sha)));
            foreach (var (map, suffix) in new[] { ("colour", "Color"), ("normal", "NormalGL"), ("rough", "Roughness"),
                                                  ("ao", "AmbientOcclusion"), ("height", "Displacement"), ("alpha", "Opacity") })
            {
                var entry = zip.GetEntry(Asset + "_2K-JPG_" + suffix + ".jpg");
                if (entry == null) continue;
                using var data = new MemoryStream();
                using (var open = entry.Open()) open.CopyTo(data);
                maps[map] = Decode(data.ToArray(), size);
            }
            return maps;
        }

        internal static byte[] Decode(byte[] image, int size, string format = "rgb24", int channels = 3)
        {
            // Rows are turned over once here, so row 0 is the bottom everywhere.
            var start = new ProcessStartInfo("ffmpeg", "-loglevel error -cpuflags 0 -threads 1 -i pipe:0 -frames:v 1 " +
                $"-vf scale={size}:{size}:flags=area+bitexact+accurate_rnd,vflip -pix_fmt {format} -f rawvideo pipe:1")
                { UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true };
            using var ffmpeg = Process.Start(start) ?? throw new IOException("Missing ffmpeg.");
            var pixels = new byte[size * size * channels];
            var writing = System.Threading.Tasks.Task.Run(() =>
            {
                try { ffmpeg.StandardInput.BaseStream.Write(image); ffmpeg.StandardInput.Close(); }
                catch (IOException) { }
            });
            ffmpeg.StandardOutput.BaseStream.ReadExactly(pixels);
            writing.Wait();
            ffmpeg.WaitForExit();
            if (ffmpeg.ExitCode != 0) throw new InvalidDataException("Damaged image.");
            return pixels;
        }
    }
}
