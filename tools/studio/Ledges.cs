using System; using System.Collections.Generic; using System.Linq; using System.Numerics;
using Labyrinth.Art; using Labyrinth.Checks; using Labyrinth.Contracts; using Labyrinth.Rendering; using Labyrinth.World;
namespace Studio {
// Edges that run askew through the courses of the old walls, and which of them a camp fire in the maze lights.
internal static partial class Shot {
  static void Ledges() {
    var works = District.Build(S, Library(), groupByStreet: true, undergrowth: false).Single(c => c.Quarry != 0);
    var found = Program.SlantedLedges(S, works, out int standing);
    var panels = DistrictPanels.Fit(works);
    Console.WriteLine($"seed {S.Seed} page {(ReferenceEquals(S, Both.Second) ? 1 : 0)}: {standing} walls stand, {found.Select(l => l.Wall).Distinct().Count()} with a slanted ledge, {found.Count} ledges, {found.Sum(l => l.Length):F0} m; {works.Indices.Length / 3} triangles, rock {works.Quarry:x6} scan {Finishes.Quarry(works.Quarry)}, {panels.Count(p => (p & 60) == DistrictPanels.Pane)} corners read as glass, {panels.Count(p => (p & 60) == DistrictPanels.Plaster)} as limewash");
    // By area, the mean colour of all that stands upright: a repair of the shape must not change it.
    Vector3 sum = default; float area = 0;
    for (int i = 0; i < works.Indices.Length; i += 3) {
      ref readonly var a = ref works.Vertices[works.Indices[i]]; ref readonly var b = ref works.Vertices[works.Indices[i + 1]]; ref readonly var c = ref works.Vertices[works.Indices[i + 2]];
      var cross = Vector3.Cross(new Vector3(b.X - a.X, b.Y - a.Y, b.Z - a.Z), new Vector3(c.X - a.X, c.Y - a.Y, c.Z - a.Z)) / 2; float size = cross.Length();
      if (a.Material != 0 || MathF.Abs(cross.Y) > .5f * size) continue;
      sum += size / 3 * new Vector3(a.R + b.R + c.R, a.G + b.G + c.G, a.B + b.B + c.B); area += size;
    }
    sum *= 255 / area; Console.WriteLine($"  upright {area:F0} m2, mean colour {sum.X:F1} {sum.Y:F1} {sum.Z:F1}");
    var walls = S.FittedWalls();
    var gates = new[] { S.Works.Entrance, S.Works.Lock, S.Works.Shortcut, S.Works.Sluice };
    if (found.Count < 500)
      foreach (var wall in found.GroupBy(l => l.Wall)) {
        var l = wall.OrderByDescending(e => e.Length).First(); var gate = gates.OrderBy(g => g.Center.Distance(walls[wall.Key].Center)).First();
        Console.WriteLine($"  wall {wall.Key} {walls[wall.Key].Center.Distance(gate.Center):F1} m from gate {Array.IndexOf(gates, gate)}: {wall.Count()} ledges, {l.Length:F2} m from {l.From - new Vector3(gate.Center.X, gate.Base, gate.Center.Z)} to {l.To - new Vector3(gate.Center.X, gate.Base, gate.Center.Z)}");
      }
    foreach (var fire in ThisRun().Spots.Where(q => q.Kind == SpotKind.Hearth))
      foreach (var wall in found.GroupBy(l => l.Wall).Where(g => walls[g.Key].Center.Distance(fire.At) < 9))
        foreach (var l in wall.Where(l => l.Length > 1 && MathF.Min(l.From.Y, l.To.Y) < fire.Y + 3 && new Point((l.From.X + l.To.X) / 2, (l.From.Z + l.To.Z) / 2).Distance(fire.At) < 4.5f).OrderByDescending(l => l.Length).Take(6))
          Console.WriteLine($"  fire {fire.At.X:F1},{fire.At.Z:F1} y {fire.Y:F1}, wall {l.Wall}: {l.Length:F2} m from {l.From - new Vector3(0, fire.Y, 0)} to {l.To - new Vector3(0, fire.Y, 0)}");
  }
}
}
