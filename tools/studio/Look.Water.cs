using System; using System.Collections.Generic; using System.Linq;
using Labyrinth.Art; using Labyrinth.Contracts; using Labyrinth.Rendering;
namespace Studio {
internal static partial class Shot {
  static partial void AddWater(Pack pack, Chunk[] chunks, FrameFacts facts, PigmentRows rows) {
    var clock = System.Diagnostics.Stopwatch.StartNew(); var loop = WaterTiles.Loop();
    if (Environment.GetEnvironmentVariable("WATER_FACTS") != null) for (int c = 0; c < 4; c++) { double sum = 0, square = 0; for (int i = c; i < loop.Length; i += 4) { double v = loop[i] / 255.0 - .5; sum += v; square += v * v; } int n = loop.Length / 4; Console.WriteLine($"  channel {c} mean {sum / n:F4} deviation {Math.Sqrt(square / n):F4}"); }
    pack.Texture("_LabWaves", "3d", "rgba8", WaterTiles.Side, WaterTiles.Side, WaterTiles.Frames, loop);
    Console.WriteLine($"  wind sea {clock.ElapsedMilliseconds} ms");
  }
}}
