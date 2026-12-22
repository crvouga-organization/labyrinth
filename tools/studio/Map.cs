using System; using System.IO; using System.Linq; using Labyrinth.Contracts; using Labyrinth.World;
namespace Studio { internal static partial class Shot {
  // 1.4 km at 1 m per pixel, world frame
  static void Map(string file, SurveyedIsland s, Point lo, int w, int h, float m = 1) {
    var px = new byte[w * h * 3];
    void Set(int x, int z, int rgb, float a = 1) { if ((uint)x >= w || (uint)z >= h) return; int i = ((h - 1 - z) * w + x) * 3; for (int c = 0; c < 3; c++) px[i + c] = (byte)(px[i + c] * (1 - a) + ((rgb >> (16 - 8 * c)) & 255) * a); }
    System.Threading.Tasks.Parallel.For(0, h, z => { for (int x = 0; x < w; x++) {
      var p = lo + new Point(x, z) * m; var g = s.Sample(p); float y2 = s.Sample(p + new Point(-m, m)).Y;
      float shade = Math.Clamp(1 + (g.Y - y2) * .28f / m, .45f, 1.4f); int rgb;
      if (g.Depth > 0) rgb = g.Y < Harbor.Sea - .02f && g.Water <= Harbor.Sea + .01f ? Mix(0x4a90b8, 0x123050, Math.Min(1, g.Depth / 14)) : 0x35a0e0;
      else { rgb = Mix(0xb5a970, 0x5d8a43, g.Cover); rgb = Mix(rgb, 0x777068, Math.Clamp((g.Y - 60) / 60, 0, .7f)); rgb = Mix(rgb, 0xa06a38, g.Wear);
        rgb = Scale(rgb, shade); }
      Set(x, z, rgb); } });
    void Box(Block b, int rgb) { for (float x = -b.Half.X; x <= b.Half.X; x += m / 2) for (float z = -b.Half.Z; z <= b.Half.Z; z += m / 2) Dot(b.Center + new Point(x, z), 0, rgb); }
    void Dot(Point p, int r, int rgb) { var q = (p - lo) * (1 / m); for (int a = -r; a <= r; a++) for (int b = -r; b <= r; b++) if (a * a + b * b <= r * r + 1) Set((int)q.X + a, (int)q.Z + b, rgb); }
    foreach (var t in s.Trees) Dot(t.At, m < 1 ? 3 : 1, 0x1d4a22);
    foreach (var b in s.Walls) Box(b, 0x302c38);
    foreach (var b in s.Plots) Box(b.Walls, 0xc02818);
    for (int i = 1; i < s.Road.Count; i++) for (float t = 0; t < 1; t += .01f) Dot(s.Road[i - 1] * (1 - t) + s.Road[i] * t, 0, 0xffe070);
    var H = new Harbor(s.Port.Landing); Box(new Block(H.Ship, new Point(3.2f, 10), 0), 0xffffff);
    Overlay(s, Dot, Box);
    File.WriteAllBytes(file, px); Console.WriteLine($"{file} {w}x{h}");
  }
  static partial void Overlay(SurveyedIsland s, Action<Point, int, int> dot, Action<Block, int> box);
  static int Mix(int a, int b, float t) { int r = 0; for (int k = 0; k < 24; k += 8) r |= (int)(((a >> k) & 255) * (1 - t) + ((b >> k) & 255) * t) << k; return r; }
  static int Scale(int a, float t) { int r = 0; for (int k = 0; k < 24; k += 8) r |= Math.Clamp((int)(((a >> k) & 255) * t), 0, 255) << k; return r; }
  static void MapCommand(string dir, ulong seed) {
    var s = (SurveyedIsland)S; Map(Path.Combine(dir, $"map-{s.Seed}.rgb"), s, new Point(-900, -900), 900, 900, 2);
    var c = s.Port.Landing; Map(Path.Combine(dir, $"town-{s.Seed}.rgb"), s, c + new Point(-150, -60), 900, 900, .333f);
  }
}}
