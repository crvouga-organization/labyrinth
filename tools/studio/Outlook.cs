using System; using System.Collections.Generic; using System.Linq;
using Labyrinth.Contracts;
namespace Studio {
internal static partial class Shot {
  // studio OUT SEED PAGE outlook: what of the old works can be seen from the road out of town, and what hides the rest.
  // Each wall of the maze is one mark, 30 cm under its top. Land or a tree's crown can stand before it.
  static void Outlook() {
    var plan = ThisRun(); var maze = plan.Maze; var woods = plan.Woods;
    var marks = S.FittedWalls().Where(w => maze.Find(w.Center) >= 0).ToArray();
    const float cell = 16; var grid = new Dictionary<(int, int), List<Trunk>>();
    for (int i = 0; i < woods.Count; i++) { var t = woods[i]; var key = ((int)MathF.Floor(t.At.X / cell), (int)MathF.Floor(t.At.Z / cell)); if (!grid.TryGetValue(key, out var l)) grid[key] = l = new List<Trunk>(); l.Add(t); }
    Console.WriteLine($"seed {S.Seed}: {marks.Length} walls, tops {marks.Min(w => w.Top):F0} to {marks.Max(w => w.Top):F0} m, {woods.Count} trees, gate {S.Works.Entrance.Center.X:F0},{S.Works.Entrance.Center.Z:F0} at {S.Works.Entrance.Base:F0} m");
    Console.WriteLine("along   eye y   gate m   seen%  land%  trees%: near only  far only  both   seen with no trees  tallest seen, degrees");
    float gone = 0, whole = 0; for (int k = 1; k < S.Road.Count; k++) whole += S.Road[k].Distance(S.Road[k - 1]);
    float next = 0;
    for (int k = 0; k < S.Road.Count; k++) {
      if (k > 0) gone += S.Road[k].Distance(S.Road[k - 1]);
      if (gone < next) continue; next += 20;
      Point eye = S.Road[k]; float y = S.Sample(eye).Y + 1.6f; int seen = 0, land = 0, near = 0, far = 0, both = 0; float loom = 0;
      foreach (var w in marks) {
        float d = eye.Distance(w.Center), top = w.Top - .3f; if (d < 8) { seen++; continue; }
        Point u = (w.Center - eye) * (1 / d); float Line(float s) => y + (top - y) * s / d;
        bool hill = false; for (float s = 3; s < d - 4 && !hill; s += 3) hill = S.Sample(eye + u * s).Y > Line(s);
        if (hill) { land++; continue; }
        bool close = false, distant = false; var tried = new HashSet<(int, int)>();
        for (float s = 0; s < d - 2 && !(close && distant); s += cell * .5f) { var at = eye + u * s; int cx = (int)MathF.Floor(at.X / cell), cz = (int)MathF.Floor(at.Z / cell);
          for (int gx = -1; gx <= 1; gx++) for (int gz = -1; gz <= 1; gz++) if (tried.Add((cx + gx, cz + gz)) && grid.TryGetValue((cx + gx, cz + gz), out var trees)) foreach (var t in trees) {
            var o = t.At - eye; float s0 = o.Dot(u); if (s0 < 1 || s0 > d - 2) continue; float off = MathF.Abs(o.Dot(u.Right)); if (off > t.Crown) continue;
            float foot = S.Sample(t.At).Y, h = Line(s0) - foot, mid = t.Height * .65f, half = t.Height * .37f; float e = off / t.Crown, v = (h - mid) / half;
            if (e * e + v * v < .8f || off < t.Radius && h > 0 && h < mid) { if (s0 < 40) close = true; else distant = true; } } }
        if (close && distant) both++; else if (close) near++; else if (distant) far++; else { seen++; loom = MathF.Max(loom, 57.3f * MathF.Atan2(top - y, d)); }
      }
      float n = marks.Length / 100f;
      Console.WriteLine($"{gone / whole,5:F2} {y,7:F1} {eye.Distance(S.Works.Entrance.Center),8:F0} {seen / n,7:F0} {land / n,6:F0} {near / n,18:F0} {far / n,9:F0} {both / n,6:F0} {(seen + near + far + both) / n,12:F0} {loom,14:F1}");
    }
  }
}}
