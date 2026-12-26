using System; using System.Collections.Generic; using System.Globalization; using System.IO; using System.Linq;
using System.Numerics; using System.Runtime.InteropServices; using System.Text;
using Labyrinth.Art; using Labyrinth.Contracts; using Labyrinth.Rendering; using Labyrinth.World;
using V = System.Numerics.Vector3; using M = System.Numerics.Matrix4x4;
namespace Studio {
// Packs a scene for look/view.js: textures, meshes, and what every camera
// sees of the light, the weather and the sea. It decides nothing itself.
internal static partial class Shot {
  static float HalfField => MathF.Tan(FrameFacts.VerticalFov * .5f);
  static M Lens(float aspect) => M.CreatePerspectiveFieldOfViewLeftHanded(
      FrameFacts.VerticalFov, aspect, FrameFacts.NearClip, FrameFacts.FarClip);

  sealed class Pack {
    readonly BinaryWriter w; readonly List<string> textures = new List<string>(), meshes = new List<string>(), cams = new List<string>(); readonly string dir; public string Extra = "[]"; readonly List<string> layouts = new List<string>();
    public readonly List<string> Strips = new List<string>();
    // The ground needs the final camera poses. Insert its meshes back in
    // the original draw order after the views have been resolved.
    public Action DeferredMeshes(Action add) {
      int place = meshes.Count;
      return () => {
        int first = meshes.Count; add();
        var later = meshes.GetRange(first, meshes.Count - first);
        meshes.RemoveRange(first, later.Count);
        meshes.InsertRange(place, later);
      };
    }
    public Pack(string dir) { this.dir = dir; Directory.CreateDirectory(dir); w = new BinaryWriter(File.Create(Path.Combine(dir, "scene.bin"))); }
    long Put(ReadOnlySpan<byte> bytes) { while (w.BaseStream.Position % 16 != 0) w.Write((byte)0); w.Flush(); long at = w.BaseStream.Position; w.Write(bytes); return at; }
    public long Put<T>(T[] data) where T : struct => Put(MemoryMarshal.AsBytes(data.AsSpan()));
    public void Texture(string name, string kind, string format, int width, int height, int layers, ReadOnlySpan<byte> data, string wrap = "repeat", int mips = 0, bool generate = true, int aniso = 0, int cam = -1) =>
      textures.Add($"{{\"name\":\"{name}\",{(cam < 0 ? "" : $"\"cam\":{cam},")}\"kind\":\"{kind}\",\"format\":\"{format}\",\"w\":{width},\"h\":{height},\"layers\":{layers},\"offset\":{Put(data)},\"wrap\":\"{wrap}\",\"mips\":{mips},\"generate\":{(generate ? "true" : "false")},\"aniso\":{aniso}}}");
    public void Mesh<T>(string name, string layout, T[] vertices, int[] faces, V low, V high, string program, string pass, string shadow = null, bool twosided = false, float[] placed = null, bool writes = true, bool everywhere = false, string at = null, int cam = -1, float[] extra = null, int frame = -1, int[] cams = null) where T : struct {
      if (faces.Length == 0 || placed != null && placed.Length == 0) return;
      string F(float x) => x.ToString("R", CultureInfo.InvariantCulture);
      long vo = Put(vertices), io = Put(faces), no = placed == null ? 0 : Put(placed);
      meshes.Add($"{{\"name\":\"{name}\",\"layout\":\"{layout}\",\"vo\":{vo},\"vb\":{vertices.Length * Marshal.SizeOf<T>()},\"io\":{io},\"count\":{faces.Length},\"program\":\"{program}\",\"pass\":\"{pass}\"" +
        (shadow != null ? $",\"shadow\":\"{shadow}\"" : "") + (twosided ? ",\"twosided\":true" : "") + (writes ? "" : ",\"writes\":false") + (at == null ? "" : "," + at) + (placed != null ? $",\"placed\":{placed.Length / 8},\"no\":{no}" : "") +
        (cam < 0 ? "" : $",\"cam\":{cam}") + (cams == null ? "" : $",\"cam\":[{string.Join(",", cams)}]") + (frame < 0 ? "" : $",\"frame\":{frame}") + (extra == null ? "" : $",\"extra\":{Put(extra)},\"extras\":{extra.Length}") +
        (everywhere ? "" : $",\"box\":[{F(low.X)},{F(low.Y)},{F(low.Z)},{F(high.X)},{F(high.Y)},{F(high.Z)}]") + "}");
    }
    // One set of copies drawn many ways: for each camera, frame and pass (the picture, then three shadow maps) a start and a count.
    public void Listed<T>(string name, string layout, T[] vertices, int[] faces, float[] placed, string lists, string program, string pass, string shadow, int cascades = 7) where T : struct {
      long vo = Put(vertices), io = Put(faces), no = Put(placed);
      meshes.Add($"{{\"name\":\"{name}\",\"layout\":\"{layout}\",\"vo\":{vo},\"vb\":{vertices.Length * Marshal.SizeOf<T>()},\"io\":{io},\"count\":{faces.Length},\"program\":\"{program}\",\"pass\":\"{pass}\",\"twosided\":true,\"cascades\":{cascades}" +
        (shadow != null ? $",\"shadow\":\"{shadow}\"" : "") + (lists == null ? "" : $",\"placed\":{placed.Length / 8},\"no\":{no},\"lists\":{lists}") + "}");
    }
    // attributes: as WebGL names them: components, type, normalized, offset. "\"position\":[4,\"UNSIGNED_SHORT\",true,0]"
    public void Layout(string name, int stride, string attributes) => layouts.Add($"\"{name}\":{{\"stride\":{stride},{attributes}}}");
    // Store just the rows under a bearing surface. In particular a
    // shot from shore with no feet nearby adds nothing to the scene.
    string ContactField(ContactShade field) {
      if (!field.Occupied) return "";
      int first = Array.FindIndex(field.Rgba, b => b != 0), last = Array.FindLastIndex(field.Rgba, b => b != 0);
      if (first < 0) return "";
      int stride = 4 * ContactShade.Size;
      int start = first / stride * stride, count = (last / stride + 1) * stride - start;
      V p = field.Origin;
      return $",\"contacts\":[{p.X},{p.Y},{p.Z},{1 / ContactShade.Span},{Put(field.Rgba.AsSpan(start, count))},{start},{count}]";
    }
    public void Camera(string name, IEnumerable<(float[] View, float[] Frame, byte[] Levels, ContactShade Feet)> frames) =>
      cams.Add($"{{\"name\":\"{name}\",\"frames\":[{string.Join(",", frames.Select(f => $"{{\"view\":{Put(f.View)},\"frame\":{Put(f.Frame)},\"levels\":{Put(f.Levels)}{ContactField(f.Feet)}}}"))}]}}");
    public void Finish(int frameWords) { w.Dispose(); File.WriteAllText(Path.Combine(dir, "scene.json"), $"{{\"frameWords\":{frameWords},\"strips\":[{string.Join(",", Strips)}],\"textures\":[{string.Join(",\n", textures)}],\n\"meshes\":[{string.Join(",\n", meshes)}],\n\"cams\":[{string.Join(",\n", cams)}],\"extra\":{Extra},\"layouts\":{{{string.Join(",", layouts)}}}}}"); }
  }
  // The game reads its scans with the same anisotropy. 8 costs 2 ms more on the Mac and moves the picture by a quarter of a step.
  const int Scan = 4;
  // The scanned surfaces, as tools/ingredients writes them.
  static readonly string[] SkinNames = "sand ripples shingle stones leaves cliff oak turf gravel mud moss soil path hay strata mossrock granite masonry cobbles plaster planks paint thatch shakes pine beech cloth iron".Split(' ');
  static void Skins(Pack pack, FrameFacts facts, string file) {
    // A software renderer reads plain pixels ten times faster than blocks. These come from the checkout with the mips the game gets.
    if (Environment.GetEnvironmentVariable("BLOCKS") == null) { PlainSkins(pack, facts); return; }
    using var r = new BinaryReader(File.OpenRead(file)); if (Encoding.ASCII.GetString(r.ReadBytes(8)) != "LABSURF1") throw new InvalidDataException(file);
    int slices = r.ReadInt32(), size = r.ReadInt32(), levels = r.ReadInt32(); r.ReadInt32();
    var layer = new Dictionary<string, (int At, float Metres)>();
    for (int i = 0; i < slices; i++) { string name = Encoding.ASCII.GetString(r.ReadBytes(16)).TrimEnd('\0'); layer[name] = (i, r.ReadSingle()); r.ReadBytes(12); }
    Rate(facts, layer);
    int bytes = 0; for (int m = 0; m < levels; m++) { int b = Math.Max(1, (size >> m) / 4); bytes += b * b * 16 * slices; }
    pack.Texture("_LabSkin", "array", "bc7srgb", size, size, slices, r.ReadBytes(bytes), mips: levels, generate: false, aniso: Scan);
    pack.Texture("_LabGrain", "array", "bc7", size, size, slices, r.ReadBytes(bytes), mips: levels, generate: false, aniso: Scan);
  }
  static void Rate(FrameFacts facts, Dictionary<string, (int At, float Metres)> layer) {
    var instead = new Dictionary<string, string> { ["mud"] = "ripples", ["moss"] = "turf", ["soil"] = "leaves", ["path"] = "ripples", ["hay"] = "turf", ["gravel"] = "shingle", ["pine"] = "oak", ["beech"] = "oak" };
    var relief = new Dictionary<string, float> { ["stones"] = 1.2f, ["cliff"] = 1.4f, ["mossrock"] = 1.3f, ["strata"] = 1.3f };
    for (int i = 0; i < SkinNames.Length; i++) { string n = SkinNames[i]; if (!layer.TryGetValue(n, out var at)) at = layer[instead.GetValueOrDefault(n, "cliff")];
      facts.Values[FrameFacts.Rates + i] = new Vector4(1 / at.Metres, relief.GetValueOrDefault(n, 1), at.At, 0); }
  }
  static void PlainSkins(Pack pack, FrameFacts facts) {
    const int size = 1024, levels = 11; int count = SkinNames.Length;
    var starts = new int[levels + 1]; for (int m = 0; m < levels; m++) starts[m + 1] = starts[m] + 4 * (size >> m) * (size >> m) * count;
    byte[] skin = new byte[starts[levels]], grain = new byte[starts[levels]]; var metres = new float[count];
    System.Threading.Tasks.Parallel.For(0, count, new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = 4 }, i => {
      using var r = new BinaryReader(File.OpenRead($"tools/ingredients/Materials/Coded/{SkinNames[i]}.surface"));
      metres[i] = r.ReadSingle(); r.ReadBytes(12); int a = r.ReadInt32(), b = r.ReadInt32();
      foreach (var (coded, to) in new[] { (r.ReadBytes(a), skin), (r.ReadBytes(b), grain) }) {
        var stream = new SurfaceStream(coded, 0);
        foreach (bool ready in stream.Decode()) if (ready) { int m = stream.Level, bytes = 4 * (size >> m) * (size >> m); Array.Copy(stream.Texels, 0, to, starts[m] + i * bytes, bytes); }
      }
    });
    Rate(facts, SkinNames.Select((n, i) => (n, i)).ToDictionary(x => x.n, x => (x.i, metres[x.i])));
    pack.Texture("_LabSkin", "array", "srgb8", size, size, count, skin, mips: levels, generate: false, aniso: Scan);
    pack.Texture("_LabGrain", "array", "rgba8", size, size, count, grain, mips: levels, generate: false, aniso: Scan);
  }
  // Where each camera stands and looks, for parts that surround the eye.
  static Skyline Land; static (V Eye, V Look)[] Views; static string[] Names;
  static bool Wanted(int cam) { var only = Environment.GetEnvironmentVariable("ONLY"); return only == null || only.Split(',').Contains(Names[cam]); }
  // What each part of the overhaul adds to the picture, in files of its own.
  static partial void AddForest(Pack pack, Chunk[] chunks, FrameFacts facts, PigmentRows rows);
  static partial void SeeForest(Pack pack);
  static partial void AddGround(Pack pack, Chunk[] chunks, FrameFacts facts, PigmentRows rows);
  static partial void AddWater(Pack pack, Chunk[] chunks, FrameFacts facts, PigmentRows rows);
  static partial void AddSky(Pack pack, Chunk[] chunks, FrameFacts facts, PigmentRows rows);
  static partial void AddTown(Pack pack, Chunk[] chunks, FrameFacts facts, PigmentRows rows);
  static partial void AddPeople(Pack pack, Chunk[] chunks, FrameFacts facts, PigmentRows rows);
  static partial void AddProps(Pack pack, Chunk[] chunks, FrameFacts facts, PigmentRows rows);
  static partial void AddFoes(Pack pack);
  static partial void AddAnimals(Pack pack, Chunk[] chunks, FrameFacts facts, string[][] cams);
  static byte[] Bytes(float[] f) => MemoryMarshal.AsBytes(f.AsSpan()).ToArray();
  static float[] Floats(Vector4[] v) => MemoryMarshal.Cast<Vector4, float>(v).ToArray();
  static float[] Floats(params M[] m) => MemoryMarshal.Cast<M, float>(m).ToArray();

  static void Look(string dir, Chunk[] chunks, IngredientLibrary dist, string[][] cams) {
    var clock = System.Diagnostics.Stopwatch.StartNew(); void Lap(string s) { Console.WriteLine($"  {s} {clock.ElapsedMilliseconds} ms"); clock.Restart(); }
    var pack = new Pack(dir); var tiles = new DistrictTiles(dist); var rows = new PigmentRows(tiles);
    var facts = new FrameFacts();   // FAIR=0 and SPELLS=0 show the sky without them
    if (Environment.GetEnvironmentVariable("FAIR") is string fair) facts.Fair = fair == "1"; if (Environment.GetEnvironmentVariable("SPELLS") is string spells) facts.Spells = spells == "1";
    // Older surfaces.
    // Scans.
    Skins(pack, facts, Environment.GetEnvironmentVariable("SKINS") ?? ".local/studio/surfaces/surfaces.raw");
    LeafPages(pack);
    Lap("scans");
    pack.Texture("_LabRipple", "2d", "rgba8", NatureTiles.Ripple, NatureTiles.Ripple, 1, NatureTiles.Ripples(), aniso: 8);
    pack.Texture("_LabNoise", "3d", "rgba8", NatureTiles.Billow, NatureTiles.Billow, NatureTiles.Billow, NatureTiles.Billows());
    Lap("tiles");
    facts.Moor(S.Port.Harbor);
    if (H.Davits)
      pack.Texture("_LabBilge", "2d", "rg8", TenderWaterline.Stations, TenderWaterline.Rows, 1, TenderWaterline.Fit(dist), "clamp", generate: false);
    else {
      facts.ShelterLaunch(H.Passage(Phase),default);
      pack.Texture("_LabBilge", "2d", "rg8", 1, 1, 1, new byte[2], "clamp", generate: false);
    }
    var swell = Swell.For(S); const int side = Swell.Side; var coast = new float[side * side * 4];
    if (swell.Charted) for (int i = 0; i < side * side; i++) swell.Copy(i, out coast[4 * i], out coast[4 * i + 1], out coast[4 * i + 2], out coast[4 * i + 3]);
    pack.Texture("_LabCoast", "2d", "rgba16f", side, side, 1, Bytes(coast), "clamp", generate: false);
    var frame = ((ILayeredIsland)S).Frame; float texel = 1f / (SurveyGrid.Step * side);
    var origin = frame.ToGeographic(default); Point east = frame.North.Right, north = frame.North;
    facts.Values[FrameFacts.Field] = new Vector4(east.X, east.Z, north.X, north.Z) * texel;
    facts.Values[FrameFacts.FieldTo] = new Vector4(origin.X * texel + .5f, origin.Z * texel + .5f, 0, 0);
    Lap("swell");
    var heights = GroundHeights.Fit(chunks); pack.Texture("_LabGround", "2d", "r16f", GroundHeights.Size, GroundHeights.Size, 1, Bytes(heights.Metres), "clamp", generate: false);
    facts.Values[FrameFacts.Bed] = new Vector4(heights.Scale.X, heights.Scale.Z, heights.Offset.X, heights.Offset.Z);
    Land = new Skyline(heights);
    var shelter = DistrictShade.Fit(S, chunks, (Run ??= ThisRun()).Woods); pack.Texture("_LabShelter", "2d", "r8", DistrictShade.Size, DistrictShade.Size, 1, shelter.Cover, "clamp");
    pack.Texture("_LabWorks", "2d", "rgba8", MazeStone.Side, MazeStone.Side, 1, MazeStone.Map(Run, S), "clamp", generate: false);
    facts.Values[FrameFacts.Shelter] = new Vector4(shelter.Scale.X, shelter.Scale.Z, shelter.Offset.X, shelter.Offset.Z);
    Lap("maps");
    var reducer = new Reducer(); var surfaces = new List<(V Low, V High, bool Land, bool Detail)>(); var saved = new long[1 + Levels.Errors.Length]; long extra = 0; var reduction = new System.Diagnostics.Stopwatch();
    var lamps = new List<Lantern>(); var wheel = District.Wheel(S);
    void Corners(string name, DistrictCorner[] corners, int[] faces, string program, string pass, string shadow, bool twosided = false, bool writes = true, int[] by = null, int[] casting = null, bool nearPlants = false) {
      V low = new V(1e9f), high = new V(-1e9f); foreach (var c in corners) { low = V.Min(low, c.Position); high = V.Max(high, c.Position); }
      Lantern lamp = default;
      foreach (var v in corners) { if (lamp.Lit && (v.Material != 5 || !lamp.Accepts(v.Position))) { if (lamp.Radius >= .04f) lamps.Add(lamp); lamp = default; } if (v.Material == 5) lamp.Extend(v.Position); }
      if (lamp.Lit && lamp.Radius >= .04f) lamps.Add(lamp);
      int cuts = 0; reduction.Start();
      bool grown = twosided || name.StartsWith("plant"); foreach (var cut in grown ? new[] { new Shape(corners, faces) } : Levels.Cut(new Shape(corners, faces), reducer)) {
        var levels = grown ? Enumerable.Repeat(cut, saved.Length).ToArray() : Levels.Of(cut, reducer); low = new V(1e9f); high = new V(-1e9f); foreach (var c in cut.Corners) { low = V.Min(low, c.Position); high = V.Max(high, c.Position); }
        for (int i = 0; i < levels.Length; i++) { saved[i] += levels[i].Faces.Length / 3; if (i > 0 && levels[i] == levels[i - 1]) continue;
          int end = i; while (end + 1 < levels.Length && levels[end + 1] == levels[i]) end++;
          extra += i == 0 ? 0 : levels[i].Corners.Length * 32L + levels[i].Faces.Length * 2;
          reduction.Stop(); pack.Mesh(cuts == 0 ? name : name + " cut " + cuts, "corner", levels[i].Corners, levels[i].Faces, low, high, program, pass, shadow, twosided, writes: writes, at: $"\"of\":{surfaces.Count},\"at\":[{i},{end}]", cams: by);
          if (casting?.Length > 0 && shadow != null) pack.Mesh(name + " shadow", "corner", levels[i].Corners, levels[i].Faces, low, high, program, "casting", shadow, twosided, at: $"\"of\":{surfaces.Count},\"at\":[{i},{end}]", cams: casting); reduction.Start(); }
        surfaces.Add((low, high, name == "ground", nearPlants)); cuts++;
      }
      reduction.Stop();
    }
    int n = 0; var pennants = new Pennants(H);
    bool Walled(DistrictCorner[] of) { var mid = of.Aggregate(default(V), (sum, c) => sum + c.Position) / Math.Max(1, of.Length); return (Run ??= ThisRun()).Maze is { } maze && maze.Contains(new Point(mid.X, mid.Z)); }
    Names = cams.Select(c => c[0]).ToArray(); Plans = cams; Views = cams.Select(c => (Spot(c[1], c[2]), Spot(c[3], c[4]))).ToArray();
    foreach (var chunk in Environment.GetEnvironmentVariable("SPECIMENS") == null ? chunks.SelectMany(District.VisibleSections) : Array.Empty<Chunk>()) {
      var source = new ChunkCorners(chunk, rows, pennants, S as ILayeredIsland); var corners = new DistrictCorner[source.Length]; bool cards = chunk.LeafCorners.Length > 0;
      for (int i = 0; i < corners.Length; i++) corners[i] = source[i];
      if (chunk.Davit != TenderPart.None) { MovingTender(pack,chunk,corners); continue; }
      if (chunk.Group == 1) {
        var b = H.Boat(Phase); var ride = Afloat(b); var bytes = MemoryMarshal.AsBytes(corners.AsSpan());
        var axle = new V(LaunchLayout.Wheel.X, LaunchLayout.Axle, LaunchLayout.Wheel.Z);
        var turn = Quaternion.CreateFromAxisAngle(V.UnitX, LaunchLayout.Turn(H, b));
        for (int i = 0; i < corners.Length; i++) {
          var both = MemoryMarshal.Cast<byte, V>(bytes.Slice(32 * i, 24));
          if (chunk.HaulWheel) {
            both[0] = axle + V.Transform(both[0] - axle, turn) + new V(b.X, 0, b.Z);
            both[1] = V.Transform(both[1], turn);
          } else both[0] += new V(b.X, ride.Lift(new Point(both[0].X, both[0].Z)), b.Z);
        }
      }
      bool ground = chunk.Vertices.Length > 0 && chunk.Vertices[0].Material == 7;
      if (ground) Corners("ground", corners, chunk.Indices, "Ground.Ground", "opaque", chunk.CastsShadow ? "Ground.Shadows" : null);
      else if (chunk.Group == 2) continue; // WaterBrook and SeaGrid draw all water
      else if (chunk.Group == 3) Turning(pack, corners, chunk.Indices, chunk.CastsShadow ? "District.Shadows" : null);
      // The walls of the maze have a name of their own, so that their price can be told from the town's.
      else Corners((chunk.Bark ? "trunk " : chunk.PlantDetail ? "plant " : cards ? "canopy " : Walled(corners) ? "part wall " : "part ") + n++, corners, chunk.Indices, cards ? "District.District_FOLIAGE" : corners.All(c => c.Plain) ? "District.District_PLAIN" : "District.District", cards ? "cutout" : "opaque", !chunk.CastsShadow ? null : cards ? "District.Shadows_FOLIAGE" : "District.Shadows", cards, nearPlants: chunk.PlantDetail);
    }
    var points = new List<DistrictCorner>(); var ids = new List<int>();
    Run = ThisRun();
    // THEME=Frozen shows this island under another fate.
    var fate = Enum.TryParse<Theme>(Environment.GetEnvironmentVariable("THEME"), out var other) ? other : Run.Theme; facts.Settle(Themes.Card(fate)); Console.WriteLine($"  {fate}");
    Fixtures(rows, points, ids);
    // In blocks as large as a court, so that a chest at the other end of the island is no part of the price.
    foreach (var place in Pieces.Select((p, k) => (p.Point, p.Index, Points: k + 1 < Pieces.Count ? Pieces[k + 1].Point : points.Count, Ids: k + 1 < Pieces.Count ? Pieces[k + 1].Index : ids.Count)).Where(p => p.Points > p.Point)
               .GroupBy(p => (MathF.Floor(points[p.Point].Position.X / Maze.Pitch), MathF.Floor(points[p.Point].Position.Z / Maze.Pitch)))) {
      var own = new List<DistrictCorner>(); var faces = new List<int>();
      foreach (var p in place) { int shift = own.Count - p.Point; own.AddRange(points.GetRange(p.Point, p.Points - p.Point)); faces.AddRange(ids.GetRange(p.Index, p.Ids - p.Index).Select(i => i + shift)); }
      if (faces.Count > 0) Corners("fixtures", own.ToArray(), faces.ToArray(), "District.District", "opaque", "District.Shadows");
    }
    // A court behind walls is not drawn, as in the game. What stands higher than its walls still throws its shadow. A camera that moves gets everything.
    for (int i = 0; i < Blocks.Count; i++) {
      var (corners, faces, casts, bed) = Blocks[i]; bool Sees(int c) => InMaze == null || cams[c].Skip(5).Any(x => x.StartsWith("clip=")) || InMaze.Stands(bed, Views[c].Eye);
      var by = Enumerable.Range(0, cams.Length).Where(Sees).ToArray(); var casting = casts && InMaze != null && InMaze.Throws(bed) ? Enumerable.Range(0, cams.Length).Where(c => !Sees(c)).ToArray() : Array.Empty<int>();
      if (by.Length + casting.Length > 0) Corners("court " + i, corners, faces, "District.District", "opaque", casts ? "District.Shadows" : null, by: by, casting: casting);
    }
    for (int c = 0; c < cams.Length && InMaze != null; c++) Console.WriteLine($"  courts for {Names[c]}: {Enumerable.Range(0, Beds.Count).Count(b => InMaze.Stands(b, Views[c].Eye))} of {Beds.Count} blocks seen, {Enumerable.Range(0, Beds.Count).Count(b => !InMaze.Stands(b, Views[c].Eye) && InMaze.Throws(b))} more throw a shadow");
    AddMantle(pack);
    AddSea(pack);
    var box = new V[8]; for (int i = 0; i < 8; i++) box[i] = new V((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1) * 20;
    pack.Mesh("sky", "point", box, new[] { 0,1,3,0,3,2,4,5,7,4,7,6,0,1,5,0,5,4,2,3,7,2,7,6,0,2,6,0,6,4,1,3,7,1,7,5 }, default, default, "Sky.Sky", "sky", everywhere: true);
    AddForest(pack, chunks, facts, rows);
    var groundMeshes = pack.DeferredMeshes(() => AddGround(pack, chunks, facts, rows));
    AddWater(pack, chunks, facts, rows);
    AddPilot(pack,rows);
    AddTrophies(pack,rows);
    AddSky(pack, chunks, facts, rows); AddTown(pack, chunks, facts, rows); AddPeople(pack, chunks, facts, rows); AddProps(pack, chunks, facts, rows); AddFoes(pack); AddAirs(pack, lamps); AddAnimals(pack, chunks, facts, cams); AddWorks(pack, rows);
    Lap("meshes"); Console.WriteLine($"  {surfaces.Count} surfaces, triangles by level {string.Join(" ", saved)}, {extra / 1e6:F1} MB more, cut and reduced in {reduction.ElapsedMilliseconds} ms");
    float focus = Levels.Focus(FrameFacts.VerticalFov, int.Parse((Environment.GetEnvironmentVariable("SIZE") ?? "1120x700").Split('x')[1])); int[] shown = new int[surfaces.Count];
    pack.Texture("_Contacts","2d","rgba8",ContactShade.Size,ContactShade.Size,1,new byte[4 * ContactShade.Size * ContactShade.Size],"clamp",generate: false);
    pack.Extra = "[" + string.Join(",", new[] { wheel.Axle - wheel.Radius + wheel.Immersion, wheel.Immersion, wheel.Radius, wheel.Axle, 1 / .66f, .238f, .27f, .0282f, 0, 0, 0, 0 }.Select(x => x.ToString("R", CultureInfo.InvariantCulture))) + "]";
    foreach (var c in cams) {
      V eye = Spot(c[1], c[2]), look = Spot(c[3], c[4]); float day = c.Length > 5 ? float.Parse(c[5]) : .25f, rain = c.Length > 6 && float.TryParse(c[6], out float wet) ? wet : 0;
      // "clip=6@30" films six seconds; "to=ANCHOR;h;ANCHOR;h" moves the camera meanwhile, four more for every further stop.
      string clip = c.Skip(5).FirstOrDefault(x => x.StartsWith("clip="));
      float seconds = clip == null ? 0 : float.Parse(clip.Substring(5).Split('@')[0]), rate = clip == null ? 30 : float.Parse(clip.Split('@')[1]);
      int count = Math.Max(1, (int)(seconds * rate)); var stops = Stops(c, eye, look);
      // Through every stop without a corner.
      V Along(float at, Func<(V Eye, V Look), V> of) => Shot.Along(stops, at, of);
      Array.Clear(shown);
      Seen.Add(new List<(V, M, V, V)>());
      pack.Camera(c[0], Enumerable.Range(0, count).Select(k => {
        float t = count > 1 ? k / (count - 1f) : 0, ease = t * t * (3 - 2 * t);
        var at = Along(ease, x => x.Eye); var gaze = Along(ease, x => x.Look);
        if (H.Davits) DeckCamera(c,k/rate,facts,ref at,ref gaze);
        for (int i = 0; i < shown.Length; i++) shown[i] = Levels.At(Levels.Metres(at, surfaces[i].Low, surfaces[i].High), focus, shown[i]);
        var (seen, facts1, feet) = Frame(at, gaze, day * Rules.Day + k / rate * Rules.Hz, rain, float.Parse(Environment.GetEnvironmentVariable("SECONDS_AT") ?? "43.1") + k / rate, facts, lamps, swell);
        // What the hills hide is left out as in the game: 128 is gone, 64 throws its shadow only, 32 throws none.
        var land = Land; land.Look(new V(1e9f)); land.Look(at); var sun = new V(facts1[0], facts1[1], facts1[2]);
        var marked = new byte[shown.Length]; for (int i = 0; i < marked.Length; i++) marked[i] = (byte)(shown[i] | (!land.Hides(surfaces[i].Low, surfaces[i].High) ? 0 : land.Shades(surfaces[i].Low, surfaces[i].High, sun, 170) ? 64 : 128)
          | (surfaces[i].Land && !land.Drops(surfaces[i].Low, surfaces[i].High, sun, Skyline.Unseen(Levels.Metres(at, surfaces[i].Low, surfaces[i].High))) ? 32 : 0));
        // Opaque roots and the short meadow share the game's distance
        // policy. DistrictMeshes expands each side by .27 m for sway.
        for (int i = 0; i < marked.Length; i++) if (surfaces[i].Detail) {
          var s = surfaces[i]; V d = (s.Low + s.High) * .5f - at, h = (s.High - s.Low) * .5f + new V(.27f);
          if (!MeshPolicy.NearPlants(d.X,d.Y,d.Z,h.X,h.Y,h.Z)) marked[i] |= 128;
        }
        if (k == 0) Console.WriteLine($"  hidden by distance or hills: {marked.Count(m => m > 63)} of {marked.Length} surfaces from {c[0]}, {marked.Count(m => m > 63 && m < 128)} still throw a shadow; so do {marked.Where((m, i) => surfaces[i].Land && (m & 32) == 0).Count()} of {surfaces.Count(x => x.Land)} pieces of land");
        return (seen, facts1, marked, feet);
      }));
    }
    groundMeshes(); SeeForest(pack); pack.Finish(4*facts.Values.Length); Lap("written");
  }

  // Where the camera of a clip goes, and where it is on the way, the first stop at 0 and the last at 1.
  static List<(V Eye, V Look)> Stops(string[] c, V eye, V look) {
    var stops = new List<(V Eye, V Look)> { (eye, look) }; if (c.Skip(5).FirstOrDefault(x => x.StartsWith("to=")) is not string to) return stops;
    var f = to.Substring(3).Split(';'); for (int i = 0; i + 3 < f.Length; i += 4) stops.Add((Spot(f[i], f[i + 1]), Spot(f[i + 2], f[i + 3]))); return stops;
  }
  static V Along(List<(V Eye, V Look)> stops, float at, Func<(V Eye, V Look), V> of) {
    float u = at * (stops.Count - 1); int i = Math.Min((int)u, Math.Max(0, stops.Count - 2)); V S0(int j) => of(stops[Math.Clamp(j, 0, stops.Count - 1)]);
    return stops.Count == 1 ? of(stops[0]) : stops.Count == 2 ? V.Lerp(S0(0), S0(1), at) : CatmullRom(S0(i - 1), S0(i), S0(i + 1), S0(i + 2), u - i);
  }
  static V CatmullRom(V a, V b, V c, V d, float t) => .5f * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t * t + (3 * b - a - 3 * c + d) * t * t * t);
  // What every camera saw: its eye, its view and the three shadow maps.
  static readonly List<List<(V Eye, M View, V Ahead, V Key)>> Seen = new List<List<(V, M, V, V)>>();
  // How many pictures a camera takes, and how many a second. "clip=6@30" films six seconds.
  static (int Pictures, float Rate) Film(int cam) {
    string clip = Plans[cam].Skip(5).FirstOrDefault(x => x.StartsWith("clip=")); if (clip == null) return (1, 30);
    var f = clip.Substring(5).Split('@'); return (Math.Max(1, (int)(float.Parse(f[0]) * float.Parse(f[1]))), float.Parse(f[1]));
  }
  // The mill wheel stands still in a picture and turns in a clip.
  static void Turning(Pack pack, DistrictCorner[] corners, int[] faces, string shadow) {
    var wheel = District.Wheel(S); var axle = new V(S.Port.Wheel.X, wheel.Axle, S.Port.Wheel.Z); var axis = new V(wheel.Axis.X, 0, wheel.Axis.Z); float from = float.Parse(Environment.GetEnvironmentVariable("SECONDS_AT") ?? "43.1");
    for (int cam = 0; cam < Plans.Length; cam++) { if (!Wanted(cam)) continue;
      var (pictures, rate) = Film(cam); if (V.Distance(Views[cam].Item1, axle) > 120) pictures = 1;
      for (int k = 0; k < pictures; k++) {
        var turn = System.Numerics.Quaternion.CreateFromAxisAngle(axis, pictures == 1 ? 0 : (float)(wheel.Angle(from + k / rate) % (2 * Math.PI))); var now = (DistrictCorner[])corners.Clone(); V low = new V(1e9f), high = new V(-1e9f);
        var bytes = MemoryMarshal.AsBytes(now.AsSpan()); for (int i = 0; i < now.Length; i++) { var both = MemoryMarshal.Cast<byte, V>(bytes.Slice(32 * i, 24)); both[0] = axle + V.Transform(both[0] - axle, turn); both[1] = V.Transform(both[1], turn); low = V.Min(low, both[0]); high = V.Max(high, both[0]); }
        pack.Mesh("wheel", "corner", now, faces, low, high, "District.District", "opaque", shadow, cam: cam, frame: pictures > 1 ? k : -1); } }
  }
  // Who stands where in every picture, so that the ground beside them is shaded as in the game.
  static readonly Dictionary<(int Cam, int Picture), List<Action<ContactShade>>> Standing = new();
  static void Stands(int cam, int picture, Action<ContactShade> who) { if (!Standing.TryGetValue((cam, picture), out var all)) Standing[(cam, picture)] = all = new(); all.Add(who); }
  static readonly LampPick Pick = new LampPick();
  // Use the same air over an occupied quay for the birds, the sea
  // and the trees. A rain study still gets its chosen storm.
  static Point WindAt(float rain, Labyrinth.Life.Conditions? weather) =>
    weather is { } actual && MathF.Abs(actual.Rain - rain) < .001f
      ? actual.WindVelocity : new Point(.78f, -.38f).Unit * (5.5f + 5 * rain);

  static (float[], float[], ContactShade) Frame(V eye, V look, float clock, float rain, float seconds, FrameFacts facts, List<Lantern> lamps, Swell swell) {
    var s = new Daylight(clock, S.Frame.North, S.Climate, rain);
    var wind = WindAt(rain, kept.TryGetValue((Seen.Count - 1, Seen[^1].Count), out var stock) ? stock.Weather : null);
    float low = Environment.GetEnvironmentVariable("FRONT") is string front ? float.Parse(front) : FrameFacts.Front(S.Seed, clock / Rules.Hz, rain); facts.Pass(rain, low);   // the front the game has at this hour of the first day
    float cover = Environment.GetEnvironmentVariable("COVER") is string sky ? float.Parse(sky) : facts.Cover(S.Climate, rain, low);
    if (Seen[^1].Count == 0) Console.WriteLine($"  sky of view {Seen.Count} {Names[Seen.Count - 1]}: cover {cover:F2}, front {low:F2}, rain {rain:F1}");
    facts.Weather(wind, seconds, rain, MathF.Min(1, rain * 1.3f), new Point(.37f, .11f) + wind * (seconds * .71f * CloudDrift.TilesPerMetre), cover);
    facts.Light(s, S.Climate.Humidity, cover); new EyeLight(S).Adapt(eye, facts, seconds);
    facts.Values[FrameFacts.Swell] = new Vector4(swell.Heading.X, swell.Heading.Z, FrameFacts.Sea(rain), facts.Under(Waters.For(S), eye, seconds, rain));
    var contacts = new ContactShade(); contacts.Begin(eye); if (Standing.TryGetValue((Seen.Count - 1, Seen[^1].Count), out var bodies)) foreach (var who in bodies) who(contacts);
    facts.Standing(contacts);
    V ahead = V.Normalize(look - eye), key = new V(facts.Values[0].X, facts.Values[0].Y, facts.Values[0].Z);
    var view = M.CreateLookAtLeftHanded(eye, look, V.UnitY) * Lens(Aspect);
    float[] reach = { 15, 48, 170 }; int map = SceneQuality.At(SceneQuality.Default).ShadowSide(key.Y, 0); var casts = new M[3];
    for (int k = 0; k < 3; k++) {
      float d = reach[k], radius = d * .80f; V centre = eye + ahead * d * .55f;
      V side = V.Normalize(V.Cross(MathF.Abs(key.Y) > .98f ? V.UnitX : V.UnitY, key)), up = V.Cross(key, side);
      // Hold the map still on the ground as the eye moves.
      float texel = 4 * radius / map; float a = V.Dot(centre, side), b = V.Dot(centre, up);
      centre += side * (MathF.Round(a / texel) * texel - a) + up * (MathF.Round(b / texel) * texel - b);
      casts[k] = M.CreateLookAtLeftHanded(centre + key * 220, centre, up) * M.CreateOrthographicLeftHanded(2 * radius, 2 * radius, 1, 440);
      casts[k] = casts[k] * new M(1,0,0,0, 0,1,0,0, 0,0,2,0, 0,0,-1,1); // -1..1 in depth, as WebGL clips
    }
    Seen[^1].Add((eye, view, ahead, key)); var data = new List<float>(); data.AddRange(Floats(view * new M(1,0,0,0, 0,1,0,0, 0,0,2,0, 0,0,-1,1))); data.AddRange(Floats(casts));
    data.AddRange(new[] { eye.X, eye.Y, eye.Z, 0, reach[0], reach[1], reach[2], 1f / map });
    // The lamps the game would light for this picture, and with a share of 0 the others that reach it.
    Span<Vector4> sides = stackalloc Vector4[4]; ForestPicker.Planes(view, sides); Pick.Choose(lamps.Select(x => (x.Center, x.Range)).ToList(), eye, sides);
    var share = Pick.Share; var touching = new List<int>();
    for (int i = 0; i < lamps.Count; i++)
      if (LampPick.Touches(lamps[i].Center, lamps[i].Range, sides)) touching.Add(i);
    float dusk = Math.Clamp((.16f - s.Sun.Y) * 4, 0, 1), amount = MathF.Max(dusk, .5f * rain);
    if (amount <= .005f) touching.Clear();
    if (Seen[^1].Count == 1) Console.WriteLine($"  view {Seen.Count}: {touching.Count} of {lamps.Count} lamps reach the picture, {touching.Count(i => share[i] > 0)} are lit");
    // The viewer chooses from them for each draw.
    var own = Burning(Seen.Count - 1, Seen[^1].Count - 1);
    int lampCount = data.Count;
    data.AddRange(new[] { (float)touching.Count + Warm.Count + own.Count, 0, 0, 0 });
    // As in HuntScene, fires remain lit independently of the window lamps.
    float powerOfFire = HearthLight.Power * HearthLight.Flicker(seconds % 4096);
    V fire = FireTint * powerOfFire;
    foreach (var at in Hearths) {
      if (!LampPick.Touches(at, HearthLight.Range, sides)) continue;
      data[lampCount]++;
      data.AddRange(new[] { at.X, at.Y, at.Z, 1 / (HearthLight.Range * HearthLight.Range), fire.X, fire.Y, fire.Z, 1 });
    }
    foreach (var (at, power, range) in Warm) data.AddRange(new[] { at.X, at.Y, at.Z, 1 / (range * range), power, power * .448f, power * .119f, 1 });
    foreach (var at in own) data.AddRange(new[] { at.X, at.Y, at.Z, 1 / (15f * 15), 4.6f, 4.6f * .477f, 4.6f * .119f, 1 }); // HuntScene.Lantern
    foreach (int i in touching) { var x = lamps[i]; float p = x.Strength * amount; data.AddRange(new[] { x.Center.X, x.Center.Y, x.Center.Z, 1 / (x.Range * x.Range), p, p * .434f, p * .084f, share[i] }); }
    return (data.ToArray(), Floats(facts.Values), contacts);
  }
}}
