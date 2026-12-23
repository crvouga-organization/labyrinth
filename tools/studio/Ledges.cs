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
    var walls = S.FittedWalls();
    foreach (var fire in ThisRun().Spots.Where(q => q.Kind == SpotKind.Hearth))
      foreach (var wall in found.GroupBy(l => l.Wall).Where(g => walls[g.Key].Center.Distance(fire.At) < 9))
        foreach (var l in wall.Where(l => l.Length > 1 && MathF.Min(l.From.Y, l.To.Y) < fire.Y + 3 && new Point((l.From.X + l.To.X) / 2, (l.From.Z + l.To.Z) / 2).Distance(fire.At) < 4.5f).OrderByDescending(l => l.Length).Take(6))
          Console.WriteLine($"  fire {fire.At.X:F1},{fire.At.Z:F1} y {fire.Y:F1}, wall {l.Wall}: {l.Length:F2} m from {l.From - new Vector3(0, fire.Y, 0)} to {l.To - new Vector3(0, fire.Y, 0)}");
  }
}
}
