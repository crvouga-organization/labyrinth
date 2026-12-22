using System; using System.Collections.Generic; using System.IO; using System.Linq;
using System.Globalization; using System.Runtime.InteropServices;
using Labyrinth.Art; using Labyrinth.Contracts; using Labyrinth.Rendering; using Labyrinth.World;
using V = System.Numerics.Vector3; using V4 = System.Numerics.Vector4;
namespace Studio {
internal static partial class Shot {
  static partial void Overlay(SurveyedIsland s, Action<Point, int, int> dot, Action<Block, int> box) {
    var plan = RunPlan.For(s, 0);
    foreach (var t in Woods.For(s).Trunks) dot(t.At, (int)MathF.Round(t.Crown * .45f), t.Young ? 0x7da04a : t.Kind switch { Timber.Oak => 0x2f6b2c, Timber.Beech => 0x4d8a34, Timber.Alder => 0x3f8f6a, Timber.Pine => 0x1f5a4a, Timber.Fir => 0x103a34, Timber.Holm => 0x5c7340, Timber.Palm => 0x9ac030, _ => 0x8a7a6a });
    foreach (var t in plan.Trails) foreach (var q in t) dot(q, 0, 0xffffff);
    foreach (var q in plan.Spots) if (q.Ring == Ring.None) dot(q.At, 1, 0xff40ff);
  }
  // What the survey knows about trees, in numbers.
  static void WoodsInfo() {
    var a = ((ILayeredIsland)S).Atlas; int land = 0, treed = 0, sites;
    var by = new SortedDictionary<int, int>(); var hist = new int[8]; var moist = new int[8]; var soil = new int[8]; var wind = new int[8]; var salt = new int[8]; var fert = new int[8]; var grade = new int[8]; var clear = new int[8]; var shrub = 0;
    for (int i = 0; i < SurveyGrid.Count; i++) { var l = a.Land[i]; if (l.WaterCm > l.BedCm || l.BedCm < 0) continue; land++; var p = a.Regrowth[i]; if (p.Tree != 0) { treed++; by[p.Tree] = by.GetValueOrDefault(p.Tree) + 1; }
      hist[p.Canopy >> 5]++; moist[l.Moisture >> 5]++; soil[Math.Min(7, l.SoilCm / 40)]++; wind[l.Wind >> 5]++; salt[l.Salt >> 5]++; fert[l.Fertility >> 5]++; grade[Math.Min(7, l.Grade / 100)]++; clear[a.Town[i].Clearing >> 5]++; if (p.Shrub != 0) shrub++; }
    sites = a.Regrowth.Sites.Count(s => s.Kind == Feature.Tree);
    Console.WriteLine($"seed {S.Seed} land {land * 16 / 10000f:F1} ha, tree cells {treed}, sites {sites}, stems {S.Trees.Count}, shrub cells {shrub}, heat {S.Climate.HeatC:F1} rain {S.Climate.RainMm:F0} humid {S.Climate.Humidity:F2}");
    void H(string n, int[] h) => Console.WriteLine($"  {n,-9}" + string.Join(" ", h.Select(x => $"{100f * x / land,5:F1}")));
    H("canopy", hist); H("moist", moist); H("soil/40", soil); H("wind", wind); H("salt", salt); H("fert", fert); H("grade/10%", grade); H("clearing", clear);
    Console.WriteLine("  " + string.Join(", ", by.Select(k => $"{FieldGuide.Plant(k.Key).Name} {k.Value}")));
    var hs = S.Trees.Select(t => t.Height).OrderBy(x => x).ToArray(); if (hs.Length > 0) Console.WriteLine($"  heights {hs[0]:F1} {hs[hs.Length / 4]:F1} {hs[hs.Length / 2]:F1} {hs[hs.Length * 3 / 4]:F1} {hs[^1]:F1}");
    var clock = System.Diagnostics.Stopwatch.StartNew(); var w = Woods.For(S); long ms = clock.ElapsedMilliseconds;
    Console.WriteLine($"  woods {w.Count} in {ms} ms, old {w.Trunks.Count(t => t.Surveyed)}, young {w.Trunks.Count(t => t.Young)}; " + string.Join(", ", w.Trunks.GroupBy(t => t.Kind).OrderBy(g => g.Key).Select(g => $"{g.Key} {g.Count()}")));
    var big = w.Trunks.Where(t => !t.Young && !t.Surveyed).Select(t => t.Height).OrderBy(x => x).ToArray(); Console.WriteLine($"  big heights {big[big.Length / 10]:F1} {big[big.Length / 2]:F1} {big[big.Length * 9 / 10]:F1}, mean crown {w.Trunks.Where(t => !t.Young).Average(t => t.Crown):F1}");
    int shaded = 0, dry = 0; for (int i = 0; i < SurveyGrid.Count; i++) { var l = a.Land[i]; if (l.WaterCm > l.BedCm || l.BedCm < 100) continue; dry++; if (w.Canopy(S.Frame.ToWorld(SurveyGrid.At(i))) > .5f) shaded++; }
    Console.WriteLine($"  under crowns {100f * shaded / dry:F0}% of dry land");
  }
  static Forest Trees; static ForestPicker Picker;
  // The leaf pages as the game's ingredients hold them.
  static (byte[], byte[]) Painted(int page) {
    using var file = new BinaryReader(File.OpenRead($"tools/ingredients/Materials/Foliage/{Leaves.Pages[page]}.surface"));
    file.ReadBytes(16); int a = file.ReadInt32(), b = file.ReadInt32(); return (file.ReadBytes(a), file.ReadBytes(b));
  }
  static partial void AddForest(Pack pack, Chunk[] chunks, FrameFacts facts, PigmentRows rows) {
    var woods = RunPlan.For(S, 0).Woods; var stock = new TreeStock(Painted); var spans = new List<double>(); var wanted = Forest.Wanted(woods);
    // Seconds of this one thread, which a busy machine cannot stretch.
    TimeSpan Own() { using var me = System.Diagnostics.Process.GetCurrentProcess(); return me.TotalProcessorTime; }
    var clock = System.Diagnostics.Stopwatch.StartNew(); var start = Own(); double last = 0;
    foreach (int _ in stock.Prepare(wanted)) { double now = clock.Elapsed.TotalMilliseconds; spans.Add(now - last); last = now; }
    var spent = Own() - start; spans.Sort();
    Console.WriteLine($"  forest: stock in {spans.Count} steps, {clock.ElapsedMilliseconds} ms, processor {spent.TotalMilliseconds:F0} ms; step p50 {spans[spans.Count / 2]:F1} p95 {spans[spans.Count * 95 / 100]:F1} p99 {spans[spans.Count * 99 / 100]:F1} worst {spans[^1]:F1} ms");
    clock.Restart(); var trees = Trees = new Forest(woods, stock, p => S.Sample(p).Y); Picker = new ForestPicker(trees); Console.WriteLine($"  forest: {woods.Count} trees set out in {clock.ElapsedMilliseconds} ms");
    foreach (int i in wanted) { var b = stock[i]; Console.WriteLine($"    {b.Habit.Kind,-6} {i % TreeSpecies.Forms} {b.Habit.Height,5:F1} m wide {b.Wide:F1}  {string.Join(" / ", b.Triangles)} triangles, {string.Join(" / ", b.Cards.Select(c => c.ToString("F0")))} m2 of card, {b.Levels.Sum(l => l.Corners.Count * TreeCorner.Bytes + l.Faces.Count * 2) / 1024} KB"); }
    pack.Layout("tree", TreeCorner.Bytes, "\"position\":[4,\"SHORT\",true,0],\"normal\":[4,\"BYTE\",true,8],\"facts\":[4,\"UNSIGNED_BYTE\",true,12],\"uv\":[2,\"UNSIGNED_SHORT\",true,16]");
    pack.Layout("plate", PlateCorner.Bytes, "\"position\":[4,\"FLOAT\",false,0],\"facts\":[4,\"UNSIGNED_BYTE\",true,16],\"more\":[2,\"UNSIGNED_SHORT\",true,20]");
    void Sheet(string name, LeafSheet sheet, int levels, int cell) {
      byte[][] light = new byte[levels][], lie = new byte[levels][]; foreach (bool _ in sheet.Shrink(levels, cell, light, lie)) { }
      pack.Texture(name, "2d", "srgb8", sheet.Size, sheet.Size, 1, light.SelectMany(x => x).ToArray(), "clamp", levels, false); pack.Texture(name + "Lie", "2d", "rgba8", sheet.Size, sheet.Size, 1, lie.SelectMany(x => x).ToArray(), "clamp", levels, false);
    }
    Sheet("_LabBough", stock.Boughs, TreeLeaf.Levels, TreeLeaf.Cell); Sheet("_LabPlate", stock.Plate, TreeStock.Levels, TreeStock.Cell);
    if (Environment.GetEnvironmentVariable("SHEETS") is string sheets) { File.WriteAllBytes(sheets + "/boughs.rgba", stock.Boughs.Light); File.WriteAllBytes(sheets + "/plates.rgba", stock.Plate.Light); }
  }
  // Every camera has its own list of trees, as the game works out each frame.
  static partial void SeeForest(Pack pack) {
    if (Trees == null) return;
    int n = TreeSpecies.Count; var placed = new List<float>[n, 3]; var lists = new List<List<int[]>>[n, 3];
    for (int b = 0; b < n; b++) for (int l = 0; l < 3; l++) { placed[b, l] = new List<float>(); lists[b, l] = new List<List<int[]>>(); }
    var planes = new V4[4]; bool specimens = Environment.GetEnvironmentVariable("SPECIMENS") != null; int row = 0;
    foreach (var cam in Seen) {
      foreach (var l in lists) l.Add(new List<int[]>());
      foreach (var (eye, view, ahead, key) in cam) {
        Picker.Begin(); ForestPicker.Planes(view, planes); Picker.See(eye, planes);
        // The balls that Look.Frame lays its two near shadow maps around.
        Picker.Cast(0, eye + ahead * (15 * .55f), 15 * .8f, key, eye); Picker.Cast(1, eye + ahead * (48 * .55f), 48 * .8f, key, eye);
        Picker.End(); foreach (var l in lists) l[^1].Add(new int[8]);
        var sums = new double[ForestPicker.Lists]; var layers = new double[3];
        foreach (var d in Picker.Draws) {
          var to = placed[d.Build, d.Level]; int pass = ForestPicker.Map(d.List) + 1; var at = lists[d.Build, d.Level][^1][^1]; at[2 * pass] = to.Count / 8; at[2 * pass + 1] = d.Count; to.AddRange(Picker.Placed.Skip(8 * d.From).Take(8 * d.Count));
          sums[d.List] += d.Count * Trees.Stock[d.Build].Triangles[d.Level];
          // How often leaf cards would cover the whole picture, facing every way alike.
          if (pass == 0) for (int k = d.From; k < d.From + d.Count; k++) { var p = Picker.Placed.AsSpan(8 * k, 4); layers[d.Level] += .5 * Trees.Stock[d.Build].Cards[d.Level] * p[3] * p[3] / Math.Max(9, V.DistanceSquared(new V(p[0], p[1] + 8 * p[3], p[2]), eye)) / (4 * MathF.Pow(MathF.Tan(1.05f / 2), 2) * Aspect); }
        }
        if (cam.Count == 1) Console.WriteLine($"  forest seen from {eye.X:F0},{eye.Z:F0}: {Picker.Draws.Count} draws, triangles near {sums[0] / 1000:F0}k middle {sums[1] / 1000:F0}k far {sums[2] / 1000:F0}k, casting {sums[3] / 1000:F0}k + {sums[4] / 1000:F0}k + {sums[5] / 1000:F0}k, cards over the picture {layers[0]:F1} + {layers[1]:F1} + {layers[2]:F1}");
      }
    }
    if (specimens) for (int b = 0; b < n; b++) if (Trees.Stock[b] != null) for (int l = 0; l < 3; l++) { var to = placed[b, l]; int from = to.Count / 8; to.AddRange(new[] { row / 3 * 14f, 300 + l * 60, 0, 1, 0, 1, -1, .5f }); row++; foreach (var c in lists[b, l]) foreach (var f in c) for (int k = 0; k < 4; k++) { f[2 * k] = from; f[2 * k + 1] = 1; } }
    for (int i = 0; i < n; i++) if (Trees.Stock[i] is { } b) for (int l = 0; l < 3; l++) {
      var p = placed[i, l]; if (p.Count == 0) continue; var s = b.Levels[l];
      pack.Listed($"{b.Habit.Kind} {i % 4} {l}", "tree", s.Corners.ToArray(), s.Faces.ToArray(), p.ToArray(), "[" + string.Join(",", lists[i, l].Select(c => "[" + string.Join(",", c.Select(f => "[" + string.Join(",", f) + "]")) + "]")) + "]", "Tree.Tree", "cutout", l == 2 ? "Tree.Shadows_SOLID" : "Tree.Shadows", 3);
    }
    var plates = Trees.Plates(out var faces); pack.Listed("far trees", "plate", plates, faces, new float[0], null, "FarTree.Tree", "cutout", "FarTree.Shadows", 7);
  }
}}
