using System; using System.Linq; using Labyrinth.Contracts;
namespace Studio { internal static partial class Shot {
  static void RunInfo() {
    var t = System.Diagnostics.Stopwatch.StartNew(); var p = RunPlan.For(S);
    { var h = p.Maze.Bays.Where(b => b.Ring == Ring.Heart); Console.WriteLine($"arena {p.Arena} chest {S.Works.Chest} latch {S.Works.Latch} sluice {S.Works.Sluice.Center} heart " + string.Join(" ", h.Select(b => $"{b.At}:{b.Links}"))); }
    Console.WriteLine($"seed {S.Seed} mount {t.ElapsedMilliseconds} ms {p.Theme} {p.Curse} weak {p.Bane} spots {p.Spots.Count} lairs {p.Lairs.Count} spikes {p.Spikes.Count} falls {p.Falls.Count} way {p.Way.Count} home {p.Route(p.Maze.Heart, p.Maze.Entry).Length} woken {p.Route(p.Maze.Heart, p.Maze.Entry, fallen: true).Length}");
    foreach (var g in p.Spots.GroupBy(s => (s.Ring, s.Kind)).OrderBy(g => g.Key)) Console.WriteLine($"  {g.Key.Ring} {g.Key.Kind} x{g.Count()} " + string.Join(" ", g.Select(s => (s.Kind == SpotKind.Person ? ((Person)s.Arg).ToString() : "") + $"({s.At.X:F0},{s.At.Z:F0})")));
    Console.WriteLine("  foes " + string.Join(" ", p.Lairs.GroupBy(l => (l.Kind, l.Woken)).Select(g => $"{g.Key.Kind}{(g.Key.Woken ? "*" : "")}x{g.Count()}")));
  }
}}
namespace Studio { internal static partial class Shot {
  static void ClimbInfo() { var m = Maze.For(S); int a=0,b=0,c=0;
    for (int i = 0; i < m.Bays.Count; i++) for (int d = 0; d < 2; d++) { int n = m.Beside(i, d); if (n < 0 || m.Open(i, d) || m.Bays[i].Ring != m.Bays[n].Ring) continue; a++; if (System.Math.Abs(m.Bays[i].Depth - m.Bays[n].Depth) > 5) { b++; if (System.MathF.Abs(m.Bays[i].Y - m.Bays[n].Y) <= 4) { c++; Point e = m.Bays[i].At + Maze.Ways[d] * 6, p = e - Maze.Ways[d] * 1.7f; var s = S.Sample(p); if (c < 6) Console.WriteLine($"  {p} y {s.Y:F2} depth {s.Depth} edges {string.Join(" ", Maze.Ways.Select(w => S.Sample(p + w * .5f).Y.ToString("F2")))} walls {S.Walls.Count(w => w.Contains(p, .5f))} slab {IslandRelief.For(S).Masonry.Count(w => w.Contains(p, .5f))} dy {m.Bays[i].Y - m.Bays[n].Y:F1}"); } } }
    Console.WriteLine($"closed {a} long {b} level {c}"); }
}}
namespace Studio { internal static partial class Shot {
  static void Sight(string dir) {
    foreach (var file in System.IO.Directory.GetFiles(dir, "*.chart").OrderBy(f => ulong.Parse(System.IO.Path.GetFileNameWithoutExtension(f)))) {
      ulong seed = ulong.Parse(System.IO.Path.GetFileNameWithoutExtension(file));
      var chart = Labyrinth.World.Surveyor.Read(System.IO.File.ReadAllBytes(file), seed);
      foreach (var island in new IIsland[] { chart.First, chart.Second }) {
        var h = new Harbor(island.Port.Landing); var maze = Maze.For(island); var heart = maze.Bays[maze.Heart];
        // Height a point must have to be seen over the ground between.
        float Need(Point eye, float y, Point at) { float d = eye.Distance(at), rise = -1; for (float s = 20; s < d - 8; s += 4) rise = MathF.Max(rise, (island.Sample(eye + (at - eye) * (s / d)).Y - y) / s); return y + rise * d; }
        var ship = h.Ship; float deck = Harbor.Deck + 1.65f; int seen = 0; float loom = 0;
        foreach (var w in island.FittedWalls()) { if (maze.Find(w.Center) < 0) continue; float need = Need(ship, deck, w.Center); if (w.Top > need + 1) { seen++; loom = MathF.Max(loom, (w.Top - need) / ship.Distance(w.Center)); } }
        float top = island.FittedWalls().Where(w => w.Center.Distance(heart.At) < 10).Max(w => w.Top);
        var t = maze.Spire; if (t == null) { Console.WriteLine($"{island.Seed} NO SPIRE"); continue; }
        float d = ship.Distance(t.At); Console.WriteLine($"{island.Seed,20} spire {t.Height,5:F0} m, {t.Feet.Count} feet, {t.At.Distance(island.Works.Chest),4:F0} m from the coffer, {d,4:F0} m from the ship, stands {57.3f * (t.Top - Spire.Horizon(island, ship, deck, t.At, Spire.Canopy)) / d,4:F1} deg over the trees");
      } } }
}}
