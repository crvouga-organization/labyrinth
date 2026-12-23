using System; using System.Collections.Generic; using System.Diagnostics; using System.Linq; using Labyrinth.Contracts; using Labyrinth.Rendering;
namespace Studio { internal static partial class Shot {
  // What grows in the maze, court by court: triangles and the time one thread
  // takes for them, so that a dense court cannot hide behind the total.
  static void GrowthInfo() {
    var plan = ThisRun(); var courts = plan.Maze.Bays.Count;
    long Count(List<Fittings.Bed> beds, int part) => beds.Sum(b => (long)(part == 0 ? b.Solid : part == 1 ? b.Cards : b.Close).Faces.Count / 3);
    List<Fittings.Bed> last = null; var made = new long[courts, 3]; var took = new double[courts];
    // The first pass only warms the compiler up. The second is measured.
    for (int pass = 0; pass < 2; pass++) {
      Array.Clear(made); Array.Clear(took);
      var beds = last = new List<Fittings.Bed>(); var openings = new List<FaceOpening>(); var was = new long[3];
      void Book(int court) { for (int k = 0; k < 3; k++) { long now = Count(beds, k); made[court, k] += now - was[k]; was[k] = now; } }
      if (plan.Edition >= 2) foreach (int court in Fittings.Courts(plan, S, beds, new List<MazeGlow>(), openings)) Book(court);
      var clock = Stopwatch.StartNew();
      int at = 0; foreach (var _ in MantleGrowth.Grow(plan, S, beds, openings)) { int court = at++; took[court] = clock.Elapsed.TotalMilliseconds; Book(court); clock.Restart(); }
    }
    var all = Enumerable.Range(0, courts).ToArray(); long Sum(int c) => made[c, 0] + made[c, 1] + made[c, 2];
    string Spread(IEnumerable<double> v) { var o = v.OrderBy(x => x).ToArray(); return $"half {o[o.Length / 2]:0.0}, 95 % {o[(int)(.95 * (o.Length - 1))]:0.0}, worst {o[^1]:0.0}"; }
    Console.WriteLine($"seed {S.Seed} {plan.Theme}: {courts} courts, solid {all.Sum(c => made[c, 0])}, leaves {all.Sum(c => made[c, 1])}, close {all.Sum(c => made[c, 2])} triangles");
    Console.WriteLine($"  triangles per court: {Spread(all.Select(c => (double)Sum(c)))}");
    Console.WriteLine($"  ms per court on one thread: {Spread(took)}, together {took.Sum():0} (climbers of the low walls are made with the courts and not timed)");
    // The same sums the run check holds to its limits, and what they are made of.
    var parts = new SortedDictionary<string, long>();
    void Tell(string set, Mantle m) { for (int i = 0; i < m.Faces.Count; i += 3) { int w = m.Corners[m.Faces[i]].Wears; string k = set + " " + (w >= Mantle.Scan ? "bark" : Leaves.Pages[w]); parts[k] = parts.GetValueOrDefault(k) + 1; } }
    foreach (var b in last) { Tell("solid", b.Solid); Tell("cards", b.Cards); Tell("close", b.Close); }
    Console.WriteLine($"  solid and leaves {all.Sum(c => made[c, 0] + made[c, 1])} of 420000, close {all.Sum(c => made[c, 2])} of 900000; {string.Join(", ", parts.Select(q => q.Key + " " + q.Value))}");
    foreach (var area in all.GroupBy(c => plan.AreaOf(c)).OrderByDescending(g => g.Average(Sum)))
      Console.WriteLine($"  {area.Key,-9} {area.Count(),3} courts, {area.Average(Sum),7:0} on average, worst {area.Max(Sum),6}, {area.Average(c => took[c]):0.0} ms; hedge and wood {area.Sum(c => made[c, 0])}, leaves {area.Sum(c => made[c, 1])}, close {area.Sum(c => made[c, 2])}");
  }
  // Every fate a voyage may draw, over many islands: charts, then "growths", every which, from which and how many voyages.
  static void GrowthSweep(string dir, int every, int from, uint voyages) {
    string fate = Environment.GetEnvironmentVariable("FATE"); // this one alone
    var files = System.IO.Directory.GetFiles(dir, "*.chart").OrderBy(f => ulong.Parse(System.IO.Path.GetFileNameWithoutExtension(f))).ToArray();
    for (int k = from; k < files.Length; k += every) {
      ulong seed = ulong.Parse(System.IO.Path.GetFileNameWithoutExtension(files[k])); var chart = Labyrinth.World.Surveyor.Read(System.IO.File.ReadAllBytes(files[k]), seed);
      foreach (var island in new IIsland[] { chart.First, chart.Second }) for (uint v = 0, found = 0; v < 60 && found < voyages; v++) {
        var plan = RunPlan.For(island, 2 * v); if (plan == null || fate != null && plan.Theme.ToString() != fate) continue; found++;
        var beds = new List<Fittings.Bed>(); var openings = new List<FaceOpening>(); foreach (int _ in Fittings.Courts(plan, island, beds, new List<MazeGlow>(), openings)) { } foreach (var _ in MantleGrowth.Grow(plan, island, beds, openings)) { }
        long solid = beds.Sum(b => b.Solid.Faces.Count / 3L), leaves = beds.Sum(b => b.Cards.Faces.Count / 3L), close = beds.Sum(b => b.Close.Faces.Count / 3L), hedge = beds.Sum(b => { long n = 0; for (int i = 0; i < b.Solid.Faces.Count; i += 3) if (b.Solid.Corners[b.Solid.Faces[i]].Wears < Mantle.Scan) n++; return n; });
        Console.WriteLine($"{solid + leaves} {plan.Theme} seed {island.Seed} voyage {2 * v} courts {plan.Maze.Bays.Count} hedge {hedge} wood {solid - hedge} leaves {leaves} close {close}");
      }
    }
  }
  // Along the foot of a low wall, where growth would sink into it or float off, and the whole of it.
  static void RuinCams() {
    var plan = ThisRun(); int n = 0;
    foreach (var b in plan.Built.All.Where(b => b.Kind == BuiltKind.Ruin).OrderByDescending(b => MathF.Max(b.Half.X, b.Half.Z)).Take(8)) {
      bool alongX = b.Half.X > b.Half.Z; float half = MathF.Max(b.Half.X, b.Half.Z), deep = MathF.Min(b.Half.X, b.Half.Z);
      Point along = alongX ? new Point(1, 0) : new Point(0, 1), away = alongX ? new Point(0, 1) : new Point(1, 0);
      foreach (int side in new[] { 1, -1 }) {
        Point o = away * side; string P(Point q) => FormattableString.Invariant($"{q.X:F2},{q.Z:F2}"); n++;
        Console.WriteLine($"foot{n} {P(b.At + along * (half + .7f) + o * (deep + .45f))} .75 {P(b.At + o * (deep + .06f))} .35 .5");
        Console.WriteLine($"face{n} {P(b.At + along * .5f + o * (deep + 2.7f))} 1.6 {P(b.At + o * deep)} 1.1 .5");
      }
    }
  }
}}
