using System; using System.IO; using System.Threading.Tasks;
using Labyrinth.Art; using Labyrinth.Contracts;
namespace Studio {
internal static partial class Shot {
  // The leaf pages and the slow change over tens of metres, with the mips the
  // game gets. Read from the checkout, so an older bake will do. The game
  // binds the pages as _LabLeaf, the trees put their own sheet in its place.
  static void LeafPages(Pack pack) {
    const int size = 1024, levels = 11; int count = Leaves.Pages.Length;
    var starts = new int[levels + 1]; for (int m = 0; m < levels; m++) starts[m + 1] = starts[m] + 4 * (size >> m) * (size >> m) * count;
    byte[] leaf = new byte[starts[levels]], vein = new byte[starts[levels]];
    Parallel.For(0, count, new ParallelOptions { MaxDegreeOfParallelism = 4 }, i => {
      using var file = new BinaryReader(File.OpenRead($"tools/ingredients/Materials/Foliage/{Leaves.Pages[i]}.surface"));
      file.ReadBytes(16); int a = file.ReadInt32(), b = file.ReadInt32();
      foreach (var (coded, to) in new[] { (file.ReadBytes(a), leaf), (file.ReadBytes(b), vein) }) {
        var stream = new SurfaceStream(coded, 0);
        foreach (bool ready in stream.Decode()) if (ready) { int m = stream.Level, bytes = 4 * (size >> m) * (size >> m); Array.Copy(stream.Texels, 0, to, starts[m] + i * bytes, bytes); }
      }
    });
    pack.Texture("_LabPage", "array", "srgb8", size, size, count, leaf, "clamp", mips: levels, generate: false);
    pack.Texture("_LabVein", "array", "rgba8", size, size, count, vein, "clamp", mips: levels, generate: false);
    var (fields, marks) = Labyrinth.Baking.Macro.Draw();
    pack.Texture("_LabMacro", "2d", "rgba8", 512, 512, 1, fields); pack.Texture("_LabMarks", "2d", "rgba8", 512, 512, 1, marks);
  }
}}
