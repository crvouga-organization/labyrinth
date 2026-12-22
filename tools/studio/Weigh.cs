using System; using System.Collections.Generic; using System.Linq; using Labyrinth.Art; using Labyrinth.Contracts; using Labyrinth.Rendering;
namespace Studio { internal static partial class Shot {
  // What the far levels cost the loading browser: Studio.dll OUT SEED 0 levels
  // Working time only. A crowded machine makes every step look longer, so the
  // worst steps are taken from the best of three.
  static void Weigh() {
    var library = Library(); var chunks = District.Build(S, library, groupByStreet: true, wildlife: new WildlifeRoutes(S)).SelectMany(District.VisibleSections).ToArray();
    var plan = RunPlan.For(S); var maze = new MazeDrawing(plan, S).Finish(); long bytes = 0; var triangles = new long[4]; int pieces = 0; var best = new List<double>();
    for (int round = 0; round < 3; round++) {
      GC.Collect(); GC.WaitForPendingFinalizers(); long before = GC.GetTotalMemory(true);
      var models = new DistrictModels(S, library); int n = 0; var clock = new System.Diagnostics.Stopwatch();
      foreach (var steps in chunks.Select(models.Steps).Append(models.Steps(maze))) {
        clock.Restart(); foreach (var _ in steps) { double took = clock.Elapsed.TotalMilliseconds; if (round == 0) best.Add(took); else best[n] = Math.Min(best[n], took); n++; clock.Restart(); }
      }
      bytes = GC.GetTotalMemory(true) - before;
      if (round == 2) foreach (var source in chunks.Cast<object>().Concat(maze.Beds.Select(b => b.Core))) foreach (var m in models.Take(source) ?? Array.Empty<Model>()) { pieces++; for (int i = 0; i < 4; i++) triangles[i] += m.Levels[i].Faces.Length / 3; }
    }
    best.Sort(); Console.WriteLine($"far levels of seed {S.Seed}: {pieces} pieces, triangles {string.Join(" ", triangles)}; {best.Sum():F0} ms in {best.Count} steps, worst {string.Join(" ", best.Skip(best.Count - 5).Select(x => x.ToString("F1")))} ms; {bytes / 1e6:F0} MB until the graphics card has them");
  }
} }
