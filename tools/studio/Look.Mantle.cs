using System; using System.Collections.Generic; using System.Linq; using Labyrinth.Rendering; using V = System.Numerics.Vector3;
namespace Studio {
internal static partial class Shot {
  // Hedges, climbers and roots, laid out as the game lays them. Each camera sees the parts that the game would show it.
  static void AddMantle(Pack pack) {
    pack.Layout("mantle", MantleCorner.Bytes, "\"position\":[3,\"FLOAT\",false,0],\"normal\":[4,\"BYTE\",true,12],\"facts\":[4,\"UNSIGNED_BYTE\",true,16],\"uv\":[2,\"UNSIGNED_SHORT\",true,20],\"dye\":[4,\"UNSIGNED_BYTE\",true,24]");
    // From inside a hedge its faces are gone and its shoots hang in the air.
    for (int c = 0; c < Views.Length; c++) foreach (var b in Run.Built.All) if (Wanted(c) && b.Gap(new Labyrinth.Contracts.Point(Views[c].Eye.X, Views[c].Eye.Z)) < .1f && Views[c].Eye.Y > b.Bottom && Views[c].Eye.Y < b.Top + .1f) Console.WriteLine($"  WARNING: camera {Names[c]} stands inside a {b.Kind}. No player can.");
    long corners = 0; int n = 0; var seen = Enumerable.Range(0, Views.Length).Select(c => { Land.Look(new V(1e9f)); Land.Look(Views[c].Eye); return Enumerable.Range(0, Beds.Count).Select(b => InMaze == null ? MantleSight.Part.Near : InMaze.At(b, Views[c].Eye, MantleSight.Part.Near, Film(c).Pictures > 1 ? null : Land)).ToArray(); }).ToArray(); var drawn = new long[Views.Length];
    foreach (var bed in Beds) {
      void Put(string name, Mantle part, string program, string pass, string shadow, bool twosided, Func<int, bool> on) {
        var cams = Enumerable.Range(0, Views.Length).Where(c => Wanted(c) && on(c)).ToArray(); if (part.Empty || cams.Length == 0) return; foreach (int c in cams) drawn[c] += part.Faces.Count / 3;
        var at = new V(bed.At.X, bed.Y, bed.At.Z); V low = new V(1e9f), high = new V(-1e9f);
        var moved = part.Corners.Select(c => c.Moved(at)).ToArray(); foreach (var c in moved) { low = V.Min(low, c.Position); high = V.Max(high, c.Position); }
        pack.Mesh($"{name} {n}", "mantle", moved, part.Faces.ToArray(), low, high, program, pass, shadow, twosided, cams: cams);
      }
      int b = n++; bool Near(int c) => seen[c][b] == MantleSight.Part.Near;
      Put("mantle", bed.Solid, "Mantle.Mantle", "opaque", "Mantle.Shadows", false, Near); Put("mantle leaves", bed.Cards, "Mantle.Mantle_CUT", "cutout", null, true, Near); Put("mantle sprigs", bed.Close, "Mantle.Mantle_CUT", "cutout", null, true, c => Near(c) && Near39(bed, Views[c].Eye));
      Put("mantle far", bed.Distant, "Mantle.Mantle", "opaque", null, false, c => seen[c][b] == MantleSight.Part.Far);
      corners += bed.Solid.Corners.Count + bed.Cards.Corners.Count + bed.Close.Corners.Count + bed.Distant.Corners.Count;
    }
    long All(Func<Fittings.Bed, Mantle> of) => Beds.Sum(b => of(b).Faces.Count / 3L);
    Console.WriteLine($"  mantle: {n} beds, triangles {All(b => b.Solid)} solid, {All(b => b.Cards)} leaves, {All(b => b.Close)} close by, {All(b => b.Distant)} far, {corners * MantleCorner.Bytes / 1e6:F1} MB of corners, most in one mesh {Beds.Max(b => Math.Max(b.Solid.Corners.Count, Math.Max(b.Cards.Corners.Count, b.Close.Corners.Count)))}");
    for (int c = 0; c < Views.Length; c++) if (Wanted(c)) Console.WriteLine($"  mantle for {Names[c]}: {seen[c].Count(p => p == MantleSight.Part.Near)} near, {seen[c].Count(p => p == MantleSight.Part.Far)} far, {seen[c].Count(p => p == MantleSight.Part.Nothing)} hidden, {drawn[c]} triangles before the frustum");
  }
  static MantleSight InMaze; static WallSight BehindWalls;
  static bool Near39(Fittings.Bed bed, V eye) { V low = new V(1e9f), high = new V(-1e9f); foreach (var c in bed.Close.Corners) { low = V.Min(low, c.Position); high = V.Max(high, c.Position); } return V.Distance(eye - bed.Origin, V.Clamp(eye - bed.Origin, low, high)) < 39; }
}}
