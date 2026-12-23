using System; using System.Collections.Generic; using System.Linq; using System.Reflection; using Labyrinth.Contracts; using Labyrinth.Rendering;
using Labyrinth.Art; using V = System.Numerics.Vector3;
namespace Studio { internal static partial class Shot {
  static void WallHoles() {
    var plan = RunPlan.For(S); var maze = new MazeDrawing(plan, S).Finish(); var w = maze.Walls;
    T Get<T>(string n) => (T)typeof(WallSight).GetField(n, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(w);
    var east = Get<float[]>("east"); var north = Get<float[]>("north"); int wide = Get<int>("wide"); float left = Get<float>("left"), near = Get<float>("near");
    var tris = new Dictionary<(int, int), List<(V, V, V, bool)>>();
    void Tri(V a, V b, V c, bool bed) { var l = V.Min(a, V.Min(b, c)); var h = V.Max(a, V.Max(b, c));
      for (int x = (int)MathF.Floor(l.X / 4); x <= (int)MathF.Floor(h.X / 4); x++) for (int z = (int)MathF.Floor(l.Z / 4); z <= (int)MathF.Floor(h.Z / 4); z++) { if (!tris.TryGetValue((x, z), out var k)) tris[(x, z)] = k = new(); k.Add((a, b, c, bed)); } }
    var bays = plan.Maze.Bays; float x0 = bays.Min(b => b.At.X) - 12, x1 = bays.Max(b => b.At.X) + 12, z0 = bays.Min(b => b.At.Z) - 12, z1 = bays.Max(b => b.At.Z) + 12;
    foreach (var c in District.Build(S, Library(), groupByStreet: true, wildlife: new WildlifeRoutes(S))) for (int i = 0; i < c.Indices.Length; i += 3) {
      V P(int k) { var v = c.Vertices[c.Indices[i + k]]; return new V(v.X, v.Y, v.Z); } V a = P(0); if (a.X < x0 || a.X > x1 || a.Z < z0 || a.Z > z1) continue; Tri(a, P(1), P(2), false); }
    foreach (var b in maze.Beds) foreach (var part in new[] { b.Core, b.Fine }) for (int i = 0; i < part.Indices.Count; i += 3) Tri(b.Origin + part.Vertices[part.Indices[i]].Position, b.Origin + part.Vertices[part.Indices[i + 1]].Position, b.Origin + part.Vertices[part.Indices[i + 2]].Position, true);
    bool Hit(V o, V d) { // along d, whole length
      for (int k = 0, lx = int.MinValue, lz = 0; k <= 4; k++) { var p = o + d * (k / 4f); int cx = (int)MathF.Floor(p.X / 4), cz = (int)MathF.Floor(p.Z / 4); if (cx == lx && cz == lz) continue; lx = cx; lz = cz; if (!tris.TryGetValue((cx, cz), out var list)) continue;
        foreach (var (a, b, c, _) in list) { V e = b - a, f = c - a, q = V.Cross(d, f); float det = V.Dot(e, q); if (MathF.Abs(det) < 1e-9f) continue; V t = o - a; float u = V.Dot(t, q) / det; if (u < -1e-4f || u > 1.0001f) continue; V r = V.Cross(t, e); float v = V.Dot(d, r) / det; if (v < -1e-4f || u + v > 1.0001f) continue; float s = V.Dot(f, r) / det; if (s >= 0 && s <= 1) return true; } }
      return false; }
    var by = new SortedDictionary<int, int>(); long seams = 0, asked = 0, open = 0; int edges = 0, holed = 0; var worst = new List<(int, string)>();
    foreach (var bay in bays) for (int way = 0; way < 4; way++) {
      int x = (int)((bay.At.X - left) / Maze.Pitch), z = (int)((bay.At.Z - near) / Maze.Pitch);
      float rim = ((way & 1) == 0 ? east : north)[x - (way == 2 ? 1 : 0) + wide * (z - (way == 3 ? 1 : 0))]; if (rim == float.MinValue) continue;
      var go = Maze.Ways[way]; var on = go.Right; edges++; int here = 0; float lo = 99, hi = -99, sl = 99, sh = -99;
      for (float s = -5.95f; s < 6; s += .1f) { var near2 = 0; for (float y = bay.Y + .3f; y < rim - 1; y += .25f) { var p = bay.At + go * (Maze.Pitch / 2 - 1.2f) + on * s; var q2 = p + go * 2.4f; if (y < S.Sample(p).Y + .05f || y < S.Sample(q2).Y + .05f || S.Walls.Any(o => y < o.Top + .1f && (o.Contains(p, .1f) || o.Contains(q2, .1f)))) continue; asked++; bool T(float up) => Hit(new V(p.X, y + up, p.Z), new V(go.X, 0, go.Z) * 2.4f); if (T(0)) continue; if (T(.004f) && T(-.004f)) { seams++; continue; } if (open < 12) { int up = 0, down = 0; while (up < 400 && !T(up * .002f)) up++; while (down < 400 && !T(-down * .002f)) down++; bool Half(float a, float b, float h) => Hit(new V(p.X + go.X * a, y + h, p.Z + go.Z * a), new V(go.X, 0, go.Z) * (b - a)); Console.WriteLine($"  hole at s {s:F2} y {y:F3} bay {bay.Y:F3}: {(up + down) * 2} mm tall, from {y - down * .002f:F3} to {y + up * .002f:F3}; at the middle just above it is hit in {string.Join(",", Enumerable.Range(0, 12).Where(k => Half(k * .2f, k * .2f + .2f, up * .002f + .002f)).Select(k => $"{k * .2f - 1.2f:F1}"))} below in {string.Join(",", Enumerable.Range(0, 12).Where(k => Half(k * .2f, k * .2f + .2f, -down * .002f - .002f)).Select(k => $"{k * .2f - 1.2f:F1}"))}"); } open++; here++; lo = MathF.Min(lo, y - bay.Y); hi = MathF.Max(hi, y - bay.Y); sl = MathF.Min(sl, s); sh = MathF.Max(sh, s); near2++; } if (near2 > 0) by[(int)MathF.Round(s * 10)] = by.GetValueOrDefault((int)MathF.Round(s * 10)) + near2; }
      if (here > 0) { holed++; worst.Add((here, $"{here} lines at {bay.At.X:F1},{bay.At.Z:F1} way {way}: {sl:F2}..{sh:F2} along, {lo:F1}..{hi:F1} up of {rim - bay.Y:F1}")); }
    }
    if (by.Count < 30) Console.WriteLine(string.Join(" ", by.Select(o => $"{o.Key / 10f}:{o.Value}"))); Console.WriteLine($"seed {S.Seed}: {edges} closed sides, {asked} lines, {seams} in a seam under 8 mm, {open} go through, in {holed} sides"); foreach (var o in worst.OrderByDescending(o => o.Item1).Take(14)) Console.WriteLine("  " + o.Item2);
  }
}}
