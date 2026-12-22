using System; using System.Collections.Generic; using System.Linq;
using Labyrinth.Art; using Labyrinth.Contracts; using Labyrinth.Rendering;
namespace Studio {
internal static partial class Shot {
  // Studio.dll OUT SEED PAGE floors: how much of the drawn ground stands above
  // the slabs and boards that a run lays over it, court kind by court kind.
  static void Floors() {
    const float step = .25f;
    var plan = RunPlan.For(S, 0); var maze = plan.Maze;
    var timer = System.Diagnostics.Stopwatch.StartNew();
    var ground = new Workshop(S).Landscape().First();
    var drawn = new Dictionary<(int, int), float>(); int faces = 0;
    static (int, int) Cell(Point p) => ((int)MathF.Floor(p.X / step), (int)MathF.Floor(p.Z / step));
    for (int f = 0; f < ground.Indices.Length; f += 3) {
      var a = ground.Vertices[ground.Indices[f]]; var b = ground.Vertices[ground.Indices[f + 1]]; var c = ground.Vertices[ground.Indices[f + 2]];
      if (maze.Find(new Point((a.X + b.X + c.X) / 3, (a.Z + b.Z + c.Z) / 3)) < 0) continue;
      faces++;
      float area = (b.X - a.X) * (c.Z - a.Z) - (c.X - a.X) * (b.Z - a.Z); if (MathF.Abs(area) < 1e-6f) continue;
      var low = Cell(new Point(MathF.Min(a.X, MathF.Min(b.X, c.X)), MathF.Min(a.Z, MathF.Min(b.Z, c.Z)))); var high = Cell(new Point(MathF.Max(a.X, MathF.Max(b.X, c.X)), MathF.Max(a.Z, MathF.Max(b.Z, c.Z))));
      for (int i = low.Item1; i <= high.Item1; i++) for (int j = low.Item2; j <= high.Item2; j++) {
        float x = (i + .5f) * step, z = (j + .5f) * step;
        float v = ((x - a.X) * (c.Z - a.Z) - (c.X - a.X) * (z - a.Z)) / area, w = ((b.X - a.X) * (z - a.Z) - (x - a.X) * (b.Z - a.Z)) / area;
        if (v < -1e-4f || w < -1e-4f || v + w > 1.0001f) continue;
        float y = a.Y + v * (b.Y - a.Y) + w * (c.Y - a.Y);
        drawn[(i, j)] = drawn.TryGetValue((i, j), out float old) ? MathF.Max(old, y) : y; }
    }
    Console.WriteLine($"ground {timer.ElapsedMilliseconds} ms, {ground.Indices.Length / 3} triangles, {faces} in the maze of {maze.Bays.Count} courts");
    foreach (var kind in Enum.GetValues<AreaKind>().Where(k => k != AreaKind.None && k != AreaKind.Count)) {
      var fit = new List<float>(); var over = new List<float>(); int laid = 0, open = 0;
      for (int bay = 0; bay < maze.Bays.Count; bay++) {
        if (plan.AreaOf(bay) != kind) continue;
        var at = maze.Bays[bay].At;
        for (float x = -5.4f; x < 5.5f; x += step) for (float z = -5.4f; z < 5.5f; z += step) {
          var cell = Cell(at + new Point(x, z)); var p = new Point((cell.Item1 + .5f) * step, (cell.Item2 + .5f) * step);
          if (!drawn.TryGetValue(cell, out float y)) continue;
          fit.Add(y - S.Sample(p).Y);
          float slab = Fittings.PavedAt(plan, S, bay, p); if (float.IsNaN(slab)) { open++; continue; }
          laid++; over.Add(y - slab); }
      }
      if (fit.Count == 0) continue;
      fit.Sort(); over.Sort();
      float Of(List<float> l, float q) => l.Count == 0 ? 0 : 100 * l[(int)(q * (l.Count - 1))];
      Console.WriteLine(FormattableString.Invariant($"{kind,-8} drawn ground against the survey p5 {Of(fit, .05f):F1} p50 {Of(fit, .5f):F1} p95 {Of(fit, .95f):F1} max {Of(fit, 1):F1} cm; over the slabs p50 {Of(over, .5f):F1} p95 {Of(over, .95f):F1} p99 {Of(over, .99f):F1} max {Of(over, 1):F1} cm, on {100f * over.Count(o => o > 0) / Math.Max(1, laid):F1}% of {laid} places, {open} bare"));
    }
  }
}}
