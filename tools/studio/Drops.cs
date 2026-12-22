using System; using System.Linq; using Labyrinth.Contracts; using Labyrinth.World;
namespace Studio { internal static partial class Shot {
  // The brook in numbers, and the steepest places it passes, for choosing views.
  static void Drops() { var s = (SurveyedIsland)S; var clock = System.Diagnostics.Stopwatch.StartNew(); var brook = Brook.For(s); long took = clock.ElapsedMilliseconds;
    Console.WriteLine($"{brook.Reaches.Count} reaches, {brook.Reaches.Sum(r => r.Length) * Brook.Pace:F0} m, {brook.Stones.Count} stones, {took} ms");
    foreach (var r in brook.Reaches.OrderByDescending(r => r.Length).Take(6)) Console.WriteLine($"  {r.Length * Brook.Pace:F0} m from {r[0].At.X:F0},{r[0].At.Z:F0} at {r[0].Level:F1} to {r[^1].At.X:F0},{r[^1].At.Z:F0} at {r[^1].Level:F1}; width {r.Average(x => x.Left + x.Right):F1} (most {r.Max(x => x.Left + x.Right):F1}), speed {r.Average(x => x.Speed):F1} (most {r.Max(x => x.Speed):F1}), slope most {r.Max(x => x.Slope):F2}, above ground {r.Average(x => x.Level - s.Sample(x.At).Y):F2} (least {r.Min(x => x.Level - s.Sample(x.At).Y):F2}), off stage {r.Average(x => MathF.Abs(x.Level - s.Sample(x.At).Water)):F2}");
    foreach (var x in brook.Reaches.SelectMany(r => r.Where((_, i) => i % 20 == 0)).OrderByDescending(x => x.Slope).Take(6)) Console.WriteLine($"  steep {x.At.X:F0},{x.At.Z:F0} slope {x.Slope:F2} way {x.Way.X:F2},{x.Way.Z:F2} width {x.Left + x.Right:F1} white {x.White:F2}");
  }
}}
