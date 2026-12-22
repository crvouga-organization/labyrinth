using System.IO;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Labyrinth.Art;
using Labyrinth.Contracts;
using Labyrinth.Rendering;
using static Labyrinth.Art.IngredientLibrary;

namespace Labyrinth.Baking
{
    internal static class Inspection
    {
        internal const int TriangleBudget = 200000;
        // Placement uploads one pair of triangles and four mask corners
        // per twig. The first two corners straddle the measured petiole.
        static void Twigs(IngredientModel crown, int pairs)
        {
            var mesh = crown.Geometry;
            Check(mesh.Vertices.Length == pairs * 4 && mesh.Indices.Length == pairs * 6);
            for (int i = 0; i < pairs; i++)
            {
                int start = i * 4;
                var a = mesh.Vertices[start];
                var b = mesh.Vertices[start + 1];
                Check(a.X == -b.X && a.Z == -b.Z && a.Y == 0 && b.Y == 0);
                for (int j = 0; j < 4; j++) Check(mesh.Vertices[start + j].Material == 4);
                int index = i * 6;
                Check(mesh.Indices[index] == start && mesh.Indices[index + 1] == start + 1 &&
                      mesh.Indices[index + 2] == start + 2 && mesh.Indices[index + 3] == start &&
                      mesh.Indices[index + 4] == start + 2 && mesh.Indices[index + 5] == start + 3);
            }
        }

        static void Deck(IngredientModel model, int group, float half)
        {
            var v = model.Geometry.Vertices;
            Check(model.Geometry.Group == group && model.Min.Y < Harbor.Sea && model.Max.Y > Harbor.Deck + 3);
            Check(model.Min.Z <= -.97f * half && model.Max.Z >= .97f * half);
            Check(v.Any(p => Math.Abs(p.Y - Harbor.Deck) <= .02f && p.NY > .95f));
            // Inspect the decoded timber, independently of how the shipwright
            // finds the hull ends. Every long board has two upwards triangles.
            // Its outer corners must fit the common hull and the three tracks
            // along the boarding lane must extend continuously to both ends.
            Check(v.Length < 65536);
            var floors = new System.Collections.Generic.List<(float x, float w, float a, float b)>();
            var f = model.Geometry.Indices;
            static bool Floor(in Vertex p) => p.Material == 1 && p.NY > .999f && Math.Abs(p.Y-Harbor.Deck) < .0001f;
            for (int i = 0; i+5 < f.Length; i += 3)
            {
                if (f[i] != f[i+3] || f[i+2] != f[i+4]) continue;
                var a = v[f[i]]; var b = v[f[i+1]]; var c = v[f[i+2]]; var d = v[f[i+5]];
                if (!Floor(a) || !Floor(b) || !Floor(c) || !Floor(d) || Math.Abs(c.Z-a.Z) < .8f) continue;
                float width = Math.Abs(a.X-b.X);
                Check(width > .14f && width < .28f && Math.Abs(a.Z-b.Z) < width && Math.Abs(c.Z-d.Z) < width);
                foreach (var corner in new[] { a,b,c,d })
                {
                    float beam = group == 0 ? Harbor.Beam(corner.Z) : Harbor.BoatHalfWidth;
                    Check(Math.Abs(corner.X) <= beam && Math.Abs(corner.Z) <= half);
                }
                floors.Add(((a.X+b.X)*.5f,width,Math.Max(a.Z,b.Z),Math.Min(c.Z,d.Z)));
                i += 3;
            }
            foreach (float x in new[] { -.7f,0,.7f })
            {
                float edge = -half;
                foreach (var plank in floors.Where(p => Math.Abs(p.x-x) < .5f*p.w).OrderBy(p => p.a))
                {
                    Check(plank.a >= edge && plank.a-edge <= (edge == -half ? .04f : .01f));
                    edge = plank.b;
                }
                Check(half-edge < .04f);
            }
        }

        static readonly HashSet<string> Seen = new HashSet<string>();

        // Decode both pictures to the last byte and compare them with what the
        // slice says about itself. The same bytes are decoded once a run.
        static void Slice(IngredientSurface slice)
        {
            string digest = Digest(slice.Colour) + Digest(slice.Relief) + slice.Metres + slice.Mean;
            lock (Seen) if (Seen.Contains(digest)) return;
            byte[] Finest(byte[] coded, Action<int, byte[]> level)
            {
                var stream = new SurfaceStream(coded, 0);
                Check(stream.Size == 1024 && stream.Levels == 11);
                int expected = 10;
                foreach (bool ready in stream.Decode())
                {
                    if (!ready) continue;
                    Check(stream.Level == expected--);
                    level?.Invoke(stream.Level, stream.Texels);
                }
                Check(expected == -1);
                return stream.Texels;
            }
            static float Linear(int v) => v <= 10 ? v / 255f / 12.92f : MathF.Pow((v / 255f + .055f) / 1.055f, 2.4f);
            // Coverage of a cutout must survive every mip that still has room for it.
            var covered = new int[11];
            var colour = Finest(slice.Colour, (level, texels) =>
            {
                for (int i = 3; i < 4 << (20 - 2 * level); i += 4) if (texels[i] >= 128) covered[level]++;
            });
            var mean = Vector3.Zero;
            double height = 0;
            for (int i = 0; i < colour.Length; i += 4)
            {
                mean += new Vector3(Linear(colour[i]), Linear(colour[i + 1]), Linear(colour[i + 2]));
                height += colour[i + 3];
            }
            mean /= colour.Length / 4;
            var relief = Finest(slice.Relief, null);
            int steep = 0, open = 0;
            for (int i = 0; i < relief.Length; i += 4)
            {
                float x = relief[i] / 127.5f - 1, y = relief[i + 1] / 127.5f - 1;
                // Coding may push a near upright face a little past the unit circle.
                if (x * x + y * y > 1.44f) steep++;
                open += relief[i + 3] > 64 ? 1 : 0;
            }
            int count = colour.Length / 4;
            Check(steep < count / 200 && open > count / 3);
            if (slice.Cutout)
            {
                float share = covered[0] / (float)count;
                Check(share > .08f && share < .8f);
                for (int level = 1; level < 6; level++)
                    Check(Math.Abs(covered[level] / (float)(count >> (2 * level)) - share) < .04f);
                for (int i = 0; i < 1024; i++)
                    foreach (int at in new[] { i, i * 1024, 1023 * 1024 + i, i * 1024 + 1023 })
                        Check(colour[4 * at + 3] < 128);
            }
            else
            {
                Check((mean - slice.Mean).Length() < .08f * slice.Mean.Length() + .004f);
                Check(height / count > 40 && height / count < 215);
            }
            lock (Seen) Seen.Add(digest);
        }

        // Share of a level whose closed pieces hold a negative volume. Faces
        // and normals of such a piece agree, but it shows only its inside.
        static float Inward(ScanLevel level, Func<int, Vector3> at)
        {
            var weld = new Dictionary<Vector3, int>();
            var point = new int[level.Corners.Length];
            for (int i = 0; i < point.Length; i++)
                if (!weld.TryGetValue(at(i), out point[i])) weld.Add(at(i), point[i] = weld.Count);
            var root = Enumerable.Range(0, weld.Count).ToArray();
            int Find(int i) { while (root[i] != i) i = root[i] = root[root[i]]; return i; }
            var edges = new Dictionary<(int, int), int>();
            var faces = level.Indices;
            for (int f = 0; f < faces.Length; f++)
            {
                int a = point[faces[f]], b = point[faces[f % 3 == 2 ? f - 2 : f + 1]], x = Find(a), y = Find(b);
                if (x != y) root[Math.Max(x, y)] = Math.Min(x, y);
                edges[(a, b)] = edges.GetValueOrDefault((a, b)) + 1;
                edges[(b, a)] = edges.GetValueOrDefault((b, a)) - 1;
            }
            var open = new HashSet<int>(edges.Where(e => e.Value != 0).Select(e => Find(e.Key.Item1)));
            var volume = new Dictionary<int, double>();
            double all = 0, wrong = 0;
            Vector3 middle = at(0);
            for (int pass = 0; pass < 2; pass++)
                for (int f = 0; f < faces.Length; f += 3)
                {
                    int piece = Find(point[faces[f]]);
                    Vector3 a = at(faces[f]) - middle, b = at(faces[f + 1]) - middle, c = at(faces[f + 2]) - middle, n = Vector3.Cross(b - a, c - a);
                    if (pass == 0) { volume[piece] = volume.GetValueOrDefault(piece) + Vector3.Dot(a, n); all += n.Length(); }
                    else if (volume[piece] < 0 && !open.Contains(piece)) wrong += n.Length();
                }
            return (float)(wrong / all);
        }

        // Every kind is there, coarser levels are coarser, faces agree with
        // their normals, and every page decodes to its last level.
        static void Scanned(ScanPack pack)
        {
            int kinds = 0;
            for (int k = 0; k < (int)ScanKind.Count; k++)
            {
                int count = Scans.Of((ScanKind)k).Count;
                Check(count > 0);
                kinds += count;
            }
            Check(kinds == Scans.Count && pack.Count == Scans.Count);
            static Vector3 Direction(sbyte x, sbyte z)
            {
                float a = x / 127f, b = z / 127f, y = 1 - MathF.Abs(a) - MathF.Abs(b), fold = MathF.Max(-y, 0);
                return Vector3.Normalize(new Vector3(a + (a >= 0 ? -fold : fold), y, b + (b >= 0 ? -fold : fold)));
            }
            for (int i = 0; i < pack.Count; i++)
            {
                var scan = Scans.At(i);
                Vector3 low = new Vector3(scan.MinX, scan.MinY, scan.MinZ), span = new Vector3(scan.MaxX, scan.MaxY, scan.MaxZ) - low;
                void Hold(bool rule, string what)
                {
                    if (!rule) throw new InvalidDataException("Part " + scan.Name + ": " + what + ".");
                }
                Hold(Scans.Find(scan.Name) == i && scan.Height > .005f && scan.Radius > .005f && scan.Radius < 40, "name or size");
                Hold(span.X > .005f && span.Y > .005f && span.Z > .005f, "flat box");
                float error = -1;
                int triangles = int.MaxValue;
                foreach (var level in pack.Part(i).Levels)
                {
                    Hold(level.Indices.Length / 3 < triangles && level.Indices.Length <= 3 * 8000, "levels do not get coarser");
                    Hold(level.Error >= error, "a coarser level claims to be closer to the scan");
                    error = level.Error; triangles = level.Indices.Length / 3;
                    double agree = 0, area = 0;
                    Vector3 At(int corner)
                    {
                        var c = level.Corners[corner];
                        return low + span * new Vector3(c.X, c.Y, c.Z) / 65535f;
                    }
                    for (int f = 0; f < level.Indices.Length; f += 3)
                    {
                        int a = level.Indices[f], b = level.Indices[f + 1], c = level.Indices[f + 2];
                        Hold(a != b && b != c && c != a, "empty triangle");
                        var face = Vector3.Cross(At(b) - At(a), At(c) - At(a));
                        var normal = Direction(level.Corners[a].NormalX, level.Corners[a].NormalY);
                        area += face.Length();
                        agree += Vector3.Dot(face, normal);
                    }
                    Hold(area > 0 && (scan.Cutout || agree > .6 * area), $"normals agree with faces by {agree / area:0.00}");
                    if (!scan.Cutout) Hold(Inward(level, At) < .02f, "a closed piece is inside out");
                }
            }
            System.Threading.Tasks.Parallel.For(0, 2 * pack.Pages.Count,
                new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = 4 }, i =>
            {
                var page = pack.Pages[i / 2];
                var stream = new SurfaceStream(i % 2 == 0 ? page.Colour : page.Relief, 0);
                Check(stream.Size == ScanPack.PageSize);
                foreach (bool _ in stream.Decode()) { }
                Check(stream.Level == 0);
            });
        }

        // Every build becomes the triangles the game may draw, and the sheets
        // still show the leaves that were drawn on them.
        static void Grown(IngredientFamily family)
        {
            void Hold(bool rule, string what) { if (!rule) throw new InvalidDataException("Tree check: " + what); }
            Check(family.Surfaces[0].Name == "boughs" && family.Surfaces[1].Name == "plates");
            var stock = new TreeStock(run => family.Runs[run]);
            foreach (int _ in stock.Prepare(Enumerable.Range(0, TreeSpecies.Count).ToArray())) { }
            int[] most = { 22000, 4400, 800 };
            for (int i = 0; i < TreeSpecies.Count; i++)
            {
                var b = stock[i];
                float tall = b.Habit.Height * (1 - b.Habit.Broken);
                Hold(b.Wide > .1f && b.Wide < 12 && b.Tall > .55f * tall && b.Tall < 1.25f * tall + .5f && b.Low < 0, $"tree {i} ({(Timber)(i / TreeSpecies.Forms)}) is {b.Tall:0.0} m tall for {tall:0.0}, {b.Wide:0.0} wide and starts at {b.Low:0.0}");
                for (int l = 0; l < 3; l++)
                {
                    var level = b.Levels[l];
                    Hold(level.Triangles <= most[l] && level.Corners.Count <= ushort.MaxValue && level.Faces.All(f => f >= 0 && f < level.Corners.Count), $"tree {i} has {level.Triangles} triangles and {level.Corners.Count} corners at level {l}");
                    foreach (var c in level.Corners)
                    {
                        var p = c.Position;
                        Hold(MathF.Abs(c.Normal.Length() - 1) < .02f, $"tree {i} has a normal {c.Normal.Length():0.000} long at level {l}");
                        Hold(p.Y > -3 && p.Y < b.Tall + 1 && MathF.Sqrt(p.X * p.X + p.Z * p.Z) < b.Wide + 1, $"tree {i}, {b.Tall:0.0} m tall and {b.Wide:0.0} wide, has a corner at {p:0.0} at level {l}");
                    }
                    if (l > 0) Hold(level.Triangles < b.Levels[l - 1].Triangles, $"tree {i} grows at level {l}");
                }
            }
            for (int sheet = 0; sheet < 2; sheet++)
            {
                var light = new SurfaceStream(family.Surfaces[sheet].Colour, 0);
                foreach (bool _ in light.Decode()) { }
                var lie = new SurfaceStream(family.Surfaces[sheet].Relief, 0);
                Check(light.Size == (sheet == 0 ? TreeLeaf.Sheet : TreeStock.Sheet) && lie.Size == (sheet == 0 ? TreeLeaf.Sheet : TreeStock.LieSheet));
                int side = sheet == 0 ? TreeLeaf.Cell : TreeStock.Cell, cells = sheet == 0 ? TreeLeaf.Count : TreeSpecies.Count * TreeStock.Views;
                for (int cell = 0; cell < cells; cell++)
                {
                    int across = light.Size / side, leaf = 0;
                    for (int y = 0; y < side; y++)
                        for (int x = 0; x < side; x++)
                            if (light.Texels[4 * ((cell / across * side + y) * light.Size + cell % across * side + x) + 3] >= 128) leaf++;
                    // A bare bole fills little of its picture, no crown fills all.
                    bool snag = sheet == 1 && cell / TreeStock.Views / TreeSpecies.Forms == (int)Timber.Snag;
                    Hold(leaf > side * side / (snag ? 100 : 20) && leaf < side * side * 3 / 4, $"cell {cell} of sheet {sheet} is {100f * leaf / (side * side):0.0}% leaf");
                }
            }
        }

        internal static void CheckFamily(Recipe recipe, IngredientFamily family)
        {
            int count = recipe.Inputs.TryGetValue("variants", out var n) ? int.Parse(n) : 0;
            var models = family.Models;
            var tiles = family.Tiles;
            var sounds = family.Sounds;
            Check(models.Sum(m => m.Geometry.Indices.Length / 3) <= TriangleBudget);
            foreach (var model in models)
            {
                var span = model.Max - model.Min;
                Check(span.X > .005f && span.Y > .005f && span.Z > .005f);
                Check(model.JointCount == 0);
                if (recipe.Family != "flagship") Check(model.Geometry.Group == 0);
            }
            int products = models.Count + tiles.Count + sounds.Count + family.Surfaces.Count;
            Check(family.Surfaces.Count == 0 || family.Surfaces.Count == products);
            if (recipe.Family is not ("trees" or "weather")) System.Threading.Tasks.Parallel.ForEach(family.Surfaces,
                new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = 4 }, Slice);
            switch (recipe.Family)
            {
                case "flagship":
                    Check(products == 2);
                    Deck(family.Model("schooner"), 0, Harbor.ShipHalfLength);
                    Deck(family.Model("launch"), 1, Harbor.BoatHalfLength);
                    break;
                case "houses":
                    Check(products == 11);
                    foreach (string part in new[] { "casement", "shutter", "left-leaf", "right-leaf", "loft", "awning", "fishmonger", "inn" })
                        Check(family.Model(part).Max.Length() < 3);
                    // The sash and closed shutters share the same sill, drip
                    // and head. Both open leaves pivot at the pintles.
                    var sash = family.Model("casement");
                    var shutter = family.Model("shutter");
                    var loft = family.Model("loft");
                    var left = family.Model("left-leaf");
                    var right = family.Model("right-leaf");
                    Check(left.Min.X < -.4f && right.Max.X > .4f && left.Max.X < .018f && right.Min.X > -.018f &&
                          left.Min.Y > sash.Min.Y && right.Max.Y < sash.Max.Y &&
                          sash.Min.X == shutter.Min.X && shutter.Min.X < loft.Min.X &&
                          sash.Min.Y == shutter.Min.Y && shutter.Min.Y == loft.Min.Y &&
                          sash.Max.Y == shutter.Max.Y && shutter.Max.Y == loft.Max.Y &&
                          sash.Max.Z == shutter.Max.Z && shutter.Max.Z == loft.Max.Z);
                    var canopy = family.Model("awning");
                    Check(canopy.Min.Y > -.5f && canopy.Min.Y < -.44f &&
                          canopy.Max.X > 1.2f && canopy.Max.X < 1.25f &&
                          canopy.Max.Z > 1.3f && canopy.Max.Z < 1.33f);
                    foreach (string part in new[] { "russets", "pears", "greens" })
                    {
                        var tray = family.Model(part);
                        Check(tray.Min.Y == 0 && tray.Max.Y > .09f && tray.Max.Y < .21f &&
                              Math.Max(-tray.Min.X, tray.Max.X) < .313f && Math.Max(-tray.Min.Z, tray.Max.Z) < .2395f &&
                              tray.Geometry.Indices.Length <= 4900*3);
                    }
                    break;
                case "ashlar":
                    Check(products == count);
                    for (int i = 0; i < count; i++)
                    {
                        var block = family.Model("block-" + i);
                        Check(block.Min.Y == 0 && block.Max.Y == .295f && block.Max.X <= .63f);
                    }
                    break;
                case "bower":
                    Check(products == 2 * count);
                    for (int i = 0; i < count; i++)
                    {
                        var near = family.Model("near-" + i);
                        var far = family.Model("far-" + i);
                        Twigs(near, 6);
                        Twigs(far, 3);
                        Check(near.Identity == far.Identity && far.Geometry.Indices.Length < near.Geometry.Indices.Length);
                        Check(near.Max.Y == far.Max.Y && near.Min.Y == far.Min.Y);
                    }
                    break;
                case "leafage":
                    var cutouts = family.Tile("cutouts");
                    Check(products == count + 1 && cutouts.Linear && cutouts.Width == 512 && cutouts.Height == 512);
                    for (int layer = 0; layer < 4; layer++)
                    {
                        int opaque = 0, feet = 0;
                        for (int j = layer; j < cutouts.Rgba.Length; j += 4)
                        {
                            if (cutouts.Rgba[j] < 87) continue;
                            if (j < 4 * cutouts.Width) feet++;
                            opaque++;
                        }
                        Check(feet > 0 && opaque > 20000 && opaque < 176000);
                    }
                    for (int i = 0; i < count; i++) Check(family.Model("frond-" + i).Max.Z < .8f);
                    break;
                case "skerries":
                    Check(products == count);
                    for (int i = 0; i < count; i++)
                    {
                        var rock = family.Model("outcrop-" + i);
                        Check(rock.Min.Y < 0 && rock.Max.Y > .5f);
                    }
                    break;
                case "glazes":
                    Check(products == 18);
                    var patina = family.Tile("patina");
                    Check(patina.Linear && patina.Width == 256 && patina.Height == 256);
                    int dents = 0, tarnished = 0, polished = 0, luminance = 0;
                    for (int j = 0; j < patina.Rgba.Length; j += 4)
                    {
                        var rgba = patina.Rgba;
                        float x = rgba[j] / 127.5f - 1, y = rgba[j+1] / 127.5f - 1;
                        Check(x*x + y*y < 1.05f && rgba[j+3] >= 36);
                        if (x*x + y*y > .01f) ++dents;
                        if (rgba[j+3] > 144) ++tarnished;
                        if (rgba[j+3] < 86) ++polished;
                        luminance += rgba[j+2];
                    }
                    Check(dents > 2000 && tarnished > 3000 && polished > 3000 &&
                          Math.Abs(luminance / 65536f - 85) < 2);
                    var skin = family.Tile("skin");
                    Check(skin.Linear && skin.Width == 256 && skin.Height == 256);
                    int colour = 0, furrows = 0;
                    for (int j = 0; j < skin.Rgba.Length; j += 4)
                    {
                        var rgba = skin.Rgba;
                        float x = rgba[j] / 127.5f - 1, y = rgba[j+1] / 127.5f - 1;
                        Check(x*x + y*y < 1.02f && rgba[j+3] > 0);
                        if (x*x + y*y > .01f) ++furrows;
                        colour += rgba[j+2];
                    }
                    Check(furrows > 2000 && Math.Abs(colour / 65536f - 85) < 2);
                    var plaster = family.Tile("plaster");
                    Check(plaster.Linear && plaster.Width == 256 && plaster.Height == 256);
                    int flakes = 0, whitewash = 0;
                    for (int j = 0; j < plaster.Rgba.Length; j += 4)
                    {
                        var rgba = plaster.Rgba;
                        float x = rgba[j] / 127.5f - 1, y = rgba[j + 1] / 127.5f - 1;
                        Check(x*x + y*y < 1.05f && rgba[j + 3] > 0);
                        if (rgba[j + 2] < 65) ++flakes;
                        if (rgba[j + 2] > 85) ++whitewash;
                    }
                    Check(flakes > 512 && whitewash > 12000 && flakes < whitewash);
                    foreach (string name in new[] { "timber", "stone", "linen", "grass", "soil", "bark", "moss" })
                    {
                        var tile = family.Tile(name);
                        var dye = family.Tile(name + "-dye");
                        Check(tile.Linear && tile.Width == 256 && tile.Height == 256);
                        Check(dye.Linear && dye.Width == tile.Width && dye.Height == tile.Height);
                        var rgba = tile.Rgba;
                        int countTexels = tile.Width * tile.Height;
                        var sum = new long[4];
                        int detail = 0;
                        int pores = 0, poreDye = 0, poreRoughness = 0;
                        for (int j = 0; j < rgba.Length; j += 4)
                        {
                            var normal = new Vector3(rgba[j], rgba[j + 1], rgba[j + 2]) / 127.5f - Vector3.One;
                            // Coded to a few parts in 255, so not quite of unit length.
                            Check(normal.Z > 0 && Math.Abs(normal.LengthSquared() - 1) < .09f && rgba[j + 3] > 0);
                            for (int c = 0; c < 4; ++c) sum[c] += dye.Rgba[j + c];
                            detail += Math.Abs(dye.Rgba[j + 1] - 85);
                            if (name == "stone" && dye.Rgba[j + 3] < 170)
                            {
                                ++pores;
                                poreDye += dye.Rgba[j + 1];
                                poreRoughness += rgba[j + 3];
                            }
                        }
                        if (name == "stone")
                            Check(pores > countTexels/100 && pores < countTexels/8 &&
                                  poreDye < 68*pores && poreRoughness > 220*pores);
                        // A coarser mip must retain the measured dry colour.
                        Check(detail > 4 * countTexels && sum[3] > 180 * countTexels);
                        for (int c = 0; c < 3; ++c) Check(Math.Abs(sum[c] - 85 * countTexels) < 7 * countTexels);
                    }
                    var waves = family.Tile("ripples");
                    Check(waves.Linear && waves.Width == 256 && waves.Height == 256);
                    int Crest(int x, int y) => waves.Rgba[4 * ((x & 255) + (y & 255) * 256) + 2];
                    for (int c = 0; c < 2; c++)
                    {
                        int net = 0, energy = 0;
                        for (int j = c; j < waves.Rgba.Length; j += 4)
                        {
                            net += waves.Rgba[j] - 128;
                            energy += Math.Abs(waves.Rgba[j] - 128);
                            int x = j / 4 % waves.Width, y = j / 4 / waves.Width;
                            int rise = c == 0 ? Crest(x+1,y) - Crest(x-1,y) : Crest(x,y+1) - Crest(x,y-1);
                            Check(Math.Abs(rise) < 9 || Math.Abs(waves.Rgba[j] - 128) < 9 || rise > 0 == waves.Rgba[j] > 128);
                        }
                        Check(Math.Abs(net) < waves.Width * waves.Height && energy > 7 * waves.Width * waves.Height);
                    }
                    break;
                case "pigments":
                    var ramp = family.Tile("wetness");
                    Check(products == 1 && !ramp.Linear && ramp.Width == 32 && ramp.Height == 15);
                    break;
                case "weather":
                    Check(products == 2);
                    var (fields, marks) = Macro.Draw();
                    var air = family.Surfaces[0]; var land = family.Surfaces[1];
                    Check(air.Name == "weather" && land.Name == "macro");
                    // What a player decodes must still be what NatureTiles draws.
                    foreach (var (coded, wanted, channels) in new[] {
                        (air.Colour, NatureTiles.Ripples(), 4), (air.Relief, Slices.Flat(NatureTiles.Billows()), 2),
                        (land.Colour, fields, 4), (land.Relief, marks, 4) })
                    {
                        var stream = new SurfaceStream(coded, 0);
                        foreach (bool _ in stream.Decode()) { }
                        Check(stream.Size == 512 && stream.Texels.Length == wanted.Length);
                        for (int c = 0; c < channels; c++)
                        {
                            double error = 0;
                            for (int j = c; j < wanted.Length; j += 4) error += (wanted[j] - stream.Texels[j]) * (wanted[j] - stream.Texels[j]);
                            Check(Math.Sqrt(error / (512 * 512)) < 6);
                        }
                    }
                    break;
                case "timbres":
                    Check(products == 12 && sounds.Count == 12);
                    foreach (string name in new[] { "earth", "timber", "stone", "grass", "water", "bell", "wheel",
                                                    "mechanism", "latch", "lift", "discovery", "bank" })
                    {
                        var clip = family.Sound(name);
                        Check(clip.Rate == 48000 && clip.Mono.Length > clip.Rate / 4);
                    }
                    break;
                case "surfaces":
                    Check(products == Surfaces.Count);
                    for (int i = 0; i < products; i++)
                        Check(family.Surfaces[i].Name == Surfaces.Name((Skin)i) && family.Surfaces[i].Metres == Surfaces.Metres((Skin)i));
                    break;
                case "foliage":
                    Check(products == Leaves.Pages.Length && family.Surfaces.All(s => s.Cutout));
                    for (int i = 0; i < products; i++) Check(family.Surfaces[i].Name == Leaves.Pages[i]);
                    foreach (var cell in Leaves.All)
                        Check(cell.Slice < products && cell.X >= 0 && cell.Y >= 0 && cell.X + cell.Wide <= LeafCell.Page &&
                              cell.Y + cell.High <= LeafCell.Page && cell.Height > .1f && cell.Height < 4);
                    // No leaf may stick out of the outline its card is cut to.
                    for (int page = 0; page < products; page++)
                    {
                        var stream = new SurfaceStream(family.Surfaces[page].Colour, 0);
                        foreach (bool _ in stream.Decode()) { }
                        for (int i = 0; i < Leaves.Count; i++)
                        {
                            var cell = Leaves.At(i);
                            if (cell.Slice != page) continue;
                            var outline = Leaves.Outline(i);
                            int corners = outline.Length / 2;
                            Check(corners >= 3 && corners <= 8 && outline.Length % 2 == 0);
                            for (int k = 0; k < corners; k++)
                            {
                                float ax = outline[2 * k] / 255f * cell.Wide, ay = outline[2 * k + 1] / 255f * cell.High;
                                int next = (k + 1) % corners, after = (k + 2) % corners;
                                float dx = outline[2 * next] / 255f * cell.Wide - ax, dy = outline[2 * next + 1] / 255f * cell.High - ay;
                                Check(dx * (outline[2 * after + 1] / 255f * cell.High - ay) - dy * (outline[2 * after] / 255f * cell.Wide - ax) >= 0);
                                for (int y = 0; y < cell.High; y++)
                                    for (int x = 0; x < cell.Wide; x++)
                                        if (stream.Texels[4 * ((cell.Y + y) * LeafCell.Page + cell.X + x) + 3] >= 128)
                                            Check(dx * (y + .5f - ay) - dy * (x + .5f - ax) >= 0);
                            }
                        }
                    }
                    break;
                case "trees":
                    Check(products == 2);
                    Grown(family);
                    break;
                case "scans":
                    Check(products == 0);
                    Scanned(new ScanPack(family.Scans));
                    break;
                default: throw new ArgumentException("Unknown recipe.");
            }
        }

        static float[] Coords(Vector3 p) => new[] { p.X, p.Y, p.Z };
        internal static object Measure(IngredientFamily kit) => new {
            models = kit.Models.Select(m => new {
                name = m.Name, identity = m.Identity.ToString(), vertices = m.Geometry.Vertices.Length,
                triangles = m.Geometry.Indices.Length / 3, group = m.Geometry.Group, joints = m.JointCount,
                height = m.Height, minMetres = Coords(m.Min), maxMetres = Coords(m.Max)
            }).ToArray(),
            tiles = kit.Tiles.Select(t => new {
                name = t.Name, width = t.Width, height = t.Height, linear = t.Linear,
                sha256 = Digest(t.Rgba), texels = t.Width * t.Height
            }).ToArray(),
            sounds = kit.Sounds.Select(s => new {
                name = s.Name, rate = s.Rate, samples = s.Mono.Length, seconds = s.Mono.Length / (double)s.Rate,
                peak = s.Mono.Max(x => Math.Abs((int)x)) / 32768d,
                rms = Math.Sqrt(s.Mono.Average(x => x * (double)x)) / 32768d
            }).ToArray(),
            slices = kit.Surfaces.Select(s => new {
                name = s.Name, metres = s.Metres, cutout = s.Cutout, meanLinear = Coords(s.Mean),
                colourBytes = s.Colour.Length, reliefBytes = s.Relief.Length
            }).ToArray()
        };
    }
}
