using System; using System.Collections.Generic; using System.IO; using System.Linq;
using Labyrinth.Art; using Labyrinth.Contracts; using Labyrinth.Rendering; using Labyrinth.World;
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
}}
