using System; using System.Collections.Generic; using System.Globalization; using System.IO; using System.Linq; using System.Runtime.InteropServices;
using Labyrinth.Art; using Labyrinth.Contracts; using Labyrinth.Rendering; using Labyrinth.World;
using V = System.Numerics.Vector3;
namespace Studio {
// The small animals of an island, as the game draws them. HERD names a file
// that adds more, a line for each:
//   kind at yaw doing [height] [size]
//   yaw    degrees, ~ from the way @line faces, or inland from @mouth. doing: stand, walk, run, graze, rest, sit, heed, call, fly, glide, perch
internal static partial class Shot {
  // What the survey has settled where: by species, how many come out by day and
  // by night, and how far the nearest is from the places a crew walks through.
  static void Fauna() {
    var routes = new WildlifeRoutes(S); var w = S.Works; var road = S.Road;
    foreach (var g in routes.Ranges.Where(r => r.HomeStatus == TrailEnd.Resource).GroupBy(r => r.Species.Id).OrderBy(g => g.Key)) {
      int Out(float day) => g.Sum(r => Enumerable.Range(0, r.Slots).Count(i => r.ObserveSlot(day * Rules.Day, i, out _, out _)));
      float Off(Point to) => g.Min(r => S.Frame.ToWorld(r.Site.At).Distance(to));
      Console.WriteLine($"{g.First().Species.Name,-22} ranges {g.Count(),3} slots {g.Sum(r => r.Slots),4} out {Out(.3f),4} {Out(.5f),4} {Out(.8f),4}  landing {Off(S.Port.Landing),5:F0} town {Off(S.Port.Center),5:F0} road {road.Min(Off),5:F0} gate {Off(w.Entrance.Center),5:F0}");
    }
  }

  static Func<float, AnimalSight>[] Herd(string file) => File.ReadAllLines(file).Select(l => l.Split(' ', StringSplitOptions.RemoveEmptyEntries)).Where(f => f.Length > 3 && f[0][0] != '#').Select((f, i) => {
    var kind = Enum.Parse<AnimalKind>(f[0], true); var at = Spot(f[1], f.Length > 4 ? f[4] : "0"); float yaw = float.Parse(f[2].TrimStart('~')) * MathF.PI / 180 + (f[2][0] == '~' ? f[1].StartsWith("@mouth") ? Mouth().Inland.Yaw : Line().Yaw : 0), own = (i * .618f + .37f) % 1; string doing = f[3];
    float size = f.Length > 5 ? float.Parse(f[5]) : 1, haste = doing == "run" ? 1 : 0, pace = doing is "walk" or "run" ? AnimalMotion.Stride(kind, haste) * (kind is AnimalKind.Dog or AnimalKind.Goat ? 1.6f + haste : 1.3f + haste) : 0;
    return (Func<float, AnimalSight>)(t => {
      var p = Point.Forward(yaw) * (pace * t); float y = f.Length > 4 ? at.Y : S.Sample(new Point(at.X, at.Z) + p).Y;
      var m = new Mood { Seconds = t + i * 3, Own = own, Go = pace > 0 ? 1 : 0, Haste = haste, Stride = pace * t / AnimalMotion.Stride(kind, haste) + own, Look = .5f * AnimalMotion.Glance(t, own, 2) };
      switch (doing) { case "graze": m.Feed = 1; break; case "rest": m.Rest = 1; break; case "sit": m.Sit = 1; break; case "heed": m.Heed = 1; m.Look = 0; break; case "call": m.Call = .5f + .5f * MathF.Sin(t * 9 + 1.3f); break;
        case "fly": m.Fly = 1; m.Power = 1; m.Beat = own + t * (kind == AnimalKind.Gull ? 2.8f : kind == AnimalKind.Martin ? 9 : kind == AnimalKind.Heron ? 2.1f : 4.5f); break; case "glide": m.Fly = 1; m.Bank = .35f; break; }
      return new AnimalSight { Kind = kind, At = new V(at.X + p.X, y, at.Z + p.Z), Yaw = yaw, Size = size, Tint = 0x808080, Own = own, Mood = m };
    });
  }).ToArray();

  static partial void AddAnimals(Pack pack, Chunk[] chunks, FrameFacts facts, string[][] cams) {
    var file = Environment.GetEnvironmentVariable("HERD"); if (file == null) return;
    pack.Layout("beast", AnimalCorner.Size, "\"position\":[3,\"FLOAT\",false,0],\"normal\":[4,\"BYTE\",true,12],\"colour\":[4,\"UNSIGNED_BYTE\",true,16],\"joints\":[4,\"UNSIGNED_BYTE\",true,20],\"cloth\":[2,\"FLOAT\",false,24]");
    var herd = Herd(file); float start = float.Parse(Environment.GetEnvironmentVariable("SECONDS_AT") ?? "43.1");
    for (int cam = 0; cam < cams.Length; cam++) {
      if (!Wanted(cam)) continue;
      string clip = cams[cam].Skip(5).FirstOrDefault(x => x.StartsWith("clip=")); float rate = clip == null ? 30 : float.Parse(clip.Split('@')[1]);
      int pictures = clip == null ? 1 : Math.Max(1, (int)(float.Parse(clip.Substring(5).Split('@')[0]) * rate));
      var (eye, look) = Views[cam]; var view = System.Numerics.Matrix4x4.CreateLookAtLeftHanded(eye, look, V.UnitY) * System.Numerics.Matrix4x4.CreatePerspectiveFieldOfViewLeftHanded(1.05f, Aspect, .08f, 6000);
      // A clip keeps the rows of its first picture.
      var sheet = new AnimalSheet(); sheet.Open(eye, view); foreach (var a in herd) sheet.Put(a(0)); sheet.Close(); if (sheet.Used == 0) continue;
      var texels = new List<float>(sheet.Texels.Take(sheet.Used * AnimalSheet.Wide * 4)); int rows = sheet.Used;
      for (int l = 0; l < sheet.Copies.Length; l++) if (sheet.Count[l] > 0) {
        var cut = AnimalSheet.Cut(l); var kind = (AnimalKind)(l / AnimalSheet.Levels);
        pack.Mesh("animal " + kind, "beast", cut.Corners, cut.Faces.Select(f => (int)f).ToArray(), default, default, "Animal.Animal", "opaque", "Animal.Shadows", twosided: true, everywhere: true, cam: cam,
          placed: sheet.Copies[l].Take(sheet.Count[l]).SelectMany(c => new[] { c.X, c.Y, c.Z, 1, 0, 1, 0, 0 }).ToArray(), extra: new[] { rows, start, rate, pictures - 1 });
      }
      for (int k = 1; k < pictures; k++) { sheet.Open(eye, view); foreach (var a in herd) sheet.Put(a(k / rate)); sheet.Close(); if (sheet.Used != rows) throw new InvalidOperationException("Somebody left the picture"); texels.AddRange(sheet.Texels.Take(rows * AnimalSheet.Wide * 4)); }
      pack.Texture("_Beasts", "2d", "rgba32f", AnimalSheet.Wide, rows * pictures, 1, Bytes(texels.ToArray()), "clamp", generate: false, cam: cam);
      Console.WriteLine($"  animals for camera {cam}: {rows}, {sheet.Triangles} triangles in {sheet.Count.Count(c => c > 0)} draws");
    }
  }

  // The bodies on their own: how many triangles at each distance, and how long they took.
  static void Bodies_() {
    foreach (AnimalKind kind in Enum.GetValues<AnimalKind>()) { if (kind == AnimalKind.Count) continue;
      var clock = System.Diagnostics.Stopwatch.StartNew(); var b = AnimalBody.For(kind);
      Console.WriteLine($"{kind,-10} joints {b.Joints.Length,2} reach {b.Reach:F3} m  triangles {string.Join(" / ", b.Cuts.Select(c => c.Triangles)),-18} corners {string.Join(" / ", b.Cuts.Select(c => c.Corners.Length)),-18} {b.Cuts.Sum(c => c.Corners.Length * 32 + c.Faces.Length * 2) / 1024f,5:F0} KB {clock.ElapsedMilliseconds} ms");
    }
  }
}}
