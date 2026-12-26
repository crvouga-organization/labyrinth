using System; using System.Collections.Generic; using System.Globalization; using System.Linq;
using Labyrinth.Contracts; using Labyrinth.Rendering; using Labyrinth.World;
using M = System.Numerics.Matrix4x4;
namespace Studio {
// Puzzles in the offline pictures. PUZZLE=start, busy or solved says how far
// somebody has got with all of them. The game's own rules take them there.
// PUZZLE=1.2 shows them that many seconds after they were solved, dust and all.
internal static partial class Shot {
  static readonly List<PuzzleCue> Said = new List<PuzzleCue>();
  static void Bring(Puzzle p, PuzzleLive live, string how) {
    if (how == "start") return;
    float after = 99; bool all = how == "solved" || float.TryParse(how, NumberStyles.Float, CultureInfo.InvariantCulture, out after);
    void Use(int part, int times = 1) { for (int i = 0; i < times; i++) { live.Timer = 0; Puzzles.Use(p, live, part, Said); } }
    void Step(int ticks, params Point[] local) { var w = local.Select(q => new Walker(p.Place(q.X, q.Z), false)).ToArray(); for (int i = 0; i < ticks; i++) Puzzles.Step(p, live, i, w, Said); }
    switch (p.Kind) {
      case PuzzleKind.Lamps: for (int i = 0; i < (all ? 4 : 2); i++) Use(i); break;
      case PuzzleKind.Scales: { int right = Enumerable.Range(1, 31).First(set => Enumerable.Range(0, 5).Sum(i => (set >> i & 1) * p.Fact(i)) == p.Fact(5));
        for (int i = 0, n = 0; i < 5; i++) if ((right & 1 << i) != 0 && (all || n++ < 2)) Use(i); break; }
      case PuzzleKind.Basin: {
        var from = new Dictionary<int, (int At, int Valve)> { { live.Cells[0], (-1, -1) } }; var queue = new Queue<int>(from.Keys);
        while (queue.Count > 0) { int at = queue.Dequeue(); for (int v = 0; v < 3; v++) { int to = Math.Max(0, at + Puzzles.Pour(p, v)); if (to <= Puzzles.BasinDepth && from.TryAdd(to, (at, v))) queue.Enqueue(to); } }
        var moves = new List<int>(); for (int at = Puzzles.Notch(p); from[at].Valve >= 0; at = from[at].At) moves.Insert(0, from[at].Valve);
        foreach (int v in all ? moves : moves.Take(Math.Max(1, moves.Count - 1))) Use(v); break; }
      case PuzzleKind.Path: Use(0); Step(all ? 400 : 3 * Puzzles.PathBeat + 6, new Point(3.2f, 4.3f)); if (all) foreach (byte t in p.Key) Step(1, Puzzles.PathTile(t)); break;
      case PuzzleKind.Shadow: for (int i = p.Key.Length - 1; i >= (all ? 0 : 1); i--) Use(i, (p.Key[i] - live.Cells[i] + 8) % (i == 0 ? Puzzles.Sizes : Puzzles.Turns)); break;
      case PuzzleKind.Kings: { int[] turns = Enumerable.Range(0, 256).Select(s => new[] { s & 3, s >> 2 & 3, s >> 4 & 3, s >> 6 }).First(t => { var k = (byte[])live.Cells.Clone(); for (int i = 0; i < 4; i++) for (int n = 0; n < t[i]; n++) Puzzles.Push(k, p.Data, i); return k.All(x => x == 0); });
        for (int i = 0; i < (all ? 4 : 1); i++) Use(i, turns[i]); break; }
      case PuzzleKind.Model: {
        var from = new Dictionary<int, int> { { Puzzles.ModelHere, -1 } }; var queue = new Queue<int>(from.Keys);
        while (queue.Count > 0) { int at = queue.Dequeue(); for (int w = 0; w < 4; w++) { int to = Puzzles.ModelBeside(at, w); if (to >= 0 && Puzzles.ModelOpen(p, at, w) && from.TryAdd(to, at)) queue.Enqueue(to); } }
        var way = new List<int>(); for (int at = Puzzles.ModelGoal(p); at >= 0; at = from[at]) way.Insert(0, at);
        foreach (int t in all ? way : way.Take(way.Count / 2 + 1)) Step(1, p.Local(p.At + Puzzles.ModelTile(t))); break; }
      case PuzzleKind.Drum: Use(0); for (int i = 0; i < 2000 && !live.Solved && (all || live.Cells[0] < 3); i++) Step(1, Puzzles.Pad(p.Data[live.Step])); break;
      case PuzzleKind.Mirrors: case PuzzleKind.Channels: for (int i = 0; i < p.Parts && !live.Solved; i++) { Use(i, p.Key[i] - live.Cells[i] & 3); if (!all) break; } break;
      case PuzzleKind.Organ: if (all) { for (int i = 0; i < 4; i++) Use(i, (p.Key[i] - live.Cells[i] + 5) % 5); Use(Puzzles.Bellows); Step(200); } else { Use(Puzzles.Fork); Step(Puzzles.OrganBeat + 8); } break;
      case PuzzleKind.Stars: for (int i = 0, n = 0; i < 9 && (all || n < 2); i++) if ((Puzzles.Constellation(p) & 1 << i) != 0) { Use(i); n++; } break;
      case PuzzleKind.Clock: Use(0, all ? (p.Key[0] - live.Cells[0] + 12) % 12 : 3); Use(1, all ? p.Key[1] - live.Cells[1] & 3 : 1); if (all) Use(2); break;
      case PuzzleKind.Heads: if (all) Use(p.Key[0]); break;
      case PuzzleKind.Echo: Use(0, all ? p.Key[0] : 3); if (all) Step(Puzzles.Hush + 1); break;
      case PuzzleKind.Watchers: if (all) Use(0); break;
    }
    if (all != live.Solved) throw new Exception($"{p.Kind} is {(live.Solved ? "" : "not ")}solved");
    if (all) live.Timer = (short)Math.Min(PuzzleLive.Settling, after * Rules.Hz);
  }

  static readonly List<(AirKind Kind, M At, float Size, float Age, float Strength)> Airs = new List<(AirKind, M, float, float, float)>();
  static readonly List<(System.Numerics.Vector3 At, float Power, float Range)> Warm = new List<(System.Numerics.Vector3, float, float)>();
  // Both non-white sRGB channels of HuntScene.Fire are above the linear toe.
  static float FireChannel(float c) => MathF.Pow((c + .055f) / 1.055f, 2.4f);
  static readonly System.Numerics.Vector3 FireTint = new(1, FireChannel(HearthLight.Green), FireChannel(HearthLight.Blue));
  static readonly List<System.Numerics.Vector3> Hearths = new List<System.Numerics.Vector3>();
  static float FireAge => 1.3f + 3.7f * (Flares.Count + Hearths.Count);
  static void Hearth(Point at, float bed) {
    var size = M.CreateScale(HearthLight.Width, HearthLight.Rise, HearthLight.Width);
    Airs.Add((AirKind.Fire, size * M.CreateTranslation(at.X, bed + HearthLight.Flame, at.Z), HearthLight.Width, FireAge, 1));
    Hearths.Add(new System.Numerics.Vector3(at.X, bed + HearthLight.Height, at.Z));
  }
  // The soft lamps in the houses still belong to the district's glass.
  static readonly List<Lantern> Flares = new List<Lantern>();
  static void Burn(AirKind kind, float x, float y, float z, float wide, float tall, float radius) {
    Airs.Add((kind, M.CreateScale(wide, tall, wide) * M.CreateTranslation(x, y, z), wide, FireAge, 1));
    var middle = new System.Numerics.Vector3(x, y + PuzzleAir.Middle * tall, z); var reach = System.Numerics.Vector3.UnitY * radius;
    Lantern lamp = default; lamp.Extend(middle - reach); lamp.Extend(middle + reach); Flares.Add(lamp);
  }
  // What blows and jars leave for a moment. AIR names a file, each line a place,
  // metres over the ground, which one was thrown (1 bolt, 2 fire, 3 salt or a hit,
  // 4 smoke), how far it reaches and the seconds since:  @road.12/0/3 1.1 3 .4 .12
  // "smoke" instead of a number is the cloud that stays:  @road.12/0/6 0 smoke 11 3
  static void AddBursts() {
    if (Environment.GetEnvironmentVariable("AIR") is not string file || file.Length == 0) return;
    foreach (var line in System.IO.File.ReadAllLines(file)) {
      var part = line.Split(' ', StringSplitOptions.RemoveEmptyEntries); if (part.Length < 5 || part[0][0] == '#') continue;
      float N(int i) => float.Parse(part[i], CultureInfo.InvariantCulture); var at = Anchor(part[0]);
      var stand = M.CreateTranslation(at.X, S.Sample(at).Y + N(1), at.Z); float since = N(4);
      if (part[2] == "smoke") for (int k = 0; k < PuzzleAir.Breaths; k++) { var (turn, size, age, strength) = PuzzleAir.Smoke(k, since, N(3) - since); Airs.Add((AirKind.Smoke, M.CreateScale(size) * M.CreateRotationY(turn) * stand, size, age, strength)); }
      else { var (kind, size, tall, strength) = PuzzleAir.Burst((int)N(2), N(3), since); if (strength > 0) Airs.Add((kind, M.CreateScale(size, size * tall, size) * stand, size, since, strength)); }
    }
  }
  static void AddAirs(Pack pack, List<Lantern> lamps) {
    AddBursts();
    // The coals glow, but the light comes from the flames over them, as in the game.
    lamps.RemoveAll(l => Airs.Any(a => a.Kind == AirKind.Fire && System.Numerics.Vector3.Distance(l.Center, a.At.Translation) < .6f * a.Size));
    lamps.AddRange(Flares);
    foreach (var (kind, at, size, age, strength) in Airs) {
      var corners = new List<MarkCorner>(); var faces = new List<int>(); PuzzleAir.Write(kind, corners, faces);
      var moved = corners.ToArray();
      for (int i = 0; i < moved.Length; i++) { var c = moved[i]; var drift = System.Numerics.Vector3.TransformNormal(new System.Numerics.Vector3(c.Motion.X, c.Motion.Y, c.Motion.Z), at); c.Position = System.Numerics.Vector3.Transform(c.Position, at); c.Motion = new System.Numerics.Vector4(drift, c.Motion.W); moved[i] = c; }
      pack.Mesh("air " + kind, "mark", moved, faces.ToArray(), default, default, "Dust.Dust", "water", twosided: true, writes: false, everywhere: true, extra: new[] { age, strength, size, PuzzleAir.Dye(kind) });
    }
  }

  static void PuzzleFixtures(RunPlan plan, Action<Fittings, M> place) {
    string how = Environment.GetEnvironmentVariable("PUZZLE") ?? "start"; float tick = float.Parse(Environment.GetEnvironmentVariable("TICK") ?? "0");
    double Make() { var t = System.Diagnostics.Stopwatch.StartNew(); for (int i = 0; i < plan.Puzzles.Count; i++) { var stage = new PuzzleStage(plan, i, S); foreach (var (mesh, kind) in stage.Shapes()) Fittings.PuzzlePart(mesh, kind); } foreach (var b in plan.Bars) { Fittings.Bars(b.Wall, S); Fittings.BarFrame(b.Wall, S, plan.Puzzles[b.Puzzle]); } return t.Elapsed.TotalMilliseconds; }
    Make(); Console.WriteLine($"puzzle courts, pieces and bars take {Make():F1} ms to make on this machine");
    var run = new RunState(plan); int pieces = 0, corners = 0, still = 0;
    for (int i = 0; i < plan.Puzzles.Count; i++) {
      var stage = new PuzzleStage(plan, i, S); var live = run.Puzzles[i];
      Bring(plan.Puzzles[i], live, how); stage.Settle(live, run);
      int before = Airs.Count; stage.Airs(plan, live, 1.3f, Airs);
      if (live.Solved) Warm.Add((stage.HeartAt, stage.Warmth, 9));
      foreach (var a in Airs.Skip(before)) if (a.Kind == AirKind.Fire) { var (range, power) = PuzzleAir.Light(a.Size); Warm.Add((a.At.Translation + System.Numerics.Vector3.UnitY * (PuzzleAir.Middle * a.At.M22), power, range)); }
      place(stage.Still, M.CreateTranslation(stage.Origin)); still += stage.Still.Vertices.Count;
      if (plan.Puzzles[i].Lamps.Length > 0) place(stage.Milestones(S), M.CreateTranslation(stage.Origin));
      var posed = new List<(PuzzleMesh Mesh, int Kind, M At)>(); stage.Pose(plan, live, tick, 1.3f, posed);
      foreach (var (mesh, kind, at) in posed) { if (!stage.Shapes().Contains((mesh, kind))) throw new Exception($"{plan.Puzzles[i].Kind} never made {mesh} {kind}"); var f = Fittings.PuzzlePart(mesh, kind); place(f, at); corners += f.Vertices.Count; }
      pieces += posed.Count;
    }
    foreach (var q in plan.Spots) {
      if (q.Kind == SpotKind.Riddle && q.Arg == 1) place(Fittings.Slab(plan.Puzzles[q.Link], 1), M.CreateRotationY(q.Facing.Yaw) * M.CreateTranslation(q.At.X, q.Y, q.At.Z));
      if (q.Kind == SpotKind.Brazier) { place(Fittings.Brazier(), M.CreateTranslation(q.At.X, q.Y, q.At.Z)); if (run.Puzzles[q.Link].Solved) { Airs.Add((AirKind.Fire, M.CreateTranslation(q.At.X, q.Y + .78f, q.At.Z), 1, 1.3f, 1)); Warm.Add((new System.Numerics.Vector3(q.At.X, q.Y + 1.3f, q.At.Z), 3.2f, 11)); } }
    }
    for (int i = 0; i < plan.Bars.Count; i++) {
      var w = plan.Bars[i].Wall; place(Fittings.BarFrame(w, S, plan.Puzzles[plan.Bars[i].Puzzle]), M.CreateTranslation(w.At.X, w.Y, w.At.Z));
      if (run.Sunk(i) < 1) place(Fittings.Bars(w, S), M.CreateTranslation(w.At.X, w.Y - Fittings.BarDrop * run.Sunk(i), w.At.Z));
    }
    Console.WriteLine($"puzzles {how}: {plan.Puzzles.Count} courts of {still / Math.Max(1, plan.Puzzles.Count)} corners, {pieces} moving pieces of {corners} corners: " + string.Join(", ", plan.Puzzles.Select(p => $"{p.Kind}/{p.Gift}")));
  }

  // @puzzleKind/x/z in the court's own metres, @barsN/side/ahead, @tale/Kind/ahead, @hazardAxe/0/side/ahead.
  static Point? PuzzleAnchor(string s) {
    Run ??= RunPlan.For(S, 0);
    float N(string t) => float.Parse(t, CultureInfo.InvariantCulture);
    if (s.StartsWith("puzzle")) { var f = s.Substring(6).Split('/'); return Run.Puzzles.First(p => p.Kind.ToString() == f[0]).Place(N(f[1]), N(f[2])); }
    if (s.StartsWith("hazard")) { var f = s.Substring(6).Split('/'); var h = Run.Hazards.Where(x => x.Kind.ToString() == f[0]).ElementAt(int.Parse(f[1])); return h.At + h.Along * N(f[2]) + h.Along.Right * N(f[3]); }
    if (s.StartsWith("bars")) { var f = s.Substring(4).Split('/'); var w = Run.Bars[int.Parse(f[0])].Wall; return w.At + w.Normal.Right * N(f[1]) + w.Normal * N(f[2]); }
    if (s.StartsWith("tale")) { var f = s.Substring(5).Split('/'); int i = Enumerable.Range(0, Run.Puzzles.Count).First(k => Run.Puzzles[k].Kind.ToString() == f[0]); var q = Run.Spots.First(x => x.Kind == SpotKind.Riddle && x.Arg == 1 && x.Link == i); return q.At + q.Facing * N(f[1]); }
    return null;
  }
}}
