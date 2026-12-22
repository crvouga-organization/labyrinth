using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Labyrinth.Art;

namespace Labyrinth.Materials
{
    internal static class Program
    {
        const int Size = 1024, LeafBytes = 256 * 1024;
        static readonly ParallelOptions Hands = new ParallelOptions { MaxDegreeOfParallelism = 6 };

        // B weighs the two slopes above roughness and cavity.
        internal static SurfaceBlocks Colours() => new SurfaceBlocks(.6f, 1, .4f, .45f);
        internal static SurfaceBlocks Slopes() => new SurfaceBlocks(1, 1, .7f, .45f);

        internal static byte[] Pack(SurfaceBlocks packer, byte[] rgba, int size)
        {
            int blocks = Math.Max(1, size / 4);
            var result = new byte[blocks * blocks * 16];
            var rows = new int[4];
            byte[] small = null;
            if (size < 4)
            {
                // A block still spans four texels at the last two levels.
                small = new byte[64];
                for (int i = 0; i < 16; i++)
                    for (int c = 0; c < 4; c++) small[4 * i + c] = rgba[4 * ((i / 4 % size) * size + i % 4 % size) + c];
            }
            for (int y = 0; y < blocks; y++)
                for (int x = 0; x < blocks; x++)
                {
                    for (int k = 0; k < 4; k++) rows[k] = small != null ? 16 * k : 4 * ((4 * y + k) * size + 4 * x);
                    packer.Pack(small ?? rgba, rows, result, 16 * (y * blocks + x));
                }
            return result;
        }

        // Uncompressed-container pack for the studio and the first renderer work.
        static object Raw(string table, string sources, string output, string[] names)
        {
            var rows = names.Select(n => Source.Read(table).Single(r => r.Name == n)).ToArray();
            int levels = 11;
            var a = new byte[rows.Length][][]; var b = new byte[rows.Length][][];
            var means = new Vector3[rows.Length];
            Parallel.For(0, rows.Length, Hands, i =>
            {
                var chain = Surface.From(rows[i], rows[i].Maps(sources, 2 * Size), Size).Levels();
                a[i] = new byte[levels][]; b[i] = new byte[levels][];
                means[i] = chain[^1].Colour[0];
                for (int level = 0; level < levels; level++)
                {
                    var (ca, cb) = chain[level].Bytes();
                    a[i][level] = Pack(Colours(), ca, chain[level].Size);
                    b[i][level] = Pack(Slopes(), cb, chain[level].Size);
                    if (level == 0) Preview.Save(output, rows[i].Name, ca, cb, Size);
                }
            });
            Directory.CreateDirectory(output);
            using (var file = new BinaryWriter(File.Create(Path.Combine(output, "surfaces.raw"))))
            {
                file.Write(Encoding.ASCII.GetBytes("LABSURF1"));
                file.Write(rows.Length); file.Write(Size); file.Write(levels); file.Write(0);
                for (int i = 0; i < rows.Length; i++)
                {
                    var name = new byte[16];
                    Encoding.ASCII.GetBytes(rows[i].Name).CopyTo(name, 0);
                    file.Write(name); file.Write(rows[i].Metres);
                    file.Write(means[i].X); file.Write(means[i].Y); file.Write(means[i].Z);
                }
                foreach (var map in new[] { a, b })
                    for (int level = 0; level < levels; level++)
                        for (int i = 0; i < rows.Length; i++) file.Write(map[i][level]);
            }
            return new { slices = names, bytes = new FileInfo(Path.Combine(output, "surfaces.raw")).Length };
        }

        internal static readonly SurfaceGrade[] ColourGrades =
            { new SurfaceGrade(2.2f, 1.6f), new SurfaceGrade(3f, 1.5f, true), new SurfaceGrade(3f, 1.5f, true), new SurfaceGrade(5f, 3f) };
        internal static readonly SurfaceGrade[] SlopeGrades =
            { new SurfaceGrade(4.2f, 2.4f), new SurfaceGrade(4.2f, 2.4f), new SurfaceGrade(8f, 3f), new SurfaceGrade(9f, 3f) };

        // Outlines matter most on a leaf page, and bare paper takes no grain.
        internal static readonly SurfaceGrade[] LeafGrades =
            { new SurfaceGrade(3f, 1.6f, false, .5f), new SurfaceGrade(3.5f, 1.5f, true, 0), new SurfaceGrade(3.5f, 1.5f, true, 0), new SurfaceGrade(6f, 1.5f, false, 0) };
        internal static readonly SurfaceGrade[] VeinGrades =
            { new SurfaceGrade(6f, 2f, false, .3f), new SurfaceGrade(6f, 2f, false, .3f), new SurfaceGrade(9f, 2f, false, 0), new SurfaceGrade(8f, 2f, false, 0) };

        // Coarsen both maps together until the slice fits its share.
        internal static (byte[] a, byte[] b, float scale) Fit(byte[][] a, byte[][] b, int size, int target, bool luma = true, bool cutout = false)
        {
            float low = 1, high = 24;
            byte[] ca = null, cb = null;
            float scale = low;
            for (int k = 0; k < 7; k++)
            {
                ca = SurfaceWriter.Write(a, size, luma, cutout ? LeafGrades : ColourGrades, scale, cutout ? a : null);
                cb = SurfaceWriter.Write(b, size, false, cutout ? VeinGrades : SlopeGrades, scale, cutout ? a : null);
                if (ca.Length + cb.Length > target) low = scale; else high = scale;
                if (k == 0 && ca.Length + cb.Length <= target) break;
                if (k < 6) scale = MathF.Sqrt(low * high);
            }
            return (ca, cb, scale);
        }

        static object Trial(string table, string sources, string output, string[] names, float scale)
        {
            var rows = names.Select(n => Source.Read(table).Single(r => r.Name == n)).ToArray();
            var report = new object[rows.Length];
            Parallel.For(0, rows.Length, Hands, i =>
            {
                var chain = Surface.From(rows[i], rows[i].Maps(sources, 2 * Size), Size).Levels();
                var a = new byte[11][]; var b = new byte[11][];
                for (int k = 0; k < 11; k++) (a[k], b[k]) = chain[k].Bytes();
                var (ca, cb, used) = Fit(a, b, Size, (int)(scale * 1024));
                var (da, ma) = Error(ca, a); var (db, mb) = Error(cb, b);
                Preview.Save(output, rows[i].Name, da, db, Size);
                report[i] = new { name = rows[i].Name, scale = used, a = ca.Length, b = cb.Length, psnrA = ma, psnrB = mb };
            });
            return report;
        }

        // The reduced input the repository keeps, one file for each material.
        static object Import(string table, string sources, string output, string[] names)
        {
            var rows = Source.Read(table);
            if (names.Length > 0) rows = rows.Where(r => names.Contains(r.Name)).ToArray();
            Directory.CreateDirectory(output);
            var report = new object[rows.Length];
            Parallel.For(0, rows.Length, Hands, i =>
            {
                var chain = Surface.From(rows[i], rows[i].Maps(sources, 2 * Size), Size).Levels();
                var a = new byte[11][]; var b = new byte[11][];
                for (int k = 0; k < 11; k++) (a[k], b[k]) = chain[k].Bytes();
                var (ca, cb, used) = Fit(a, b, Size, rows[i].Kilobytes * 1024);
                Coded.Save(Path.Combine(output, rows[i].Name + ".surface"), rows[i].Metres, chain[^1].Colour[0], ca, cb);
                report[i] = new { name = rows[i].Name, scale = used, a = ca.Length, b = cb.Length };
            });
            return report;
        }

        // Pictures of the committed files, as a player will decode them.
        static object Show(string folder, string output)
        {
            var files = Directory.GetFiles(folder, "*.surface").OrderBy(f => f, StringComparer.Ordinal).ToArray();
            Parallel.ForEach(files, Hands, file =>
            {
                var (_, _, a, b) = Coded.Load(file);
                byte[] Top(byte[] stream)
                {
                    var reader = new SurfaceStream(stream, 0);
                    foreach (bool _ in reader.Decode()) { }
                    return reader.Texels;
                }
                var top = Top(a);
                Preview.Save(output, Path.GetFileNameWithoutExtension(file), top, Top(b), (int)Math.Sqrt(top.Length / 4));
            });
            return files.Length;
        }

        // Boxes of the pieces of every sheet, to choose from by eye.
        static object Pieces(string table, string sources)
        {
            var rows = Source.Read(table);
            var report = new object[rows.Length];
            Parallel.For(0, rows.Length, Hands, i => report[i] = new { asset = rows[i].Asset,
                pieces = Sprite.Cut(rows[i], sources).Select(p => new[] { p.Left, p.Bottom, p.Wide, p.High, p.Area }).ToArray() });
            return report;
        }

        // One page after another, or the named ones.
        // Coded files to the uncompressed studio pack, with the packer the player uses.
        static object Blocks(string folder, string output, string[] names)
        {
            var a = new byte[names.Length][][]; var b = new byte[names.Length][][];
            var heads = new (float metres, Vector3 mean)[names.Length];
            Parallel.For(0, names.Length, Hands, i =>
            {
                var (metres, mean, colour, relief) = Coded.Load(Path.Combine(folder, names[i] + ".surface"));
                heads[i] = (metres, mean);
                var slice = new IngredientSurface(names[i], metres, mean, colour, relief);
                a[i] = new byte[11][]; b[i] = new byte[11][];
                var mips = new SurfaceMips(true);
                foreach (bool ready in mips.Run(slice, false)) if (ready) a[i][mips.Level] = mips.Bytes.AsSpan(0, mips.Length).ToArray();
                foreach (bool ready in mips.Run(slice, true)) if (ready) b[i][mips.Level] = mips.Bytes.AsSpan(0, mips.Length).ToArray();
            });
            using var file = new BinaryWriter(File.Create(output));
            file.Write(Encoding.ASCII.GetBytes("LABSURF1"));
            file.Write(names.Length); file.Write(Size); file.Write(11); file.Write(0);
            for (int i = 0; i < names.Length; i++)
            {
                var name = new byte[16];
                Encoding.ASCII.GetBytes(names[i]).CopyTo(name, 0);
                file.Write(name); file.Write(heads[i].metres);
                file.Write(heads[i].mean.X); file.Write(heads[i].mean.Y); file.Write(heads[i].mean.Z);
            }
            foreach (var array in new[] { a, b })
                for (int level = 0; level < 11; level++) foreach (var slice in array) file.Write(slice[level]);
            return new { output, bytes = file.BaseStream.Length };
        }

        // Paint the leaf pages, code them and show what comes back out.
        static object Pages(string table, string sources, string output, string[] names)
        {
            var all = Labyrinth.Contracts.Leaves.Pages;
            var pages = Enumerable.Range(0, all.Length).Where(i => names.Length == 0 || names.Contains(all[i])).ToArray();
            Directory.CreateDirectory(output);
            var report = new object[pages.Length];
            Parallel.For(0, pages.Length, Hands, k =>
            {
                var clock = System.Diagnostics.Stopwatch.StartNew();
                string name = all[pages[k]];
                var chain = new Foliage(table, sources).Page(pages[k]).Cutouts();
                double painted = clock.Elapsed.TotalSeconds;
                var a = new byte[11][]; var b = new byte[11][];
                for (int level = 0; level < 11; level++) (a[level], b[level]) = chain[level].Bytes();
                // A page without a hole in it has twice as much to tell.
                var (ca, cb, used) = Fit(a, b, Size, Labyrinth.Contracts.Leaves.Tiles(pages[k]) ? 7 * LeafBytes / 4 : LeafBytes, cutout: true);
                // Cutouts repeat nowhere, so their metres are zero.
                Coded.Save(Path.Combine(output, name + ".surface"), 0, chain[^1].Colour[0], ca, cb);
                var hidden = new List<string>();
                byte[] da = null, db = null;
                var stream = new SurfaceStream(ca, 0);
                foreach (bool ready in stream.Decode())
                {
                    if (!ready) continue;
                    int n = Size >> stream.Level, count = 0;
                    for (int i = 0; i < n * n; i++) if (stream.Texels[4 * i + 3] >= 128) count++;
                    if (n > 8) hidden.Insert(0, (count / (float)(n * n)).ToString("0.000"));
                    if (stream.Level == 0) da = stream.Texels.AsSpan(0, 4 * n * n).ToArray();
                }
                stream = new SurfaceStream(cb, 0);
                foreach (bool ready in stream.Decode()) if (ready && stream.Level == 0) db = stream.Texels.AsSpan(0, 4 * Size * Size).ToArray();
                Preview.Save(output, name, da, db, Size);
                report[k] = new { name, painted, seconds = clock.Elapsed.TotalSeconds, scale = used, a = ca.Length, b = cb.Length, hidden };
            });
            return report;
        }

        static (byte[], string) Error(byte[] stream, byte[][] levels)
        {
            var reader = new SurfaceStream(stream, 0);
            byte[] top = null;
            var text = new StringBuilder(); var parts = new List<string>();
            foreach (bool ready in reader.Decode())
            {
                if (!ready || reader.Level > 2) continue;
                var want = levels[reader.Level];
                for (int c = 0; c < 4; c++)
                {
                    double sum = 0;
                    for (int k = c; k < want.Length; k += 4) sum += (want[k] - reader.Texels[k]) * (want[k] - reader.Texels[k]);
                    text.Append(Math.Round(10 * Math.Log10(65025.0 * want.Length / 4 / Math.Max(1, sum)), 1)).Append(' ');
                }
                parts.Insert(0, text.ToString().Trim()); text.Clear();
                if (reader.Level == 0) top = (byte[])reader.Texels.Clone();
            }
            return (top, string.Join(" | ", parts));
        }

        // Bytes per channel and level, each coded alone.
        static object Where(string table, string sources, string name, float scale)
        {
            var row = Source.Read(table).Single(r => r.Name == name);
            var chain = Surface.From(row, row.Maps(sources, 2 * Size), Size).Levels();
            var a = new byte[11][]; var b = new byte[11][];
            for (int k = 0; k < 11; k++) (a[k], b[k]) = chain[k].Bytes();
            var lines = new List<string>();
            foreach (var (map, luma, grades) in new[] { (a, true, ColourGrades), (b, false, SlopeGrades) })
                for (int c = 0; c < 4; c++)
                {
                    var alone = new SurfaceGrade[4];
                    for (int k = 0; k < 4; k++) alone[k] = k == c ? grades[k] : new SurfaceGrade(9999);
                    var stream = SurfaceWriter.Write(map, Size, luma, alone, scale);
                    lines.Add((luma ? "A" : "B") + c + " " + string.Join(" ", SurfaceWriter.LevelBytes));
                }
            return lines;
        }

        static object Clock(string table, string sources, string name)
        {
            var row = Source.Read(table).Single(r => r.Name == name);
            var chain = Surface.From(row, row.Maps(sources, 2 * Size), Size).Levels();
            var a = new byte[11][];
            for (int k = 0; k < 11; k++) a[k] = chain[k].Bytes().a;
            var coded = SurfaceWriter.Write(a, Size, true, ColourGrades, 1);
            double decode = 1e9, pack = 1e9; int steps = 0;
            for (int turn = 0; turn < 8; turn++)
            {
                var clock = System.Diagnostics.Stopwatch.StartNew();
                steps = 0;
                foreach (bool _ in new SurfaceStream(coded, 0).Decode()) steps++;
                decode = Math.Min(decode, clock.Elapsed.TotalMilliseconds);
                clock.Restart();
                Pack(Colours(), a[0], Size);
                pack = Math.Min(pack, clock.Elapsed.TotalMilliseconds);
            }
            return new { name, bytes = coded.Length, decodeMs = decode, steps, packMs = pack };
        }

        static int Main(string[] args)
        {
            try
            {
                if (Environment.GetEnvironmentVariable("ROUND") is string round) SurfaceWriter.Round = long.Parse(round);
                object result = args.Length == 5 && args[0] == "raw" ? Raw(args[1], args[2], args[3], args[4].Split(',')) :
                    args.Length == 6 && args[0] == "trial" ? Trial(args[1], args[2], args[3], args[4].Split(','), float.Parse(args[5])) :
                    args.Length == 5 && args[0] == "where" ? Where(args[1], args[2], args[3], float.Parse(args[4])) :
                    args.Length >= 4 && args[0] == "import" ? Import(args[1], args[2], args[3], args.Skip(4).ToArray()) :
                    args.Length == 3 && args[0] == "outline" ? Outline.Write(args[1], args[2]) :
                    args.Length == 4 && args[0] == "sheet" ? Sheet.Draw(args[1], args[2], args[3], Hands) :
                    args.Length == 3 && args[0] == "show" ? Show(args[1], args[2]) :
                    args.Length >= 4 && args[0] == "pages" ? Pages(args[1], args[2], args[3], args.Skip(4).ToArray()) :
                    args.Length >= 3 && args[0] == "blocks" ? Blocks(args[1], args[2], args.Length > 3 ? args.Skip(3).ToArray() : Labyrinth.Contracts.Leaves.Pages) :
                    args.Length == 3 && args[0] == "pieces" ? Pieces(args[1], args[2]) :
                    args.Length == 4 && args[0] == "clock" ? Clock(args[1], args[2], args[3]) :
                    throw new ArgumentException("Expected raw TABLE SOURCES OUTPUT NAME,NAME.");
                Console.WriteLine(JsonSerializer.Serialize(result));
                return 0;
            }
            catch (Exception failure)
            {
                Console.Error.WriteLine(failure);
                return 1;
            }
        }
    }
}
