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

        // Whoever hands in where to cut the courts has one at a time in memory,
        // first what was built there and then what grows on it.
        public IEnumerable<object> Steps(DistrictModels cut = null)
        {
            if (spent) throw new InvalidOperationException("The shapes of this maze were let go of. Draw it anew.");
            foreach (var _ in FoesForms.Prepare(plan)) yield return null;
            if (grown) yield break;
            var openings = new List<FaceOpening>();
            Sight = new MantleSight(plan, island);
            cut?.Rest();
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
            foreach (var court in MantleGrowth.Grow(plan, island, Beds, openings))
            {
                yield return null;
                Sight.Grow(court);
                if (cut != null) foreach (var part in cut.Grown(court)) yield return null;
            }
            Sight.Learn(Beds);
            cut?.Rest();
            if (plan.Edition >= 2) Live = new MazePieces(plan, island);
            grown = true;
        }

        // Once the graphics card has every court. What moves is still needed.
        internal void LetGo() { Beds.Clear(); spent = true; }

        public MazeDrawing Finish() { foreach (var _ in Steps()) { } return this; }
    }
}
