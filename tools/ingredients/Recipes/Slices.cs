using System;
using System.IO;
using System.Linq;
using System.Numerics;
using Labyrinth.Art;
using Labyrinth.Contracts;
using Labyrinth.Materials;
using Labyrinth.Rendering;

namespace Labyrinth.Baking
{
    // The scanned materials and leaf pages, already reduced and coded by
    // tools/ingredients/Materials. A bake only checks and collects them, so it
    // needs neither the scans nor a picture decoder.
    internal static class Slices
    {
        internal static IngredientFamily Surfaces() => new IngredientFamily(surfaces: Enumerable
            .Range(0, Contracts.Surfaces.Count)
            .Select(i => Read("Materials/", Contracts.Surfaces.Name((Skin)i), Contracts.Surfaces.Metres((Skin)i))).ToArray());

        internal static IngredientFamily Foliage() => new IngredientFamily(surfaces: Leaves.Pages
            .Select(name => Read("Foliage/", name, 0)).ToArray());

        // The rippled sea and the billows of the clouds, worked out here because
        // a browser would need a second for them. The sixty four layers of the
        // billows lie side by side, eight to a row.
        internal static IngredientFamily Weather()
        {
            var smooth = new[] { new SurfaceGrade(1.6f, 1.3f), new SurfaceGrade(1.6f, 1.3f), new SurfaceGrade(3), new SurfaceGrade(3) };
            var soft = new[] { new SurfaceGrade(1.6f, 1.3f, grain: 0), new SurfaceGrade(1.6f, 1.3f, grain: 0), new SurfaceGrade(9), new SurfaceGrade(9) };
            var broad = new[] { new SurfaceGrade(3), new SurfaceGrade(3), new SurfaceGrade(3), new SurfaceGrade(3) };
            var (fields, marks) = Macro.Draw();
            return new IngredientFamily(surfaces: new[] { new IngredientSurface("weather", 0, new Vector3(.5f),
                SurfaceWriter.Write(Mips(NatureTiles.Ripples(), 512), 512, false, smooth, 1),
                SurfaceWriter.Write(Mips(Flat(NatureTiles.Billows()), 512), 512, false, soft, 1)),
                new IngredientSurface("macro", 0, new Vector3(.5f),
                    SurfaceWriter.Write(Mips(fields, 512), 512, false, broad, 1),
                    SurfaceWriter.Write(Mips(marks, 512), 512, false, broad, 1)) });
        }

        // A tile of slopes, dyes or outlines, to about one part in 255.
        internal static byte[] Tile(IngredientTile tile)
        {
            var fine = new SurfaceGrade(TileStep, 1.25f);
            return SurfaceWriter.Write(Mips(tile.Rgba, tile.Width), tile.Width, false, new[] { fine, fine, fine, fine }, 1);
        }

        internal const float TileStep = 2;

        internal static byte[] Flat(byte[] billows)
        {
            const int n = NatureTiles.Billow, across = 512 / n;
            var flat = new byte[billows.Length];
            for (int z = 0; z < n; z++)
                for (int y = 0; y < n; y++)
                    Array.Copy(billows, 4 * ((z * n + y) * n), flat, 4 * ((z / across * n + y) * 512 + z % across * n), 4 * n);
            return flat;
        }

        static byte[][] Mips(byte[] finest, int size)
        {
            var levels = new System.Collections.Generic.List<byte[]> { finest };
            for (int wide = size / 2; wide > 0; wide /= 2)
            {
                var from = levels[levels.Count - 1];
                var to = new byte[4 * wide * wide];
                for (int i = 0; i < to.Length; i++)
                {
                    int c = i & 3, x = i / 4 % wide, y = i / 4 / wide, at = 4 * (2 * y * 2 * wide + 2 * x) + c, down = 8 * wide;
                    to[i] = (byte)((from[at] + from[at + 4] + from[at + down] + from[at + down + 4] + 2) / 4);
                }
                levels.Add(to);
            }
            return levels.ToArray();
        }

        // Reduced and coded by tools/scans.
        internal static IngredientFamily Scans()
        {
            using var input = typeof(Slices).Assembly.GetManifestResourceStream("Scans/scans.pack")
                ?? throw new InvalidDataException("Missing scanned parts");
            using var file = new BinaryReader(input);
            return new IngredientFamily(scans: file.ReadBytes(checked((int)input.Length)));
        }

        static IngredientSurface Read(string folder, string name, float metres)
        {
            using var input = typeof(Slices).Assembly.GetManifestResourceStream(folder + name + ".surface")
                ?? throw new InvalidDataException("Missing coded slice " + name);
            using var file = new BinaryReader(input);
            if (file.ReadSingle() != metres) throw new InvalidDataException("Another scale for " + name);
            var mean = new Vector3(file.ReadSingle(), file.ReadSingle(), file.ReadSingle());
            int colour = file.ReadInt32(), relief = file.ReadInt32();
            var result = new IngredientSurface(name, metres, mean, file.ReadBytes(colour), file.ReadBytes(relief));
            if (result.Colour.Length != colour || result.Relief.Length != relief || input.Position != input.Length)
                throw new InvalidDataException("Damaged slice " + name);
            return result;
        }
    }
}
