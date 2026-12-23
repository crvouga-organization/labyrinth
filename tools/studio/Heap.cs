using System; using System.Collections; using System.Collections.Generic; using System.Diagnostics; using System.IO; using System.Linq; using System.Reflection; using System.Runtime.CompilerServices;
using Labyrinth.Art; using Labyrinth.Contracts; using Labyrinth.Life; using Labyrinth.Motion; using Labyrinth.Player; using Labyrinth.Rendering; using Labyrinth.World;
namespace Studio { internal static partial class Shot {
  // What an island costs the browser's heap: Studio.dll OUT SEED 0 heap
  //
  // Goes through the loading of DesktopPlayer.BrowserScene and DistrictView.Build
  // in their order, holding what they hold. For every stage: what is alive after
  // it, the most that was alive at once, how much was made and dropped, and the
  // most made in one step. A browser collects only between steps, and its heap
  // never shrinks, so the last three count as much as the first. Then the longest
  // step in milliseconds, and how many took more than ten.
  //
  // Then every object is weighed as WebAssembly lays it out, with pointers of
  // four bytes, and booked to whoever reaches it first. Engine code does not run
  // here: what Unity itself holds, and its copies of textures and meshes on
  // their way to the graphics card, are worked out and not measured.
  // Run it with DOTNET_TieredCompilation=0: code in its first tier holds on to
  // what it no longer needs.
  sealed class HeapMeter {
    readonly bool quiet; long live, floor; public string At; // what is being worked on, for whoever wants to know where the peak was
    public HeapMeter(bool quiet) { this.quiet = quiet; floor = live = Settle(); }
    static long Settle() { GC.Collect(2, GCCollectionMode.Forced, true); return GC.GetTotalMemory(false); }
    public void Run(string name, Action work) { IEnumerable<int> Once() { work(); yield return 0; } Steps(name, Once()); }
    public void Steps<T>(string name, IEnumerable<T> work) {
      long made = 0, since = 0, step = 0, peak = live, slow = 0; int slower = 0; string top = At = null, late = null; using var at = work.GetEnumerator();
      for (bool more = true; more;) {
        string was = At; long start = Stopwatch.GetTimestamp(), from = GC.GetAllocatedBytesForCurrentThread(); more = at.MoveNext(); long took = Stopwatch.GetTimestamp() - start, now = GC.GetAllocatedBytesForCurrentThread() - from;
        made += now; since += now; step = Math.Max(step, now); if (took > slow) { slow = took; late = was == At ? At : was + " and then " + At; } if (took * 100 > Stopwatch.Frequency) slower++;
        // Looking costs a collection, so not after every crumb.
        if (since > 4 << 20) { long here = Settle(); if (here > peak) { peak = here; top = At; } since = 0; }
      }
      long after = Settle(); peak = Math.Max(peak, after);
      if (!quiet) Console.WriteLine($"  {name,-26}{(after - floor) / 1e6,8:F1}{(after - live) / 1e6,9:F1}{(peak - floor) / 1e6,9:F1}{made / 1e6,9:F0}{step / 1e6,9:F1}{slow * 1e3 / Stopwatch.Frequency,9:F1}{slower,8}{(top == null ? "" : "  peak at " + top)}{(late == null ? "" : ", longest at " + late)}");
      live = after;
    }
  }

  // Bytes of a graph of objects under a runtime with pointers of four bytes.
  sealed class Scales {
    readonly HashSet<object> seen = new HashSet<object>(ReferenceEqualityComparer.Instance);
    readonly Dictionary<Type, (int Size, int Align, bool Points)> kinds = new Dictionary<Type, (int, int, bool)>();
    readonly Dictionary<Type, FieldInfo[]> fields = new Dictionary<Type, FieldInfo[]>();
    FieldInfo[] Fields(Type t) {
      if (fields.TryGetValue(t, out var known)) return known;
      var all = new List<FieldInfo>(); for (var up = t; up != null && up != typeof(object) && up != typeof(ValueType); up = up.BaseType) all.AddRange(up.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly));
      return fields[t] = all.ToArray();
    }
    (int Size, int Align, bool Points) Kind(Type t) {
      if (!t.IsValueType) return (4, 4, true); if (t.IsEnum) t = Enum.GetUnderlyingType(t); if (t.IsPointer || t == typeof(IntPtr) || t == typeof(UIntPtr)) return (4, 4, false);
      if (t.IsPrimitive) { int s = t == typeof(bool) ? 1 : t == typeof(char) ? 2 : System.Runtime.InteropServices.Marshal.SizeOf(t); return (s, s, false); }
      if (kinds.TryGetValue(t, out var known)) return known;
      int size = 0, align = 1; bool points = false; foreach (var f in Fields(t)) { var k = Kind(f.FieldType); size = (size + k.Align - 1) / k.Align * k.Align + k.Size; align = Math.Max(align, k.Align); points |= k.Points; }
      return kinds[t] = (Math.Max(1, (size + align - 1) / align * align), align, points);
    }
    static bool Foreign(Type t) => typeof(MemberInfo).IsAssignableFrom(t) || typeof(Module).IsAssignableFrom(t) || typeof(Assembly).IsAssignableFrom(t) || typeof(System.Threading.Thread).IsAssignableFrom(t) || t.Namespace?.StartsWith("System.Threading", StringComparison.Ordinal) == true || t.Namespace?.StartsWith("System.Globalization", StringComparison.Ordinal) == true;
    // Books everything reached from here and not booked before, by the first two names on the way.
    public Dictionary<string, long> Weigh(string name, object root) {
      var book = new Dictionary<string, long>(); var next = new Queue<(object It, string Way, int Deep)>(); next.Enqueue((root, name, 0));
      while (next.Count > 0) {
        var (it, way, deep) = next.Dequeue(); if (it == null) continue; var t = it.GetType(); if (Foreign(t) || !t.IsValueType && !seen.Add(it)) continue;
        long bytes; void Down(object to, string by) { if (to != null) next.Enqueue((to, deep < 2 && by != null ? way + "." + by : way, by == null ? deep : deep + 1)); }
        void Parts(object of, Type kind) { foreach (var f in Fields(kind)) { var k = Kind(f.FieldType); if (!k.Points || f.FieldType.IsPointer || f.FieldType.IsByRefLike) continue; var value = f.GetValue(of); if (value == null) continue; if (f.FieldType.IsValueType) Parts(value, f.FieldType); else Down(value, Plain(f.Name)); } }
        if (it is string s) bytes = 14 + 2 * s.Length;
        else if (it is Array a) { var e = Kind(t.GetElementType()); bytes = 16 + (long)a.Length * e.Size; if (e.Points) foreach (var x in a) { if (x == null) continue; if (t.GetElementType().IsValueType) Parts(x, x.GetType()); else Down(x, null); } }
        else { bytes = 8; foreach (var f in Fields(t)) bytes += Kind(f.FieldType).Size; Parts(it, t); }
        // A weak table shows its values to whoever counts them.
        if (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(ConditionalWeakTable<,>)) foreach (var pair in (IEnumerable)it) Down(pair.GetType().GetProperty("Value").GetValue(pair), null);
        book[way] = book.GetValueOrDefault(way) + bytes;
      }
      return book;
    }
    static string Plain(string field) { int a = field.IndexOf('<'), b = field.IndexOf('>'); return a == 0 && b > 1 ? field.Substring(1, b - 1) : field; }
  }

  static void Heap(byte[] chart, ulong seed, bool second) {
    // Once before, so that the compiler's own memory and one-time tables are not booked to an island.
    HeapRun(chart, seed, second, true); GC.Collect(); GC.WaitForPendingFinalizers(); AnimalSheet.Forget();
    Console.WriteLine($"heap for seed {seed}, MB\n  {"stage",-26}{"alive",8}{"change",9}{"peak",9}{"made",9}{"one step",9}{"longest",9}{"over 10",8}");
    var held = HeapRun(chart, seed, second, false); var scales = new Scales(); var all = new List<(string, long)>();
    foreach (var (name, root) in held) foreach (var (way, bytes) in scales.Weigh(name, root)) all.Add((way, bytes));
    foreach (var type in typeof(Rules).Assembly.GetTypes().Where(t => t.Namespace?.StartsWith("Labyrinth", StringComparison.Ordinal) == true && t.Namespace != "Labyrinth.Checks" && !t.ContainsGenericParameters))
      foreach (var f in type.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)) {
        if (f.IsLiteral || f.FieldType.IsPrimitive || f.FieldType.IsByRefLike) continue; object value; try { value = f.GetValue(null); } catch (Exception) { continue; }
        long sum = value == null ? 0 : scales.Weigh("s", value).Values.Sum(); if (sum > 0) all.Add(("static " + type.Name + "." + f.Name, sum));
      }
    Console.WriteLine($"\nheld once the island is on screen, {all.Sum(x => x.Item2) / 1e6:F1} MB as WebAssembly lays it out");
    foreach (var (group, sum, parts) in all.GroupBy(x => x.Item1.Split('.')[0]).Select(g => (g.Key, g.Sum(x => x.Item2), g)).OrderByDescending(g => g.Item2)) {
      if (sum < 200_000) continue; Console.WriteLine($"  {group,-34}{sum / 1e6,8:F1}");
      foreach (var (way, bytes) in parts.OrderByDescending(p => p.Item2).Take(14)) if (bytes > 400_000 && way != group) Console.WriteLine($"      {way.Substring(Math.Min(way.Length, group.Length + 1)),-46}{bytes / 1e6,8:F1}");
    }
  }

  // Stands for the graphics card of a browser.
  sealed class Away : ICarrier { public long Bytes; public object Carry(Shape shape) { Bytes += 32L * shape.Corners.Length + 2L * shape.Faces.Length; return new object(); } public object Carry(Mantle part) { Bytes += (long)MantleCorner.Bytes * part.Corners.Count + 2L * part.Faces.Count; return new object(); } public void Drop(object carried) { } }

  // By itself, or what it reads from would hold on to everything beside it.
  static IngredientLibrary Opened(Dictionary<string, byte[]> files) => IngredientLibrary.Open(p => files[p], Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(files[IngredientLibrary.IndexPath])));

  static TreeStock Stocked(IngredientFamily baked) => new TreeStock(run => baked.Runs[run]);

  static List<(string, object)> HeapRun(byte[] chart, ulong seed, bool second, bool quiet) {
    var m = new HeapMeter(quiet); var held = new List<(string, object)>(); void Keep(string name, object what) => held.Add((name, what));
    var home = Path.GetFullPath(Environment.GetEnvironmentVariable("INGREDIENTS") ?? ".local/StreamingAssets"); var files = new Dictionary<string, byte[]>();
    m.Run("files", () => { foreach (var f in Directory.GetFiles(Path.Combine(home, "Ingredients"))) files["Ingredients/" + Path.GetFileName(f)] = File.ReadAllBytes(f); });
    IngredientLibrary library = null; m.Run("open library", () => library = Opened(files));
    foreach (var entry in library.Entries) m.Run("  " + entry.Family, () => library.Load(entry.Family));
    m.Run("files let go", files.Clear);
    byte[] body = File.ReadAllBytes("Assets/Labyrinth/Motion/Resources/LabyrinthFigure.bytes"); PlayerAssets game = null;
    m.Run("figure and crew", () => game = PlayerAssets.Preload(library, body, default)); body = null;

    // What the pages of the graphics card go through. TreeShelf and SurfaceArrays do this between the other stages.
    var scans = new ScanPack(library.Load("scans").Scans);
    IEnumerable<bool> Pages(IReadOnlyList<IngredientSurface> from, int size) { for (int map = 0; map < 2; map++) { var mips = new SurfaceMips(true); foreach (var s in from) foreach (bool b in mips.Run(s, map == 1, size)) yield return b; } }
    IEnumerable<bool> Sheet(IngredientSurface from, int side, int lie) { foreach (bool b in new SurfaceMips(true).Run(from, false, side)) yield return b; foreach (bool b in new SurfaceMips(true).Run(from, true, lie)) yield return b; }
    foreach (int size in quiet ? new[] { 256 } : new[] { 256, 512, 1024 }) foreach (var (what, from) in new[] { ("materials", library.Load("surfaces").Surfaces), ("leaves", library.Load("foliage").Surfaces), ("scans", scans.Pages) }) m.Steps($"{what} {from.Count} x {size}", Pages(from, size));
    var trees = library.Load("trees"); if (!quiet) { m.Steps($"boughs {TreeLeaf.Sheet}", Sheet(trees.Surfaces[0], TreeLeaf.Sheet, TreeLeaf.Sheet)); m.Steps($"far trees {TreeStock.Sheet}", Sheet(trees.Surfaces[1], TreeStock.Sheet, TreeStock.LieSheet)); }
    // The game lets go of these once their pages are on the card.
    library.Forget("foliage"); library.Forget("scans"); scans = null; if (!quiet) m.Run("leaves, scans let go", () => { });

    IIsland island = null, other = null; m.Run("chart", () => { var pair = Surveyor.Islands(chart, seed); island = second ? pair.Second : pair.First; other = second ? pair.First : pair.Second; });
    RunPlan plan = null; m.Run("run plan", () => plan = RunPlan.For(island));
    WildlifeRoutes routes = null; m.Run("wildlife routes", () => routes = WildlifeRoutes.For(island, default)); m.Steps("brooks", Brook.Steps(island));
    var away = new Away(); var models = new DistrictModels(island, library, away); var chunks = new List<Chunk>(); var supports = new WildSupports();
    IEnumerable<object> Land() { foreach (var batch in District.Steps(island, library, groupByStreet: true, wildlife: routes, supports: supports, undergrowth: false)) { if (batch != null) models.Next(batch); if (batch != null) foreach (var chunk in District.VisibleSections(batch)) { chunks.Add(chunk); m.At = $"cutting piece {chunks.Count}, {Kind(chunk)} of {chunk.Vertices.Length} corners"; foreach (var s in models.Steps(chunk)) yield return s; models.LetGo(chunk); } m.At = $"making what follows piece {chunks.Count}"; yield return null; } }
    m.Steps("land, cut in pieces", Land());
    if (!quiet) foreach (var kind in chunks.GroupBy(c => (Kind(c), c.CastsShadow))) Console.WriteLine($"    {kind.Key.Item1}{(kind.Key.CastsShadow ? "" : ", no shadow")} {kind.Sum(c => 40L * c.Vertices.Length + 4L * c.Indices.Length) / 1e6:F1}");
    var dressed = new List<Outfit>(); HuntCast cast = null;
    IEnumerable<int> Dress() { cast = new HuntCast(plan, game.Figure); while (cast.Step()) yield return 0; foreach (var r in new Village(island).Residents.ToArray()) { dressed.Add(Outfit.Resident(game.Figure, BodyShape.Resident(r.Identity.Face, r.Identity.Height), Wardrobe.For(r.Identity.Face, r.Identity.People, r.Identity.Age, r.Identity.Complexion, r.Occupation)).Packed()); yield return 0; } }
    m.Steps("people dressed", Dress());
    var maze = new MazeDrawing(plan, island); m.Steps("maze", maze.Steps(models));
    if (!quiet) Console.WriteLine($"    courts alone {maze.Beds.Sum(b => new[] { b.Core, b.Fine }.Sum(f => 32L * f.Vertices.Capacity + 4L * f.Indices.Capacity)) / 1e6:F1}");
    var water = new WaterDrawing(island, plan); m.Steps("brooks drawn", water.Steps()); m.Steps("animal bodies", AnimalSheet.Prepare());
    AnimalField animals = null; GuardianActor[] guardians = null; SpearSpace spears = null; WildBatch wild = null; AtlasWildlife inspector = null;
    m.Run("animals placed", () => { inspector = new AtlasWildlife(routes, supports); wild = new WildBatch(island.Frame, routes, default, supports, species => AnimalWild.Knows(species, out _)); animals = new AnimalField(island, plan, routes, supports, AnimalField.Lamps(chunks), default); });
    m.Run("guardians, spears", () => { guardians = GuardianActor.Prepare(island, default, chunks); spears = new SpearSpace(island, default); });

    m.Run("sea", () => { Swell.For(island); Waters.For(island); });
    IEnumerable<bool> Sky() { var mips = new SurfaceMips(false); var from = library.Load("weather"); foreach (var s in from.Surfaces) for (int map = 0; map < 2; map++) foreach (bool b in mips.Run(s, map == 1)) yield return b; }
    m.Steps("ripples and clouds", Sky()); m.Steps("ground heights", models.Heights != null ? new[] { models.Heights } : GroundHeights.Steps(chunks)); m.Steps("ground shelter", DistrictShade.Steps(island, chunks, plan.Woods)); m.Run("water sent", () => { water.Waves = water.Heaves = null; water.Pieces.Clear(); });
    m.Run("stones", () => Stones.For(island, plan)); CoverMap cover = null; CoverScatter scatter = null; m.Run("cover", () => { var survey = new CoverSurvey(island, plan); cover = new CoverMap(survey); scatter = new CoverScatter(island, survey, Stones.For(island, plan)); });
    m.Run("cover filled", () => cover.Fill(island.Port.Landing));
    m.Run("blades", () => { for (int l = 0; l < CoverBlades.Levels; l++) CoverBlades.Build(l, out _, out _); });
    TreeStock stock = null; IEnumerable<int> Grow() { stock = Stocked(trees); foreach (int done in stock.Prepare(Forest.Wanted(plan.Woods))) { if (done >= 0) stock[done].Levels = null; yield return done; } }
    m.Steps("trees", Grow()); Forest forest = null; ForestPicker picker = null; m.Run("forest", () => { forest = new Forest(plan.Woods, stock, p => island.Sample(p).Y); picker = new ForestPicker(forest); forest.Plates(out _); }); library.Forget("trees"); trees = null; m.Run("tree pack let go", () => { });

    // Mounted: DistrictMeshes takes the pieces and thins them out over the next seconds.
    var pieces = new List<Model>(); m.Run("pieces taken", () => { foreach (var c in chunks) pieces.AddRange(models.Take(c) ?? Array.Empty<Model>()); foreach (var bed in maze.Beds) foreach (var part in new[] { bed.Core, bed.Fine }) pieces.AddRange(models.Take(part) ?? Array.Empty<Model>()); maze.LetGo(); });
    m.Run("land and water let go", () => { chunks = null; models = null; water = null; });
    Console.WriteLine($"    sent while loading {away.Bytes / 1e6:F1}, pieces {pieces.Count}, not sent {pieces.Count(p => p.Carried == null)}"); pieces = null; m.Run("on screen", () => { });

    foreach (var entry in library.Entries) if (entry.Family is not ("timbres" or "foliage" or "scans" or "trees")) Keep("library " + entry.Family, library.Load(entry.Family)); Keep("library", library); Keep("figure", game.Figure); Keep("crew", game); Keep("residents", dressed); Keep("cast", cast);
    Keep("island", island); Keep("other island", other); Keep("run plan", plan); Keep("routes", routes); Keep("inspector", inspector); Keep("supports", supports); Keep("maze drawing", maze); Keep("animals", animals); Keep("wild batch", wild); Keep("guardians", guardians); Keep("spears", spears);
    Keep("cover map", cover); Keep("cover scatter", scatter); Keep("tree stock", stock); Keep("forest", forest); Keep("forest picker", picker); return held;
  }
} }
