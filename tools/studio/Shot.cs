using System; using System.Collections.Generic; using System.Globalization; using System.IO; using System.Linq;
using System.Numerics; using System.Runtime.InteropServices; using System.Security.Cryptography;
using Labyrinth.Art; using Labyrinth.Contracts; using Labyrinth.Rendering; using Labyrinth.World;
using V = System.Numerics.Vector3; using M = System.Numerics.Matrix4x4;
namespace Studio {
internal static partial class Shot {
  static IIsland S; static Harbor H; static int Phase;
  static float Aspect { get { var size = (Environment.GetEnvironmentVariable("SIZE") ?? "1120x700").Split((char)120); return float.Parse(size[0]) / float.Parse(size[1]); } }
  internal static IngredientLibrary Library() {
    var home = Path.GetFullPath(Environment.GetEnvironmentVariable("INGREDIENTS") ?? ".local/StreamingAssets");
    string hash = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(Path.Combine(home,"Ingredients","ingredients.index"))));
    return IngredientLibrary.Open(p => File.ReadAllBytes(Path.Combine(home,p)), hash);
  }
  // out seed page cameras
  static void Main(string[] a) { if (a.Length > 3 && a[0] == "restore") { RestoreSaves(a[1], ulong.Parse(a[2]), a[3]); return; } if (a.Length > 1 && a[1] == "sight") { Sight(a[0]); return; }
    CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
    ulong seed = ulong.Parse(a[1]);
    string file = Path.Combine(a[0], "chart-" + seed + ".chart");
    Directory.CreateDirectory(a[0]);
    if (!File.Exists(file)) {
      var t0 = System.Diagnostics.Stopwatch.StartNew();
      File.WriteAllBytes(file, Surveyor.Create(seed, null, default).Encode());
      Console.WriteLine($"created {seed} in {t0.ElapsedMilliseconds} ms");
    }
    var pair = Surveyor.Read(File.ReadAllBytes(file), seed);
    S = a[2] == "1" ? pair.Second : pair.First;
    H = new Harbor(S.Port.Landing);
    if (a.Length > 3 && a[3] == "info") { Info(); return; }
    if (a[3] == "run") { RunInfo(); return; }
    if (a[3] == "climb") { ClimbInfo(); return; }
    if (a[3] == "maze") { MazeText(); return; }
    if (a[3] == "areas") { AreaStats(); return; }
    if (a[3] == "cams") { AreaCams(); return; }
    if (a[3] == "tally") { MazeLive(new List<DistrictCorner>(), new List<int>(), new PigmentRows(new DistrictTiles(Library())), RunPlan.For(S)); return; }
    if (a[3] == "near") { AreaNear(float.Parse(a[4]), float.Parse(a[5])); return; }
    if (a[3] == "rivers") { Rivers(); return; }
    if (a[3] == "woods") { WoodsInfo(); return; }
    if (a[3] == "drops") { Drops(); return; }
    if (a[3] == "levels") { Weigh(); return; }
    if (a[3] == "map") { MapCommand(a[0], seed); return; }
    var cams = File.ReadAllLines(a[3]).Where(l => l.Length > 0 && l[0] != '#').Select(l => l.Split(' ', StringSplitOptions.RemoveEmptyEntries)).ToArray();
    Phase = 0;
    var timer = System.Diagnostics.Stopwatch.StartNew();
    var lib = Library();
    var chunks = District.Build(S, lib, groupByStreet: true, wildlife: new WildlifeRoutes(S)).ToArray();
    Console.WriteLine($"district {timer.ElapsedMilliseconds} ms, {chunks.Length} chunks, {chunks.Sum(c => (long)c.Vertices.Length)} vertices, {chunks.Sum(c => (long)c.Indices.Length / 3)} triangles");
    Look(Path.Combine(a[0], "scene"), chunks, lib, cams);
  }
  static void Info() {
    var p = S.Port; var w = S.Works;
    void Put(string n, Point q) => Console.WriteLine($"{n,-10} {q.X,8:F1} {q.Z,8:F1} y {S.Sample(q).Y,6:F1} water {S.Sample(q).Water}");
    Put("landing", p.Landing); Put("center", p.Center); Put("counter", p.Counter); Put("exit", p.Exit);
    Put("entrance", w.Entrance.Center); Put("lock", w.Lock.Center); Put("shortcut", w.Shortcut.Center); Put("sluice", w.Sluice.Center); Put("chest", w.Chest); Put("pen", w.Pen); Put("den", w.Den);
    int i = 0; foreach (var b in S.Plots) Put("plot" + i++ + " " + b.Use, b.Walls.Center);
    Console.WriteLine($"trees {S.Trees.Count} walls {S.Walls.Count} road {S.Road.Count}");
  }
  static Point Anchor(string s) {
    Point P(string t) { var q = t.Split(','); return new Point(float.Parse(q[0]), float.Parse(q[1])); }
    int plus = s.IndexOf('+'); Point off = default;
    if (plus > 0) { off = P(s.Substring(plus + 1)); s = s.Substring(0, plus); }
    if (s[0] != '@') return P(s) + off;
    s = s.Substring(1); var w = S.Works;
    if (s.StartsWith("plot")) { var plot = S.Plots[int.Parse(s.Substring(4))]; return plot.Walls.Center + off; }
    if (s.StartsWith("road")) return S.Road[(int)(float.Parse(s.Substring(4)) * (S.Road.Count - 1))] + off;
    if (s.StartsWith("tree")) return S.Trees[int.Parse(s.Substring(4))].At + off;
    if (s.StartsWith("line")) { var l = Line(); float n = float.Parse(s.Substring(4).Split('/')[0]), d = float.Parse(s.Substring(4).Split('/')[1]); return l.At + l.Side * n + Point.Forward(l.Yaw) * d; }
    if (s.StartsWith("entranceout")) return w.Entrance.Center + w.Entrance.Outward * float.Parse(s.Substring(11));
    if (s.StartsWith("mouth")) { // metres along the shore / metres inland, from where the mill stream meets the sea
      var f = s.Substring(5).Split('/'); var m = Mouth(); return m.At + m.Inland.Right * float.Parse(f[0]) + m.Inland * float.Parse(f[1]); }
    if (s.StartsWith("bay")) { // nth court on the way in / court ahead (0..1) / metres to the side
      var f = s.Substring(3).Split('/'); Run ??= RunPlan.For(S, 0); var way = Run.Way; int k = int.Parse(f[0]); var q = Run.Maze.Bays[way[k]].At; var n = Run.Maze.Bays[way[k + 1]].At;
      var step = n - q; return q + step * float.Parse(f[1]) + step.Unit.Right * float.Parse(f[2]); }
    if (s.StartsWith("piece")) { // pieceKey/nth/ahead/side, for whatever the island plan has set down
      var f = s.Substring(5).Split('/'); Run ??= RunPlan.For(S, 0);
      var q = IslandPieces.For(Run, S).Where(x => x.Key.Replace(" ", "") == f[0]).ElementAt(int.Parse(f[1])); var ahead = Point.Forward(q.Yaw);
      return q.At + ahead * float.Parse(f[2]) + ahead.Right * float.Parse(f[3]); }
    if (s.StartsWith("spot")) { // spotKind/nth/ahead/side, or by name with spotPerson=Smith or spotPlace=Well
      var f = s.Substring(4).Split('/'); Run ??= RunPlan.For(S, 0);
      var who = f[0].Split('=');
      string Name(Labyrinth.Contracts.Spot x) => x.Kind == SpotKind.Person ? ((Person)x.Arg).ToString() : x.Kind == SpotKind.Place ? ((PlaceKind)x.Arg).ToString() : x.Kind == SpotKind.Errand ? Run.Jobs[x.Arg].Quest.ToString() : x.Arg.ToString();
      var q = Run.Spots.Where((x, i) => x.Kind.ToString() == who[0] && (who.Length < 2 || Name(x) == who[1] || who[1] == "Shut" && Run.Shut(i))).ElementAt(int.Parse(f[1]));
      return q.At + q.Facing * float.Parse(f[2]) + q.Facing.Right * (f.Length > 3 ? float.Parse(f[3]) : 0); }
    if (PuzzleAnchor(s) is Point found) return found + off;
    Point b = s switch { "landing" => S.Port.Landing, "center" => S.Port.Center, "counter" => S.Port.Counter, "exit" => S.Port.Exit,
      "entrance" => w.Entrance.Center, "lock" => w.Lock.Center, "shortcut" => w.Shortcut.Center, "sluice" => w.Sluice.Center, "chest" => w.Chest, "pen" => w.Pen, "den" => w.Den,
      "ship" => H.Ship, "boat" => H.Boat(Phase), _ => throw new Exception(s) };
    return b + off;
  }
  // The test place on any island: where the brook that turns the mill reaches the beach.
  static (Point At, Point Inland)? mouth;
  static (Point At, Point Inland) Mouth() {
    if (mouth != null) return mouth.Value;
    var mill = S.Plots[0].Walls.Center; float best = 1e9f; Point at = S.Port.Landing;
    for (float x = -140; x <= 140; x += 1) for (float z = -140; z <= 140; z += 1) {
      var p = mill + new Point(x, z); var g = S.Sample(p);
      if (!(g.Depth > .02f && g.Water <= Harbor.Sea + .02f)) continue;
      bool brook = false; for (int k = 0; k < 8 && !brook; k++) { var q = S.Sample(p + Point.Forward(k * MathF.PI / 4) * 2.5f); brook = q.Depth > .05f && q.Water > Harbor.Sea + .06f; }
      float d = p.Distance(mill); if (brook && d < best) { best = d; at = p; } }
    var uphill = new Point(0, 0);
    for (int k = 0; k < 32; k++) { var way = Point.Forward(k * MathF.PI / 16); uphill = uphill + way * Math.Clamp(S.Sample(at + way * 24).Y - Harbor.Sea, -3f, 3f); }
    mouth = (at, uphill.Unit); Console.WriteLine($"mouth {at} inland {uphill.Unit}, {best:F0} m from the mill"); return mouth.Value;
  }
  // name eye height look height day-fraction rain   heights: "=y" absolute, "~d" above deck, otherwise above terrain/sea
  static V Spot(string at, string h) {
    var p = Anchor(at);
    float y = h[0] == '=' ? float.Parse(h.Substring(1)) : h[0] == '~' ? Harbor.Deck + float.Parse(h.Substring(1)) : Math.Max(S.Sample(p).Y, Harbor.Sea) + float.Parse(h);
    return new V(p.X, y, p.Z);
  }
  static RunPlan Run; static float Along; static List<Fittings.Bed> Beds; static readonly List<IslandPiece> Pools = new();
  // The flattest dry 20 m in the open country beside the road.
  static (Point At, Point Side, float Yaw) Line() {
    float best = 1e9f; (Point, Point, float) found = default;
    for (int i = 10; i < S.Road.Count - 10; i += 2) for (int k = 0; k < 8; k++) for (int s = -1; s < 2; s += 2) {
      float yaw = k * MathF.PI / 4; var side = Point.Forward(yaw + MathF.PI / 2); var at = S.Road[i] + side * (s * 9f);
      float low = 1e9f, high = -1e9f; bool wet = false;
      for (float a = -1; a <= 33; a += 1.5f) for (float b = -1; b <= 9; b += 2.5f) { var q = S.Sample(at + side * a + Point.Forward(yaw) * b); low = MathF.Min(low, q.Y); high = MathF.Max(high, q.Y); wet |= q.Water > q.Y; }
      float cost = high - low + (wet ? 100 : 0) + S.Walls.Count(b => (b.Center - (at + side * 10 + Point.Forward(yaw) * 4)).Squared < 900) * 3 + S.Plots.Count(b => (b.Walls.Center - (at + side * 10 + Point.Forward(yaw) * 4)).Squared < 500) * 3 + S.Trees.Count(t => (t.At - (at + side * 10 + Point.Forward(yaw) * 4)).Squared < 130) * 2;
      if (cost < best) { best = cost; found = (at, side, yaw); }
    }
    return found;
  }
  static void Fixtures(PigmentRows rows, List<DistrictCorner> points, List<int> ids) {
    var w = S.Works;
    void Part(Fittings shape, Point at, float y, float yaw = 0, float pitch = 0, float wide = 1, float tall = 1) {
      int first = points.Count; M m = M.CreateScale(wide, tall, wide) * M.CreateRotationX(pitch) * M.CreateRotationY(yaw) * M.CreateTranslation(at.X, y, at.Z);
      foreach (var v in shape.Vertices) points.Add(new DistrictCorner(new Fittings.Vertex(V.Transform(v.Position, m), V.TransformNormal(v.Normal, m), v.Color, v.Material, v.Detail), rows));
      foreach (int i in shape.Indices) ids.Add(i + first);
    }
    void Door(Portal p, GateSize size) { var h = new Hoist(S, p, size); Part(Fittings.Bearings(h), p.Center, p.Base, p.Outward.Yaw); Part(Fittings.Leaf(h), p.Center, p.Base, p.Outward.Yaw); }
    Door(w.Entrance, GateSize.Outer); Door(w.Lock, GateSize.Grille); Door(w.Shortcut, GateSize.Grille); Door(w.Sluice, GateSize.Sluice);
    float chest = S.Sample(w.Chest).Y;
    Part(Fittings.Coffer(false), w.Chest, chest, w.Sluice.Outward.Yaw);
    Part(Fittings.Coffer(true), Chest.Hinge(w), chest + Chest.Rim, w.Sluice.Outward.Yaw);
    var plan = Run = Labyrinth.Contracts.RunPlan.For(S, 0);
    void Prop(Spot q) {
      switch (q.Kind) {
        case SpotKind.Person: Part(Fittings.Stall((Person)q.Arg).Footed(IslandPieces.Fall(S, q)), q.At, q.Y, q.Facing.Yaw); break;
        case SpotKind.Part: case SpotKind.Riddle: case SpotKind.Brazier: break; // with their puzzle
        case SpotKind.TurnCoffer: case SpotKind.Chest: case SpotKind.Prize: case SpotKind.Barrel: case SpotKind.RuneCoffer: case SpotKind.KeyCoffer: case SpotKind.BellCoffer:
          Part(Fittings.Casket(q.Kind, false), q.At, q.Y, q.Facing.Yaw);
          Part(Fittings.Casket(q.Kind, true), q.At + q.Facing * Fittings.CasketBack, q.Y + Fittings.CasketRim, q.Facing.Yaw); break;
        case SpotKind.Rune: Part(Fittings.PillarFoot(), q.At, q.Y, q.Facing.Yaw); Part(Fittings.Pillar(), q.At, q.Y, q.Facing.Yaw); break;
        case SpotKind.Bell: Part(Fittings.Bell(q.Arg, false), q.At, q.Y, q.Facing.Yaw); break;
        case SpotKind.Chime: Part(Fittings.Chime(), q.At, q.Y, q.Facing.Yaw); break;
        case SpotKind.Hearth: Part(Fittings.Prop(q.Kind, 0, plan), q.At, q.Y, q.Facing.Yaw); Part(Fittings.Flames(), q.At, q.Y); break;
        case SpotKind.Hold: Part(Fittings.Prop(q.Kind, 0, plan), q.At, q.Y, q.Facing.Yaw); Part(Fittings.HungRope(), q.At, q.Y, q.Facing.Yaw); break;
        case SpotKind.Place: case SpotKind.Errand: case SpotKind.Lore: case SpotKind.Pool: case SpotKind.Blind: break;
        default: Part(Fittings.Prop(q.Kind, q.Arg, plan), q.At, q.Y, q.Facing.Yaw); break;
      }
    }
    foreach (var q in plan.Spots) Prop(q);
    PuzzleFixtures(plan, (shape, m) => {
      int first = points.Count;
      foreach (var v in shape.Vertices) points.Add(new DistrictCorner(new Fittings.Vertex(V.Transform(v.Position, m), V.TransformNormal(v.Normal, m), v.Color, v.Material, v.Detail), rows));
      foreach (int i in shape.Indices) ids.Add(i + first);
    });
    Pools.Clear();
    // The island as it is on the first morning, or as DAY and DONE=1 leave it.
    var run = new RunState(plan);
    if (Environment.GetEnvironmentVariable("DAY") is string day) run.Day = byte.Parse(day);
    if (Environment.GetEnvironmentVariable("DONE") == "1") {
      run.Planked = 255;
      for (int i = 0; i < plan.Spots.Count; i++) run.Spots[i] |= RunState.Opened | RunState.Cut;
    }
    foreach (var piece in IslandPieces.For(plan, S))
      if (piece.Water) Pools.Add(piece);
      else if (piece.When == null || piece.When(run)) Part(piece.Shape(), piece.At, piece.Y, piece.Yaw, wide: piece.Wide, tall: piece.Tall);
    foreach (var bed in Beds) Part(bed.Core, bed.At, bed.Y);
    MazeLive(points, ids, rows, plan);
    var spire = plan.Maze.Spire;
    if (spire != null) { var tower = Fittings.Spire(spire, S.Seed); Console.WriteLine($"spire at {spire.At} height {spire.Height:F1} bearing {spire.Bearing - spire.Floor:F1}, {spire.Feet.Count} feet, {spire.At.Distance(w.Chest):F1} m from the coffer, {tower.Indices.Count / 3} triangles"); Part(tower, spire.At, spire.Floor); }
    // A line of every creature and weapon, in the open, facing the viewer.
    var stand = Line();
    int nth = 0;
    if (Environment.GetEnvironmentVariable("LINE") == "island") {
      // Every place, then every thing an errand leaves about, each at its own footprint.
      void Row(Fittings shape, float along, float back) { var at = stand.At + stand.Side * along + Point.Forward(stand.Yaw) * -back; Part(shape, at, S.Sample(at).Y, stand.Yaw); }
      for (int k = 1; k < (int)PlaceKind.Count; k++) Row(Fittings.Landmark((PlaceKind)k), ((k - 1) % 8) * 4.1f, k < 9 ? 0 : 5.5f);
      for (int k = 0; k < (int)Quest.Count; k++) { Row(Fittings.Token((Quest)k, false), k * 1.6f, -4.5f); Row(Fittings.Token((Quest)k, true), k * 1.6f, -6.2f); }
      for (int g = 1; g < (int)Ware.Count; g++) Row(Fittings.Pile((Ware)g), g * .62f, -8);
      return;
    }
    void Foe(FoeKind kind, FoeState state, float progress, float gap) {
      var at = stand.At + stand.Side * (nth++ * 0f + Along); Along += gap;
      var parts = Fittings.Beast(kind); var pose = new M[FoeMotion.MostParts];
      FoeMotion.Pose(kind, state, progress, 1.1f, state == FoeState.Chase ? 1 : 0, 2.2f, pose);
      var place = M.CreateRotationY(stand.Yaw) * M.CreateTranslation(at.X, S.Sample(at).Y, at.Z);
      for (int i = 0; i < parts.Length; i++) {
        int first = points.Count; var m = pose[i] * place;
        foreach (var v in parts[i].Vertices) points.Add(new DistrictCorner(new Fittings.Vertex(V.Transform(v.Position, m), V.TransformNormal(v.Normal, m), v.Color, v.Material, v.Detail), rows));
        foreach (int k in parts[i].Indices) ids.Add(k + first);
      }
    }
    Foe(FoeKind.Rat, FoeState.Chase, 0, 1); Foe(FoeKind.Moth, FoeState.Chase, 0, 1.4f); Foe(FoeKind.Hound, FoeState.Chase, 0, 1.6f);
    Foe(FoeKind.Hound, FoeState.Windup, .8f, 1.9f); Foe(FoeKind.Briar, FoeState.Rest, 0, 2); Foe(FoeKind.Briar, FoeState.Windup, .9f, 2.2f);
    Foe(FoeKind.Sentinel, FoeState.Rest, 0, 2.2f); Foe(FoeKind.Sentinel, FoeState.Windup, .9f, 3.4f);
    Foe(FoeKind.Warden, FoeState.Chase, 0, 4.2f); Foe(FoeKind.Warden, FoeState.Slam, .78f, 4.2f); Foe(FoeKind.Warden, FoeState.Sweep, .8f, 4.2f); Foe(FoeKind.Warden, FoeState.Exposed, .5f, 0);
    float along = 0;
    foreach (var good in new[] { Ware.Knife, Ware.Spear, Ware.Axe, Ware.Maul, Ware.Cutlass, Ware.Billhook, Ware.Count }) {
      var at = stand.At + stand.Side * (along + 3) + Point.Forward(stand.Yaw) * 3; along += .7f;
      Part(Fittings.Weapon(good), at, S.Sample(at).Y + 1.3f, stand.Yaw, -MathF.PI / 2);
    }
    for (int g = 1; g < (int)Ware.Count; g++) {
      var at = stand.At + stand.Side * (g * .55f) + Point.Forward(stand.Yaw) * 4.2f;
      Part(Fittings.Pile((Ware)g), at, S.Sample(at).Y, stand.Yaw);
    }
  }
}}
