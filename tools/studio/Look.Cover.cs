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
    string file = Environment.GetEnvironmentVariable("SCANS") ?? ".local/studio/scans/scans.pack"; if (!System.IO.File.Exists(file)) { Console.WriteLine("  no scans at " + file); return null; }
    var scans = new ScanPack(System.IO.File.ReadAllBytes(file)); int size = scans.PageSize, bytes = 0; var at = new int[scans.Mips]; for (int m = 0; m < scans.Mips; m++) { at[m] = bytes; bytes += (size >> m) * (size >> m) * 4 * scans.Pages; }
    foreach (var (name, map, format) in new[] { ("_ScanColour", 0, "srgb8"), ("_ScanSlope", 1, "rgba8") }) {
      var all = new byte[bytes];
      System.Threading.Tasks.Parallel.For(0, scans.Pages, new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = 6 }, page => { var s = scans.Open(map, page);
        foreach (bool ready in s.Decode()) if (ready && s.Level < scans.Mips) { int n = (size >> s.Level) * (size >> s.Level) * 4; Buffer.BlockCopy(s.Texels, 0, all, at[s.Level] + page * n, n); } });
      pack.Texture(name, "array", format, size, size, scans.Pages, all, "clamp", mips: scans.Mips, generate: false, aniso: 4);
    }
    pack.Layout("scan", ScanCorner.Size, "\"position\":[4,\"UNSIGNED_SHORT\",true,0],\"frame\":[4,\"BYTE\",true,8],\"sway\":[4,\"UNSIGNED_BYTE\",true,12],\"uv\":[2,\"UNSIGNED_SHORT\",true,16]");
    return Enumerable.Range(0, scans.Count).Select(scans.Part).ToArray();
  }
  static partial void AddGround(Pack pack, Chunk[] chunks, FrameFacts facts, PigmentRows rows) {
    if (Environment.GetEnvironmentVariable("BARE") != null) return;
    var clock = Stopwatch.StartNew(); var survey = new CoverSurvey(S);
    pack.Layout("blade", BladeCorner.Size, "\"position\":[4,\"UNSIGNED_SHORT\",true,0],\"trait\":[4,\"UNSIGNED_BYTE\",true,8]");
    var blades = new (BladeCorner[] C, int[] F)[CoverBlades.Levels];
    for (int l = 0; l < blades.Length; l++) { CoverBlades.Build(l, out var c, out var f); blades[l] = (c, f.Select(x => (int)x).ToArray()); }
    float lines = float.Parse((Environment.GetEnvironmentVariable("SIZE") ?? "1120x700").Split('x')[1]), pixel = 2 * MathF.Tan(1.05f / 2) / lines;
    clock.Restart(); var stones = Stones.For(S, Run ??= RunPlan.For(S, 0)); Console.WriteLine($"  stones {clock.ElapsedMilliseconds} ms, {stones.All.Count}: " + string.Join(", ", stones.All.GroupBy(s => s.Site).Select(g => $"{g.Key} {g.Count()} up to {g.Max(s => s.Top - s.Y):F1} m")));
    var parts = Scanned(pack); var scatter = new CoverScatter(S, survey, stones);
    for (int cam = 0; cam < Views.Length; cam++) {
      if (!Wanted(cam)) continue;
      var (eye, look) = Views[cam]; clock.Restart(); while (!scatter.Follow(new Point(eye.X, eye.Z), 1024)) { } long laid = clock.ElapsedMilliseconds; var map = new CoverMap(survey); clock.Restart(); map.Fill(new Point(eye.X, eye.Z)); long ms = clock.ElapsedMilliseconds;
      pack.Texture("_LabLay", "2d", "rgba16h", CoverMap.Side, CoverMap.Side, 1, MemoryMarshal.AsBytes(map.Lay.AsSpan()), generate: false, cam: cam);
      pack.Texture("_LabFacts", "2d", "rgba8", CoverMap.Side, CoverMap.Side, 1, map.Facts, generate: false, cam: cam);
      pack.Texture("_LabSward", "2d", "rgba8", CoverMap.Side, CoverMap.Side, 1, map.Sward, generate: false, cam: cam);
      var tiles = new List<V>[CoverBlades.Levels]; for (int l = 0; l < tiles.Length; l++) tiles[l] = new List<V>();
      CoverBlades.Choose(eye, map, InFront(eye, look), tiles);
      var extra = new float[36]; extra[0] = pixel; for (int k = 0; k < 8; k++) { extra[4 + 4 * k + 1] = -999; extra[4 + 4 * k + 3] = .5f; }
      long total = 0;
      for (int l = 0; l < tiles.Length; l++) {
        var placed = tiles[l].SelectMany(t => new[] { t.X, t.Y, t.Z, 1, 0, 1, 0, 0 }).ToArray(); total += tiles[l].Count * (long)blades[l].F.Length / 3;
        pack.Mesh("blades " + l, "blade", blades[l].C, blades[l].F, default, default, "Cover.Blade", "opaque", twosided: true, placed: placed, everywhere: true, cam: cam, extra: extra);
      }
      long things = 0, faces = 0; int draws = 0; var sorted = Enumerable.Range(0, 3 * Scans.Count).Select(_ => new List<Strewn>()).ToArray();
      if (parts != null) {
        var inside = InFront(eye, look); scatter.Choose(eye, (at, r) => inside(at - new V(r, r, r), at + new V(r, r, r)), sorted);
        for (int k = 0; k < sorted.Length; k++) if (sorted[k].Count > 0) {
          var scan = Scans.At(k / 3); var level = parts[k / 3].Levels[k % 3]; var (slice, moss) = CoverScatter.Grain(scan.Kind); string leaves = scan.Cutout ? "_LEAVES" : "";
          pack.Mesh(scan.Name + " " + k % 3, "scan", level.Corners, level.Indices.Select(x => (int)x).ToArray(), default, default, "Rock.Rock" + leaves, scan.Cutout ? "cutout" : "opaque", scan.MaxY > .25f ? "Rock.Shadows" + leaves : null, scan.Cutout,
            placed: sorted[k].SelectMany(t => new[] { t.At.X, t.At.Y, t.At.Z, t.Size, MathF.Sin(t.Yaw), MathF.Cos(t.Yaw), 0, 0 }).ToArray(), everywhere: true, cam: cam,
            extra: new[] { scan.MinX, scan.MinY, scan.MinZ, parts[k / 3].Page, scan.MaxX - scan.MinX, scan.MaxY - scan.MinY, scan.MaxZ - scan.MinZ, scan.Cutout ? 1 : 0, slice, moss, 0, 0, 0, 0, 0, 0 });
          things += sorted[k].Count; faces += sorted[k].Count * (long)level.Indices.Length / 3; draws++;
        }
      }
      Console.WriteLine($"  strewn {laid} ms, {scatter.All.Count()} laid: " + string.Join(", ", scatter.All.GroupBy(t => Scans.At(t.Part).Kind).Select(g => $"{g.Key} {g.Count()}")) + $"; {things} seen, {faces} triangles, {draws} draws");
      Console.WriteLine($"  cover for camera {cam}: map {ms} ms, tiles {string.Join("/", tiles.Select(t => t.Count))}, {total} blade triangles");
    }
  }
}}
