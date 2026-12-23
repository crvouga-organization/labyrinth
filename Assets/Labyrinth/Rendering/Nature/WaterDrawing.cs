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
        internal ushort[] Heaves { get; private set; }
        // Foam round what stands in the sea, and spray over the falls.
        internal readonly List<MarkCorner> Hems = new List<MarkCorner>();
        internal readonly List<int> HemFaces = new List<int>();
        readonly IIsland island;
        readonly RunPlan plan;
        public bool Cold => plan != null && plan.Edition > 1 && plan.Card.Cold;
        bool done;

        public WaterDrawing(IIsland island, RunPlan plan = null) { this.island = island; this.plan = plan; }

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
            foreach (var pool in WaterBrook.Floods(plan, island))
            {
                Pieces.Add(pool);
                yield return null;
            }
            WaterMarks.Fixed(island, plan, Hems, HemFaces);
            yield return null;
            WaterMarks.Falls(Brook.For(island), Hems, HemFaces);
            WaterMarks.Splashes(Hems, HemFaces);
            yield return null;
            if (!Kept)
            {
                const int page = WaterTiles.Side * WaterTiles.Side * 2;
                var waves = new ushort[page * WaterTiles.Frames];
                var heaves = new ushort[page * WaterTiles.Frames];
                for (int f = 0; f < WaterTiles.Frames; f++)
                {
                    WaterTiles.Slice(f, new System.Span<ushort>(waves, f * page, page), new System.Span<ushort>(heaves, f * page, page));
                    yield return null;
                }
                Waves = waves;
                Heaves = heaves;
            }
            done = true;
        }

        public WaterDrawing Finish() { foreach (var _ in Steps()) { } return this; }

        // Water of this run that the survey does not know, for whoever wades.
        internal void Lay(WaterMarks marks)
        {
            if (plan == null || Cold) return;
            foreach (var pool in plan.Pools) marks.Lay(pool.At, pool.Radius, pool.Y + .005f, .7f);
        }

        // Let go of what the graphics card holds now.
        internal void Release() { Pieces.Clear(); Waves = Heaves = null; Hems.Clear(); HemFaces.Clear(); }
    }
}
