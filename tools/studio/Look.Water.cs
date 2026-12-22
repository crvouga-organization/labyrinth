using System; using System.Collections.Generic; using System.Linq;
using Labyrinth.Art; using Labyrinth.Contracts; using Labyrinth.Rendering;
namespace Studio {
internal static partial class Shot {
  static partial void AddWater(Pack pack, Chunk[] chunks, FrameFacts facts, PigmentRows rows) {
    var clock = System.Diagnostics.Stopwatch.StartNew(); var loop = WaterTiles.Loop();
    if (Environment.GetEnvironmentVariable("WATER_FACTS") != null) for (int c = 0; c < 4; c++) { double sum = 0, square = 0; for (int i = c; i < loop.Length; i += 4) { double v = loop[i] / 255.0 - .5; sum += v; square += v * v; } int n = loop.Length / 4; Console.WriteLine($"  channel {c} mean {sum / n:F4} deviation {Math.Sqrt(square / n):F4}"); }
    pack.Texture("_LabWaves", "3d", "rgba8", WaterTiles.Side, WaterTiles.Side, WaterTiles.Frames, loop);
    Console.WriteLine($"  wind sea {clock.ElapsedMilliseconds} ms"); clock.Restart();
    pack.Layout("brook", BrookCorner.Size, "\"position\":[3,\"FLOAT\",false,0],\"flow\":[4,\"FLOAT\",false,12],\"facts\":[4,\"UNSIGNED_BYTE\",true,28],\"more\":[4,\"UNSIGNED_BYTE\",true,32]");
    pack.Layout("cobble", CobbleCorner.Size, "\"position\":[3,\"FLOAT\",false,0],\"facts\":[4,\"UNSIGNED_BYTE\",true,12],\"more\":[4,\"UNSIGNED_BYTE\",true,16]");
    int pieces = 0, triangles = 0, cobbles = 0;
    foreach (var piece in WaterBrook.Build(S)) { pieces++; triangles += piece.Faces.Length / 3; pack.Mesh("brook " + pieces, "brook", piece.Corners, piece.Faces.Select(x => (int)x).ToArray(), piece.Low, piece.High, "Stream.Stream", "water", twosided: true); cobbles += piece.CobbleFaces.Length / 3; pack.Mesh("cobbles " + pieces, "cobble", piece.Cobbles, piece.CobbleFaces.Select(x => (int)x).ToArray(), piece.Low, piece.High, "Cobble.Cobble", "opaque", twosided: true); }
    Console.WriteLine($"  brook {clock.ElapsedMilliseconds} ms, {pieces} pieces, {triangles} triangles, {cobbles} of stones");
  }
}}
