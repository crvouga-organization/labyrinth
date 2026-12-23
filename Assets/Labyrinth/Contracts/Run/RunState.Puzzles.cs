using System;

namespace Labyrinth.Contracts
{
    public sealed partial class RunState
    {
        public PuzzleLive[] Puzzles = Array.Empty<PuzzleLive>();

        partial void BeginPuzzles()
        {
            Puzzles = new PuzzleLive[plan.Puzzles.Count];
            for (int i = 0; i < Puzzles.Length; i++) Puzzles[i] = new PuzzleLive(plan.Puzzles[i]);
        }

        partial void ExchangePuzzles(Pipe p)
        {
            for (int i = 0; i < Puzzles.Length; i++)
            {
                var live = Puzzles[i];
                p.Flag(ref live.Solved); p.Flag(ref live.Read);
                p.Byte(ref live.Mood); p.Byte(ref live.Step); p.Short(ref live.Timer); p.Short(ref live.Mask);
                for (int k = 0; k < live.Cells.Length; k++) p.Byte(ref live.Cells[k]);
                Pipe.Check(Contracts.Puzzles.Sound(plan.Puzzles[i], live));
            }
        }

        // The bars have gone down, or are on their way.
        public bool Barred(int bar) => Sunk(bar) < .6f;

        // How far down they are, from 0 to 1. Nobody is shut in when the maze wakes.
        public float Sunk(int bar)
        {
            float solved = Puzzles[plan.Bars[bar].Puzzle].Settled, woken = Math.Min(1, AwakeTicks / 45f);
            return Math.Max(solved, woken);
        }
    }
}
