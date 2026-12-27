using System;
using System.IO;
using System.Linq;
using System.Threading;
using Labyrinth.Checks.Run;
using Labyrinth.Contracts;
using Labyrinth.Rendering;
using Labyrinth.World;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // What lives where, seed by seed, without playing any of it.
        static void FoeChecks(string[] args)
        {
            ulong first = 0;
            int count = 8;
            string charts = null, watch = null;
            bool trials = false, reigns = false, reel = false, hunter = false;
            for (int i = 1; i < args.Length; i++)
                switch (args[i])
                {
                    case "--seed": first = Rules.ParseSeed(args[++i]); break;
                    case "--count": count = int.Parse(args[++i]); break;
                    case "--charts": charts = args[++i]; break;
                    case "--trials": trials = true; break;
                    case "--hunter": hunter = true; break;
                    case "--bosses": reigns = true; break;
                    case "--baked" when i + 3 == args.Length: CheckBakedFoes(args[i + 1], args[i + 2]); return;
                    case "--bodies": CheckBodies(); return;
                    case "--reel": reel = true; break;
                    case "--watch": watch = args[++i]; break;
                    default: throw new ArgumentException("Use foes [--seed ID] [--count N] [--charts DIRECTORY] [--trials] [--bosses] [--hunter] [--bodies] [--baked STREAMING_ASSETS INDEX_SHA256] [--reel] [--watch KIND]");
                }
            Chart Load(ulong seed)
            {
                string saved = charts == null ? null : Path.Combine(charts, seed + ".chart");
                return saved != null && File.Exists(saved) ? Surveyor.Read(File.ReadAllBytes(saved), seed) : Surveyor.Create(seed, null, CancellationToken.None);
            }
            // The trials alone, or one kind tick by tick against somebody who stands still.
            if (trials) { CheckBlows(Load(7)); return; }
            if (hunter) { using var test = new HuntTrials(Load(first)); CheckHunter(test); return; }
            if (reigns) { using var court = new HuntTrials(Load(7)); CheckBosses(court); CheckHunter(court); return; }
            if (watch != null) { using var stage = new HuntTrials(Load(7)); stage.Watch(Enum.Parse<FoeKind>(watch, true)); return; }
            if (reel)
            {
                // Each kind walks up to somebody in the sixth court and strikes, as it does in play.
                using var stage = new HuntTrials(Load(7));
                var (sailor, from) = stage.Court(6);
                string through = "";
                foreach (var kind in Enum.GetValues<FoeKind>().Where(k => k < FoeKind.Count && FoesForms.Has(k)))
                {
                    var moments = stage.Reel(kind, sailor, from, 14 * Rules.Hz);
                    int cue = HuntTrials.Cue(moments, 60);
                    Console.WriteLine(cue < 0 ? $"{kind,-12} never strikes" : HuntTrials.Judge(kind, moments, cue, 150));
                    // Nobody who leaps may end up inside the person they leapt at.
                    float near = HuntTrials.Nearest(moments), least = Foes.Card(kind).Radius + .2f;
                    var (share, when, back) = HuntTrials.Within(kind, moments);
                    if (cue >= 0) Console.WriteLine($"{"",-12} {share:P1} of its body inside them at worst, in {when}; {back:F1} m further back would do; {moments.Count(m => m.Struck)} blows landed");
                    if (!Foes.Boss(kind) && Foes.Card(kind).Lunge > 0 && cue >= 0 && !moments.Any(m => m.Struck)) through += $"{kind} never hits somebody who stands still; ";
                    if (Foes.Card(kind).Lunge > 0 && share > .06f) through += $"{share:P0} of {kind} is inside them in {when}; ";
                    if (Foes.Card(kind).Lunge > 0 && near < least) through += $"{kind} comes within {near:F2} m, and its own half is {least:F2}; ";
                }
                if (through != "") throw new System.IO.InvalidDataException(through);
                return;
            }
            var bosses = new int[(int)FoeKind.Count + 1];
            var lessers = new int[(int)FoeKind.Count + 1];
            for (int n = 0; n < count; n++)
            {
                ulong seed = unchecked(first + (ulong)n);
                var chart = Load(seed);
                foreach (var island in new[] { chart.First, chart.Second })
                {
                    if (island == chart.Second && count > 1) break;
                    var plan = RunPlan.For(island);
                    bosses[(int)plan.Boss]++;
                    lessers[(int)plan.Lesser]++;
                    string Kinds(Func<FoeDen, bool> of) => string.Join(", ", plan.Lairs.Where(of).GroupBy(l => l.Kind)
                        .OrderBy(g => g.Key).Select(g => g.Count() > 1 ? $"{g.Count()} {g.Key}" : g.Key.ToString()));
                    Ring Lies(FoeDen l) => l.Bay < 0 ? Ring.None : plan.Maze.Bays[l.Bay].Ring;
                    Console.WriteLine($"seed {island.Seed} {plan.Theme}: way {plan.Way.Count} courts, {plan.Lairs.Count(l => !l.Woken)} lie in wait and {plan.Lairs.Count(l => l.Woken)} rise, {plan.Boss} at the heart and {plan.Lesser} in the stone ring");
                    foreach (var ring in new[] { Ring.None, Ring.Hedge, Ring.Stone, Ring.Heart })
                    {
                        string asleep = Kinds(l => Lies(l) == ring && !l.Woken), risen = Kinds(l => Lies(l) == ring && l.Woken);
                        if (asleep.Length + risen.Length > 0) Console.WriteLine($"    {(ring == Ring.None ? "Island" : ring.ToString()),-7} {asleep}; later {risen}");
                    }
                    Console.WriteLine("    on the way " + string.Join(" | ", plan.Way.Select((bay, k) => (k, at: string.Join("+", plan.Lairs.Where(l => l.Bay == bay && !l.Woken && l.Threat == 1).Select(l => l.Kind).Distinct())))
                        .Where(b => b.at.Length > 0).Select(b => $"{b.k} {b.at}")));
                }
            }
            string Tally(int[] of) => string.Join(", ", Enumerable.Range(0, of.Length).Where(k => of[k] > 0).Select(k => $"{(FoeKind)k} {of[k]}"));
            Console.WriteLine($"at the heart {Tally(bosses)}; in the stone ring {Tally(lessers)}");
        }
    }
}
