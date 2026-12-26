using System; using System.Collections.Generic; using System.Globalization; using System.IO; using System.Linq; using System.Runtime.InteropServices;
using Labyrinth.Art; using Labyrinth.Contracts; using Labyrinth.Life; using Labyrinth.Rendering; using Labyrinth.World;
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

  static Func<float, AnimalSight>[] Herd(string file) => File.ReadAllLines(file).Select(l => l.Split(' ', StringSplitOptions.RemoveEmptyEntries)).Where(f => f.Length > 3 && f[0][0] != '#' && f[0] is not ("crew" or "foe")).Select((f, i) => {
    var kind = Enum.Parse<AnimalKind>(f[0], true); var at = Spot(f[1], f.Length > 4 ? f[4] : "0"); float yaw = float.Parse(f[2].TrimStart('~')) * MathF.PI / 180 + (f[2][0] == '~' ? f[1].StartsWith("@mouth") ? Mouth().Inland.Yaw : Line().Yaw : 0), own = (i * .618f + .37f) % 1; string doing = f[3];
    float size = f.Length > 5 ? float.Parse(f[5]) : 1, haste = doing == "run" ? 1 : 0, pace = doing is "walk" or "run" ? AnimalMotion.Stride(kind, haste) * (kind is AnimalKind.Dog or AnimalKind.Goat ? 1.6f + haste : 1.3f + haste) : 0;
    return (Func<float, AnimalSight>)(t => {
      var p = Point.Forward(yaw) * (pace * t); float y = f.Length > 4 ? at.Y : S.Sample(new Point(at.X, at.Z) + p).Y;
      var m = new Mood { Seconds = t + i * 3, Own = own, Go = pace > 0 ? 1 : 0, Haste = haste, Stride = pace * t / AnimalMotion.Stride(kind, haste) + own, Look = .5f * AnimalMotion.Glance(t, own, 2) };
      if (f.Length <= 4) { var ahead = Point.Forward(yaw) * .25f; var on = new Point(at.X, at.Z) + p; m.Slope = (S.Sample(on + ahead).Y - S.Sample(on - ahead).Y) * 2; if (doing is "rest" or "sit") y = AnimalHerd.Settle(q => S.Sample(q).Y, on, yaw, size, 1, y, ref m); }
      switch (doing) { case "graze": m.Feed = 1; break; case "rest": m.Rest = 1; break; case "sit": m.Sit = 1; break; case "heed": m.Heed = 1; m.Look = 0; break; case "call": m.Call = .5f + .5f * MathF.Sin(t * 9 + 1.3f); break;
        case "fly": m.Fly = 1; m.Power = 1; m.Beat = own + t * (kind == AnimalKind.Gull ? 2.8f : kind == AnimalKind.Martin ? 9 : kind == AnimalKind.Heron ? 2.1f : 4.5f); break; case "glide": m.Fly = 1; m.Bank = .35f; break; }
      return new AnimalSight { Kind = kind, At = new V(at.X + p.X, y, at.Z + p.Z), Yaw = yaw, Size = size, Tint = 0x808080, Own = own, Mood = m };
    });
  }).ToArray();

  // The sheep, the martins and the people of the village as each picture finds
  // them. Whoever draws the people runs the village, and tells of it here.
  // Include an earlier inspection and the bird's subsequent return
  // to its flock before starting a view of a busy landing.
  static int LookBack => (H.Wharf.Count > 0 ? 30 : 12) * Rules.Hz;
  static readonly Dictionary<int, (int Now, byte[] Prior)> watches = new();
  static void NextWatch(Village v, Sailor[] crew) =>
    v.Step(v.Tick + 1, Labyrinth.Simulation.Crew.NextClock(v.Clock, v.Tick + 1, S.Climate.DaylightHours), crew);

  static readonly Dictionary<(int Cam, int Picture), (List<ActorPose> Animals, Conditions Weather)> kept = new();
  static void Stock(int cam, int picture, Village village) {
    var animals = new List<ActorPose>();
    foreach (ref readonly var a in village.Sheep) animals.Add(new ActorPose(64 + a.Id, ActorKind.Sheep, new PropPose(a.Position, a.Y, a.Yaw), a.Velocity, a.Motion.Gaze, phase: a.Phase, slope: a.Motion.Slope, climb: a.Motion.RiseSpeed, pose: (byte)a.Pose, size: a.Size));
    foreach (ref readonly var b in village.Birds) animals.Add(new ActorPose(128 + b.Id, ActorKind.Bird, new PropPose(b.Position, b.Y, b.Yaw), b.Velocity, default, phase: b.Phase, climb: b.Climb, airborne: b.Airborne, feeding: b.Feeding, singing: b.Singing));
    kept[(cam, picture)] = (animals, village.Weather);
  }

  // Everybody the island itself keeps, as the game shows them. A line "crew at"
  // or "foe at [metres a second] [degrees]" in HERD sends somebody among them.
  sealed class Fauna_ {
    public readonly WildBatch Wild;
    public readonly AnimalField Field; readonly (Presence Who, Point At, Point Go)[] about; 
    static readonly IReadOnlyList<WildEncounter> nobody = Array.Empty<WildEncounter>();
    public Fauna_(Chunk[] chunks, string file) {
      Run ??= ThisRun();
      var routes = WildlifeRoutes.For(S);
      Field = new AnimalField(S, Run, routes, WildSeats, AnimalField.Lamps(chunks));
      Wild = new WildBatch(S.Frame, routes, supports: WildSeats, elsewhere: species => AnimalWild.Knows(species, out _), yard: Apiary.For(S, Run));
      about = file == null ? Array.Empty<(Presence, Point, Point)>() : File.ReadAllLines(file).Select(l => l.Split(' ', StringSplitOptions.RemoveEmptyEntries)).Where(f => f.Length > 1 && f[0] is "crew" or "foe").Select(f => (f[0] == "foe" ? Presence.Foe : Presence.Crew, Anchor(f[1]), f.Length > 3 ? Point.Forward(float.Parse(f[3]) * MathF.PI / 180) * float.Parse(f[2]) : default)).ToArray();
    }
    // The state of things so many seconds into a clip that begins at this hour.
    readonly Sailor[] crew = new Sailor[Rules.Crew];
    List<ActorPose> animals;
    Village village;
    int first, stepped;
    public void Among(int cam, int picture) {
      animals = kept.TryGetValue((cam, picture), out var stock) ? stock.Animals : null;
      if (picture != 0) return;
      village = null;
      if (watches.TryGetValue(cam, out var watch)) {
        village = Village.Restore(S, watch.Prior);
        first = watch.Now;
      }
    }
    void Tell(V eye, float day, float rain, float start, int step) {
      var news = Field.News; float t = step / (float)Rules.Hz;
      double seconds = start + step / (double)Rules.Hz;
      float clock = day * Rules.Day + step;
      news.Tick = (ulong)Math.Round(seconds * Rules.Hz); news.Seconds = seconds; news.Alpha = 1; news.Clock = clock; news.Rain = rain; news.Eye = eye;
      news.Night = AnimalNews.Dark(new Daylight(clock, S.Frame.North, S.Climate, rain).Sun.Y); news.Clear();
      // A basket collected part way through a walk must not be visible
      // to a bird before then, even if the first picture shows it full.
      if (village != null) {
        int tick = first + step;
        while ((int)village.Tick < tick) NextWatch(village, crew);
        foreach (ref readonly var r in village.Residents) if (!r.InBed) {
          var who = r.Identity;
          var face = new ResidentAppearance(who.Face, who.People, who.Age, who.Height, who.Complexion, r.Occupation);
          news.Resident(S, new ActorPose(r.Id, ActorKind.Resident, new PropPose(r.Position, r.Y, r.Yaw), r.Velocity, r.Gaze, r.LoadKg, phase: r.Phase, pose: (byte)r.Job, appearance: face), r.Load == Goods.Tideglass);
        }
      }
      news.Wind = WindAt(rain, village?.Weather);
      foreach (var (who, at, go) in about) { var p = at + go * t; news.Add(who, p, Math.Max(S.Sample(p).Y, Harbor.Sea), go.Length, who == Presence.Foe); }
    }
    public void Settle(V eye, float day, float rain, float start) {
      int lead = Math.Min(LookBack, (int)(start * Rules.Hz));
      if (village != null) lead = Math.Min(lead, first);
      for (stepped = -lead; stepped < 0; ++stepped) { Tell(eye, day, rain, start, stepped); Field.Step(); }
      Field.Settle();
    }
    public void Show(V eye, float day, float rain, float start, float t, AnimalSheet sheet) {
      // One observation per authority tick, including the ticks between
      // successive pictures. Drawing more often cannot advance the village.
      for (int until = (int)MathF.Round(t * Rules.Hz); stepped <= until; ++stepped) {
        Tell(eye, day, rain, start, stepped);
        Field.Step();
      }
      Field.News.Seconds = start + (double)t;
      Field.News.Eye = eye;
      Field.Bees?.Observe(Field.News);
      Field.Show(animals, animals, new WildPassage(nobody, nobody, 1), sheet);
    }
  }

  // The second animal mesh in the browser. Interleave the existing streams
  // for WebGL using the same offsets and normalized colour as WildlifeView.
  [StructLayout(LayoutKind.Sequential, Pack = 4)]
  struct WildCorner { public AnimalSkin.Frame Frame; public AnimalSkin.Coating Coat; }

  static void Ranges(Pack pack, Fauna_ fauna, int cam, int picture, V look, float diagonal) {
    var news = fauna.Field.News; var wild = fauna.Wild; var feet = ContactShade.NearFeet();
    V direction = look - news.Eye;
    var horizontal = new Point(direction.X, direction.Z);
    wild.Show(new Point(news.Eye.X, news.Eye.Z), news.Eye.Y, horizontal.Yaw,
      MathF.Atan2(direction.Y, horizontal.Length), news.Clock, (float)news.Seconds, diagonal,
      surface: Swimmers.On(S, news.Wind, news.Rain), feet: feet, bees: fauna.Field.Bees?.Visitors, flight: fauna.Field.Flights?.Observe);
    if (feet.Count > 0) Stands(cam, Math.Max(picture, 0), field => field.Walkers(feet));
    if (wild.IndexCount == 0) return;
    var corners = new WildCorner[wild.Count];
    for (int i = 0; i < corners.Length; i++) corners[i] = new WildCorner { Frame = wild.Frames[i], Coat = wild.Coats[i] };
    var faces = new int[wild.IndexCount];
    for (int i = 0; i < faces.Length; i++) faces[i] = wild.Indices[i];
    pack.Mesh("wildlife", "wild", corners, faces, wild.Minimum, wild.Maximum,
      "District.District", "opaque", "District.Shadows", cam: cam, frame: picture);
    if (picture <= 0) Console.WriteLine($"  wildlife for camera {cam}: {wild.Bodies} bodies, {wild.Detailed} detailed, {wild.Omitted} omitted, {wild.IndexCount / 3} triangles");
  }

  static partial void AddAnimals(Pack pack, Chunk[] chunks, FrameFacts facts, string[][] cams) {
    if (Environment.GetEnvironmentVariable("NOLIFE") == "1") return;
    var file = Environment.GetEnvironmentVariable("HERD"); var clock = System.Diagnostics.Stopwatch.StartNew();
    pack.Layout("wild", Marshal.SizeOf<WildCorner>(), "\"position\":[3,\"FLOAT\",false,0],\"normal\":[3,\"FLOAT\",false,12],\"tint\":[4,\"UNSIGNED_BYTE\",true,24],\"surface\":[3,\"FLOAT\",false,28]");
    pack.Layout("beast", AnimalCorner.Size, "\"position\":[3,\"FLOAT\",false,0],\"normal\":[4,\"BYTE\",true,12],\"colour\":[4,\"UNSIGNED_BYTE\",true,16],\"joints\":[4,\"UNSIGNED_BYTE\",true,20],\"cloth\":[2,\"FLOAT\",false,24]");
    var herd = file == null ? Array.Empty<Func<float, AnimalSight>>() : Herd(file); float start = float.Parse(Environment.GetEnvironmentVariable("SECONDS_AT") ?? "43.1"); var fauna = new Fauna_(chunks, file);
    Console.WriteLine($"  animals settled in {clock.ElapsedMilliseconds} ms: " + Settled(fauna.Field)); Console.WriteLine("  lamps " + string.Join("  ", AnimalField.Lamps(chunks).Select(l => $"{l.X:F1},{l.Z:F1} ={l.Y:F1}")));
    for (int cam = 0; cam < cams.Length; cam++) {
      if (!Wanted(cam)) continue;
      float day = cams[cam].Length > 5 ? float.Parse(cams[cam][5]) : .25f, rain = cams[cam].Length > 6 ? float.Parse(cams[cam][6]) : 0;
      string clip = cams[cam].Skip(5).FirstOrDefault(x => x.StartsWith("clip=")); float rate = clip == null ? 30 : float.Parse(clip.Split('@')[1]);
      int pictures = clip == null ? 1 : Math.Max(1, (int)(float.Parse(clip.Substring(5).Split('@')[0]) * rate));
      var (eye, look) = Views[cam]; var lens = System.Numerics.Matrix4x4.CreatePerspectiveFieldOfViewLeftHanded(1.05f, Aspect, .08f, 6000); var stops = Stops(cams[cam], eye, look);
      // Each picture has its own sheet, but one list of meshes serves the whole
      // clip, so whoever is seen at any time in it keeps a row throughout.
      var sheets = new List<AnimalSheet>(); fauna.Among(cam, 0); fauna.Settle(eye, day, rain, start);
      float half = MathF.Tan(1.05f * .5f), diagonal = .95f / MathF.Sqrt(1 + half * half * (1 + Aspect * Aspect));
      for (int k = 0; k < pictures; k++) {
        float along = pictures > 1 ? k / (pictures - 1f) : 0; along *= along * (3 - 2 * along);
        eye = Along(stops, along, x => x.Eye); look = Along(stops, along, x => x.Look);
        var sheet = new AnimalSheet();
        sheet.Open(eye, System.Numerics.Matrix4x4.CreateLookAtLeftHanded(eye, look, V.UnitY) * lens);
        foreach (var a in herd) sheet.Put(a(k / rate));
        if (k > 0) fauna.Among(cam, k);
        fauna.Show(eye, day, rain, start, k / rate, sheet);
        sheet.Close(); sheets.Add(sheet);
        Stands(cam, k, sheet.Press);
        Ranges(pack, fauna, cam, pictures > 1 ? k : -1, look, diagonal);
      }
      int[] most = Enumerable.Range(0, sheets[0].Copies.Length).Select(l => sheets.Max(s => s.Count[l])).ToArray(); int rows = most.Sum(); if (rows == 0) continue;
      int wide = AnimalSheet.Wide * 4; var texels = new float[rows * pictures * wide]; int first = 0;
      for (int l = 0; l < most.Length; l++) if (most[l] > 0) {
        var cut = AnimalSheet.Cut(l); var kind = (AnimalKind)(l / AnimalSheet.Levels);
        for (int k = 0; k < pictures; k++) for (int i = 0; i < sheets[k].Count[l]; i++) Array.Copy(sheets[k].Texels, (int)sheets[k].Copies[l][i].X * wide, texels, (k * rows + first + i) * wide, wide);
        // The coat of a row is that of whoever held it when it was last used.
        var coats = Enumerable.Range(0, most[l]).Select(i => sheets.Last(s => s.Count[l] > i).Copies[l][i]).ToArray();
        var with = sheets.Where(s => s.Count[l] > 0).ToArray(); V low = with.Select(s => s.Low[l]).Aggregate(V.Min), high = with.Select(s => s.High[l]).Aggregate(V.Max);
        pack.Mesh("animal " + kind, "beast", cut.Corners, cut.Faces.Select(f => (int)f).ToArray(), low, high, "Animal.Animal", "opaque", with.Any(s => s.Casts(l)) ? "Animal.Shadows" : null, twosided: true, cam: cam,
          placed: coats.SelectMany((c, i) => new[] { first + i, c.Y, c.Z, 1, 0, 1, 0, 0 }).ToArray(), extra: new[] { rows, start, rate, pictures - 1 });
        first += most[l];
      }
      pack.Texture("_Beasts", "2d", "rgba32f", AnimalSheet.Wide, rows * pictures, 1, Bytes(texels), "clamp", generate: false, cam: cam);
      Console.WriteLine($"  animals for camera {cam}: {sheets[0].Used}, {sheets.Max(s => s.Triangles)} triangles in {sheets.Max(s => s.Count.Count(c => c > 0))} draws: " + string.Join(", ", Enumerable.Range(0, AnimalSheet.Kinds).Select(k => (Kind: (AnimalKind)k, N: Enumerable.Range(0, AnimalSheet.Levels).Sum(l => sheets[0].Count[k * AnimalSheet.Levels + l]))).Where(x => x.N > 0).Select(x => $"{x.N} {x.Kind}")));
      Console.WriteLine("    " + string.Join("  ", Enumerable.Range(0, sheets[0].Count.Length).SelectMany(l => Enumerable.Range(0, sheets[0].Count[l]).Select(i => (Kind: (AnimalKind)(l / AnimalSheet.Levels), At: Trunk(sheets[0], (int)sheets[0].Copies[l][i].X))))
        .OrderBy(x => V.Distance(x.At, stops[0].Eye)).Take(20).Select(x => $"{x.Kind} {x.At.X:F1},{x.At.Z:F1} ={x.At.Y:F1} {V.Distance(x.At, stops[0].Eye):F0} m")));
    }
  }
  // Where the first joint of a row is, which is the trunk.
  static V Trunk(AnimalSheet s, int row) { int i = row * AnimalSheet.Wide * 4; return new V(s.Texels[i + 3], s.Texels[i + 7], s.Texels[i + 11]); }

  static string Settled(AnimalField f) => $"{f.Gulls.Count} gulls on {f.Places.Gulls.Count} perches, {f.Crows.Count} crows on {f.Places.Crows.Count}, {f.Places.Yards.Count} hens, {(f.Yard.Dog ? "a dog" : "no dog")} on {f.Places.Beat.Count} points, {f.Places.Burrows.Count} crabs, {f.Places.Shoals.Count} shoals, {f.Swarms.Lamps} lamps, {f.Wild} surveyed ranges";

  // What the field settles where, for finding a view: Studio.dll OUT SEED PAGE places
  // How far the feet a sheep stands on are from the ground there, in centimetres: front left and right, hind left and right.
  static string Footing(Point at, float y, float yaw, float phase, float slope, bool goes, float size) {
    var body = AnimalBody.For(AnimalKind.Sheep); var flat = new Flesh.Bone[AnimalBody.MostJoints]; var here = new Flesh.Bone[AnimalBody.MostJoints]; var turn = System.Numerics.Quaternion.CreateFromAxisAngle(V.UnitY, yaw); string all = "";
    if (AnimalHerd.Land(p => Math.Max(Harbor.Sea, S.Sample(p).Y), at, y, yaw, size, out float level, out float own)) (y, slope) = (level, own);
    AnimalMotion.Pose(AnimalKind.Sheep, body.Joints, new Mood { Go = goes ? 1 : 0, Stride = phase }, flat); AnimalMotion.Pose(AnimalKind.Sheep, body.Joints, new Mood { Go = goes ? 1 : 0, Stride = phase, Slope = slope }, here);
    foreach (int end in new[] { Beast.FrontL + 2, Beast.FrontL + 5, Beast.FrontL + 8, Beast.FrontL + 11 }) {
      var tip = new V(0, -body.Joints[end].Y, .038f); var foot = V.Transform(here[end].Out(tip), turn) * size;
      all += flat[end].Out(tip).Y > .01f ? "  --" : $" {100 * (y + foot.Y - S.Sample(new Point(at.X + foot.X, at.Z + foot.Z)).Y),3:F0}";
    }
    return $"[{all} at {slope,5:F2}]";
  }

  // When the flock is on its feet between dawn and dusk, which way it goes and
  // who is by. WALKS=1 lists the walks, WALKS=.62 follows twelve seconds from then.
  static void Walks_() {
    var village = new Village(S, families: Environment.GetEnvironmentVariable("FAMILIES") != "0"); var crew = new Sailor[Rules.Crew]; ulong tick = 1; int from = -1, close = (int)(float.Parse(Environment.GetEnvironmentVariable("WALKS")) * Rules.Day); Point began = default; float most = 0; string by = "";
    while (village.Clock < .8f * Rules.Day) {
      village.Step(tick, Labyrinth.Simulation.Crew.NextClock(village.Clock, tick, S.Climate.DaylightHours), crew); tick++;
      if (close < Rules.Day && village.Clock >= close && (village.Clock - close) % Rules.Hz == 0) {
        if (village.Clock > close + 12 * Rules.Hz) return;
        Console.Write("feet " + string.Join(" ", Enumerable.Range(0, village.Sheep.Length).Select(i => Footing(village.Sheep[i].Position, village.Sheep[i].Y, village.Sheep[i].Yaw, village.Sheep[i].Phase, village.Sheep[i].Motion.Slope, village.Sheep[i].Velocity.Length > .04f, village.Sheep[i].Size))) + " | ");
        Console.Write($"{(village.Clock - close) / Rules.Hz,3} s "); foreach (ref readonly var a in village.Sheep) Console.Write($" {a.Position.X:F1},{a.Position.Z:F1} {a.Velocity.Length:F1} {a.Pose}"); Console.Write("   by:");
        foreach (ref readonly var o in village.Residents) if (!o.InBed && o.Position.Distance(village.Sheep[0].Position) < 25) Console.Write($"  {o.Occupation} {o.Position.X:F1},{o.Position.Z:F1} {o.Speed:F1}"); Console.WriteLine();
      }
      if (close < Rules.Day || tick % 15 != 0) continue;
      int walking = 0; Point middle = default, way = default; foreach (ref readonly var a in village.Sheep) { middle += a.Position; way += a.Velocity; if (a.Velocity.Length > .15f) walking++; }
      int all = village.Sheep.Length; middle = middle * (1f / Math.Max(1, all)); way = way * (1f / Math.Max(1, all));
      if (walking * 2 >= all && all > 0) {
        if (from < 0) { from = village.Clock; began = middle; most = 0; by = ""; }
        foreach (ref readonly var r in village.Residents) if (!r.InBed && r.Position.Distance(middle) < 7) { string one = $"{r.Occupation} {r.Position.X:F1},{r.Position.Z:F1} at {(float)village.Clock / Rules.Day:F4}"; if (by.Length < 170) by += "; " + one; }
        most = Math.Max(most, way.Length);
      }
      else if (from >= 0) { if (began.Distance(middle) > 2) Console.WriteLine($"{(float)from / Rules.Day:F4} for {(village.Clock - from) / (float)Rules.Hz,5:F1} s from {began.X:F1},{began.Z:F1} to {middle.X:F1},{middle.Z:F1}, up to {most:F2} m/s{by}"); from = -1; }
    }
  }

  // Who is within thirty metres of a place, second by second, before any picture is drawn: WHO="place;day[;seconds] ..."
  static void Who_(string[] ask) {
    Run ??= ThisRun(); var fauna = new Fauna_(Array.Empty<Chunk>(), Environment.GetEnvironmentVariable("HERD")); var at = Anchor(ask[0]); float day = float.Parse(ask[1]); var eye = new V(at.X, S.Sample(at).Y + 1.6f, at.Z);
    var above = System.Numerics.Matrix4x4.CreateLookAtLeftHanded(eye + new V(0, 100, 0), eye, V.UnitZ) * System.Numerics.Matrix4x4.CreateOrthographicLeftHanded(60, 60, 1, 300);
    fauna.Settle(eye, day, 0, 43.1f);
    for (int k = 0; k <= (ask.Length > 2 ? int.Parse(ask[2]) : 0); k++) {
      var sheet = new AnimalSheet(); sheet.Open(eye, above); fauna.Show(eye, day, 0, 43.1f, k, sheet); sheet.Close();
      Console.WriteLine($"{at.X:F0},{at.Z:F0} at {day} after {k} s: " + string.Join("  ", Enumerable.Range(0, sheet.Count.Length).SelectMany(l => Enumerable.Range(0, sheet.Count[l]).Select(i => (Kind: (AnimalKind)(l / AnimalSheet.Levels), At: Trunk(sheet, (int)sheet.Copies[l][i].X)))).OrderBy(x => V.Distance(x.At, eye)).Take(40).Select(x => $"{x.Kind} {x.At.X:F1},{x.At.Z:F1} ={x.At.Y:F1}")));
    }
  }

  static void Places_() {
    if (Environment.GetEnvironmentVariable("WALKS") != null) { Walks_(); return; }
    if (Environment.GetEnvironmentVariable("WHO") is string who) { foreach (var one in who.Split(' ')) Who_(one.Split(';')); return; }
    var clock = System.Diagnostics.Stopwatch.StartNew(); Run ??= ThisRun(); double plan = clock.Elapsed.TotalMilliseconds; clock.Restart();
    foreach (var _ in AnimalSheet.Prepare()) { } double grown = clock.Elapsed.TotalMilliseconds; clock.Restart();
    var routes = WildlifeRoutes.For(S, default); double walked = clock.Elapsed.TotalMilliseconds; clock.Restart();
    // The processor time of this thread, so that a busy machine does not count. Once cold, then warm.
    static double Mine(Action work) { double from = Worked(); work(); return Worked() - from; }
    double stones = Mine(() => Stones.For(S, Run)), cold = 0, warm = 1e9, sites = 1e9, bodies = 1e9; AnimalField f = null;
    cold = Mine(() => f = new AnimalField(S, Run, routes, null, null)); for (int k = 0; k < 4; k++) { warm = Math.Min(warm, Mine(() => new AnimalField(S, Run, routes, null, null))); sites = Math.Min(sites, Mine(() => new AnimalPlaces(S, Run))); }
    for (int k = 0; k < 3; k++) { AnimalSheet.Forget(); bodies = Math.Min(bodies, Mine(() => { foreach (var _ in AnimalSheet.Prepare()) { } })); }
    Console.WriteLine($"{Run.Theme}: bodies {grown:F0} ms at first, {bodies:F0} warm; stones {stones:F0} ms; field {cold:F0} ms cold, {warm:F0} warm, of which places {sites:F0}; {Settled(f)}");
    Console.WriteLine($"herons at {string.Join("  ", f.Places.Waders.Select(p => $"{p.At.X:F1},{p.At.Z:F1}"))}  frogs at {string.Join("  ", f.Places.Banks.Select(b => $"{b.Bank.X:F1},{b.Bank.Z:F1} > {b.Water.X:F1},{b.Water.Z:F1}"))}");
    Console.WriteLine("flooded runs (RUN=N): " + string.Join("  ", Enumerable.Range(0, 24).Select(n => (n, Plan: RunPlan.For(S, (uint)n))).Where(x => x.Plan.Pools.Count > 0 && !x.Plan.Card.Cold).Select(x => $"{x.n} {x.Plan.Theme}: " + string.Join(" ", x.Plan.Pools.Select(q => $"{q.At.X:F1},{q.At.Z:F1} r {q.Radius:F1}")))));
    // Where butterflies can be: beds of flowers around places on the road, in the pasture and before the walls.
    foreach (var spot in new[] { "@road0.1", "@road0.2", "@road0.3", "@road0.4", "@road0.5", "@road0.6", "@road0.7", "@road0.8", "@road0.9", "@pasture", "@entranceout14" }) {
      var o = Anchor(spot); f.News.Eye = new V(o.X, S.Sample(o).Y + 1.6f, o.Z); f.Settle(); int n = 0, cover = 0, wear = 0, bed = 0, open = 0;
      for (int z = -20; z <= 20; z++) for (int x = -20; x <= 20; x++) { var q = o + new Point(x, z); var g = S.Sample(q); n++; if (g.Cover > .45f) cover++; if (g.Wear < .3f) wear++; if (Swarms.Bed(q) > .3f) bed++; if (f.Places.Open(q, .25f, .5f)) open++; }
      Console.WriteLine($"  {spot,-15} {f.Swarms.Butterflies,3} butterflies; of the ground {100 * cover / n}% covered, {100 * wear / n}% unworn, {100 * bed / n}% in a bed, {100 * open / n}% open");
    }
    var l = S.Port.Landing; string At(V p) => $"{p.X:F1},{p.Z:F1} y {p.Y:F1}"; string On(Point p) => $"{p.X:F1},{p.Z:F1}";
    Console.WriteLine($"landing {On(l)} town {On(S.Port.Center)} gate {On(S.Works.Entrance.Center)}");
    Console.WriteLine("gulls   " + string.Join("  ", f.Places.Gulls.Select(p => (p.Ground ? "sand " : "") + At(p.At)))); Console.WriteLine("crows   " + string.Join("  ", f.Places.Crows.Take(80).Select(p => At(p.At) + $" up {p.At.Y - S.Sample(p.Level).Y:F1}")));
    Console.WriteLine("hens    " + string.Join("  ", f.Places.Yards.Select(y => On(y[0])))); Console.WriteLine("dog     " + string.Join("  ", f.Places.Beat.Select(On)));
    Console.WriteLine("crabs   " + string.Join("  ", f.Places.Burrows.Select(b => On(b.Sand) + " > " + On(b.Water)))); Console.WriteLine("shoals  " + string.Join("  ", f.Places.Shoals.Select(s => On(s.At) + $" r {s.Radius:F1}")));
    foreach (var g in routes.Ranges.Where(r => r.HomeStatus == TrailEnd.Resource && AnimalWild.Knows(r.Species, out AnimalKind k)).GroupBy(r => r.Species.Name)) Console.WriteLine($"{g.Key,-22}" + string.Join("  ", g.OrderBy(r => S.Frame.ToWorld(r.Site.At).Distance(S.Port.Center)).Take(6).Select(r => { r.ObserveSlot(.3f * Rules.Day, 0, out _, out var p); return On(p.At); })));
    // What a frame costs on this machine, once it is warm.
    var sheet = new AnimalSheet(); var eye = new V(l.X, 3, l.Z); var view = System.Numerics.Matrix4x4.CreateLookAtLeftHanded(eye, new V(S.Port.Center.X, 3, S.Port.Center.Z), V.UnitY) * System.Numerics.Matrix4x4.CreatePerspectiveFieldOfViewLeftHanded(1.05f, 1.6f, .08f, 6000);
    var news = f.News; news.Eye = eye; news.Wind = new Point(5, -2); news.Alpha = 1; double best = 1e9, worst = 0; long before = 0;
    for (int k = 0; k < 1200; k++) {
      if (k == 600) before = GC.GetAllocatedBytesForCurrentThread(); long from = System.Diagnostics.Stopwatch.GetTimestamp();
      news.Seconds = 43 + k / 60.0; news.Tick = (ulong)(news.Seconds * Rules.Hz); news.Clock = .3f * Rules.Day + k * .5f; news.Clear(); for (int i = 0; i < 40; i++) news.Add(Presence.Folk, S.Port.Center + new Point(i % 7 - 3, i / 7), 2, 1);
      f.Step(); sheet.Open(eye, view); f.Show(null, null, default, sheet); sheet.Close(); double took = System.Diagnostics.Stopwatch.GetElapsedTime(from).TotalMilliseconds; if (k > 600) { best = Math.Min(best, took); worst = Math.Max(worst, took); }
    }
    Console.WriteLine($"a frame from the landing: least {best:F3} ms, most {worst:F3} ms, {sheet.Used} drawn, {sheet.Triangles} triangles, {(GC.GetAllocatedBytesForCurrentThread() - before) / 600.0:F0} bytes a frame");
  }

  // The bodies on their own: how many triangles at each distance, and how long they took.
  static void Bodies_() {
    foreach (AnimalKind kind in Enum.GetValues<AnimalKind>()) { if (kind == AnimalKind.Count) continue;
      var clock = System.Diagnostics.Stopwatch.StartNew(); var b = AnimalBody.For(kind);
      Console.WriteLine($"{kind,-10} joints {b.Joints.Length,2} reach {b.Reach:F3} m  triangles {string.Join(" / ", b.Cuts.Select(c => c.Triangles)),-18} corners {string.Join(" / ", b.Cuts.Select(c => c.Corners.Length)),-18} {b.Cuts.Sum(c => c.Corners.Length * 32 + c.Faces.Length * 2) / 1024f,5:F0} KB {clock.ElapsedMilliseconds} ms");
    }
  }
}}
