using System; using System.Collections.Generic; using System.Linq; using Labyrinth.Contracts; using Labyrinth.Rendering; using V = System.Numerics.Vector3; using M = System.Numerics.Matrix4x4;
namespace Studio { internal static partial class Shot {
  // The run in the picture. EDITION=1 is the maze before it had areas.
  static RunPlan ThisRun() => RunPlan.For(S, uint.Parse(Environment.GetEnvironmentVariable("RUN") ?? "0"), Environment.GetEnvironmentVariable("EDITION") is string e ? byte.Parse(e) : RunPlan.Latest);
  // How much ground, wall and choice the courts of one maze really have.
  // Everything within a court of a point, for finding out why a rule failed.
  static void AreaNear(float x, float z) {
    var p = RunPlan.For(S); var at = new Point(x, z); int bay = p.Maze.Find(at); var b = p.Maze.Bays[bay];
    Console.WriteLine($"bay {bay} {p.AreaOf(bay)} at {b.At} y {b.Y:F1} links {b.Links} gaps {b.Gaps} gates {b.Gates}");
    foreach (var s in p.Spots) if (s.At.Distance(b.At) < 9) Console.WriteLine($"  spot {s.Kind} {s.Arg} at {(s.At - b.At)} y {s.Y - b.Y:F1} solid {s.Solid} faces {s.Facing}");
    foreach (var q in p.Built.All) if (q.Bay == bay || q.Gap(at) < 2) Console.WriteLine($"  {q.Kind} at {(q.At - b.At)} half {q.Half} from {q.Bottom - b.Y:F1} to {q.Top - b.Y:F1} rise {q.Rise}");
    foreach (var h in p.Hazards) if (h.Bay == bay) Console.WriteLine($"  hazard {h.Kind} at {(h.At - b.At)}");
    foreach (var r in IslandRelief.For(S).Rocks) if (r.Center.Distance(b.At) < 9) Console.WriteLine($"  rock at {(r.Center - b.At)} radius {r.Radius:F1}");
    foreach (var t in S.Trees) if (t.At.Distance(b.At) < 9) Console.WriteLine($"  tree at {(t.At - b.At)} height {t.Height:F1}");
    foreach (var w in S.Walls) if (w.Center.Distance(b.At) < 6 + w.Half.Length) Console.WriteLine($"  wall at {(w.Center - b.At)} half {w.Half} top {w.Top - b.Y:F1}");
    foreach (var r in IslandRelief.For(S).Rocks) if (r.Center.Distance(b.At) < 9) Console.WriteLine($"  rock at {(r.Center - b.At)} radius {r.Radius:F2}");
    foreach (var l in IslandRelief.For(S).Timber) if (l.Center.Distance(b.At) < 9) Console.WriteLine($"  log at {(l.Center - b.At)} half {l.Bounds}");
    foreach (var h in Guardians.For(S)) if (h.At.Distance(b.At) < 9) Console.WriteLine($"  guardian at {(h.At - b.At)} radius {h.Radius:F2}");
    foreach (var r in IslandRelief.For(S).Masonry) if (r.Center.Distance(b.At) < 9) Console.WriteLine($"  slab at {(r.Center - b.At)} half {r.Bounds}");
    for (int j = 6; j >= -6; j--) { for (int i = -6; i <= 6; i++) Console.Write($"{S.Sample(b.At + new Point(i, j)).Y - b.Y,5:F1}"); Console.WriteLine(); }
  }
  static void AreaStats() {
    var m = Maze.For(S); var walls = S.FittedWalls(); var p = RunPlan.For(S);
    var rough = m.Bays.Select(b => { float lo = 1e9f, hi = -1e9f; for (int x = -5; x <= 5; x++) for (int z = -5; z <= 5; z++) { var q = S.Sample(b.At + new Point(x, z)); lo = MathF.Min(lo, q.Y); hi = MathF.Max(hi, q.Y); } return hi - lo; }).ToArray();
    int wet = m.Bays.Count(b => { for (int x = -5; x <= 5; x++) for (int z = -5; z <= 5; z++) if (S.Sample(b.At + new Point(x, z)).Depth > 0) return true; return false; });
    float Pct(float[] v, float t) { var o = v.OrderBy(x => x).ToArray(); return o[(int)(t * (o.Length - 1))]; }
    var tops = m.Bays.SelectMany((b, i) => Enumerable.Range(0, 4).Where(d => (b.Gaps & 1 << d) == 0).Select(d => { var e = b.At + Maze.Ways[d] * 6; float t = -99; foreach (var w in walls) if (w.Contains(e, .05f)) t = MathF.Max(t, w.Top); return t - b.Y; })).Where(t => t > -50).ToArray();
    int trees = m.Bays.Sum(b => S.Trees.Count(t => MathF.Abs(t.At.X - b.At.X) < 6 && MathF.Abs(t.At.Z - b.At.Z) < 6)); var rel = IslandRelief.For(S);
    int rocks = m.Bays.Sum(b => rel.Rocks.Count(t => MathF.Abs(t.Center.X - b.At.X) < 6 && MathF.Abs(t.Center.Z - b.At.Z) < 6) + rel.Masonry.Count(t => MathF.Abs(t.Center.X - b.At.X) < 6 && MathF.Abs(t.Center.Z - b.At.Z) < 6));
    float step = 0; int steep = 0, links = 0; for (int i = 0; i < m.Bays.Count; i++) for (int d = 0; d < 2; d++) if (m.Open(i, d)) { links++; float dy = MathF.Abs(m.Bays[i].Y - m.Bays[m.Beside(i, d)].Y); step = MathF.Max(step, dy); if (dy > 3) steep++; }
    Console.WriteLine($"seed {S.Seed} bays {m.Bays.Count} {string.Join("/", m.Bays.GroupBy(b => b.Ring).OrderBy(g => g.Key).Select(g => g.Count()))} exits {string.Join("/", Enumerable.Range(1, 4).Select(e => m.Bays.Count(b => b.Exits == e)))} links {links} loops {links - m.Bays.Count + 1} way {p.Way.Count} relief50/80/95 {Pct(rough, .5f):F1}/{Pct(rough, .8f):F1}/{Pct(rough, .95f):F1} wall10/50/90 {Pct(tops, .1f):F1}/{Pct(tops, .5f):F1}/{Pct(tops, .9f):F1} wet {wet} trees {trees} rocks {rocks} step {step:F1} steep {steep}");
    int closed = 0, near = 0, eight = 0; for (int i = 0; i < m.Bays.Count; i++) for (int d = 0; d < 4; d++) { int k = m.Beside(i, d); if (k < 0 || m.Open(i, d)) continue; closed++; if (m.Bays[k].Ring == m.Bays[i].Ring) near++; if (m.Bays[k].Ring == m.Bays[i].Ring && m.Bays[k].Depth - m.Bays[i].Depth >= 8) eight++; }
    Console.WriteLine($"  walls between courts {closed}, in one ring {near}, eight apart {eight}, deepest {m.Bays.Max(b => b.Depth)}");
    var sw = System.Diagnostics.Stopwatch.StartNew(); RunPlan.For(S, 40, 1); double old = sw.Elapsed.TotalMilliseconds; sw.Restart(); var q = RunPlan.For(S, 42); double took = sw.Elapsed.TotalMilliseconds; p = RunPlan.For(S);
    Console.WriteLine("  " + string.Join(", ", p.Areas.Select(a => $"{a.Kind} {a.Bays.Count}")) + $"; plan {old:F0} -> {took:F0} ms");
    Console.WriteLine("  boxes " + string.Join(", ", p.Built.All.GroupBy(b => b.Kind).OrderBy(g => g.Key).Select(g => $"{g.Key} {g.Count()}")));
    Console.WriteLine("  hazards " + string.Join(", ", p.Hazards.GroupBy(b => b.Kind).OrderBy(g => g.Key).Select(g => $"{g.Key} {g.Count()}")) + "; lofts " + string.Join(", ", p.Lofts.Select(l => $"{l.Area}/{l.Gap}")) + $"; ladders {p.Spots.Count(s => s.Kind == SpotKind.Ladder && s.Arg == 0)}, risers {string.Join("/", p.Risers.Select(r => r.Delay))}, turning {p.Laps}; empty courts {p.Maze.Bays.Where((b, i) => b.Ring != Ring.Heart && !p.Built.All.Any(x => x.Bay == i)).Count()}");
  }
  static readonly List<MazeGlow> Glows = new List<MazeGlow>();
  static readonly List<(DistrictCorner[] Corners, int[] Faces, bool Casts, int Bed)> Blocks = new List<(DistrictCorner[], int[], bool, int)>();
  // Each block of courts by itself, as the game places them, so that what is out of sight costs nothing.
  static void Block(Fittings.Bed bed, Fittings shape, PigmentRows rows, bool casts, int number) {
    if (shape.Indices.Count == 0) return;
    var at = new V(bed.At.X, bed.Y, bed.At.Z);
    Blocks.Add((shape.Vertices.Select(v => new DistrictCorner(new Fittings.Vertex(v.Position + at, v.Normal, v.Color, v.Material, v.Detail, v.Lean), rows)).ToArray(), shape.Indices.ToArray(), casts, number));
  }
  static readonly List<(WaterBrook.Piece Piece, V At)> Surges = new List<(WaterBrook.Piece, V)>();
  // The sixteen candles nearest to a camera burn softly, within 12 metres of it, as in the game.
  static bool Soft(V at, GlowKind kind) => kind == GlowKind.Candle && Views != null && Enumerable.Range(0, Views.Length).Any(c => Wanted(c) && V.Distance(at, Views[c].Eye) < 12 && Glows.Count(g => g.Kind == GlowKind.Candle && V.Distance(g.At, Views[c].Eye) < V.Distance(at, Views[c].Eye)) < 16);
  // The live half of the maze as it stands on one tick: TICK=, AWAKE= seconds.
  static void MazeLive(List<DistrictCorner> points, List<int> ids, PigmentRows rows, RunPlan plan) {
    int Read(string name, int other) => int.TryParse(Environment.GetEnvironmentVariable(name), out int n) ? n : other;
    if (plan.Edition < 2) return;
    var watch = System.Diagnostics.Stopwatch.StartNew();
    double worst = 0, last = 0; int courts = 0; var maze = new MazeDrawing(plan, S);
    foreach (var _ in maze.Steps()) { double now = watch.Elapsed.TotalMilliseconds; if (courts++ > 3) worst = Math.Max(worst, now - last); last = now; }
    double still = watch.Elapsed.TotalMilliseconds; var beds = maze.Beds; var live = maze.Live; InMaze = maze.Sight; SlabCuts = maze.Paving; Glows.AddRange(maze.Glows);
    var run = new RunState(plan) { Ticks = Read("TICK", 40) }; int awake = Read("AWAKE", 0);
    // LADDERS=1 shows them let down.
    if (Read("LADDERS", 0) > 0) for (int i = 0; i < plan.Spots.Count; i++) if (plan.Spots[i].Kind == SpotKind.Ladder) run.Spots[i] |= RunState.Opened;
    if (awake > 0) { run.Awake = true; run.AwakeTicks = awake * Rules.Hz; for (int i = 0; i < plan.Risers.Count; i++) if (plan.Risers[i].Delay < awake) run.Rises[i] = Riser.Rise; }
    void Put(Fittings shape, M m) {
      Pieces.Add((points.Count, ids.Count)); int first = points.Count;
      foreach (var v in shape.Vertices) points.Add(new DistrictCorner(v.Turned(m), rows));
      foreach (int i in shape.Indices) ids.Add(i + first);
    }
    { var w = S.Works; Put(Fittings.Lever(), M.CreateRotationX(-32 * MathF.PI / 180) * M.CreateRotationY(w.Sluice.Outward.Yaw) * M.CreateTranslation(w.Latch.X, S.Sample(w.Latch).Y + .126f, w.Latch.Z)); }
    foreach (var bed in beds) { Block(bed, bed.Core, rows, true, Beds.Count); Block(bed, bed.Fine, rows, false, Beds.Count); Beds.Add(bed); }
    int seen = 0;
    Works = (live, run);
    foreach (var piece in live.Pieces) if (Names != null && Moving(piece.Kind)) continue; else if (live.Pose(piece, run, run, 1, run.Ticks * Rules.Seconds, out int shape, out M pose)) { if (piece.Kind == PieceKind.Water) Surges.Add((live.Waters[shape], pose.Translation)); else if (piece.Kind == PieceKind.Spores) { var (age, thick) = live.Cloud(piece, run, 1); Airs.Add((AirKind.Pollen, pose, 1, age, thick)); } else Put(live.Shapes[shape], pose); seen++; }
    for (int i = Glows.Count - 1; i >= 0; i--) { if (!Glows[i].Burns(run, i)) { Glows.RemoveAt(i); continue; } var g = Glows[i].At; if (Soft(g, Glows[i].Kind)) Burn(AirKind.Candle, g.X, g.Y, g.Z, .09f, .09f, .045f); else Put(Fittings.Glow(Glows[i].Kind), M.CreateTranslation(g)); if (Glows[i].Kind == GlowKind.Fire) Burn(AirKind.Fire, g.X, g.Y, g.Z, .62f, .64f, .35f); }
    Console.WriteLine($"courts {beds.Count} beds, {beds.Sum(b => b.Core.Indices.Count / 3)} triangles that cast, worst {beds.Max(b => b.Core.Indices.Count / 3)}, {beds.Sum(b => b.Fine.Indices.Count / 3)} that do not, worst {beds.Max(b => b.Fine.Indices.Count / 3)}; with the growth in {still:F0} ms, worst court {worst:F1}; {live.Pieces.Count} pieces of {live.Shapes.Count} shapes, {seen} showing; {Glows.Count} flames");
    { long[] kinds = new long[4]; foreach (var b in beds) { foreach (var (part, at) in new[] { (b.Solid, 0), (b.Cards, 2), (b.Close, 3) }) for (int i = 0; i < part.Faces.Count; i += 3) kinds[at + (at == 0 && part.Corners[part.Faces[i]].Wears >= Mantle.Scan ? 1 : 0)]++; }
      Console.WriteLine($"growth on {plan.Maze.Bays.Count} courts: hedge {kinds[0]}, bark {kinds[1]}, leaves {kinds[2]}, close {kinds[3]} triangles; {beds.Sum(b => b.Solid.Corners.Count + b.Cards.Corners.Count + b.Close.Corners.Count) * 28 / 1e6:F1} MB"); }
  }
  static (MazePieces Live, RunState Run) Works;
  // A still catches the same pose as frame zero in a clip. Later frames
  // use the time of their own camera, including a shutter letting go.
  static bool Moving(PieceKind kind) => kind is PieceKind.Blade or PieceKind.Sweep ||
      Run.Edition >= 3 && kind is PieceKind.Shutter or PieceKind.Pot or PieceKind.Shards;
  static void AddWorks(Pack pack, PigmentRows rows) {
    if (Works.Live == null) return; int from = Works.Run.Ticks;
    for (int cam = 0; cam < Plans.Length; cam++) { if (!Wanted(cam)) continue; var (pictures, rate) = Film(cam); int n = 0;
      foreach (var piece in Works.Live.Pieces) {
        if (!Moving(piece.Kind)) continue;
        var gap = piece.At - Views[cam].Eye;
        if (gap.X * gap.X + gap.Z * gap.Z > piece.Range * piece.Range) continue;
        for (int k = 0; k < pictures; k++) {
          float now = k * Rules.Hz / rate;
          int tick = (int)MathF.Ceiling(now);
          Works.Run.Ticks = from + tick;
          if (!Works.Live.Pose(piece, Works.Run, Works.Run, 1 + now - tick, (from + now) * Rules.Seconds, out int shape, out M pose)) continue;
          if (piece.Kind == PieceKind.Pot) Stands(cam, k, shade => shade.Crockery(pose, piece.At.Y));
          var form = Works.Live.Shapes[shape]; var corners = form.Vertices.Select(v => new DistrictCorner(v.Turned(pose), rows)).ToArray(); var ends = form.Vertices.Select(v => V.Transform(v.Position, pose)).ToArray();
          pack.Mesh("works " + n, "corner", corners, form.Indices.ToArray(), ends.Aggregate(V.Min), ends.Aggregate(V.Max), "District.District", "opaque", "District.Shadows", cam: cam, frame: pictures > 1 ? k : -1);
        }
        n++;
      }
    }
    Works.Run.Ticks = from;
  }
  // Where to stand to see each area for what it is.
  static void AreaCams() {
    var p = RunPlan.For(S); var m = p.Maze;
    string At(Point q) => $"{q.X:F1},{q.Z:F1}";
    foreach (var area in p.Areas) {
      var good = area.Bays.Where(b => m.Bays[b].Depth > 0 && m.Bays[b].Exits > 1).OrderByDescending(b => p.Built.All.Count(x => x.Bay == b) + 3 * p.Hazards.Count(h => h.Bay == b)).ToList();
      if (good.Count == 0) good = area.Bays.ToList();
      for (int k = 0; k < 2 && k < good.Count; k++) {
        var b = m.Bays[good[k]]; int d = 0; while (d < 3 && (b.Links & 1 << d) == 0) d++;
        var h = p.Hazards.FirstOrDefault(x => x.Bay == good[k]); if (h.Reach > 0) for (int i = 0; i < 4; i++) if ((b.Links & 1 << i) != 0 && (h.At - b.At).Dot(Maze.Ways[i]) < (h.At - b.At).Dot(Maze.Ways[d])) d = i;
        Point way = Maze.Ways[d]; Console.WriteLine($"{area.Kind.ToString().ToLower()}{k + 1} {At(b.At + way * 5.6f + way.Right * .5f)} 1.62 {At(b.At - way * 4)} 1.75 .36");
      }
    }
    foreach (var l in p.Lofts.Take(4)) { var c = m.Bays[l.Bay].At; Point f = (l.Foot - c); Console.WriteLine($"loft-{l.Gap.ToString().ToLower()}-{l.Area.ToString().ToLower()} {At(c + (c - (l.Near + l.Far) * .5f).Unit * 5.5f)} 1.62 {At((l.Near + l.Far) * .5f)} 2.6 .36"); }
    if (p.Turning >= 0) { var c = p.TurningAt; var o = (p.Spots[p.Turning].At - c).Unit; Console.WriteLine($"door {At(c + o * 4.6f + o.Right * .7f)} 1.62 {At(c + o * 1.9f)} 1.2 .36"); Console.WriteLine($"pillar {At(c - o * 5.4f)} 1.62 {At(c)} 1.8 .36"); }
    foreach (var s in p.Spots.Where(s => s.Kind == SpotKind.Ladder && s.Arg == 0).Take(1)) Console.WriteLine($"ladder {At(s.At - s.Facing * 5 + s.Facing.Right * 1.5f)} 1.62 {At(s.At)} 2.6 .36");
    foreach (var r in p.Risers.Take(1)) Console.WriteLine($"riser {At(r.At + r.Normal * 6)} 1.62 {At(r.At)} 1.6 .36");
  }
}}
