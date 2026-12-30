using System; using System.Collections.Generic; using System.IO; using System.Linq; using System.Runtime.InteropServices;
using Labyrinth.Art; using Labyrinth.Contracts; using Labyrinth.Rendering; using Labyrinth.World; using V = System.Numerics.Vector3;
namespace Studio { internal static partial class Shot {
  // What a player waits for while an island loads: Studio.dll OUT SEED 0 loading
  // Every stage a browser has to work through before the first picture, in
  // milliseconds of this thread's own time, with the longest single step. The
  // browser compiles the same code to WebAssembly, so read these as shares and
  // as before against after, not as seconds on a player's machine.
  struct Moment { public long Seconds, Nanoseconds; }
  [DllImport("libc")] static extern int clock_gettime(int clock, out Moment at);
  static double Worked() { clock_gettime(3, out var t); return t.Seconds * 1e3 + t.Nanoseconds * 1e-6; }
  sealed class Stage { public string Name; public double Sum, Worst; public int Steps; public void Add(double took) { Sum += took; Worst = Math.Max(Worst, took); Steps++; } }
  static List<Stage> Load(IIsland island) {
    var stages = new List<Stage>(); Stage At(string name) { var s = stages.FirstOrDefault(x => x.Name == name); if (s == null) stages.Add(s = new Stage { Name = name }); return s; }
    void Run(string name, Action work) { double t = Worked(); work(); At(name).Add(Worked() - t); }
    void Steps<T>(string name, IEnumerable<T> work) { double t = Worked(); foreach (var _ in work) { At(name).Add(Worked() - t); t = Worked(); } At(name).Add(Worked() - t); }
    IngredientLibrary library = null; Run("art pack", () => library = Library());
    // As in the game. Older packs have none, and then they are grown here.
    if (library.Entries.Any(e => e.Family == "foes")) Run("art pack", () => FoeShelf.Open(library));
    WildlifeRoutes routes = null; Run("wildlife routes", () => routes = WildlifeRoutes.For(island, default));
    var chunks = new List<Chunk>(); double from = Worked(), held = 0, longest = 0;
    // The time up to a chunk belongs to what the chunk is.
    foreach (var chunk in District.Steps(island, library, groupByStreet: true, wildlife: routes, supports: new WildSupports(), undergrowth: false, waterSheet: false)) {
      double took = Worked() - from; held += took; longest = Math.Max(longest, took);
      if (chunk != null) { var s = At(Kind(chunk)); s.Sum += held; s.Worst = Math.Max(s.Worst, longest); s.Steps++; held = longest = 0; Run("sections", () => chunks.AddRange(District.VisibleSections(chunk))); }
      from = Worked();
    }
    Run("sea swell", () => Swell.For(island)); Run("ground heights", () => GroundHeights.Fit(chunks)); Run("ground shelter", () => DistrictShade.Fit(island, chunks));
    RunPlan plan = null; Run("run plan", () => plan = RunPlan.For(island)); var maze = new MazeDrawing(plan, island); Steps("maze", maze.Steps());
    Steps("puzzles", Enumerable.Range(0, plan.Puzzles.Count).Select(i => new PuzzleStage(plan, i, island)));
    var models = new DistrictModels(island, library); foreach (var c in chunks) Steps("cut in pieces", models.Steps(c)); Steps("cut in pieces", models.Steps(maze));
    var grown = library.Load("trees"); var stock = Forest.MountedStock(run => grown.Runs[run]);
    Steps("trees", stock.Prepare(Forest.Wanted(plan.Woods))); Run("trees", () => new Forest(island, plan.Woods, stock));
    CoverSurvey survey = null; Run("cover", () => survey = new CoverSurvey(island, plan)); Run("cover", () => new CoverMap(survey).Fill(island.Port.Landing)); Run("cover", () => { for (int l = 0; l < CoverBlades.Levels; l++) CoverBlades.Build(l, out _, out _); });
    Run("stones", () => Stones.For(island, plan)); AnimalSheet.Forget(); Steps("animal bodies", AnimalSheet.Prepare()); Run("animal places", () => new AnimalField(island, plan, routes, null, AnimalField.Lamps(chunks)));
    // From here on the island is on screen.
    var pieces = new[] { "land", "streams", "built", "maze" }.Select(kind => (kind, (kind == "maze" ? maze.Beds.Select(b => (object)b.Core) : chunks.Where(c => Kind(c) == kind)).SelectMany(x => models.Take(x) ?? Array.Empty<Model>()).ToArray())).ToArray();
    var reducer = new Reducer(); foreach (var (_, made) in pieces) foreach (var m in made) Steps(Later, m.Steps(reducer)); Weighed = pieces; return stages;
  }
  const string Later = "far levels";
  static (string Kind, Model[] Made)[] Weighed;
  static string Kind(Chunk c) => c.Group == 1 ? "boat" : c.Group == 3 ? "wheel" : c.Vertices[0].Material == 7 ? "land" : c.Group == 2 ? "streams" : c.Bark || c.LeafCorners.Length > 0 && c.CastsShadow ? "old trees" : c.PlantDetail || c.LeafCorners.Length > 0 ? "old plants" : "built";
  static void Loading(byte[] chart, ulong seed, bool second) {
    IIsland Mount() { var pair = Surveyor.Read(chart, seed); return second ? pair.Second : pair.First; }
    // Twice to have the code compiled, then the least of three. A new mount forgets all that was worked out.
    Load(Mount()); var runs = new List<List<Stage>>(); for (int i = 0; i < 3; i++) runs.Add(Load(Mount()));
    Console.WriteLine($"loading seed {seed}, ms of one thread");
    double all = 0; foreach (var name in runs[0].Select(s => s.Name)) { var same = runs.Select(r => r.First(s => s.Name == name)).ToArray(); double sum = same.Min(s => s.Sum); if (name == Later) { Console.WriteLine($"  {"at the door",-16}{all,7:F0}\n  once on screen"); } all += sum; Console.WriteLine($"  {name,-16}{sum,7:F0}  in {same[0].Steps,5} steps, longest {same.Min(s => s.Worst),6:F1}"); }
    long bytes = 0; foreach (var (kind, made) in Weighed) {
      var triangles = new long[1 + Levels.Errors.Length]; long held = 0; foreach (var m in made) for (int i = 0; i < triangles.Length; i++) { triangles[i] += m.Levels[i].Faces.Length / 3; if (i == 0 || m.Levels[i] != m.Levels[i - 1]) held += m.Levels[i].Corners.Length * 32L + m.Levels[i].Faces.Length * 4L; }
      bytes += held; Console.WriteLine($"  {kind,-8}{made.Length,4} pieces, triangles {string.Join(" / ", triangles),-28} {held / 1e6,4:F0} MB");
    }
    Console.WriteLine($"  all levels take {bytes / 1e6:F0} MB on the graphics card");
  }
} }
