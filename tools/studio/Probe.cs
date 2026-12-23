using System; using System.Collections.Generic; using System.Diagnostics; using System.Linq; using Labyrinth.Art; using Labyrinth.Contracts; using Labyrinth.Rendering;
namespace Studio {
internal static partial class Shot {
  static void Means(ScanPart[] parts) {
    var scans = new ScanPack(System.IO.File.ReadAllBytes(new[] { "tools/ingredients/Scans/scans.pack", ".local/studio/scans/scans.pack" }.First(System.IO.File.Exists)));
    for (int i = 0; i < parts.Length; i++) { var part = parts[i]; var st = new SurfaceStream(scans.Pages[part.Page].Colour, 0); byte[] px = null; int side = 0;
      foreach (bool ready in st.Decode()) if (ready && st.Level == 3) { side = st.Size >> 3; px = (byte[])st.Texels.Clone(); }
      double r = 0, g = 0, b = 0; int n = 0; foreach (var c in part.Levels[0].Corners) { int x = Math.Min(side - 1, c.U * side / 65536), y = Math.Min(side - 1, c.V * side / 65536), k = 4 * (y * side + x); r += Math.Pow(px[k] / 255.0, 2.2); g += Math.Pow(px[k + 1] / 255.0, 2.2); b += Math.Pow(px[k + 2] / 255.0, 2.2); n++; }
      Console.WriteLine($"NEAR scan {Scans.At(i).Name} page {part.Page}: linear {r / n:F3} {g / n:F3} {b / n:F3}"); }
  }
  static void Clock(Point eye) {
    var survey = new CoverSurvey(S, Run); var stones = Stones.For(S, Run); double tick = 1000.0 / Stopwatch.Frequency;
    for (int go = 0; go < 4; go++) { var one = new CoverScatter(S, survey, stones); var ms = new List<double>(); bool more = true;
      while (more) { long t = Stopwatch.GetTimestamp(); more = !one.Follow(eye, CoverScatter.AFrame); ms.Add((Stopwatch.GetTimestamp() - t) * tick); }
      var by = ms.OrderBy(x => x).ToArray(); if (go < 2) continue;
      Console.WriteLine($"NEAR time {ms.Count} frames, {ms.Sum():F0} ms, {one.All.Count()} things; p50 {by[by.Length / 2]:F2} p95 {by[by.Length * 95 / 100]:F2} p99 {by[by.Length * 99 / 100]:F2} most {by[^1]:F2}, {by[^2]:F2}, {by[^3]:F2}");
      if (go == 3) Console.WriteLine("NEAR time first: " + string.Join(" ", ms.Take(60).Select(x => x.ToString("F2")))); }
    { var geo = S.Frame.ToGeographic(eye); var whole = new CoverScatter(S, survey, stones); for (int go = 0; go < 4; go++) { var ms = new List<double>();
      for (int j = -2; j <= 2; j++) for (int i = -2; i <= 2; i++) { int tile = SurveyGrid.Owner(geo + new Point(i * SurveyGrid.Chunk, j * SurveyGrid.Chunk)); long t = Stopwatch.GetTimestamp(); whole.Survey(tile); ms.Add((Stopwatch.GetTimestamp() - t) * tick); }
      Console.WriteLine("NEAR time in one go: mean " + ms.Average().ToString("F2") + ", all " + string.Join(" ", ms.Select(x => x.ToString("F2")))); } }
    var cut = new PlantCut((ILayeredIsland)S); var list = new List<PlantObservation>(); int home = SurveyGrid.Owner(S.Frame.ToGeographic(eye));
    for (int go = 0; go < 5; go++) { list.Clear(); long t = Stopwatch.GetTimestamp(); cut.Read(home, list); Console.WriteLine($"NEAR time look up {list.Count} plants {(Stopwatch.GetTimestamp() - t) * tick:F2} ms, trees {list.Count(q => q.Tier == PlantTier.Tree)}"); }
  }
  static void Near(Labyrinth.Rendering.CoverScatter scatter, Labyrinth.Rendering.CoverSurvey survey) {
    var f = Environment.GetEnvironmentVariable("NEAR").Split(',').Select(float.Parse).ToArray();
    var eye = new Point(f[0], f[1]); var ahead = (new Point(f[2], f[3]) - eye).Unit; var right = ahead.Right;
    if (Environment.GetEnvironmentVariable("TIME") != null) { Clock(eye); return; }
    while (!scatter.Follow(eye, 4096)) { }
    if (Environment.GetEnvironmentVariable("TOWN") != null) { var town = S.Plots.Select(q => q.Walls.Center).ToArray(); int bush = 0, over = 0, big = 0, kept = 0, all = 0, wetted = 0; var wears = new List<float>();
      foreach (var c in town) { while (!scatter.Follow(c, 4096)) { } foreach (var t in scatter.All.Where(t => Math.Abs(t.At.X - c.X) + Math.Abs(t.At.Z - c.Z) < 9 && town.OrderBy(q => q.Distance(new Point(t.At.X, t.At.Z))).First().Equals(c))) {
        var p = new Point(t.At.X, t.At.Z); var w = survey.At(p); all++;
        if (t.Planted) { var card = CoverPlants.At((PlantKind)(t.Part - Scans.Count)); float r = card.Radius * t.Size; if (card.Height * t.Size > .45f) { bush++; if (Enumerable.Range(0, 8).Any(k => survey.At(p + Point.Forward(k * MathF.PI / 4) * (.8f * r)).Wear > .35f)) { over++; Console.WriteLine($"NEAR over: {(PlantKind)(t.Part - Scans.Count)} {card.Height * t.Size:F2} m at {p.X:F1},{p.Z:F1}"); } } }
        else if (Scans.At(t.Part).Height * t.Size > .12f && Scans.At(t.Part).Kind == ScanKind.Stone) { big++; if (w.Wear > .3f) { kept++; Console.WriteLine($"NEAR big: {Scans.At(t.Part).Name} {Scans.At(t.Part).Height * t.Size:F2} m at {p.X:F1},{p.Z:F1}"); } if (w.Moisture > .9f) wetted++; } } }
      Console.WriteLine($"NEAR town: {town.Length} houses, {all} things, {bush} plants over 45 cm and {over} of them over trodden ground; {big} stones over 12 cm, {kept} on trodden ground, {wetted} shown wet"); while (!scatter.Follow(eye, 4096)) { } }
    foreach (var q in S.Plots) Console.WriteLine($"NEAR plot {q.Use} at {q.Walls.Center.X:F1},{q.Walls.Center.Z:F1} door {q.Door.X:F1},{q.Door.Z:F1}");
    Console.WriteLine($"NEAR well {S.Port.Well.X:F1},{S.Port.Well.Z:F1} market {S.Port.Market.X:F1},{S.Port.Market.Z:F1}");
    foreach (var r in IslandRelief.For(S).Rocks) if (r.Center.Distance(eye) < f[4]) { var d = r.Center - eye; var g = survey.At(r.Center); Console.WriteLine($"NEAR relief rock at {r.Center.X:F2},{r.Center.Z:F2}: ahead {d.Dot(ahead):F1} right {d.Dot(right):F1}, r {r.Radius:F2} ground {S.Sample(r.Center).Y:F2} wear {g.Wear:F2} lane {g.Lane:F2}"); }
    foreach (var r in Stones.For(S, Run ??= ThisRun()).All) if (r.At.Distance(eye) < f[4]) { var d = r.At - eye; Console.WriteLine($"NEAR stone {r.Site} at {r.At.X:F2},{r.At.Z:F2}: ahead {d.Dot(ahead):F1} right {d.Dot(right):F1}, r {r.Radius:F2}"); }
    foreach (var t in scatter.All.Select(t => (t, d: new Point(t.At.X, t.At.Z) - eye)).Where(x => x.d.Length < f[4] && x.d.Dot(ahead) > .5f).OrderBy(x => x.d.Length)) {
      var p = new Point(t.t.At.X, t.t.At.Z); var s = survey.At(p); string kind = t.t.Planted ? ((PlantKind)(t.t.Part - Scans.Count)).ToString() : Scans.At(t.t.Part).Name;
      float wide = t.t.Planted ? CoverPlants.At((PlantKind)(t.t.Part - Scans.Count)).Radius * t.t.Size : .5f * MathF.Max(Scans.At(t.t.Part).MaxX - Scans.At(t.t.Part).MinX, Scans.At(t.t.Part).MaxZ - Scans.At(t.t.Part).MinZ) * t.t.Size;
      float high = t.t.Planted ? CoverPlants.At((PlantKind)(t.t.Part - Scans.Count)).Height * t.t.Size : Scans.At(t.t.Part).Height * t.t.Size;
      if (high < .12f && t.t.Planted) continue;
      float rim = Enumerable.Range(0, 8).Max(k => S.Sample(p + Point.Forward(k * MathF.PI / 4) * wide).Wear);
      Console.WriteLine($"NEAR {kind} at {p.X:F2},{p.Z:F2}: ahead {t.d.Dot(ahead):F1} right {t.d.Dot(right):F1}, r {wide:F2} high {high:F2}, wear {s.Wear:F2} raw {S.Sample(p).Wear:F2} rim {rim:F2}, lane {s.Lane:F2} room {s.Room:F2} tall {s.Tall:F2} litter {s.Litter:F2} moist {s.Moisture:F2} over sea {s.Height - Harbor.Sea:F2} size {t.t.Size:F2}");
    }
  }
}
}
