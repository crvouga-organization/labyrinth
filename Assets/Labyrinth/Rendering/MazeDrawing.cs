using System.Collections.Generic;
using Labyrinth.Contracts;

namespace Labyrinth.Rendering
{
    // The shapes of one maze, made while the island loads. A worker makes
    // them in one go. A browser takes a court at a time.
    public sealed class MazeDrawing
    {
        internal readonly List<Fittings.Bed> Beds = new List<Fittings.Bed>();
        internal readonly List<MazeGlow> Glows = new List<MazeGlow>();
        internal MazePieces Live { get; private set; }
        readonly RunPlan plan;
        readonly IIsland island;

        public MazeDrawing(RunPlan plan, IIsland island) { this.plan = plan; this.island = island; }

        public IEnumerable<object> Steps()
        {
            foreach (var _ in FoesForms.Grow(plan)) yield return null;
            if (plan.Edition < 2 || Live != null) yield break;
            foreach (int _ in Fittings.Courts(plan, island, Beds, Glows)) yield return null;
            Live = new MazePieces(plan, island);
        }

        public MazeDrawing Finish() { foreach (var _ in Steps()) { } return this; }
    }
}
