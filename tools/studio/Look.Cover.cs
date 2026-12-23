using System; using System.Collections.Generic; using System.Diagnostics; using System.Linq; using System.Runtime.InteropServices;
using Labyrinth.Art; using Labyrinth.Contracts; using Labyrinth.Rendering;
using V = System.Numerics.Vector3; using M = System.Numerics.Matrix4x4;
namespace Studio {
// Grass, undergrowth, rocks and driftwood, chosen for each camera by the
// game's own rules.
internal static partial class Shot {
  static Func<V, V, bool> InFront(V eye, V look) {
    var view = M.CreateLookAtLeftHanded(eye, look, V.UnitY) * M.CreatePerspectiveFieldOfViewLeftHanded(1.05f, Aspect, .08f, 6000);
    return (low, high) => {
      for (int side = 0; side < 5; side++) {
        bool any = false;
        for (int i = 0; i < 8 && !any; i++) {
          var c = System.Numerics.Vector4.Transform(new V((i & 1) == 0 ? low.X : high.X, (i & 2) == 0 ? low.Y : high.Y, (i & 4) == 0 ? low.Z : high.Z), view);
          any = side == 0 ? c.X > -c.W : side == 1 ? c.X < c.W : side == 2 ? c.Y > -c.W : side == 3 ? c.Y < c.W : c.W > 0;
        }
        if (!any) return false;
      }
      return true;
    };
  }
  // The pack of scans as plain pixels, every mip its own.
  static ScanPart[] Scanned(Pack pack) {
    string file = Environment.GetEnvironmentVariable("SCANS") ?? new[] { "tools/ingredients/Scans/scans.pack", ".local/studio/scans/scans.pack" }.FirstOrDefault(System.IO.File.Exists); if (file == null) { Console.WriteLine("  no scans"); return null; }
    var scans = new ScanPack(System.IO.File.ReadAllBytes(file)); const int levels = 9; int pages = scans.Pages.Count;
    foreach (var (name, second, format) in new[] { ("_ScanColour", false, "srgb8"), ("_ScanSlope", true, "rgba8") }) {
      int size = new SurfaceStream(second ? scans.Pages[0].Relief : scans.Pages[0].Colour, 0).Size, bytes = 0; var at = new int[levels]; for (int m = 0; m < levels; m++) { at[m] = bytes; bytes += (size >> m) * (size >> m) * 4 * pages; }
      var all = new byte[bytes];
      System.Threading.Tasks.Parallel.For(0, pages, new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = 6 }, page => { var s = new SurfaceStream(second ? scans.Pages[page].Relief : scans.Pages[page].Colour, 0);
        foreach (bool ready in s.Decode()) if (ready && s.Level < levels) { int n = (size >> s.Level) * (size >> s.Level) * 4; Buffer.BlockCopy(s.Texels, 0, all, at[s.Level] + page * n, n); } });
      pack.Texture(name, "array", format, size, size, pages, all, "clamp", mips: levels, generate: false, aniso: 4);
    }
    pack.Layout("scan", ScanCorner.Size, "\"position\":[4,\"UNSIGNED_SHORT\",true,0],\"frame\":[4,\"BYTE\",true,8],\"sway\":[4,\"UNSIGNED_BYTE\",true,12],\"uv\":[2,\"UNSIGNED_SHORT\",true,16]");
    return Enumerable.Range(0, scans.Count).Select(scans.Part).ToArray();
  }
  static partial void AddGround(Pack pack, Chunk[] chunks, FrameFacts facts, PigmentRows rows) {
    if (Environment.GetEnvironmentVariable("BARE") != null) return;
    var clock = Stopwatch.StartNew(); var survey = new CoverSurvey(S, Run ??= ThisRun()); PuzzleStage.Clear(survey, Run);
    pack.Layout("blade", BladeCorner.Size, "\"position\":[4,\"UNSIGNED_SHORT\",true,0],\"trait\":[4,\"UNSIGNED_BYTE\",true,8]");
    var blades = new (BladeCorner[] C, int[] F)[CoverBlades.Levels];
    for (int l = 0; l < blades.Length; l++) { CoverBlades.Build(l, out var c, out var f); blades[l] = (c, f.Select(x => (int)x).ToArray()); }
    var tufts = Enumerable.Range(0, CoverBlades.TuftLevels).Select(l => { CoverBlades.BuildTufts(l, out var c, out var f); return (C: c, F: f.Select(x => (int)x).ToArray()); }).ToArray();
    float lines = float.Parse((Environment.GetEnvironmentVariable("SIZE") ?? "1120x700").Split('x')[1]), pixel = 2 * MathF.Tan(1.05f / 2) / lines;
    clock.Restart(); var stones = Stones.For(S, Run ??= ThisRun()); Console.WriteLine($"  stones {clock.ElapsedMilliseconds} ms, {stones.All.Count}: " + string.Join(", ", stones.All.GroupBy(s => s.Site).Select(g => $"{g.Key} {g.Count()} up to {g.Max(s => s.Top - s.Y):F1} m")));
    var parts = Scanned(pack); var scatter = new CoverScatter(S, survey, stones);
    pack.Layout("plant", PlantCorner.Size, "\"position\":[4,\"SHORT\",true,0],\"normal\":[4,\"BYTE\",true,8],\"along\":[4,\"BYTE\",true,12],\"trait\":[4,\"UNSIGNED_BYTE\",true,16],\"uv\":[2,\"UNSIGNED_SHORT\",true,20]");
    for (int cam = 0; cam < Views.Length; cam++) {
      if (!Wanted(cam)) continue;
      var (eye, look) = Views[cam]; clock.Restart(); while (!scatter.Follow(new Point(eye.X, eye.Z), 1024)) { } long laid = clock.ElapsedMilliseconds; var map = new CoverMap(survey); clock.Restart(); map.Fill(new Point(eye.X, eye.Z)); long ms = clock.ElapsedMilliseconds;
      pack.Texture("_LabLay", "2d", "rgba16h", CoverMap.Side, CoverMap.Side, 1, MemoryMarshal.AsBytes(map.Lay.AsSpan()), generate: false, cam: cam);
      pack.Texture("_LabFacts", "2d", "rgba8", CoverMap.Side, CoverMap.Side, 1, map.Facts, generate: false, cam: cam);
      pack.Texture("_LabSward", "2d", "rgba8", CoverMap.Side, CoverMap.Side, 1, map.Sward, generate: false, cam: cam);
      var tiles = new List<V>[CoverBlades.Levels]; for (int l = 0; l < tiles.Length; l++) tiles[l] = new List<V>();
      Land.Look(new V(1e9f)); Land.Look(eye); var front = InFront(eye, look); bool one = Film(cam).Pictures <= 1;
      CoverBlades.Choose(eye, map, (low, high) => front(low, high) && !(one && Land.Hides(low, high)), tiles);
      // Grass behind the walls of the maze, which the game leaves out, has a name of its own: {"walls":0} draws it.
      var behind = new List<V>[CoverBlades.Levels]; for (int l = 0; l < behind.Length; l++) behind[l] = new List<V>();
      if (one && BehindWalls != null) { BehindWalls.Look(eye, V.UnitY, 170); CoverBlades.Choose(eye, map, (low, high) => front(low, high) && !Land.Hides(low, high) && BehindWalls.Hides(low, high), behind); }
      var extra = new float[40]; extra[0] = pixel; extra[5] = -999; for (int k = 0; k < 8; k++) { extra[8 + 4 * k + 1] = -999; extra[8 + 4 * k + 3] = .5f; }
      long total = 0;
      for (int l = 0; l < tiles.Length; l++) {
        tiles[l] = tiles[l].Except(behind[l]).ToList(); var placed = tiles[l].SelectMany(t => new[] { t.X, t.Y, t.Z, 1, 0, 1, 0, 0 }).ToArray(); total += tiles[l].Count * (long)blades[l].F.Length / 3;
        var hidden = behind[l].SelectMany(t => new[] { t.X, t.Y, t.Z, 1, 0, 1, 0, 0 }).ToArray(); if (hidden.Length > 0) Console.WriteLine($"  walls hide {behind[l].Count} tiles of grass of {behind[l].Count + tiles[l].Count} at level {l} from {Names[cam]}");
        pack.Mesh("behind walls blades " + l, "blade", blades[l].C, blades[l].F, default, default, "Cover.Blade", "opaque", twosided: true, placed: hidden, everywhere: true, cam: cam, extra: extra);
        if (l < tufts.Length) pack.Mesh("behind walls tufts " + l, "blade", tufts[l].C, tufts[l].F, default, default, "Cover.Blade_TUFTS", "cutout", twosided: true, placed: hidden, everywhere: true, cam: cam, extra: extra);
        pack.Mesh("blades " + l, "blade", blades[l].C, blades[l].F, default, default, "Cover.Blade", "opaque", twosided: true, placed: placed, everywhere: true, cam: cam, extra: extra);
        if (l >= tufts.Length) continue;
        pack.Mesh("tufts " + l, "blade", tufts[l].C, tufts[l].F, default, default, "Cover.Blade_TUFTS", "cutout", twosided: true, placed: placed, everywhere: true, cam: cam, extra: extra); total += tiles[l].Count * (long)tufts[l].F.Length / 3;
      }
      long things = 0, faces = 0, green = 0; int draws = 0; var sorted = Enumerable.Range(0, 3 * Strewn.Kinds).Select(_ => new List<Strewn>()).ToArray();
      var inside = InFront(eye, look); scatter.Choose(eye, (at, r) => inside(at - new V(r, r, r), at + new V(r, r, r)), sorted);
      for (int k = 0; k < sorted.Length; k++) {
        if (sorted[k].Count == 0) continue;
        var placed = sorted[k].SelectMany(t => new[] { t.At.X, t.At.Y, t.At.Z, t.Size, MathF.Sin(t.Yaw), MathF.Cos(t.Yaw), 0, 0 }).ToArray(); things += sorted[k].Count;
        if (k / 3 >= Scans.Count) {
          var kind = (PlantKind)(k / 3 - Scans.Count); CoverPlants.Build(kind, k % 3, out var c, out var f); green += sorted[k].Count * (long)f.Length / 3; draws++;
          pack.Mesh(kind + " " + k % 3, "plant", c, f.Select(x => (int)x).ToArray(), default, default, "Plant.Plant", "cutout", CoverPlants.At(kind).Casts ? "Plant.Shadows" : null, true, placed: placed, everywhere: true, cam: cam, extra: extra.Skip(4).Concat(new float[4]).ToArray());
          continue;
        }
        if (parts == null) continue;
        var scan = Scans.At(k / 3); var level = parts[k / 3].Levels[k % 3]; var (slice, moss) = CoverScatter.Grain(scan.Kind); string leaves = scan.Cutout ? "_LEAVES" : "";
        pack.Mesh(scan.Name + " " + k % 3, "scan", level.Corners, level.Indices.Select(x => (int)x).ToArray(), default, default, "Rock.Rock" + leaves, scan.Cutout ? "cutout" : "opaque", scan.MaxY > .25f ? "Rock.Shadows" + leaves : null, scan.Cutout,
          placed: placed, everywhere: true, cam: cam,
          extra: new[] { scan.MinX, scan.MinY, scan.MinZ, parts[k / 3].Page, scan.MaxX - scan.MinX, scan.MaxY - scan.MinY, scan.MaxZ - scan.MinZ, scan.Cutout ? 1 : 0, slice, moss, 0, 0, 0, 0, 0, 0 });
        faces += sorted[k].Count * (long)level.Indices.Length / 3; draws++;
      }
      Console.WriteLine($"  strewn {laid} ms, {scatter.All.Count()} laid: " + string.Join(", ", scatter.All.GroupBy(t => t.Planted ? ((PlantKind)(t.Part - Scans.Count)).ToString() : Scans.At(t.Part).Kind.ToString()).Select(g => $"{g.Key} {g.Count()}")) + $"; {things} seen, {faces} scan and {green} leaf triangles, {draws} draws");
      Console.WriteLine($"  cover for camera {cam}: map {ms} ms, tiles {string.Join("/", tiles.Select(t => t.Count))}, {total} blade triangles");
    }
  }
}}
