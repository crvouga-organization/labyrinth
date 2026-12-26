using System;
using System.Linq;
using V = System.Numerics.Vector3;
using Labyrinth.Rendering;

namespace Studio {
internal static partial class Shot {
  static void AddPilot(Pack pack, PigmentRows rows) {
    var timer = System.Diagnostics.Stopwatch.StartNew();
    var pilot = new PilotChart(S);
    var ink = pilot.Sheet;
    Console.WriteLine($"  pilot sheet {pilot.Depths.Length} stations, {pilot.Soundings.Count} depths, {ink.Vertices.Count} corners, {ink.Indices.Count/3} triangles, {timer.Elapsed.TotalMilliseconds:F2} ms");
    var center = new V(pilot.At.X,pilot.Y,pilot.At.Z);
    pack.Mesh("pilot","corner",ink.Vertices.Select(v => new DistrictCorner(v,rows)).ToArray(),ink.Indices.ToArray(),
      center+new V(-.47f,.01f,-.26f),center+new V(1.13f,.17f,.26f),"District.District","opaque",
      placed:new[] { pilot.At.X,pilot.Y,pilot.At.Z,1,0,1,0,0 });
  }
}}
