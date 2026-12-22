using System; using System.Collections.Generic; using System.IO; using System.Linq; using Labyrinth.Contracts; using Labyrinth.Rendering; using V = System.Numerics.Vector3;
namespace Studio {
internal static partial class Shot {
  // What the walls of the maze hide from each camera, if the courts were put together in blocks of three by three, two by two or one
  // by one: "studio OUT SEED PAGE hidden CAMERAS". No picture. Near enough to choose by: triangles go by their middle.
  static void Hidden(string file) {
    var plan = RunPlan.For(S); var maze = new MazeDrawing(plan, S).Finish(); var sight = maze.Sight;
    var tris = new List<(V At, V High, V Low, int Kind)>(); // 0 stone that casts, 1 fine stone, 2 bark and hedge, 3 leaves, 4 sprigs
    foreach (var bed in maze.Beds) {
      void Put(Func<int, V> at, IReadOnlyList<int> faces, int kind) { for (int i = 0; i < faces.Count; i += 3) { V a = at(faces[i]), b = at(faces[i + 1]), c = at(faces[i + 2]); tris.Add(((a + b + c) / 3 + bed.Origin, V.Max(a, V.Max(b, c)) + bed.Origin, V.Min(a, V.Min(b, c)) + bed.Origin, kind)); } }
      Put(i => bed.Core.Vertices[i].Position, bed.Core.Indices, 0); Put(i => bed.Fine.Vertices[i].Position, bed.Fine.Indices, 1);
      Put(i => bed.Solid.Corners[i].Position, bed.Solid.Faces, 2); Put(i => bed.Cards.Corners[i].Position, bed.Cards.Faces, 3); Put(i => bed.Close.Corners[i].Position, bed.Close.Faces, 4);
    }
    var cams = File.ReadAllLines(file).Where(l => l.Length > 0 && l[0] != '#').Select(l => l.Split(' ', StringSplitOptions.RemoveEmptyEntries)).ToArray();
    Console.WriteLine($"{plan.Maze.Bays.Count} courts, {tris.Count} triangles");
    foreach (int span in new[] { 3, 2, 1 }) {
      float side = Maze.Pitch * span;
      var blocks = tris.GroupBy(t => (X: MathF.Floor(t.At.X / side), Z: MathF.Floor(t.At.Z / side), Growth: t.Kind > 1)).Select(g => {
        var looks = g.GroupBy(t => (MathF.Floor(t.At.X / 4), MathF.Floor(t.At.Z / 4))).SelectMany(q => { var hi = q.MaxBy(t => t.High.Y); var lo = q.MinBy(t => t.Low.Y); return new[] { new V(hi.At.X, hi.High.Y, hi.At.Z), new V(lo.At.X, lo.Low.Y, lo.At.Z) }; }).ToArray();
        V low = new V(1e9f), high = new V(-1e9f); var of = new int[5]; foreach (var t in g) { low = V.Min(low, t.Low); high = V.Max(high, t.High); of[t.Kind]++; }
        return (looks, low, high, of);
      }).ToArray();
      foreach (var c in cams) {
        V eye = Spot(c[1], c[2]), way = V.Normalize(Spot(c[3], c[4]) - eye), right = V.Normalize(V.Cross(V.UnitY, way)), up = V.Cross(way, right); float tall = MathF.Tan(1.05f / 2), wide = tall * Aspect;
        bool Ahead(V low, V high) { int l = 0, r = 0, b = 0, t = 0, n = 0; for (int i = 0; i < 8; i++) { V p = new V((i & 1) == 0 ? low.X : high.X, (i & 2) == 0 ? low.Y : high.Y, (i & 4) == 0 ? low.Z : high.Z) - eye; float z = V.Dot(p, way), x = V.Dot(p, right), y = V.Dot(p, up); if (z < 0) n++; if (x < -wide * z) l++; if (x > wide * z) r++; if (y < -tall * z) b++; if (y > tall * z) t++; } return l < 8 && r < 8 && b < 8 && t < 8 && n < 8; }
        int seen = 0, ahead = 0, draws = 0; var sum = new int[5]; var cast = 0;
        foreach (var b in blocks) {
          float metres = V.Distance(eye, V.Clamp(eye, b.low, b.high)); if (metres > 0 && b.looks.All(l => sight.Hidden(eye, l))) continue;
          seen++; if (metres < 45) cast += b.of[0] + b.of[2]; if (!Ahead(b.low, b.high)) continue; ahead++;
          for (int k = 0; k < 5; k++) if (b.of[k] > 0 && (k != 4 || metres < 39) && (k < 2 || metres < Mantle.Thin)) { sum[k] += b.of[k]; draws++; }
        }
        Console.WriteLine($"{span}x{span} {c[0],-10} {blocks.Length} blocks, {seen} not behind walls, {ahead} ahead, {draws} draws; stone {sum[0]} fine {sum[1]} bark {sum[2]} leaves {sum[3]} sprigs {sum[4]}; casts within 45 m {cast}");
      }
    }
  }
}}
