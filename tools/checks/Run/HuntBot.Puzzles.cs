using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Labyrinth.Contracts;
using Labyrinth.Player;
using Labyrinth.Simulation;

namespace Labyrinth.Checks.Run
{
    // Solving. It reads the slabs, looks at what is painted, built or lit,
    // and listens. It never asks a puzzle for its answer.
    internal sealed partial class HuntBot
    {
        readonly List<int> chimes = new List<int>(); // every tone heard, in order
        internal readonly Dictionary<PuzzleKind, int> Solved = new Dictionary<PuzzleKind, int>(); // ticks each one took
        internal readonly Dictionary<PuzzleKind, int> Slips = new Dictionary<PuzzleKind, int>(); // wrong tries by somebody who has read the slab
        internal int Wrongs; // times something broke while solving
        internal bool Carried; // a fixture that is set down in the courts, instead of walking to them
        internal Action<int> Pause; // for a check that wants to interfere half way

        PuzzleLive Live(int i) => Run.Puzzles[i];

        internal bool Solve(int index)
        {
            var p = plan.Puzzles[index];
            int start = report.Ticks, broken = Wrongs;
            for (int attempt = 0; attempt < 5 && !Live(index).Solved; attempt++)
            {
                try
                {
                    string slab = Hear(Slab(index, 0));
                    if (slab == null) { Say($"cannot read the slab for {p.Kind}"); continue; }
                    string tale = RunPlan.Remote(p.Kind) ? Hear(Slab(index, 1)) : null;
                    if (RunPlan.Remote(p.Kind) && tale == null) { Say($"cannot find what tells of {p.Kind}"); continue; }
                    if (Carried) Carry(Slab(index, 0));
                    switch (p.Kind)
                    {
                        case PuzzleKind.Lamps: Lamps(index, p); break;
                        case PuzzleKind.Scales: Weigh(index, p, slab); break;
                        case PuzzleKind.Basin: Fill(index, p); break;
                        case PuzzleKind.Path: Cross(index, p); break;
                        case PuzzleKind.Shadow: Shade(index, p); break;
                        case PuzzleKind.Kings: Crowns(index, p); break;
                        case PuzzleKind.Model: Trace(index, p); break;
                        case PuzzleKind.Drum: Dance(index, p); break;
                        case PuzzleKind.Mirrors: Reflect(index, p); break;
                        case PuzzleKind.Channels: Irrigate(index, p); break;
                        case PuzzleKind.Organ: Play(index, p); break;
                        case PuzzleKind.Stars: Kindle(index, p, tale); break;
                        case PuzzleKind.Clock: Chronicle(index, p, tale); break;
                        case PuzzleKind.Heads: Judge(index, p, slab); break;
                        case PuzzleKind.Echo: Knock(index, p, tale); break;
                        case PuzzleKind.Watchers: Sneak(index, p); break;
                    }
                    Wait(4);
                }
                catch (Blocked e) { Say($"{p.Kind}: {e.Message}"); }
            }
            if (Live(index).Solved)
            {
                Solved[p.Kind] = report.Ticks - start;
                Slips[p.Kind] = Wrongs - broken;
                Say($"solved {p.Kind} for {p.Gift} in {(report.Ticks - start) / Rules.Hz} s");
            }
            else Say($"could not solve {p.Kind}");
            return Live(index).Solved;
        }

        // The puzzle that bars the way on has to be solved, whoever plays.
        void Unbar(Ring ring)
        {
            for (int i = 0; i < plan.Puzzles.Count; i++)
                if (plan.Puzzles[i].Ring == ring && plan.Puzzles[i].Gift == PuzzleGift.Gate)
                {
                    if (!Solve(i)) throw new Blocked($"the {ring} bars, {plan.Puzzles[i].Kind}");
                    Until(() => !Enumerable.Range(0, plan.Bars.Count).Any(b => plan.Bars[b].Puzzle == i && Run.Barred(b)), 5 * Rules.Hz, "bars");
                }
        }

        int Bars()
        {
            int up = 0;
            for (int i = 0; i < plan.Bars.Count; i++) if (Run.Barred(i)) up |= 1 << i;
            return up;
        }

        // The nearest slab about this puzzle that can be walked to.
        int Slab(int index, int arg)
        {
            int best = -1;
            for (int i = 0; i < plan.Spots.Count; i++)
            {
                Spot s = plan.Spots[i];
                if (s.Kind != SpotKind.Riddle || s.Link != index || s.Arg != arg) continue;
                if (best < 0 || s.At.Distance(Here) < plan.Spots[best].At.Distance(Here)) best = i;
            }
            return best;
        }

        // Only a check may do this. It borrows the rope between two courts.
        internal void Carry(int spot)
        {
            if (plan.Spots[spot].At.Distance(Here) < 3) return;
            Vital v = Run.Crew[0];
            v.Speaker = -1;
            v.Page = Talk.None;
            v.ClimbTo = (short)spot;
            v.Climb = 1;
            Tick();
            Tick();
        }

        string Hear(int spot)
        {
            if (spot < 0) return null;
            if (Carried) Carry(spot);
            for (int n = 0; n < 3; n++)
            {
                if (!Approach(spot, 1f) || Me.Hint != RunHint.Read) continue;
                Tick(verb: Verb.Use);
                for (int i = 0; i < 40 && Me.Speaker == spot; i++) if (!Defend()) Tick();
                if (Me.Speaker != spot) continue;
                string text = PuzzleWords.Speech(plan, plan.Spots[spot]);
                Tick(verb: Verb.Use);
                return text;
            }
            return null;
        }

        void Touch(int index, int part)
        {
            int spot = plan.Puzzles[index].First + part;
            for (int n = 0; n < 3; n++)
            {
                if (Me.HintArg != spot && !Approach(spot, .6f)) continue;
                for (int i = 0; i < 40 && Me.Hint != RunHint.Work && Me.HintArg == spot && !Live(index).Solved; i++) if (!Defend()) Tick();
                if (Live(index).Solved) return;
                if (Me.Hint != RunHint.Work || Me.HintArg != spot) { Wait(6); continue; }
                Tick(verb: Verb.Use);
                Tick();
                return;
            }
            throw new Blocked($"cannot work part {part}, offered {Me.Hint} {Me.HintArg} for {spot} from {Here}");
        }

        // Straight there, whatever the ground is painted with.
        bool Stride(Point to, float near = .12f, float pace = 1, Point? look = null)
        {
            float best = float.MaxValue;
            for (int i = 0, stall = 0; i < 12 * Rules.Hz && stall < 30; i++)
            {
                Point d = to - Here;
                if (d.Length <= near) return true;
                if (Defend()) return false;
                if (d.Length < best - .02f) { best = d.Length; stall = 0; } else stall++;
                Tick(d.Unit * MathF.Min(d.Length < .8f ? 1 : pace, MathF.Max(.15f, d.Length * 5)), look ?? d);
            }
            return false;
        }

        static readonly string[] Numbers = { "no", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten", "eleven", "twelve" };
        static readonly string[] Strokes = { "twelfth", "first", "second", "third", "fourth", "fifth", "sixth", "seventh", "eighth", "ninth", "tenth", "eleventh" };
        static readonly string[] Moons = { "dark", "young", "half", "full" };
        static readonly string[] Named = { "crown", "beard", "veil" };

        static string After(string text, string mark)
        {
            int at = text.IndexOf(mark, StringComparison.Ordinal);
            if (at < 0) throw new Blocked($"nothing about '{mark}' in '{text}'");
            return text.Substring(at + mark.Length).TrimStart().Split(' ', '.', ',', '\n')[0];
        }

        static int Count(string word)
        {
            int n = Array.IndexOf(Numbers, word.ToLowerInvariant());
            return n >= 0 ? n : int.Parse(word);
        }

        // ------------------------------------------------------- one of each

        void Lamps(int index, Puzzle p)
        {
            // The one with the most oil first, so that it is still alight at the end.
            foreach (int part in Enumerable.Range(0, 4).OrderBy(i => p.Fact(i))) { Touch(index, part); Pause?.Invoke(index); }
        }

        void Weigh(int index, Puzzle p, string slab)
        {
            int king = Count(After(slab, "weighs")), want = 0;
            for (int set = 1; set < 1 << Puzzles.ScaleStones; set++)
                if (Enumerable.Range(0, Puzzles.ScaleStones).Where(i => (set & 1 << i) != 0).Sum(i => p.Fact(i)) == king) want = set;
            for (int pass = 0; pass < 2; pass++)
                for (int i = 0; i < Puzzles.ScaleStones; i++)
                {
                    bool laid = (Live(index).Mask & 1 << i) != 0, wanted = (want & 1 << i) != 0;
                    if (laid != wanted && laid == (pass == 0)) { Touch(index, i); Pause?.Invoke(index); }
                }
        }

        void Fill(int index, Puzzle p)
        {
            for (int n = 0; n < 16 && !Live(index).Solved; n++)
            {
                int valve = Search(Live(index).Cells[0], at => at == Puzzles.Notch(p), Puzzles.Valves, (at, v) =>
                {
                    int to = at + Puzzles.Pour(p, v);
                    return to > Puzzles.BasinDepth ? -1 : Math.Max(0, to);
                }, Puzzles.BasinDepth + 1);
                Touch(index, valve);
                Wait(15);
                Pause?.Invoke(index);
            }
        }

        // Which move to make first. States are small numbers, and -1 is not allowed.
        static int Search(int from, Func<int, bool> goal, int moves, Func<int, int, int> next, int states)
        {
            var first = new int[states];
            Array.Fill(first, -1);
            var queue = new Queue<int>();
            queue.Enqueue(from);
            first[from] = 99;
            while (queue.Count > 0)
            {
                int at = queue.Dequeue();
                if (goal(at)) return first[at];
                for (int m = 0; m < moves; m++)
                {
                    int to = next(at, m);
                    if (to < 0 || first[to] >= 0) continue;
                    first[to] = first[at] == 99 ? m : first[at];
                    queue.Enqueue(to);
                }
            }
            throw new Blocked("no way to work it out");
        }

        void Cross(int index, Puzzle p)
        {
            Touch(index, 0);
            var order = new List<int>();
            while (Live(index).Mood == 1)
            {
                for (int tile = 0; tile < 16; tile++) if (Puzzles.Lit(p, Live(index), tile) && (order.Count == 0 || order[order.Count - 1] != tile)) order.Add(tile);
                if (!Defend()) Tick();
            }
            if (order.Count == 0) return;
            Pause?.Invoke(index);
            Point first = Puzzles.PathTile(order[0]);
            Go(p.Place(first.X, 3.2f), .2f);
            foreach (int tile in order)
            {
                Point at = Puzzles.PathTile(tile);
                if (!Stride(p.Place(at.X, at.Z)) || Live(index).Mood == 3) break;
            }
            // Off the stones again, so that they can rise.
            if (!Live(index).Solved) Go(p.Place(0, 3.6f), .4f);
        }

        void Shade(int index, Puzzle p)
        {
            for (int part = 0; part < p.Facts; part++)
                for (int n = 0; n < Puzzles.Turns && Live(index).Cells[part] != p.Fact(part); n++) { Touch(index, part); Pause?.Invoke(index); }
        }

        void Crowns(int index, Puzzle p)
        {
            for (int n = 0; n < 24 && !Live(index).Solved; n++)
            {
                var cells = Live(index).Cells;
                int king = Search(cells[0] | cells[1] << 2 | cells[2] << 4 | cells[3] << 6, at => at == 0, 4, (at, i) =>
                {
                    int One(int s, int k) { int face = (s >> 2 * k & 3) + 1 & 3; return s & ~(3 << 2 * k) | face << 2 * k; }
                    return One(One(at, i), p.Fact(i));
                }, 256);
                Touch(index, king);
                Pause?.Invoke(index);
            }
        }

        void Trace(int index, Puzzle p)
        {
            // The walls of the maze are the walls of the floor.
            var back = Enumerable.Repeat(-1, 25).ToArray();
            var queue = new Queue<int>();
            queue.Enqueue(Puzzles.ModelGoal(p));
            back[Puzzles.ModelGoal(p)] = Puzzles.ModelGoal(p);
            while (queue.Count > 0)
            {
                int at = queue.Dequeue();
                int bay = plan.Maze.Find(p.At + new Point(at % 5 - 2, at / 5 - 2) * Maze.Pitch);
                for (int way = 0; way < 4; way++)
                {
                    int to = Puzzles.ModelBeside(at, way);
                    if (to < 0 || back[to] >= 0 || !plan.Maze.Open(bay, way)) continue;
                    back[to] = at;
                    queue.Enqueue(to);
                }
            }
            // Walk off first if somebody left it half done.
            for (int i = 0; i < 3 && Live(index).Mood != 0; i++) { Go(p.At + Away(p), .3f); Wait(4); if (Live(index).Mood == 1) Stride(p.At + Puzzles.ModelTile(0)); }
            if (!Stride(p.At) || Live(index).Mood != 1) { Go(p.At + Away(p), .3f); return; }
            for (int at = Puzzles.ModelHere; at != Puzzles.ModelGoal(p) && Live(index).Mood == 1;)
            {
                at = back[at];
                if (!Stride(p.At + Puzzles.ModelTile(at))) break;
                Pause?.Invoke(index);
            }
            if (!Live(index).Solved) Go(p.At + Away(p), .3f);
        }

        static Point Away(Puzzle p) => p.Ahead * 3.7f;

        void Dance(int index, Puzzle p)
        {
            Touch(index, 0);
            for (int i = 0; i < 60 * Rules.Hz && Live(index).Mood == 1 && !Live(index).Solved; i++)
            {
                int lit = Enumerable.Range(0, Puzzles.Pads).FirstOrDefault(k => Puzzles.Lit(p, Live(index), k), -1);
                Point pad = Puzzles.Pad(Math.Max(0, lit)), d = p.Place(pad.X, pad.Z) - Here;
                // Round the drum, not through it.
                Point drum = p.Place(0, -.3f) - Here;
                if (drum.Length < 1.2f && drum.Unit.Dot(d.Unit) > .3f) d = drum.Unit.Right * (drum.Unit.Right.Dot(d) > 0 ? 1 : -1);
                if (Defend()) continue;
                Tick(d.Length < .2f ? default : d.Unit * (d.Length > 1 ? Walking.Sprint : 1), d);
            }
        }

        void Reflect(int index, Puzzle p)
        {
            int count = p.Parts, states = 1 << 2 * count;
            byte[] Turns(int s) => Enumerable.Range(0, count).Select(i => (byte)(s >> 2 * i & 3)).ToArray();
            for (int n = 0; n < 20 && !Live(index).Solved; n++)
            {
                var cells = Live(index).Cells;
                int from = 0;
                for (int i = 0; i < count; i++) from |= cells[i] << 2 * i;
                int Way(bool careful) => Search(from, at => Puzzles.Beam(p, Turns(at)) == p.Fact(1), count, (at, i) =>
                {
                    int to = at & ~(3 << 2 * i) | ((at >> 2 * i & 3) + 1 & 3) << 2 * i;
                    return careful && Puzzles.Beam(p, Turns(to)) == p.Fact(2) ? -1 : to;
                }, states);
                // Whoever has turned them at random may have to wake the black eye once.
                int mirror;
                try { mirror = Way(true); }
                catch (Blocked) { mirror = Way(false); }
                Touch(index, mirror);
                Pause?.Invoke(index);
            }
        }

        void Irrigate(int index, Puzzle p)
        {
            byte[] now = Live(index).Cells.ToArray(), best = null;
            int least = int.MaxValue;
            var turns = new byte[9];
            for (int s = 0; s < 1 << 18; s++)
            {
                int cost = 0;
                for (int i = 0; i < 9; i++) { turns[i] = (byte)(s >> 2 * i & 3); cost += turns[i] - now[i] & 3; }
                if (cost >= least || Puzzles.Flow(p, turns, out _) != p.Fact(1)) continue;
                least = cost;
                best = (byte[])turns.Clone();
            }
            if (best == null) throw new Blocked("the water cannot get across");
            for (int i = 0; i < 9; i++)
                for (int n = 0; n < 4 && Live(index).Cells[i] != best[i] && !Live(index).Solved; n++) { Touch(index, i); Pause?.Invoke(index); }
        }

        void Play(int index, Puzzle p)
        {
            chimes.Clear();
            Touch(index, Puzzles.Fork);
            for (int i = 0; i < 10 && Live(index).Mood == 0; i++) Tick();
            while (Live(index).Mood == 1) if (!Defend()) Tick();
            var song = chimes.Take(Puzzles.Pipes).Select(Puzzles.Note).ToArray();
            if (song.Length < Puzzles.Pipes) return;
            for (int i = 0; i < Puzzles.Pipes; i++)
                for (int n = 0; n < Puzzles.Notes && Live(index).Cells[i] != song[i]; n++) { Touch(index, i); Pause?.Invoke(index); }
            Touch(index, Puzzles.Bellows);
            for (int i = 0; i < 5 * Rules.Hz && (Live(index).Mood != 0 || i < 4) && !Live(index).Solved; i++) if (!Defend()) Tick();
        }

        void Kindle(int index, Puzzle p, string tale)
        {
            var rows = tale.Split('\n').Reverse().Take(3).Reverse().ToArray();
            for (int row = 0; row < 3; row++)
            {
                var marks = rows[row].Split(' ', StringSplitOptions.RemoveEmptyEntries);
                for (int column = 0; column < 3; column++)
                {
                    int star = row * 3 + 2 - column; // the left of whoever comes in
                    if (marks[column] == "O" && !Puzzles.Lit(p, Live(index), star) && !Live(index).Solved) { Touch(index, star); Pause?.Invoke(index); }
                }
            }
        }

        void Chronicle(int index, Puzzle p, string tale)
        {
            int bell = Array.IndexOf(Strokes, After(tale, "wall at the")), moon = Array.IndexOf(Moons, After(tale, "under a"));
            for (int n = 0; n < 12 && Live(index).Cells[0] != bell; n++) { Touch(index, 0); Pause?.Invoke(index); }
            for (int n = 0; n < 4 && Live(index).Cells[1] != moon; n++) Touch(index, 1);
            Touch(index, 2);
        }

        void Judge(int index, Puzzle p, string slab)
        {
            int honest = After(slab, "Ask the heads which.") == "One" ? 1 : 2;
            var says = new string[3];
            for (int i = 0; i < 3; i++) says[i] = Hear(Slab(index, 2 + i)) ?? throw new Blocked("a head said nothing");
            int About(string text, int head) => text.Contains(" me") ? head : Array.FindIndex(Named, n => text.Contains(n));
            int way = -1;
            for (int under = 0; under < 3; under++)
                for (int truth = 0; truth < 8; truth++)
                {
                    if (System.Numerics.BitOperations.PopCount((uint)truth) != honest) continue;
                    bool fits = true;
                    for (int i = 0; i < 3 && fits; i++)
                    {
                        int about = About(says[i], i);
                        bool so = says[i].Contains("Never listen") ? (truth >> about & 1) == 0 : says[i].Contains("does not lie under") ? about != under : about == under;
                        fits = so == ((truth >> i & 1) != 0);
                    }
                    if (fits) way = under;
                }
            if (way < 0) throw new Blocked("the heads make no sense: " + string.Join(" ", says));
            Touch(index, way);
        }

        void Knock(int index, Puzzle p, string tale)
        {
            int masons = Count(After(tale, "Here lie"));
            for (int i = 0; i < 100 && Live(index).Step > 0; i++) if (!Defend()) Tick();
            for (int i = 0; i < masons; i++)
            {
                // Some knock and some shout. It makes no difference to the ear.
                Touch(index, 0);
                Pause?.Invoke(index);
                for (int k = 0; k < 6; k++) Tick();
            }
            for (int i = 0; i < 4 * Rules.Hz && Live(index).Step > 0; i++) Tick();
        }

        // Watch them turn for a round, then go when all three will be looking away.
        void Sneak(int index, Puzzle p)
        {
            Go(p.Place(0, 3.55f), .15f);
            Wait(12);
            const float pace = 3.9f; // a walk
            for (int i = 0; i < 2 * Puzzles.GazePeriod(p); i++)
            {
                bool seen = Live(index).Timer > 0;
                for (int t = 0; !seen; t += 2)
                {
                    float z = 3.55f - pace * Math.Max(0, t - 2) * Rules.Seconds;
                    if (z < Puzzles.Lee) break;
                    seen = Puzzles.Watched(p, new Point(0, z), Run.Ticks % 1000000 + t, .2f);
                }
                if (!seen) break;
                if (!Defend()) Tick();
            }
            Stride(p.Place(0, -2.65f), .15f, 1, -p.Ahead);
            Touch(index, 0);
        }
    }
}
