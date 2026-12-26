using System;
using System.Collections.Generic;
using Labyrinth.Contracts;

namespace Labyrinth.Simulation
{
    // Puzzles on the authority: who touched what, who heard it, and what a
    // solved one opens. How each type behaves is in Contracts.Puzzles.
    public sealed partial class Expedition
    {
        readonly List<PuzzleCue> cues = new List<PuzzleCue>();

        partial void StepPuzzles()
        {
            Span<Walker> near = stackalloc Walker[Rules.Crew];
            for (int i = 0; i < run.Puzzles.Length; i++)
            {
                var p = plan.Puzzles[i];
                var live = run.Puzzles[i];
                int count = 0, who = -1;
                for (int seat = 0; seat < Rules.Crew; seat++)
                {
                    Sailor s = crew[seat];
                    if (!Quarry(seat) || s.Position.Distance(p.At) > 8 || MathF.Abs(s.Y - plan.Maze.Bays[p.Bay].Y) > 4) continue;
                    if (who < 0) who = seat;
                    near[count++] = new Walker(s.Position, crew.Intent(seat).Action == Verb.Call);
                }
                if (live.Resting(p, count)) continue;
                cues.Clear();
                Contracts.Puzzles.Step(p, live, (int)(run.Ticks % 1000000), near.Slice(0, count), cues);
                Answer(i, who);
            }
        }

        void WorkPuzzle(int spot, int seat)
        {
            Spot s = plan.Spots[spot];
            cues.Clear();
            var puzzle = plan.Puzzles[s.Link];
            Contracts.Puzzles.Use(puzzle, run.Puzzles[s.Link], s.Arg, cues);
            if (puzzle.Kind == PuzzleKind.Heads && cues.Count != 0)
                Tell(VoyageEventKind.Clicked, s.At, s.Y + Puzzles.Grip, seat);
            Answer(s.Link, seat);
        }

        void Answer(int index, int seat)
        {
            var p = plan.Puzzles[index];
            foreach (var cue in cues)
            {
                Point at = p.At;
                float y = plan.Maze.Bays[p.Bay].Y;
                if (cue.Part >= 0 && p.First >= 0) { Spot s = plan.Spots[p.First + cue.Part]; at = s.At; y = s.Y; }
                switch (cue.Sound)
                {
                    case PuzzleSound.Move: Tell(VoyageEventKind.Moving, at, y + .8f, seat); break;
                    case PuzzleSound.Click:
                        Tell(VoyageEventKind.Clicked, at, y + (p.Kind == PuzzleKind.Lamps ? Puzzles.Wick(0) : .8f), seat);
                        break;
                    case PuzzleSound.Tone: Tell(VoyageEventKind.Chimed, at, y + 1, seat, cue.Tone); break;
                    case PuzzleSound.Fire:
                        float surface = Puzzles.Fuel(p, run.Puzzles[index], cue.Part);
                        Tell(VoyageEventKind.Burst, at, y + Puzzles.Wick(surface), seat, 1, Puzzles.Kindling);
                        break;
                    case PuzzleSound.Water: Tell(VoyageEventKind.Splash, at, y + .5f, seat, value: 3); break;
                    case PuzzleSound.Wrong:
                        // Costs a visitor, never the puzzle.
                        Tell(VoyageEventKind.Broke, at, y + .8f, seat);
                        if (seat >= 0) Draw(p.At, p.Hard ? 32 : 24, seat);
                        break;
                    default: Pay(index, seat, y); break;
                }
            }
        }

        void Pay(int index, int seat, float y)
        {
            var p = plan.Puzzles[index];
            if (p.Gift == PuzzleGift.Gate)
            {
                // The local pull starts at the socket. Clue can name a
                // second telling elsewhere, which has no moving stone.
                for (int i = 0; i < plan.Spots.Count; i++)
                {
                    var s = plan.Spots[i];
                    if (s.Kind != SpotKind.Riddle || s.Link != index || s.Arg != 0) continue;
                    Tell(VoyageEventKind.Moving, s.At, s.Y + .36f, seat);
                    break;
                }
            }
            else Tell(VoyageEventKind.Unsealed, p.At, y + 1, seat);
            if (p.Ladder >= 0)
            {
                run.Spots[p.Ladder] |= RunState.Opened;
                run.Spots[p.Ladder + 1] |= RunState.Opened;
            }
            for (int i = 0; i < plan.Bars.Count; i++)
                if (plan.Bars[i].Puzzle == index) Tell(VoyageEventKind.Moving, plan.Bars[i].Wall.At, plan.Bars[i].Wall.Y + 1, seat);
        }

        // A fire somebody lit by solving for it is as good as any other, and
        // keeps burning when the maze puts the others out.
        bool Burning(int spot)
        {
            Spot s = plan.Spots[spot];
            return s.Kind == SpotKind.Hearth ? run.Burning(spot) : s.Kind == SpotKind.Brazier && run.Puzzles[s.Link].Solved;
        }

        // Bars stop a body. They hide nobody, and a stone goes between them.
        bool Barring(Point a, Point b)
        {
            for (int i = 0; i < plan.Bars.Count; i++)
                if (run.Barred(i) && Crossed(plan.Bars[i].Wall, a, b)) return true;
            return false;
        }

        int AtBars(in Sailor p)
        {
            for (int i = 0; i < plan.Bars.Count; i++)
            {
                var wall = plan.Bars[i].Wall;
                Point d = p.Position - wall.At;
                if (MathF.Abs(d.Dot(wall.Normal)) < 1.9f && MathF.Abs(d.Dot(wall.Normal.Right)) < Fall.Half && MathF.Abs(p.Y - wall.Y) < 2.5f && run.Barred(i)) return i;
            }
            return -1;
        }

        static bool Crossed(in Fall fall, Point a, Point b)
        {
            float x = (a - fall.At).Dot(fall.Normal), y = (b - fall.At).Dot(fall.Normal);
            // Whoever leans against it can still walk off, or along it.
            if (x * y > 0 && (MathF.Abs(y) >= MathF.Abs(x) || MathF.Abs(y) > Fall.Thick + .3f)) return false;
            Point p = a + (b - a) * (x == y ? 0 : Rules.Clamp(x / (x - y), 0, 1));
            return MathF.Abs((p - fall.At).Dot(fall.Normal.Right)) < Fall.Half;
        }

        static Point Halt(in Fall fall, Body body, float girth, Point velocity)
        {
            Point d = body.Position - fall.At;
            float gap = d.Dot(fall.Normal), side = d.Dot(fall.Normal.Right);
            if (MathF.Abs(side) > Fall.Half + girth || MathF.Abs(gap) > 3 || MathF.Abs(body.Y - fall.Y) > 3) return velocity;
            float closing = -velocity.Dot(fall.Normal) * MathF.Sign(gap), room = MathF.Abs(gap) - Fall.Thick - girth;
            if (closing * Rules.Seconds <= room || closing <= 0) return velocity;
            return velocity + fall.Normal * (MathF.Sign(gap) * (closing - MathF.Max(0, room) * Rules.Hz));
        }
    }
}
