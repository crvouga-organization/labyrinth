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
        const int Size = 1024;
        static readonly ParallelOptions Hands = new ParallelOptions { MaxDegreeOfParallelism = 6 };

        // B weighs the two slopes above roughness and cavity.
        internal static SurfaceBlocks Colours(bool thorough) => new SurfaceBlocks(.6f, 1, .4f, .45f, thorough);
        internal static SurfaceBlocks Slopes(bool thorough) => new SurfaceBlocks(1, 1, .7f, .45f, thorough);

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
                    a[i][level] = Pack(Colours(true), ca, chain[level].Size);
                    b[i][level] = Pack(Slopes(true), cb, chain[level].Size);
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

        static int Main(string[] args)
        {
            try
            {
                object result = args.Length == 5 && args[0] == "raw" ? Raw(args[1], args[2], args[3], args[4].Split(',')) :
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
