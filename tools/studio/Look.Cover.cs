using System; using System.Collections.Generic; using System.Diagnostics; using System.Linq; using System.Runtime.InteropServices;
using Labyrinth.Art; using Labyrinth.Contracts; using Labyrinth.Rendering;
using V = System.Numerics.Vector3; using M = System.Numerics.Matrix4x4;
namespace Studio {
// Grass, undergrowth, rocks and driftwood, chosen for each camera by the
// game's own rules.
internal static partial class Shot {
  static Func<V, V, bool> InFront(V eye, V look) => InFront(M.CreateLookAtLeftHanded(eye, look, V.UnitY) * Lens(Aspect));
  static Func<V, V, bool> InFront(M view) {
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
  // A clip reuses each plant and blade mesh. Keep the range of copies
  // selected in each frame, sharing consecutive identical sets.
  sealed class Sightings {
    readonly List<float> placed = new();
    readonly int[] ranges;
    int start; bool changes;
    public Sightings(int pictures) { ranges = new int[2 * pictures]; }
    public void Place(V p, float size = 1, float yaw = 0) {
      placed.Add(p.X); placed.Add(p.Y); placed.Add(p.Z); placed.Add(size);
      placed.Add(MathF.Sin(yaw)); placed.Add(MathF.Cos(yaw)); placed.Add(0); placed.Add(0);
    }
    public void Finish(int frame) {
      int i = frame * 2, count = placed.Count - start;
      ranges[i] = start / 8; ranges[i + 1] = count / 8; Count += count / 8;
      if (frame > 0 && ranges[i + 1] == ranges[i - 1]) {
        var all = CollectionsMarshal.AsSpan(placed);
        if (all.Slice(start).SequenceEqual(all.Slice(start - count, count))) {
          placed.RemoveRange(start, count); ranges[i] = ranges[i - 2]; return;
        }
      }
      changes |= frame > 0; start = placed.Count;
    }
    public long Count { get; private set; }
    public (float[] Copies, string Range) Bind(Pack pack) =>
      (placed.ToArray(), changes ? $"\"sightings\":{pack.Put(ranges)}" : null);
  }

  // The cover map wraps every 96 metres. When the eye changes cells,
  // only the new strips need storing. The viewer can replay them at
  // any point in a take, including after jumping to an earlier frame.
  static void Shift(Pack pack, CoverMap map, int cam, int frame, V from, V to) {
    const int side = CoverMap.Side;
    int Origin(float x) => (int)MathF.Floor(x / CoverMap.Texel) - side / 2;
    void Patch(int x, int z, int width, int depth) {
      long Rows<T>(T[] source) where T : struct {
        var strip = new T[4 * width * depth];
        for (int j = 0; j < depth; ++j)
          Array.Copy(source, 4 * ((z + j) * side + x), strip, 4 * j * width, 4 * width);
        return pack.Put(strip);
      }
      pack.Strips.Add($"[{cam},{frame},{x},{z},{width},{depth},{Rows(map.Lay)},{Rows(map.Facts)},{Rows(map.Sward)}]");
    }
    void Enter(int a, int b, bool across) {
      int n = Math.Abs(b - a), first = (Math.Min(a, b) % side + side) % side;
      void Store(int low, int length) {
        if (across) Patch(low, 0, length, side);
        else Patch(0, low, side, length);
      }
      if (n == 0) return;
      Store(first, Math.Min(n, side - first));
      if (first + n > side) Store(0, first + n - side);
    }
    int x0 = Origin(from.X), x1 = Origin(to.X), z0 = Origin(from.Z), z1 = Origin(to.Z);
    if (Math.Abs(x1 - x0) >= side || Math.Abs(z1 - z0) >= side) Patch(0, 0, side, side);
    else { Enter(x0, x1, true); Enter(z0, z1, false); }
  }

  static List<(Point, Point)> SlabCuts;
  static partial void AddGround(Pack pack, Chunk[] chunks, FrameFacts facts, PigmentRows rows) {
    if (Environment.GetEnvironmentVariable("BARE") != null) return;
    var paving = SlabCuts == null ? null : new CourtPaving(SlabCuts, chunks);
    pack.Texture("_LabPaving", "2d", "rgba8", paving?.Width ?? 1, paving?.Height ?? 1, 1, paving?.Stones ?? new byte[4], "clamp", generate: false);
    var clock = Stopwatch.StartNew(); var survey = new CoverSurvey(S, Run ??= ThisRun()); PuzzleStage.Clear(survey, Run);
    pack.Layout("blade", BladeCorner.Size, "\"position\":[4,\"UNSIGNED_SHORT\",true,0],\"trait\":[4,\"UNSIGNED_BYTE\",true,8]");
    var blades = new (BladeCorner[] C, int[] F)[CoverBlades.Levels];
    for (int l = 0; l < blades.Length; l++) { CoverBlades.Build(l, out var c, out var f); blades[l] = (c, f.Select(x => (int)x).ToArray()); }
    var tufts = Enumerable.Range(0, CoverBlades.TuftLevels).Select(l => { CoverBlades.BuildTufts(l, out var c, out var f); return (C: c, F: f.Select(x => (int)x).ToArray()); }).ToArray();
    float lines = float.Parse((Environment.GetEnvironmentVariable("SIZE") ?? "1120x700").Split('x')[1]), pixel = 2 * HalfField / lines;
    clock.Restart(); var stones = Stones.For(S, Run ??= ThisRun()); Console.WriteLine($"  stones {clock.ElapsedMilliseconds} ms, {stones.All.Count}: " + string.Join(", ", stones.All.GroupBy(s => s.Site).Select(g => $"{g.Key} {g.Count()} up to {g.Max(s => s.Top - s.Y):F1} m")));
    var parts = Scanned(pack); var scatter = new CoverScatter(S, survey, stones);
    pack.Layout("plant", PlantCorner.Size, "\"position\":[4,\"SHORT\",true,0],\"normal\":[4,\"BYTE\",true,8],\"along\":[4,\"BYTE\",true,12],\"trait\":[4,\"UNSIGNED_BYTE\",true,16],\"uv\":[2,\"UNSIGNED_SHORT\",true,20]");
    for (int cam = 0; cam < Views.Length; cam++) {
      if (!Wanted(cam)) continue;
      var frames = Seen[cam]; var start = frames[0].Eye;
      int pictures = frames.All(f => f.Eye == start && f.View == frames[0].View) ? 1 : frames.Count;
      var map = new CoverMap(survey); clock.Restart(); map.Fill(new Point(start.X, start.Z)); long ms = clock.ElapsedMilliseconds;
      pack.Texture("_LabLay", "2d", "rgba16h", CoverMap.Side, CoverMap.Side, 1, MemoryMarshal.AsBytes(map.Lay.AsSpan()), generate: false, cam: cam);
      pack.Texture("_LabFacts", "2d", "rgba8", CoverMap.Side, CoverMap.Side, 1, map.Facts, generate: false, cam: cam);
      pack.Texture("_LabSward", "2d", "rgba8", CoverMap.Side, CoverMap.Side, 1, map.Sward, generate: false, cam: cam);
      var tiles = Enumerable.Range(0, CoverBlades.Levels).Select(_ => new List<V>()).ToArray();
      var sorted = Enumerable.Range(0, 3 * Strewn.Kinds).Select(_ => new List<Strewn>()).ToArray();
      var grass = tiles.Select(_ => new Sightings(pictures)).ToArray();
      var items = sorted.Select(_ => new Sightings(pictures)).ToArray();
      clock.Restart();
      for (int k = 0; k < pictures; k++) {
        var (eye, view, _, _) = frames[k];
        var ground = new Point(eye.X, eye.Z);
        if (k > 0 && map.Follow(ground, int.MaxValue, out bool changed) && changed)
          Shift(pack, map, cam, k, frames[k - 1].Eye, eye);
        while (!scatter.Follow(ground, 1024)) { }
        Land.Look(new V(1e9f)); Land.Look(eye); var front = InFront(view);
        CoverBlades.Choose(eye, map, (low, high) => front(low, high) && !Land.Hides(low, high), tiles);
        scatter.Choose(eye, (at, r) => front(at - new V(r), at + new V(r)), sorted);
        for (int l = 0; l < tiles.Length; l++) {
          foreach (var t in tiles[l]) grass[l].Place(t);
          grass[l].Finish(k);
        }
        for (int l = 0; l < sorted.Length; l++) {
          foreach (var t in sorted[l]) items[l].Place(t.At, t.Size, t.Yaw);
          items[l].Finish(k);
        }
      }
      long laid = clock.ElapsedMilliseconds;
      var extra = new float[40]; extra[0] = pixel; extra[5] = -999; for (int k = 0; k < 8; k++) { extra[8 + 4 * k + 1] = -999; extra[8 + 4 * k + 3] = .5f; }
      long total = 0;
      if (paving != null) { extra[1] = 1; extra[2] = paving.Low.X; extra[3] = paving.Low.Z; }
      for (int l = 0; l < tiles.Length; l++) {
        var (placed, range) = grass[l].Bind(pack);
        total += grass[l].Count * blades[l].F.Length / 3;
        pack.Mesh("blades " + l, "blade", blades[l].C, blades[l].F, default, default, "Cover.Blade", "opaque", twosided: true, placed: placed, everywhere: true, cam: cam, at: range, extra: extra);
        if (l >= tufts.Length) continue;
        pack.Mesh("tufts " + l, "blade", tufts[l].C, tufts[l].F, default, default, "Cover.Blade_TUFTS", "cutout", twosided: true, placed: placed, everywhere: true, cam: cam, at: range, extra: extra); total += grass[l].Count * tufts[l].F.Length / 3;
      }
      long things = 0, faces = 0, green = 0; int groups = 0;
      for (int k = 0; k < items.Length; k++) {
        var (placed, range) = items[k].Bind(pack);
        if (placed.Length == 0) continue;
        things += items[k].Count;
        if (k / 3 >= Scans.Count) {
          var kind = (PlantKind)(k / 3 - Scans.Count); CoverPlants.Build(kind, k % 3, out var c, out var f); green += items[k].Count * f.Length / 3; groups++;
          pack.Mesh(kind + " " + k % 3, "plant", c, f.Select(x => (int)x).ToArray(), default, default, "Plant.Plant", "cutout", CoverPlants.At(kind).Casts ? "Plant.Shadows" : null, true, placed: placed, everywhere: true, cam: cam, at: range, extra: extra.Skip(4).Concat(new float[4]).ToArray());
          continue;
        }
        if (parts == null) continue;
        var scan = Scans.At(k / 3); var level = parts[k / 3].Levels[k % 3]; var (slice, moss) = CoverScatter.Grain(scan.Kind); string leaves = scan.Cutout ? "_LEAVES" : "";
        pack.Mesh(scan.Name + " " + k % 3, "scan", level.Corners, level.Indices.Select(x => (int)x).ToArray(), default, default, "Rock.Rock" + leaves, scan.Cutout ? "cutout" : "opaque", scan.MaxY > .25f ? "Rock.Shadows" + leaves : null, scan.Cutout,
          placed: placed, everywhere: true, cam: cam, at: range,
          extra: new[] { scan.MinX, scan.MinY, scan.MinZ, parts[k / 3].Page, scan.MaxX - scan.MinX, scan.MaxY - scan.MinY, scan.MaxZ - scan.MinZ, scan.Cutout ? 1 : 0, slice, moss, 0, 0, 0, 0, 0, 0 });
        faces += items[k].Count * level.Indices.Length / 3; groups++;
      }
      Console.WriteLine($"  strewn {laid} ms, {scatter.All.Count()} laid: " + string.Join(", ", scatter.All.GroupBy(t => t.Planted ? ((PlantKind)(t.Part - Scans.Count)).ToString() : Scans.At(t.Part).Kind.ToString()).Select(g => $"{g.Key} {g.Count()}")) + $"; {things} seen, {faces} scan and {green} leaf triangles, {groups} groups over {pictures} view(s)");
      Console.WriteLine($"  cover for camera {cam}: map {ms} ms, tiles {string.Join("/", tiles.Select(t => t.Count))}, {total} blade triangles over {pictures} picture(s)");
    }
  }
}}
