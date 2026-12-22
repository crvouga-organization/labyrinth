using Labyrinth.Art; using Labyrinth.Rendering;
namespace Studio {
internal static partial class Shot {
  static partial void AddSky(Pack pack, Chunk[] chunks, FrameFacts facts, PigmentRows rows) {
    FallGrid.Build(out var cards, out var faces);
    pack.Mesh("fall", "point", cards, faces, default, default, "Fall.Fall", "water", twosided: true, writes: false, everywhere: true);
  }
}}
