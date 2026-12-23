using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;

namespace Labyrinth.Scanning
{
    static class Program
    {
        static int Main(string[] args)
        {
            string root = Environment.GetEnvironmentVariable("SCANS_CACHE") ?? Path.GetFullPath(".local/scans");
            string pins = Path.Combine("tools", "scans", "pins.tsv");
            switch (args.FirstOrDefault())
            {
                case "pin":
                {
                    var chosen = args.Skip(1).Select(a => a.Split(':')).Select(a => (a[0], a.Length > 1 ? a[1] : "1k")).ToList();
                    var all = Sources.Pins(pins);
                    foreach (var pin in Sources.Choose(root, chosen)) all[pin.Path] = pin;
                    Sources.Save(pins, all.Values);
                    return 0;
                }
                case "prune":
                {
                    // Keep only what the catalogue reads.
                    var used = Catalogue.All.Select(r => r.Asset).ToHashSet();
                    Sources.Save(pins, Sources.Pins(pins).Values.Where(p => used.Contains(p.Path.Split('/')[0])));
                    return 0;
                }
                case "look":
                {
                    foreach (string asset in args.Skip(2))
                    {
                        var clock = System.Diagnostics.Stopwatch.StartNew();
                        var m = Model.Load(root, asset);
                        Console.WriteLine($"{asset}: {m.Triangles} triangles, {clock.ElapsedMilliseconds} ms");
                        var pieces = m.Pieces();
                        Console.WriteLine($"  {m.Nodes.Count} nodes {string.Join(' ', m.Nodes.Take(20).Select(n => n.Name + ":" + n.Count))}");
                        Console.WriteLine($"  {pieces.Count} pieces, largest {string.Join(' ', pieces.Take(12).Select(p => p.Count))}");
                        var cells = new List<byte[]>();
                        foreach (var node in m.Nodes.Take(8))
                        {
                            var part = m.Take(Enumerable.Range(node.First, node.Count), Matrix4x4.Identity);
                            var (lo, hi) = part.Box();
                            Console.WriteLine($"  {node.Name} box {lo} {hi} size {hi - lo}");
                            var s = new Source(part);
                            foreach (float turn in new[] { .6f, 3.6f })
                                cells.Add(Studio.Shoot(s, (lo + hi) / 2, (hi - lo).Length() / 2, lo.Y, 300, 220, turn, zoom: 1.35f));
                        }
                        var sheet = Studio.Sheet(cells, 6, 300, 220, out int w, out int h);
                        Studio.Save(Path.Combine(args[1], asset + ".png"), w, h, sheet);
                    }
                    return 0;
                }
                case "bake":
                {
                    // Parts are independent. Order never depends on which ends first.
                    var recipes = Catalogue.Shipped;
                    Sources.Fetch(root, Sources.Pins(pins).Values.Where(p => recipes.Any(r => r.Asset == p.Path.Split('/')[0])));
                    var parts = new Part[recipes.Length];
                    System.Threading.Tasks.Parallel.For(0, recipes.Length, new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = 3 },
                        i =>
                        {
                            try { parts[i] = Build.Make(root, recipes[i]); }
                            catch (InvalidOperationException e) { Console.Error.WriteLine(recipes[i].Name + ": " + e.Message); }
                        });
                    foreach (var part in parts) if (part != null) Console.WriteLine(part.Log);
                    if (parts.Contains(null)) return 1;
                    var pack = Pages.Write(parts, out string report);
                    Console.WriteLine(report + ", SHA-256 " + Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(pack)));
                    Directory.CreateDirectory(args[1]);
                    File.WriteAllBytes(Path.Combine(args[1], "scans.pack"), pack);
                    File.WriteAllText(Path.Combine(args[1], "ScansTable.cs"), Pages.Table(parts));
                    return 0;
                }
                case "list":
                case "check":
                {
                    string now = Shipped.Read(File.ReadAllBytes(Shipped.Pack), Sources.Pins(pins).Values, File.ReadAllText(Path.Combine("tools", "scans", "README.md")));
                    if (args[0] == "list") { File.WriteAllText(Shipped.List, now); return 0; }
                    bool same = File.Exists(Shipped.List) && File.ReadAllText(Shipped.List) == now;
                    Console.WriteLine(same ? $"{Labyrinth.Contracts.Scans.Count} parts, every one with its source" : "The pack holds something else than " + Shipped.List + " says");
                    return same ? 0 : 1;
                }
                case "preview":
                {
                    var pack = new Packed(File.ReadAllBytes(args[1]));
                    const int cw = 400, ch = 300;
                    var wanted = Enumerable.Range(0, pack.Pack.Count).Where(i => args.Length < 4 || args.Skip(3).Contains(Labyrinth.Contracts.Scans.At(i).Name)).ToArray();
                    for (int first = 0; first < wanted.Length; first += 8)
                    {
                        var cells = new List<byte[]>();
                        foreach (int i in wanted.Skip(first).Take(8))
                        {
                            var scan = Labyrinth.Contracts.Scans.At(i);
                            Vector3 lo = new(scan.MinX, 0, scan.MinZ), hi = new(scan.MaxX, scan.MaxY, scan.MaxZ);
                            for (int l = 0; l < 3; l++)
                                cells.Add(l < scan.Levels ? Studio.Shoot(pack.Level(i, l), (lo + hi) / 2, (hi - lo).Length() / 2, 0, cw, ch, zoom: 1.45f) : Enumerable.Repeat((byte)186, cw * ch * 3).ToArray());
                        }
                        var sheet = Studio.Sheet(cells, 6, cw, ch, out int w, out int h);
                        Studio.Save(Path.Combine(args[2], $"levels-{first / 8}.png"), w, h, sheet);
                    }
                    return 0;
                }
                case "try":
                {
                    var names = args.Skip(2).ToHashSet();
                    System.Threading.Tasks.Parallel.ForEach(Catalogue.All.Where(r => names.Count == 0 || names.Contains(r.Name)),
                        new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = 3 }, r =>
                    {
                        Part part;
                        try { part = Build.Make(root, r); }
                        catch (InvalidOperationException e) { Console.WriteLine(r.Name + ": " + e.Message); return; }
                        Console.WriteLine(part.Log);
                        var cells = new List<byte[]>();
                        var centre = (part.Min + part.Max) / 2; float radius = (part.Max - part.Min).Length() / 2;
                        for (int i = 0; i < part.Levels.Count; i++)
                            cells.Add(Studio.Shoot(new Finished(part.Levels[i], part.Canvases[part.Paint[i]]), centre, radius, 0, 360, 300, zoom: 1.5f));
                        cells.Add(Studio.Shoot(new Finished(part.Levels[0], part.Canvases[0]), centre, radius, 0, 360, 300, zoom: 1.5f, grey: true));
                        var sheet = Studio.Sheet(cells, 4, 360, 300, out int w, out int h);
                        Studio.Save(Path.Combine(args[1], "try-" + r.Name + ".png"), w, h, sheet);
                        var c = part.Canvases[0];
                        var rgb = new byte[c.W * c.H * 6];
                        for (int y = 0; y < c.H; y++)
                            for (int x = 0; x < c.W; x++)
                            {
                                int j = y * c.W + x, o = 3 * (y * 2 * c.W + x), q = o + 3 * c.W;
                                var v = c.Colour[j] * (c.Alpha[j] < .5f ? .3f : 1); var m = c.Normal[j] * .5f + new Vector3(.5f);
                                rgb[o] = Image.ToGamma(v.X); rgb[o + 1] = Image.ToGamma(v.Y); rgb[o + 2] = Image.ToGamma(v.Z);
                                rgb[q] = (byte)(m.X * 255); rgb[q + 1] = (byte)(m.Y * 255); rgb[q + 2] = (byte)(c.Shade[j] * 255);
                            }
                        Studio.Save(Path.Combine(args[1], "map-" + r.Name + ".png"), 2 * c.W, c.H, rgb);
                    });
                    return 0;
                }
            }
            Console.Error.WriteLine("scans pin ASSET... | prune | look DIR ASSET... | try DIR [PART...] | bake DIR | list | check | preview PACK DIR [PART...]");
            return 2;
        }
    }
}
