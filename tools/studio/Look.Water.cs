using System; using System.Collections.Generic; using System.Linq;
using Labyrinth.Art; using Labyrinth.Contracts; using Labyrinth.Rendering;
using V = System.Numerics.Vector3;
namespace Studio {
internal static partial class Shot {
  static partial void AddWater(Pack pack, Chunk[] chunks, FrameFacts facts, PigmentRows rows) {
    var clock = System.Diagnostics.Stopwatch.StartNew(); var loop = WaterTiles.Loop();
    if (Environment.GetEnvironmentVariable("WATER_FACTS") != null) for (int c = 0; c < 4; c++) { double sum = 0, square = 0; for (int i = c; i < loop.Length; i += 4) { double v = (double)BitConverter.UInt16BitsToHalf(loop[i]); sum += v; square += v * v; } int n = loop.Length / 4; Console.WriteLine($"  channel {c} mean {sum / n:F4} deviation {Math.Sqrt(square / n):F4}"); }
    pack.Texture("_LabWaves", "3d", "rgba16h", WaterTiles.Side, WaterTiles.Side, WaterTiles.Frames, System.Runtime.InteropServices.MemoryMarshal.AsBytes<ushort>(loop));
    Console.WriteLine($"  wind sea {clock.ElapsedMilliseconds} ms"); clock.Restart();
    pack.Layout("brook", BrookCorner.Size, "\"position\":[3,\"FLOAT\",false,0],\"flow\":[4,\"FLOAT\",false,12],\"facts\":[4,\"UNSIGNED_BYTE\",true,28],\"more\":[4,\"UNSIGNED_BYTE\",true,32]");
    pack.Layout("cobble", CobbleCorner.Size, "\"position\":[3,\"FLOAT\",false,0],\"facts\":[4,\"UNSIGNED_BYTE\",true,12],\"more\":[4,\"UNSIGNED_BYTE\",true,16]");
    int pieces = 0, triangles = 0, cobbles = 0;
    foreach (var piece in WaterBrook.Build(S).Concat(WaterBrook.Floods(Run ??= ThisRun(), S))) { pieces++; triangles += piece.Faces.Length / 3; pack.Mesh("brook " + pieces, "brook", piece.Corners, piece.Faces.Select(x => (int)x).ToArray(), piece.Low, piece.High, "Stream.Stream", "water", twosided: true); cobbles += piece.CobbleFaces.Length / 3; pack.Mesh("cobbles " + pieces, "cobble", piece.Cobbles, piece.CobbleFaces.Select(x => (int)x).ToArray(), piece.Low, piece.High, "Cobble.Cobble", "opaque", twosided: true); }
    foreach (var (piece, at) in Surges) { var moved = piece.Corners.ToArray(); for (int i = 0; i < moved.Length; i++) moved[i].Position += at; pack.Mesh("surge " + ++pieces, "brook", moved, piece.Faces.Select(x => (int)x).ToArray(), piece.Low + at, piece.High + at, "Stream.Stream", "water", twosided: true); }
    Console.WriteLine($"  brook {clock.ElapsedMilliseconds} ms, {pieces} pieces, {triangles} triangles, {cobbles} of stones");
    // Foam round what stands in the sea, spray at the falls, and a wake with SAIL=ticks into the crossing.
    pack.Layout("mark", MarkCorner.Size, "\"position\":[3,\"FLOAT\",false,0],\"flow\":[4,\"FLOAT\",false,12],\"more\":[4,\"FLOAT\",false,28],\"facts\":[4,\"UNSIGNED_BYTE\",true,44]");
    void Marks(string name, MarkCorner[] at, int[] order) => pack.Mesh(name, "mark", at, order, default, default, "Spray.Spray", "water", twosided: true, writes: false, everywhere: true);
    var marks = new List<MarkCorner>(); var faces = new List<int>();
    WaterMarks.Fixed(S, Run, marks, faces); WaterMarks.Falls(Brook.For(S), marks, faces); int still = faces.Count / 3; Marks("mark fixed", marks.ToArray(), faces.ToArray());
    marks.Clear(); faces.Clear(); WaterMarks.Launch(marks, faces); for (int i = 0; i < marks.Count; i++) { var m = marks[i]; var at = H.Boat(Phase); m.Position += new V(at.X, 0, at.Z); marks[i] = m; } Marks("mark launch", marks.ToArray(), faces.ToArray());
    Console.WriteLine($"  marks {still} triangles");
    AddWake(Marks);
  }
  // How the launch lies on the swell in the second a still shows.
  static Ride Afloat(Point at) => Waters.For(S).Aboard(at, Harbor.BoatHalfLength, Harbor.BoatHalfWidth, float.Parse(Environment.GetEnvironmentVariable("SECONDS_AT") ?? "43.1"), 0);
  // The last seconds of the launch, a wader and a fall into the water, as the game would write them.
  static void AddWake(Action<string, MarkCorner[], int[]> put) {
    var waters = Waters.For(S); double now = float.Parse(Environment.GetEnvironmentVariable("WAKE") ?? "0"); if (now <= 0) return;
    var marks = new WaterMarks(waters); const float step = 1f / 60; Point walker = Anchor(Environment.GetEnvironmentVariable("WADE") ?? "@mouth-14/-3"), way = waters.Swell.Way(walker).Right;
    for (double t = now - 9; t < now + 6; t += step) { int phase = Math.Clamp(Phase + (int)((t - now) * Rules.Hz), 0, Harbor.Journey), then = Math.Clamp(phase - 1, 0, Harbor.Journey);
      marks.Hull(H.Boat(phase), (H.Boat(phase) - H.Boat(then)) * Rules.Hz, t, 0);
      Point p = walker + way * (float)((t - now) * 1.4); marks.Body(1, p, S.Sample(p).Y, 1.7f, .2f, t, 0); if ((int)(t * 2) != (int)((t - step) * 2)) marks.Strike(p, S.Sample(p).Y, .45f, t, 0); }
    var order = new int[WaterMarks.Most * 6]; for (int i = 0; i < WaterMarks.Most; i++) { int c = 4 * i; new[] { c, c + 1, c + 2, c + 2, c + 1, c + 3 }.CopyTo(order, 6 * i); }
    put("mark wake", marks.Corners.ToArray(), order); }
}}
