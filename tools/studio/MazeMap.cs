using System; using System.Linq; using Labyrinth.Contracts;
namespace Studio { internal static partial class Shot {
  static void MazeText() {
    var t = System.Diagnostics.Stopwatch.StartNew(); var m = Maze.For(S); Console.WriteLine($"mount {t.ElapsedMilliseconds} ms bays {m.Bays.Count} rings {string.Join(",", m.Bays.GroupBy(b => b.Ring).Select(g => g.Key + ":" + g.Count()))} entry {m.Entry} gate {m.Gate} depth {(m.Gate>=0?m.Bays[m.Gate].Depth:-9)} heart {m.Heart} depth {(m.Heart>=0?m.Bays[m.Heart].Depth:-9)} unreach {m.Bays.Count(b => b.Depth < 0)} dead {m.Bays.Count(b=>b.Exits==1)}");
    var w = S.Works; Console.WriteLine($"heights {S.Walls.Min(b=>b.Top-S.Sample(b.Center).Y):F1}..{S.Walls.Max(b=>b.Top-S.Sample(b.Center).Y):F1} avg {S.Walls.Average(b=>b.Top-S.Sample(b.Center).Y):F1} floor {m.Bays.Min(b=>b.Y):F1}..{m.Bays.Max(b=>b.Y):F1}");
    float x0 = m.Bays.Min(b => b.At.X), x1 = m.Bays.Max(b => b.At.X), z0 = m.Bays.Min(b => b.At.Z), z1 = m.Bays.Max(b => b.At.Z);
    for (float z = z1; z >= z0; z -= 12) { string a = "", c = "";
      for (float x = x0; x <= x1; x += 12) { int i = m.Find(new Point(x, z)); if (i < 0) { a += "    "; c += "    "; continue; }
        var b = m.Bays[i]; string mark = b.Ring == Ring.Hedge ? " " : b.Ring == Ring.Stone ? "." : "#";
        void At(Point p, string s) { if (m.Find(p) == i) mark = s; }
        At(w.Pen, "p"); At(w.Den, "d"); At(w.Pan, "w"); At(w.Plate, "s"); At(w.Chest, "T"); if (i == m.Entry) mark = "E";
        a += $"{(b.Depth < 0 ? "?" : b.Depth.ToString()),2}{mark}" + (m.Open(i, 0) ? (b.Gates & 1) != 0 ? "G" : " " : "|"); c += "--" + (m.Open(i, 3) ? (b.Gates & 8) != 0 ? "G" : " " : "-") + "+"; }
      Console.WriteLine(a); Console.WriteLine(c); }
  }
}}
