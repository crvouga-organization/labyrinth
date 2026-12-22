using System; using System.Linq; using Labyrinth.Contracts; using Labyrinth.World;
namespace Studio { internal static partial class Shot {
  // The brook in numbers, and the steepest places it passes, for choosing views.
  static void Drops() { var s = (SurveyedIsland)S; var clock = System.Diagnostics.Stopwatch.StartNew(); var brook = Brook.For(s); long took = clock.ElapsedMilliseconds;
    Console.WriteLine($"{brook.Reaches.Count} reaches, {brook.Reaches.Sum(r => r[^1].Along):F0} m, {brook.Reaches.Sum(r => r.Length)} stations, {brook.Sills.Count} sills, {brook.Stones.Count} stones, {took} ms");
    foreach (var r in brook.Reaches.OrderByDescending(r => r[^1].Along).Take(6)) Console.WriteLine($"  {r[^1].Along:F0} m from {r[0].At.X:F0},{r[0].At.Z:F0} at {r[0].Level:F1} to {r[^1].At.X:F0},{r[^1].At.Z:F0} at {r[^1].Level:F1}; width {r.Average(x => x.Left + x.Right):F1} (most {r.Max(x => x.Left + x.Right):F1}), speed {r.Average(x => x.Speed):F1} (most {r.Max(x => x.Speed):F1}), slope most {r.Max(x => x.Slope):F2}, above ground {r.Average(x => x.Level - s.Sample(x.At).Y):F2} (least {r.Min(x => x.Level - s.Sample(x.At).Y):F2}), off stage {r.Average(x => MathF.Abs(x.Level - s.Sample(x.At).Water)):F2}");
    // Views up the brook from the bank below its best falls.
    foreach (var (reach, along, drop) in brook.Sills.OrderByDescending(x => x.Drop * (1 + .5f * Rules.Unit(9, (ulong)(x.Along * 8)))).Where((_, i) => i % 7 == 0).Take(8)) {
      var line = brook.Reaches[reach]; Brook.Station Near(float at) => line.OrderBy(x => MathF.Abs(x.Along - at)).First();
      var low = Near(along + 7); var up = Near(along - 3); var p = low.At + low.Way.Right * (low.Right + .8f);
      Console.WriteLine($"view fall{drop * 100:F0} {p.X:F1},{p.Z:F1} 1.6 {up.At.X:F1},{up.At.Z:F1} 0"); }
  }
}}
