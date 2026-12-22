using System.Collections.Generic;
using Labyrinth.Contracts;

namespace Labyrinth.Rendering
{
    // The brooks and the wind sea of one island, made while it loads. A
    // worker makes them in one go. A browser takes a reach, a piece or a
    // moment of the waves at a time.
    public sealed class WaterDrawing
    {
        // The waves are the same everywhere. A host keeps its first copy.
        internal static bool Kept { get; set; }
        internal readonly List<WaterBrook.Piece> Pieces = new List<WaterBrook.Piece>();
        internal ushort[] Waves { get; private set; }
        readonly IIsland island;
        bool done;

        public WaterDrawing(IIsland island) { this.island = island; }

        public IEnumerable<object> Steps()
        {
            if (done) yield break;
            Swell.For(island);
            yield return null;
            foreach (object _ in Brook.Steps(island)) yield return null;
            foreach (var piece in WaterBrook.Build(island))
            {
                if (piece.Faces.Length != 0 || piece.CobbleFaces.Length != 0) Pieces.Add(piece);
                yield return null;
            }
            if (!Kept)
            {
                const int page = WaterTiles.Side * WaterTiles.Side * 4;
                var waves = new ushort[page * WaterTiles.Frames];
                for (int f = 0; f < WaterTiles.Frames; f++)
                {
                    WaterTiles.Slice(f, new System.Span<ushort>(waves, f * page, page));
                    yield return null;
                }
                Waves = waves;
            }
            done = true;
        }

        public WaterDrawing Finish() { foreach (var _ in Steps()) { } return this; }

        // Let go of what the graphics card holds now.
        internal void Release() { Pieces.Clear(); Waves = null; }
    }
}
