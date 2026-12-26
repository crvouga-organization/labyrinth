using System; using System.Collections.Generic; using System.Linq;
using Labyrinth.Art; using Labyrinth.Contracts; using Labyrinth.Rendering;
using V = System.Numerics.Vector3;
namespace Studio {
internal static partial class Shot {
  // @head5/-3 is five metres downstream, three left of the thread of
  // the brook nearest the wheel. Negative distances look back up its valley.
  static Point Head(string offset) {
    var f = offset.Split('/');
    float along = float.Parse(f[0]), right = float.Parse(f[1]);
    var land = ((ILayeredIsland)S).Atlas.Land;
    Point Place(int i) => S.Frame.ToWorld(SurveyGrid.At(i));
    int cell = Enumerable.Range(0, SurveyGrid.Count).Where(i => (land[i].Form & Landform.Channel) != 0)
      .OrderBy(i => Place(i).Distance(S.Port.Wheel)).First();
    // Follow the greatest contributing area through pond breaks too.
    for (int n = 0; n < SurveyGrid.Count; n++) {
      int best = -1;
      for (int k = 0; k < 9; k++) {
        int i = cell + k % 3 - 1 + (k / 3 - 1) * SurveyGrid.Side;
        if ((uint)i >= SurveyGrid.Count || land[i].Downstream != cell || land[i].Depth <= 0) continue;
        if (best < 0 || land[i].Catchment > land[best].Catchment) best = i;
      }
      if (best < 0) break;
      cell = best;
    }
    while ((uint)cell < SurveyGrid.Count && (land[cell].Form & Landform.Sea) == 0) {
      int next = land[cell].Downstream;
      if ((uint)next >= SurveyGrid.Count || next == cell) break;
      Point delta = Place(next) - Place(cell);
      if (along <= delta.Length) return Place(cell) + delta.Unit * along + delta.Unit.Right * right;
      along -= delta.Length;
      cell = next;
    }
    throw new ArgumentOutOfRangeException(nameof(offset), "Beyond the end of the mill brook");
  }

  static partial void AddWater(Pack pack, Chunk[] chunks, FrameFacts facts, PigmentRows rows) {
    var clock = System.Diagnostics.Stopwatch.StartNew(); var loop = WaterTiles.Loop();
    // CRESTS=ANCHOR says when the tallest waves reach a place.
    if (Environment.GetEnvironmentVariable("COURSE") != null) { var zero = Anchor("@mouth0/0"); Point across = Anchor("@mouth1/0") - zero, in1 = Anchor("@mouth0/1") - zero; string Put(Point q) => $"{(q - zero).Dot(across):F1}/{(q - zero).Dot(in1):F1}"; foreach (var reach in Brook.For(S).Reaches) if (reach[^1].At.Distance(zero) < 25) Console.WriteLine("  course " + string.Join(" ", reach.Where((x, i) => x.At.Distance(zero) < 45 && i % 3 == 0).Select(x => $"{Put(x.At)}:{x.Level - Harbor.Sea:F1}m,{x.Speed:F1}m/s"))); var b = S.Port.Bridge; Console.WriteLine($"  bridge {Put(b.Center)} half {b.Half.X:F1} x {b.Half.Z:F1}, landing {Put(S.Port.Landing)}"); }
    if (Environment.GetEnvironmentVariable("CRESTS") is string where) { var at = Waters.For(S).Swell.At(Anchor(where)); var p = Anchor(where); var tops = new List<(float High, float When)>(); for (float t = 20; t < 200; t += .1f) { float h = Waters.For(S).Swell.Height(p, t, .85f); if (h > Waters.For(S).Swell.Height(p, t - .1f, .85f) && h >= Waters.For(S).Swell.Height(p, t + .1f, .85f)) tops.Add((h, t)); } Console.WriteLine($"  {where} {at.Depth:F2} m deep, open {at.Open:F2}: " + string.Join(", ", tops.OrderByDescending(x => x.High).Take(8).Select(x => $"{x.High:F2} m at {x.When:F1}"))); }
    foreach (var (name, texels) in new[] { ("_LabWaves", loop.Slopes), ("_LabHeaves", loop.Heaves) }) pack.Texture(name, "3d", "rg16h", WaterTiles.Side, WaterTiles.Side, WaterTiles.Frames, System.Runtime.InteropServices.MemoryMarshal.AsBytes<ushort>(texels));
    Console.WriteLine($"  wind sea {clock.ElapsedMilliseconds} ms"); clock.Restart();
    pack.Layout("brook", BrookCorner.Size, "\"position\":[3,\"FLOAT\",false,0],\"flow\":[4,\"FLOAT\",false,12],\"facts\":[4,\"UNSIGNED_BYTE\",true,28],\"more\":[4,\"UNSIGNED_BYTE\",true,32]");
    pack.Layout("cobble", CobbleCorner.Size, "\"position\":[3,\"FLOAT\",false,0],\"facts\":[4,\"UNSIGNED_BYTE\",true,12],\"more\":[4,\"UNSIGNED_BYTE\",true,16]");
    int pieces = 0, triangles = 0, cobbles = 0;
    foreach (var piece in WaterBrook.Build(S).Concat(WaterBrook.Floods(Run ??= ThisRun(), S))) { pieces++; triangles += piece.Faces.Length / 3; pack.Mesh("brook " + pieces, "brook", piece.Corners, piece.Faces.Select(x => (int)x).ToArray(), piece.Low, piece.High, "Stream.Stream", "water", twosided: true); cobbles += piece.CobbleFaces.Length / 3; pack.Mesh("cobbles " + pieces, "cobble", piece.Cobbles, piece.CobbleFaces.Select(x => (int)x).ToArray(), piece.Low, piece.High, "Cobble.Cobble", "opaque", "Cobble.Shadows", twosided: true); }
    foreach (var (piece, at) in Surges) { var moved = piece.Corners.ToArray(); for (int i = 0; i < moved.Length; i++) moved[i].Position += at; pack.Mesh("surge " + ++pieces, "brook", moved, piece.Faces.Select(x => (int)x).ToArray(), piece.Low + at, piece.High + at, "Stream.Stream", "water", twosided: true); }
    Console.WriteLine($"  brook {clock.ElapsedMilliseconds} ms, {pieces} pieces, {triangles} triangles, {cobbles} of stones");
    // Foam round what stands in the sea, spray at the falls, and a wake with SAIL=ticks into the crossing.
    pack.Layout("mark", MarkCorner.Size, "\"position\":[3,\"FLOAT\",false,0],\"flow\":[4,\"FLOAT\",false,12],\"more\":[4,\"FLOAT\",false,28],\"facts\":[4,\"UNSIGNED_BYTE\",true,44]");
    void Marks(string name, MarkCorner[] at, int[] order) => pack.Mesh(name, "mark", at, order, default, default, "Spray.Spray", "water", twosided: true, writes: false, everywhere: true);
    var marks = new List<MarkCorner>(); var faces = new List<int>();
    WaterMarks.Fixed(S, Run, marks, faces); WaterMarks.Falls(Brook.For(S), marks, faces); WaterMarks.Splashes(marks, faces); int still = faces.Count / 3; Marks("mark fixed", marks.ToArray(), faces.ToArray());
    if (!H.Davits) { marks.Clear(); faces.Clear(); WaterMarks.Launch(marks, faces); for (int i = 0; i < marks.Count; i++) { var m = marks[i]; var at = H.Boat(Phase); m.Position += new V(at.X, 0, at.Z); marks[i] = m; } Marks("mark launch", marks.ToArray(), faces.ToArray()); }
    Console.WriteLine($"  marks {still} triangles");
    if (H.Davits) BoatWake(pack);
    AddWake(Marks);
  }

  // Sample the same observations as DistrictView. Copy only new cards.
  // They carry their birth seconds and a lifetime, so one mesh serves a
  // whole clip without leaving the motion history behind at frame zero.
  static void BoatWake(Pack pack) {
    double clock = float.Parse(Environment.GetEnvironmentVariable("SECONDS_AT") ?? "43.1");
    for (int cam = 0; cam < Plans.Length; ++cam) {
      if (!Wanted(cam)) continue;
      var plan = Plans[cam];
      var arg = plan.Skip(5).FirstOrDefault(x => x.StartsWith("phase="));
      if (arg == null) continue;
      float phase = float.Parse(arg.Substring(6));
      var (pictures,rate) = Film(cam);
      float rain = plan.Length > 6 && float.TryParse(plan[6],out float wet) ? wet : 0;
      var marks = new WaterMarks(S); var corners = new List<MarkCorner>(); var order = new List<int>();
      int end = (int)MathF.Ceiling((pictures-1)*Rules.Hz/rate);
      for (int k = -Rules.Hz*9; k <= end; k++) {
        double t = clock+k/(double)Rules.Hz;
        var craft = H.Passage(Math.Clamp(phase+k,0,H.Crossing*2));
        Point last = H.Passage(Math.Clamp(phase+k-1,0,H.Crossing*2)).Center;
        marks.Cutter = craft;
        marks.Hull(craft.Center,(craft.Center-last)*Rules.Hz,t,rain);
        if (!marks.Take()) continue;
        for (int i = 0; i < marks.Corners.Length; i += 4) {
          var m = marks.Corners[i];
          if (m.Kind == 0 || m.Motion.Z != (float)t || m.Motion.Z+m.Motion.W < clock) continue;
          WaterMarks.Card(order,corners.Count);
          for (int j = i; j < i+4; j++) corners.Add(marks.Corners[j]);
        }
      }
      if (order.Count > 0) pack.Mesh("oar pools", "mark", corners.ToArray(), order.ToArray(), default,default,
        "Spray.Spray","water",twosided:true,writes:false,everywhere:true,cam:cam);
    }
  }
  // The sea as the game draws it: for each camera the parts before it that no wall hides.
  static void AddSea(Pack pack) {
    SeaGrid.Build(out var points, out var faces, out var starts); var sight = new WaterSight(S); float high = MathF.Tan(1.05f / 2), wide = high * Aspect; var drawn = new int[Views.Length];
    var seen = Views.Select((view, cam) => { int parts = 0; var stops = Stops(Plans[cam], view.Eye, view.Look); int steps = stops.Count == 1 ? 1 : 240;
      var (pictures,rate) = Film(cam);
      bool travelling = H.Davits && Plans[cam].Any(x => x.StartsWith("follow="));
      if (travelling) steps = Math.Max(steps,Math.Min(240,pictures));
      for (int k = 0; k < steps; k++) { float at = steps == 1 ? 0 : k / (steps - 1f); V eye = Along(stops, at, x => x.Eye), look = Along(stops, at, x => x.Look);
        if (travelling) DeckCamera(Plans[cam],at*(pictures-1)/rate,null,ref eye,ref look);
        V way = V.Normalize(look - eye); int open = sight.Open(eye);
        for (int i = 0; i < SeaGrid.Parts; i++) if ((open & 1 << i) != 0 && SeaGrid.Seen(i, MathF.Atan2(way.X, way.Z), MathF.Asin(way.Y), wide, high)) parts |= 1 << i; }
      return parts; }).ToArray();
    for (int i = 0; i < SeaGrid.Parts; i++) { var cams = Enumerable.Range(0, Views.Length).Where(c => (seen[c] & 1 << i) != 0).ToArray(); foreach (int c in cams) drawn[c] += (starts[i + 1] - starts[i]) / 3; if (cams.Length == 0) continue;
      var part = faces[starts[i]..starts[i + 1]]; var used = part.Distinct().OrderBy(x => x).ToArray(); var place = new Dictionary<int, int>(); for (int k = 0; k < used.Length; k++) place[used[k]] = k;
      pack.Mesh("sea " + i, "point", used.Select(x => points[x]).ToArray(), part.Select(x => place[x]).ToArray(), default, default, "Sea.Sea", "water", twosided: true, everywhere: true, cams: cams); }
    Console.WriteLine($"  sea of {faces.Length / 3} triangles: " + string.Join(", ", Enumerable.Range(0, Views.Length).Select(c => $"{Names[c]} {drawn[c]}")));
  }
  // Stands in every court of the maze and holds what WaterSight leaves out against the stone as it is drawn.
  static void SightInfo(Chunk[] chunks) {
    static V Stand(Chunk c, int i) { var v = c.Vertices[c.Indices[i]]; return new V(v.X, v.Y, v.Z); }
    var sight = new WaterSight(S); var maze = Maze.For(S); const int ways = 1024; int all = 0, none = 0, parts = 0, wrong = 0, asked = 0; var worst = new List<string>();
    var solid = chunks.Where(c => c.LeafCorners.Length == 0 && !c.PlantDetail).ToArray(); var dice = new Random(5); var cut = new V[3];
    foreach (var eye in maze.Bays.SelectMany(b => new[] { b.At, b.At + new Point(4 * (float)dice.NextDouble() - 2, 4 * (float)dice.NextDouble() - 2) }).Select(p => new V(p.X, S.Sample(p).Y + 1.62f, p.Z))) {
      int open = sight.Open(eye); all++; int count = System.Numerics.BitOperations.PopCount((uint)open); parts += count; if (count == 0) none++; if (count == SeaGrid.Parts) continue;
      foreach (float low in new[] { 0f, .8f }) { var hit = new bool[ways];
        foreach (var c in solid) for (int i = 0; i < c.Indices.Length; i += 3) { V a = Stand(c, i) - eye, b = Stand(c, i + 1) - eye, d = Stand(c, i + 2) - eye; a.Y += low; b.Y += low; d.Y += low;
          if (MathF.Min(a.Y, MathF.Min(b.Y, d.Y)) > 0 || MathF.Max(a.Y, MathF.Max(b.Y, d.Y)) < 0 || MathF.Abs(a.X) > 80 || MathF.Abs(a.Z) > 80) continue;
          int n = 0; if (a.Y * b.Y < 0) cut[n++] = V.Lerp(a, b, a.Y / (a.Y - b.Y)); if (b.Y * d.Y < 0) cut[n++] = V.Lerp(b, d, b.Y / (b.Y - d.Y)); if (d.Y * a.Y < 0) cut[n++] = V.Lerp(d, a, d.Y / (d.Y - a.Y)); if (n < 2) continue;
          float from = MathF.Atan2(cut[0].X, cut[0].Z), turn = MathF.IEEERemainder(MathF.Atan2(cut[1].X, cut[1].Z) - from, 2 * MathF.PI); if (turn < 0) { from += turn; turn = -turn; }
          for (int k = (int)MathF.Ceiling(from / (2 * MathF.PI) * ways - .02f); k <= (from + turn) / (2 * MathF.PI) * ways + .02f; k++) hit[((k % ways) + ways) % ways] = true; }
        for (int k = 0; k < ways; k++) { int sector = 1 + k * SeaGrid.Sectors / ways; if ((open & 1 << sector) != 0) continue; asked++; if (hit[k]) continue; wrong++; if (worst.Count < 12) worst.Add($"{eye.X:F1},{eye.Z:F1} +{eye.Y:F1} way {k * 360f / ways:F1} low {low}"); } } }
    Console.WriteLine($"{all} places in the maze, {none} without any sea, {parts / (float)all:F1} of {SeaGrid.Parts} parts drawn on average; of {asked} looks left out {wrong} meet no stone"); foreach (string w in worst) Console.WriteLine("  " + w);
  }
  // How the launch lies on the swell in the second a still shows.
  static Ride Afloat(Point at) => Waters.For(S).Aboard(at, LaunchLayout.HalfHull, Harbor.BoatHalfWidth, float.Parse(Environment.GetEnvironmentVariable("SECONDS_AT") ?? "43.1"), 0);
  // The last seconds of the launch, a wader and a fall into the water, as the game would write them.
  static void AddWake(Action<string, MarkCorner[], int[]> put) {
    var waters = Waters.For(S); double now = float.Parse(Environment.GetEnvironmentVariable("WAKE") ?? "0"); if (now <= 0) return;
    var marks = new WaterMarks(S); const float step = 1f / 60; Point walker = Anchor(Environment.GetEnvironmentVariable("WADE") ?? "@mouth-14/-3"), way = waters.Swell.Way(walker).Right;
    for (double t = now - 9; t < now + float.Parse(Environment.GetEnvironmentVariable("WAKE_FOR") ?? "0.1"); t += step) { int phase = Math.Clamp(Phase + (int)((t - now) * Rules.Hz), 0, Harbor.Journey), then = Math.Clamp(phase - 1, 0, Harbor.Journey);
      marks.Hull(H.Boat(phase), (H.Boat(phase) - H.Boat(then)) * Rules.Hz, t, 0);
      Point p = walker + way * (float)((t - now) * 1.4); marks.Body(1, p, S.Sample(p).Y, 1.7f, .2f, t, 0); if ((int)(t * 2) != (int)((t - step) * 2)) marks.Strike(p, S.Sample(p).Y, .45f, t, 0); }
    var order = new int[WaterMarks.Most * 6]; for (int i = 0; i < WaterMarks.Most; i++) { int c = 4 * i; new[] { c, c + 1, c + 2, c + 2, c + 1, c + 3 }.CopyTo(order, 6 * i); }
    put("mark wake", marks.Corners.ToArray(), order); }
}}
