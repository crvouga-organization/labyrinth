using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Labyrinth.Art;
using Labyrinth.Contracts;
using Labyrinth.Rendering;
using Labyrinth.World;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // Count what the Web player would mount for a seed: one row per kind of
        // mesh. No renderer. Triangle and vertex totals are exact, draw calls
        // are the number of separate meshes before any culling.
        static void SceneCensus(string[] args)
        {
            int assets = Array.IndexOf(args, "--assets"), at = Array.IndexOf(args, "--seed");
            if (assets < 0 || assets + 2 >= args.Length)
                throw new ArgumentException("scene --assets STREAMING_ASSETS INGREDIENT_DIGEST [--seed N] [--levels]");
            ulong seed = at < 0 ? 7 : Rules.ParseSeed(args[at + 1]);
            var library = IngredientLibrary.Open(file => File.ReadAllBytes(Path.Combine(args[assets + 1], file)), args[assets + 2]);
            var island = Surveyor.Survey(seed, 1, null, default);
            var clock = Stopwatch.StartNew();
            var routes = new WildlifeRoutes(island);
            var chunks = District.Build(island, library, groupByStreet: true, wildlife: routes)
                .SelectMany(District.VisibleSections).ToArray();
            Console.WriteLine($"Seed {seed}, fitted in {clock.ElapsedMilliseconds} ms. {island.Trees.Count} trees, " +
                $"{island.Plots.Count} plots, {island.Walls.Count} walls");
            static string Kind(Chunk c) => c.Group == 1 ? "launch" : c.Group == 2 ? "water" : c.Group == 3 ? "wheel" :
                c.LeafCorners.Length > 0 ? c.CastsShadow ? "canopy cards" : "meadow cards" : c.Bark ? "bark" :
                c.PlantDetail ? "plant detail" : c.Waterline.Length > 0 ? "ground" :
                c.Vertices[0].Material == 0 && !c.CastsShadow ? "loose rock" : "built";
            Console.WriteLine($"{"kind",-14}{"meshes",8}{"vertices",12}{"triangles",12}{"MiB",8}{"max tris",10}");
            void Row(string name, IReadOnlyCollection<Chunk> rows)
            {
                long v = rows.Sum(c => (long)c.Vertices.Length), t = rows.Sum(c => c.Indices.Length / 3L);
                double bytes = v * 32 + rows.Sum(c => c.Indices.Length * (MeshPolicy.Wide(c.Vertices.Length) ? 4L : 2));
                Console.WriteLine($"{name,-14}{rows.Count,8}{v,12:N0}{t,12:N0}{bytes / (1 << 20),8:F1}{rows.Max(c => c.Indices.Length / 3),10:N0}");
            }
            foreach (var group in chunks.GroupBy(Kind).OrderByDescending(g => g.Sum(c => c.Indices.Length))) Row(group.Key, group.ToArray());
            Row("total", chunks);
            // Meshes the cheaper _PLAIN shader variant can draw. One lamp or
            // window sends its whole mesh to the full one.
            var tiles = new DistrictTiles(library);
            var pigments = new PigmentRows(tiles);
            bool Plain(Chunk c)
            {
                if (c.LeafCorners.Length > 0) return false;
                var panels = DistrictPanels.Fit(c);
                for (int i = 0; i < c.Vertices.Length; ++i)
                    if (c.Vertices[i].Material == 6 || !new DistrictCorner(c.Vertices[i], pigments, 0, c.Group == 3, 0, c.Bark,
                            !c.CastsShadow, panels.Length == 0 ? (byte)0 : panels[i]).Plain) return false;
                return true;
            }
            foreach (var group in chunks.Where(c => c.LeafCorners.Length == 0).GroupBy(Kind))
            {
                var plain = group.Where(Plain).ToArray();
                Console.WriteLine($"plain {group.Key}: {plain.Length} of {group.Count()} meshes, " +
                    $"{plain.Sum(c => c.Indices.Length / 3L):N0} triangles");
            }
            int lamps = 0;
            foreach (var c in chunks)
            {
                Lantern lamp = default;
                foreach (var v in c.Vertices)
                {
                    var p = new System.Numerics.Vector3(v.X, v.Y, v.Z);
                    if (lamp.Lit && (v.Material != 5 || !lamp.Accepts(p))) { if (lamp.Radius >= .04f) ++lamps; lamp = default; }
                    if (v.Material == 5) lamp.Extend(p);
                }
                if (lamp.Lit && lamp.Radius >= .04f) ++lamps;
            }
            Console.WriteLine($"{lamps} point lights");
            if (args.Contains("--levels")) CountSurfaces(island, library, chunks);
        }

        // Match the static district path through DistrictModels and the
        // uploaded index ranges in DistrictMeshes.Send. Reusing a level
        // reuses its buffer. A hidden level has no buffer at all.
        static void CountSurfaces(IIsland island, IngredientLibrary library, Chunk[] chunks)
        {
            using var models = new DistrictModels(island, library);
            var reducer = new Reducer();
            var counts = new int[(int)Coating.Count];
            var faces = new long[counts.Length];
            var levels = new long[Levels.Errors.Length + 1];
            long extra = 0, bytes = 0;
            int pieces = 0, mixed = 0, meshes = 0, passes = 0;
            foreach (var chunk in chunks)
            {
                foreach (var _ in models.Steps(chunk)) { }
                var parts = models.Take(chunk);
                if (parts == null) continue;
                pieces += parts.Length;
                foreach (var part in parts)
                {
                    foreach (var _ in part.Steps(reducer)) { }
                    for (int i = 0; i < levels.Length; i++)
                    {
                        var shape = part.Levels[i];
                        levels[i] += shape.Faces.Length / 3;
                        if (shape.Faces.Length == 0 || i > 0 && shape == part.Levels[i - 1]) continue;
                        var indices = shape.GroupFaces(counts);
                        Require(counts.Sum() == shape.Faces.Length && indices.Length == counts.Sum(),
                            "district finish ranges do not cover the mesh");
                        int groups = counts.Count(n => n != 0);
                        long size = indices.Length * (MeshPolicy.Wide(shape.Corners.Length) ? 4L : 2);
                        ++meshes;
                        passes += groups;
                        bytes += size;
                        if (groups > 1) { ++mixed; extra += size; }
                        if (!part.Earth)
                            for (int j = 0; j < counts.Length; ++j) faces[j] += counts[j] / 3;
                    }
                }
            }
            Console.WriteLine($"Still district: {pieces} pieces, triangles by level {string.Join(", ", levels)}");
            Console.WriteLine($"Distinct buffers: {meshes} meshes, {mixed} mixed, {passes} colour sections, " +
                $"{bytes} bytes of indices + {extra} bytes for combined depth and shadows");
            for (int i = 0; i < faces.Length; ++i)
                Console.WriteLine($"{(Coating)i} (excluding ground): {faces[i]} triangles");
        }
    }
}
