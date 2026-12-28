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
        internal List<(Point, Point)> Paving { get; private set; }
        internal MazePieces Live { get; private set; }
        internal MantleSight Sight { get; private set; }
        bool grown, spent;
        readonly RunPlan plan;
        readonly IIsland island;

        public MazeDrawing(RunPlan plan, IIsland island)
        {
            this.plan = plan; this.island = island;
            if (plan.Edition >= 2) Paving = new List<(Point, Point)>();
        }

        // The same fitted flags that hold back the grass. A bare joint
        // of a few millimetres still supports a boot on either side.
        public static AreaKind Paved(RunPlan plan, Point point)
        {
            if (plan == null || plan.Edition < 2) return AreaKind.None;
            int bay = plan.Maze.Find(point);
            if (bay < 0) return AreaKind.None;
            var area = plan.AreaOf(bay);
            return area != AreaKind.None && Fittings.Laid(plan, bay, point) ? area : AreaKind.None;
        }

        // The courts weigh more than all that grows on them. Whoever hands in
        // where to cut them never has both in memory.
        public IEnumerable<object> Steps(DistrictModels cut = null)
        {
            if (spent) throw new InvalidOperationException("The shapes of this maze were let go of. Draw it anew.");
            foreach (var _ in FoesForms.Prepare(plan)) yield return null;
            if (grown) yield break;
            var openings = new List<FaceOpening>();
            Sight = new MantleSight(plan, island);
            yield return null;
            if (plan.Edition >= 2)
            {
                var buffers = cut == null ? null : new Fittings.Bed();
                foreach (var bed in Fittings.Courts(plan, island, buffers, Glows, openings, Paving))
                {
                    yield return null;
                    if (bed == null) continue;
                    Beds.Add(bed);
                    Sight.Stand(bed);
                    yield return null;
                    if (cut != null) foreach (var _ in cut.Steps(bed, buffers)) yield return null;
                }
            }
            foreach (int _ in MantleGrowth.Grow(plan, island, Beds, openings)) yield return null;
            foreach (int _ in Sight.Learn(Beds)) yield return null;
            if (plan.Edition >= 2) Live = new MazePieces(plan, island);
            grown = true;
        }

        // Once the graphics card has every court. What moves is still needed.
        internal void LetGo() { Beds.Clear(); Paving = null; spent = true; }

        public MazeDrawing Finish() { foreach (var _ in Steps()) { } return this; }
    }
}
