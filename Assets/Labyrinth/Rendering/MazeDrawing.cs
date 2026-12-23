using System;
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
        internal MantleSight Sight { get; private set; }
        internal WallSight Walls { get; private set; }
        bool grown, spent;
        readonly RunPlan plan;
        readonly IIsland island;

        public MazeDrawing(RunPlan plan, IIsland island) { this.plan = plan; this.island = island; }

        // The courts weigh more than all that grows on them. Whoever hands in
        // where to cut them has one at a time in memory, and none of them with
        // what grows there.
        public IEnumerable<object> Steps(DistrictModels cut = null)
        {
            if (spent) throw new InvalidOperationException("The shapes of this maze were let go of. Draw it anew.");
            foreach (var _ in FoesForms.Grow(plan)) yield return null;
            if (grown) yield break;
            var openings = new List<FaceOpening>();
            Sight = new MantleSight(plan, island);
            yield return null;
            Walls = new WallSight(plan, island);
            yield return null;
            if (plan.Edition >= 2)
                foreach (int _ in Fittings.Courts(plan, island, Beds, Glows, openings))
                {
                    yield return null;
                    var court = Beds[Beds.Count - 1];
                    Walls.Deepen(Sight.Stand(court));
                    if (cut != null) foreach (var piece in cut.Steps(court)) yield return null;
                }
            foreach (int _ in MantleGrowth.Grow(plan, island, Beds, openings)) yield return null;
            foreach (int _ in Sight.Learn(Beds)) yield return null;
            if (plan.Edition >= 2) Live = new MazePieces(plan, island);
            grown = true;
        }

        // Once the graphics card has every court. What moves is still needed.
        internal void LetGo() { Beds.Clear(); spent = true; }

        public MazeDrawing Finish() { foreach (var _ in Steps()) { } return this; }
    }
}
