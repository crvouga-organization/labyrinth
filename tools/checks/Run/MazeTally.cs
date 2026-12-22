using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Labyrinth.Contracts;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // What a court of each area gives somebody to do, counted over many
        // islands. An area that is empty, flat or full of one thing shows here
        // before anybody has to walk it.
        sealed class Tally
        {
            internal int Courts, Bare, Foes, Harms, Finds, People, Puzzles, Reads, Height, Choice, Blind;
            internal float Shapes, Boxes;
            internal readonly SortedDictionary<string, int> Kinds = new SortedDictionary<string, int>(StringComparer.Ordinal);
        }

        static void Count(IIsland island, SortedDictionary<AreaKind, Tally> all, bool log)
        {
            var plan = RunPlan.For(island, 0);
            for (int i = 0; i < plan.Maze.Bays.Count; i++)
            {
                var kind = plan.AreaOf(i);
                if (kind == AreaKind.None || plan.Maze.Bays[i].Depth < 0) continue;
                if (!all.TryGetValue(kind, out var t)) all.Add(kind, t = new Tally());
                void Add(string what) => t.Kinds[what] = t.Kinds.GetValueOrDefault(what) + 1;
                var spots = plan.Spots.Where(s => plan.Maze.Find(s.At) == i).ToList();
                var boxes = plan.Built.All.Where(b => b.Bay == i).ToList();
                var dens = plan.Lairs.Where(l => l.Bay == i).ToList();
                var harms = plan.Hazards.Where(h => h.Bay == i).ToList();
                int spikes = plan.Spikes.Count(k => plan.Maze.Find(k.At) == i);
                bool foe = dens.Count > 0, harm = harms.Count > 0 || spikes > 0 || boxes.Any(b => b.Kind == BuiltKind.Trap), find = spots.Any(s => s.Holds), person = spots.Any(s => s.Kind == SpotKind.Person),
                    puzzle = plan.Puzzles.Any(p => p.Bay == i), read = spots.Any(s => s.Kind is SpotKind.Tablet or SpotKind.Mural or SpotKind.Lore or SpotKind.Riddle),
                    height = spots.Any(s => s.Kind is SpotKind.Ladder or SpotKind.Swing) || boxes.Any(b => b.Kind == BuiltKind.Stairs);
                int ways = Enumerable.Range(0, 4).Count(d => (plan.Maze.Bays[i].Links & 1 << d) != 0);
                t.Courts++;
                if (foe) t.Foes++;
                if (harm) t.Harms++;
                if (find) t.Finds++;
                if (person) t.People++;
                if (puzzle) t.Puzzles++;
                if (read) t.Reads++;
                if (height) t.Height++;
                if (ways > 2) t.Choice++;
                if (ways < 2) t.Blind++;
                if (!foe && !harm && !find && !person && !puzzle && !read && !height)
                {
                    t.Bare++;
                    if (log) Console.WriteLine($"bare {kind} seed {island.Seed} at {plan.Maze.Bays[i].At}: {string.Join(", ", boxes.GroupBy(b => b.Kind).Select(g => $"{g.Count()} {g.Key}"))}");
                }
                t.Boxes += boxes.Count; t.Shapes += boxes.Select(b => b.Kind).Distinct().Count();
                foreach (var den in dens) Add("foe " + den.Kind);
                foreach (var h in harms) Add("harm " + h.Kind);
                for (int k = 0; k < spikes; k++) Add("harm Spikes");
                foreach (var b in boxes) Add("box " + b.Kind);
            }
        }

        static string Show(SortedDictionary<AreaKind, Tally> all)
        {
            var text = new StringBuilder("| Area | courts | nothing to do | foe | hazard | find | person | puzzle | reading | way up | 3+ ways | dead end | boxes | kinds of box |\n" +
                                         "| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |\n");
            foreach (var (kind, t) in all)
            {
                string Share(int n) => $"{100f * n / t.Courts:F0}%";
                text.Append($"| {kind} | {t.Courts} | {Share(t.Bare)} | {Share(t.Foes)} | {Share(t.Harms)} | {Share(t.Finds)} | {Share(t.People)} | {Share(t.Puzzles)} | {Share(t.Reads)} | {Share(t.Height)} | " +
                            $"{Share(t.Choice)} | {Share(t.Blind)} | {t.Boxes / t.Courts:F1} | {t.Shapes / t.Courts:F1} |\n");
            }
            foreach (var (kind, t) in all) text.Append($"{kind}: {string.Join(", ", t.Kinds.OrderByDescending(k => k.Value).ThenBy(k => k.Key, StringComparer.Ordinal).Select(k => $"{k.Key} {(float)k.Value / t.Courts:F2}"))}\n");
            return text.ToString();
        }
    }
}
