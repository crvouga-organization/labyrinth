using System; using System.Collections.Generic; using System.Linq; using Labyrinth.Rendering; using V = System.Numerics.Vector3;
namespace Studio {
internal static partial class Shot {
  // Hedges, climbers and roots, laid out as the game lays them.
  static void AddMantle(Pack pack) {
    pack.Layout("mantle", MantleCorner.Bytes, "\"position\":[3,\"FLOAT\",false,0],\"normal\":[4,\"BYTE\",true,12],\"facts\":[4,\"UNSIGNED_BYTE\",true,16],\"uv\":[2,\"UNSIGNED_SHORT\",true,20],\"dye\":[4,\"UNSIGNED_BYTE\",true,24]");
    long solid = 0, cards = 0, fine = 0, corners = 0; int n = 0;
    foreach (var bed in Beds) {
      void Put(string name, Mantle part, string program, string pass, string shadow, bool twosided) {
        if (part.Empty) return; var at = new V(bed.At.X, bed.Y, bed.At.Z); V low = new V(1e9f), high = new V(-1e9f);
        var moved = part.Corners.Select(c => c.Moved(at)).ToArray(); foreach (var c in moved) { low = V.Min(low, c.Position); high = V.Max(high, c.Position); }
        pack.Mesh($"{name} {n}", "mantle", moved, part.Faces.ToArray(), low, high, program, pass, shadow, twosided);
      }
      Put("mantle", bed.Solid, "Mantle.Mantle", "opaque", "Mantle.Shadows", false); Put("mantle leaves", bed.Cards, "Mantle.Mantle_CUT", "cutout", null, true); Put("mantle sprigs", bed.Close, "Mantle.Mantle_CUT", "cutout", null, true); n++;
      solid += bed.Solid.Faces.Count / 3; cards += bed.Cards.Faces.Count / 3; fine += bed.Close.Faces.Count / 3; corners += bed.Solid.Corners.Count + bed.Cards.Corners.Count + bed.Close.Corners.Count;
    }
    Console.WriteLine($"  mantle: {n} beds, triangles {solid} solid, {cards} leaves, {fine} close by, {corners * MantleCorner.Bytes / 1e6:F1} MB of corners, most in one mesh {Beds.Max(b => Math.Max(b.Solid.Corners.Count, Math.Max(b.Cards.Corners.Count, b.Close.Corners.Count)))}");
  }
}}
