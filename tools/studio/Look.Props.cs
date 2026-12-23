using System; using System.Collections.Generic; using System.Linq;
using Labyrinth.Art; using Labyrinth.Contracts; using Labyrinth.Rendering;
using V = System.Numerics.Vector3;
namespace Studio {
// Barrels, crates and gear in the town and on the quay, chosen for each camera
// by the game's own rules. The painted pages come with the ground cover.
internal static partial class Shot {
  static partial void AddProps(Pack pack, Chunk[] chunks, FrameFacts facts, PigmentRows rows) {
    if (Environment.GetEnvironmentVariable("BARE") != null) return;
    string file = Environment.GetEnvironmentVariable("SCANS") ?? "tools/ingredients/Scans/scans.pack";
    if (!System.IO.File.Exists(file)) { Console.WriteLine("  no props without " + file); return; }
    var scans = new ScanPack(System.IO.File.ReadAllBytes(file)); var laid = Props.For(S, Run ??= RunPlan.For(S, 0)); var yards = Props.Yards(laid); var parts = new Dictionary<int, ScanPart>();
    Console.WriteLine($"  props, {laid.Count} laid: " + string.Join(", ", laid.GroupBy(t => Scans.At(t.Part).Name).OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => $"{g.Key} {g.Count()}")));
    if (Environment.GetEnvironmentVariable("LIST") != null) foreach (var t in laid) Console.WriteLine($"    {Scans.At(t.Part).Name} {t.At.X:F1},{t.At.Z:F1} height {t.At.Y:F2} yaw {t.Yaw:F2} size {t.Size:F2}");
    for (int cam = 0; cam < Views.Length; cam++) {
      if (!Wanted(cam)) continue;
      var (eye, look) = Views[cam]; var inside = InFront(eye, look); bool Near(Strewn t) => (t.At - eye).Length() < MathF.Min(130, 2 * t.Reach) && inside(t.At - new V(t.Girth + .5f), t.At + new V(t.Girth + .5f)); long faces = 0; int draws = 0, seen = 0;
      foreach (var group in laid.Select((t, i) => (Thing: t, Yard: yards[i])).Where(x => Near(x.Thing))
                                .GroupBy(x => Props.Call(x.Thing, x.Yard, (x.Thing.At - eye).Length()), x => x.Thing).OrderBy(g => g.Key)) {
        int kind = group.Key % (3 * Scans.Count), i = kind / 3; var scan = Scans.At(i); if (!parts.TryGetValue(i, out var part)) parts.Add(i, part = scans.Part(i)); var level = part.Levels[kind % 3]; var grain = Props.Grain(i);
        pack.Mesh(scan.Name + " prop " + kind % 3, "scan", level.Corners, level.Indices.Select(x => (int)x).ToArray(), default, default, "Rock.Rock", "opaque", "Rock.Shadows",
          placed: group.SelectMany(t => new[] { t.At.X, t.At.Y, t.At.Z, t.Size, MathF.Sin(t.Yaw), MathF.Cos(t.Yaw), 0, 0 }).ToArray(), everywhere: true, cam: cam,
          extra: new[] { scan.MinX, scan.MinY, scan.MinZ, part.Page, scan.MaxX - scan.MinX, scan.MaxY - scan.MinY, scan.MaxZ - scan.MinZ, 0, grain.X, grain.Y, grain.Z, grain.W, 0, 0, 0, 0 });
        seen += group.Count(); faces += group.Count() * (long)level.Indices.Length / 3; draws++;
      }
      Console.WriteLine($"  props for {Names[cam]}: {seen} seen, {faces} triangles, {draws} draws");
    }
  }
}}
