using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using Labyrinth.Contracts;
using Labyrinth.World;

namespace Labyrinth.Budget
{
    internal record Cost(string phase, double ms, long allocatedBytes, int slot = 0, int calls = 1,
                         int? scale = null);

    internal readonly struct Stamp
    {
        internal readonly long Ticks;
        readonly long bytes;
        Stamp(long ticks, long bytes) { Ticks = ticks; this.bytes = bytes; }
        internal static Stamp Now() => new Stamp(Stopwatch.GetTimestamp(), GC.GetAllocatedBytesForCurrentThread());
        internal Cost Until(Stamp end, string phase, int slot = 0, int? scale = null) =>
            new Cost(phase, (end.Ticks - Ticks) * 1000d / Stopwatch.Frequency, end.bytes - bytes, slot, scale: scale);
    }

    // Inside creation only save raw marks. Parsing messages, hashing, audits
    // and all output must happen after the last timestamp.
    internal sealed class Trace
    {
        readonly List<(Stamp at, int slot, string phase)> marks = new List<(Stamp, int, string)>(64);
        internal int Slot;
        internal void Mark(string message) => marks.Add((Stamp.Now(), Slot, message));
        internal bool OverBudget => marks[^1].at.Ticks - marks[0].at.Ticks > 20L * Stopwatch.Frequency;
        internal Cost Total => marks[0].at.Until(marks[^1].at, "pair");

        internal Cost[] Phases()
        {
            var intervals = new List<Cost>();
            int[] scales = { -1, -1, -1 };
            for (int i = 0; i + 1 < marks.Count; i++)
            {
                var (start, slot, name) = marks[i];
                int split = name.IndexOf(" · ", StringComparison.Ordinal);
                if (split > 0 && name.StartsWith("Island ", StringComparison.Ordinal))
                {
                    slot = name[7] - '0';
                    name = name.Substring(split + 3);
                }
                // A scale can fail before the first inlet. Do not infer its
                // cost from the number of detailed fits in the diagnostics.
                if (slot != 0 && name is "Surveying the basement" or "Resurveying the same faults at a wider scale")
                    scales[slot]++;
                intervals.Add(start.Until(marks[i + 1].at, name, slot, scales[slot] < 0 ? null : scales[slot]));
            }
            return intervals.GroupBy(c => (c.slot, c.phase, c.scale)).Select(group =>
                new Cost(group.Key.phase, group.Sum(c => c.ms), group.Sum(c => c.allocatedBytes),
                         group.Key.slot, group.Count(), group.Key.scale)).ToArray();
        }
    }

    internal sealed class Program
    {
        const string Usage = "Budget [--archive | --release | --grid] [--seed U64] [--count 20] [--passes 2] [--edges]";
        static readonly ulong[] Edges = { 0, 1, 32, 33, int.MaxValue, uint.MaxValue, long.MaxValue,
                                          ulong.MaxValue - 1, ulong.MaxValue };

        static string Id(ulong value) => value.ToString(CultureInfo.InvariantCulture);
        internal static void Report(object value) => Console.WriteLine(JsonSerializer.Serialize(value));

        static int Main(string[] args)
        {
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            try
            {
                bool release = false, archive = false, edges = false, grid = false;
                ulong first = 0;
                int count = 20, passes = 2;
                for (int i = 0; i < args.Length; i++)
                {
                    string Next() => i + 1 < args.Length ? args[++i] : throw new ArgumentException(Usage);
                    switch (args[i])
                    {
                        case "--release": release = true; break;
                        case "--archive": archive = true; break;
                        case "--edges": edges = true; break;
                        case "--grid": grid = true; break;
                        case "--seed": first = Rules.ParseSeed(Next()); break;
                        case "--count": count = int.Parse(Next()); break;
                        case "--passes": passes = int.Parse(Next()); break;
                        case "--help": Console.WriteLine(Usage); return 0;
                        default: throw new ArgumentException(Usage);
                    }
                }
                if (count < 1 || count > 10000 || passes < 1 || passes > 100)
                    throw new ArgumentException("Expected 1–10000 starts and 1–100 passes");
                if (release && archive || grid && (release || archive)) throw new ArgumentException(Usage);
                var seeds = new List<ulong>();
                ulong seed = first;
                for (int i = 0; i < count; i++, seed = Rules.Successor(seed)) seeds.Add(seed);
                if (edges) foreach (ulong edge in Edges) if (!seeds.Contains(edge)) seeds.Add(edge);
                foreach (ulong edge in Edges)
                    if (Rules.ParseSeed(Id(edge)) != edge || Rules.Successor(edge) != unchecked(edge + 1))
                        throw new InvalidDataException("Seed identity changed at " + Id(edge));
                foreach (string invalid in new[] { "-1", "-9223372036854775808", "+1", "18446744073709551616" })
                {
                    try { Rules.ParseSeed(invalid); }
                    catch (FormatException) { continue; }
                    throw new InvalidDataException("Accepted invalid unsigned seed " + invalid);
                }
                Report(new
                {
                    type = "run", mode = grid ? "grid" : release ? "authority" : archive ? "archive" : "candidate",
                    first = Id(first), count, edges, passes, starts = seeds.Select(Id), ceilingMs = 20000,
                    chartLimit = Rules.ChartLimit, generator = Rules.Generator,
                    build = typeof(Program).Module.ModuleVersionId, runtime = RuntimeInformation.FrameworkDescription,
                    os = RuntimeInformation.OSDescription, arch = RuntimeInformation.ProcessArchitecture.ToString(),
                    processors = Environment.ProcessorCount, tickHz = Stopwatch.Frequency
                });
                int gridFailures = Spatial.Check();
                if (grid) return gridFailures == 0 ? 0 : 1;
                var run = new Program();
                for (int pass = 1; pass <= passes; pass++)
                {
                    foreach (ulong start in seeds) run.Pair(start, pass, release, archive);
                    seeds.Reverse();
                }
                Summary("all", run.samples);
                if (edges) Summary("consecutive", run.samples.Where(s =>
                    unchecked(Rules.ParseSeed(s.seed) - first) < (ulong)count).ToList());
                Summary("cold", run.samples.Take(1).ToList());
                Summary("warm", run.samples.Skip(1).ToList());
                int failed = run.samples.Count(s => s.failed);
                Report(new
                {
                    type = "end", pairs = run.samples.Count, failed, gridFailures,
                    uniqueIslands = run.seen.Count, distinctTerrains = run.terrainOwners.Count,
                    overlappingIslands = run.firstSlots.Intersect(run.secondSlots).Count(),
                    repeatedIslands = run.repeats, repeatedCharts = run.repeatedCharts,
                    acceptedReplays = run.replays, repeatedExhaustions = run.repeatedExhaustions
                });
                return gridFailures == 0 && failed == 0 ? 0 : 1;
            }
            catch (Exception e)
            {
                Report(new { type = "error", error = e.Message });
                return 2;
            }
        }

        readonly Evidence evidence = new Evidence();
        readonly Dictionary<ulong, Dictionary<string, Bank>> seen = new Dictionary<ulong, Dictionary<string, Bank>>();
        readonly Dictionary<string, ulong> terrainOwners = new Dictionary<string, ulong>();
        readonly Dictionary<ulong, string> encoded = new Dictionary<ulong, string>();
        readonly Dictionary<ulong, string> exhausted = new Dictionary<ulong, string>();
        readonly HashSet<ulong> firstSlots = new HashSet<ulong>(), secondSlots = new HashSet<ulong>();
        int repeats, repeatedCharts, repeatedExhaustions, replays;

        record Fit(string seed, int? scale, int? offers, int rejectedSites, int rejectedInlets, int[] rejectedByScale);

        static Fit Attempts(ulong seed, int? scale, int? offers, IReadOnlyList<string> rejections)
        {
            // Both issued site diagnostics and the later inlet/bank diagnostics
            // start with a scale. End-of-scale summaries do not count as fits.
            var counts = new int[Surveyor.LastScale + 1];
            for (int i = 0; i < counts.Length; i++)
            {
                string prefix = $"Scale {i}, ";
                counts[i] = rejections.Count(r => r.StartsWith(prefix, StringComparison.Ordinal));
            }
            int inlets = rejections.Count(r => r.Contains(", inlet ", StringComparison.Ordinal));
            return new Fit(Id(seed), scale, offers, counts.Sum(), inlets, counts);
        }

        record Sample(string seed, Cost pair, Cost[] phases, Cost audit, bool over, bool failed,
                      long? atlasBytes, int? chartBytes, List<Fit> fits, List<(string seed, Cost cost)> replay)
        {
            public double CreateMs => phases.Where(c => c.phase != "Encode" && c.phase != "Read").Sum(c => c.ms);
        }
        readonly List<Sample> samples = new List<Sample>();

        void Pair(ulong start, int pass, bool release, bool archive)
        {
            var errors = new List<string>();
            var trace = new Trace();
            Action<string> progress = trace.Mark;
            ulong next = Rules.Successor(start);
            SurveyedIsland first = null, second = null;
            Chart mounted = null;
            byte[] bytes = null;
            var faults = new List<(ulong seed, Exception cause)>();

            SurveyedIsland Candidate(ulong seed, int slot)
            {
                trace.Slot = slot;
                trace.Mark("entry");
                try { return Chronology.Survey(seed, progress, default); }
                catch (Exception e) { faults.Add((seed, e)); return null; }
            }
            try
            {
                Chart chart = null;
                if (release)
                {
                    trace.Mark("entry");
                    chart = Surveyor.Create(start, progress, default);
                    first = (SurveyedIsland)chart.First;
                    second = (SurveyedIsland)chart.Second;
                }
                else
                {
                    first = Candidate(start, 1);
                    second = Candidate(next, 2);
                    if (archive && first != null && second != null)
                    {
                        trace.Slot = 0;
                        trace.Mark("Sealing both landfalls");
                        chart = new Chart(first, second);
                    }
                }
                if (chart != null)
                {
                    trace.Mark("Encode");
                    bytes = chart.Encode();
                    trace.Mark("Read");
                    mounted = Surveyor.Read(bytes, start);
                }
            }
            catch (Exception e) { faults.Add((start, e)); }
            trace.Mark("end");

            var audit = Stamp.Now();
            var fits = new List<Fit>();
            var failedFits = new List<object>();
            foreach (var fault in faults)
            {
                // The public Create call can fail in either slot before it
                // returns any island. Keep all reported fits, even then.
                string message = fault.cause.Message;
                bool found = false;
                foreach (ulong seed in new[] { start, next })
                {
                    string prefix = $"Island {seed} could not be occupied. ";
                    if (!message.StartsWith(prefix, StringComparison.Ordinal)) continue;
                    string[] rejections = message.Substring(prefix.Length).Split(Environment.NewLine);
                    var fit = Attempts(seed, null, null, rejections);
                    fits.Add(fit);
                    failedFits.Add(new { fit.seed, slot = seed == start ? 1 : 2, fit.rejectedSites,
                                         fit.rejectedInlets, fit.rejectedByScale, rejections });
                    errors.Add(prefix + $"{fit.rejectedSites} rejected fits");
                    if (seen.ContainsKey(seed)) errors.Add($"Previously accepted island {seed} failed");
                    if (exhausted.TryGetValue(seed, out string earlier))
                    {
                        if (earlier != message) errors.Add($"Island {seed} changed its rejection history");
                        else repeatedExhaustions++;
                    }
                    else exhausted.Add(seed, message);
                    found = true;
                    break;
                }
                if (!found) errors.Add($"Start {fault.seed}: {fault.cause}");
            }
            if (faults.Count == 0 && (first == null || second == null || (release || archive) && mounted == null))
                errors.Add("Incomplete pair");
            var pair = trace.Total;
            var phases = trace.Phases();
            if (trace.OverBudget) errors.Add("Pair exceeded 20000 ms");
            string chartHash = null;
            if (bytes != null)
            {
                chartHash = Convert.ToHexString(SHA256.HashData(bytes));
                if (bytes.Length > Rules.ChartLimit) errors.Add("Chart exceeds byte limit");
                if (mounted != null)
                {
                    try
                    {
                        if (!bytes.AsSpan().SequenceEqual(mounted.Encode()) ||
                            !bytes.AsSpan().SequenceEqual(ChartCodec.Encode((SurveyedIsland)mounted.First,
                                                                          (SurveyedIsland)mounted.Second)))
                            errors.Add("Mounted or re-encoded chart bytes differ");
                    }
                    catch (Exception e) { errors.Add("Re-encoding failed: " + e); }
                }
                if (encoded.TryGetValue(start, out string earlier))
                {
                    if (earlier != chartHash) errors.Add("Chart bytes differ across passes");
                    else repeatedCharts++;
                }
                else encoded.Add(start, chartHash);
            }

            long atlasBytes = 0;
            int measuredAtlases = 0;
            var stages = new List<(string seed, Cost cost)>();
            object Inspect(ulong expected, int slot, SurveyedIsland island, IIsland read)
            {
                if (island == null) return null;
                var fit = Attempts(expected, island.Land.Scale, island.Offers, island.Rejections);
                fits.Add(fit);
                if (phases.Where(p => p.slot == slot).Max(p => p.scale) != fit.scale)
                    errors.Add($"Island {expected} progress does not account for its accepted scale");
                if (exhausted.ContainsKey(expected)) errors.Add($"Previously rejected island {expected} succeeded");
                Dictionary<string, Bank> banks = null;
                object roots = null;
                List<Cost> replay = null;
                int rawBytes = 0;
                try
                {
                    if (island.Seed != expected || (read != null && read.Seed != expected))
                        throw new InvalidDataException("Wrong landfall or seed");
                    if (!release && island.Atlas == null) throw new InvalidDataException("Missing candidate atlas");
                    banks = evidence.Capture(island);
                    rawBytes = banks.Where(b => b.Key is "land" or "plants" or "animals" or "ancients"
                        or "ruins" or "regrowth" or "wildlife" or "town").Sum(b => b.Value.bytes);
                    atlasBytes += rawBytes;
                    if (island.Atlas != null) measuredAtlases++;
                    if (read != null) Evidence.Compare(banks, evidence.Capture((SurveyedIsland)read), "mount");
                    string bare = banks["terrain"].sha256;
                    if (terrainOwners.TryGetValue(bare, out ulong owner) && owner != expected)
                        throw new InvalidDataException("Terrain aliases seed " + Id(owner));
                    terrainOwners[bare] = expected;
                    if (seen.TryGetValue(expected, out var earlier))
                    {
                        Evidence.Compare(earlier, banks, $"pass {pass}, slot {slot}");
                        repeats++;
                    }
                    else
                    {
                        if (island.Atlas != null)
                        {
                            replay = evidence.Replay(island, banks);
                            foreach (var cost in replay) stages.Add((fit.seed, cost));
                            replays++;
                        }
                        seen.Add(expected, banks);
                    }
                    (slot == 1 ? firstSlots : secondSlots).Add(expected);
                    roots = Evidence.Roots(island, errors);
                }
                catch (Exception e) { errors.Add($"Island {expected}, slot {slot}: {e}"); }
                return new
                {
                    fit.seed, slot, fit.scale, scaleFactor = island.Scale,
                    fit.offers, site = island.Site.Id, rejections = island.Rejections,
                    fit.rejectedSites, fit.rejectedInlets, fit.rejectedByScale, attempts = fit.rejectedSites + 1,
                    atlas = island.Atlas != null, atlasBytes = rawBytes, banks, roots, replay
                };
            }
            var a = Inspect(start, 1, first, mounted?.First);
            var b = Inspect(next, 2, second, mounted?.Second);
            long? raw = measuredAtlases == 2 ? atlasBytes : null;
            var sample = new Sample(Id(start), pair, phases, audit.Until(Stamp.Now(), "audit"),
                                    trace.OverBudget, errors.Count != 0,
                                    raw, bytes?.Length, fits, stages);
            samples.Add(sample);
            Report(new
            {
                type = "pair", seed = Id(start), successor = Id(next), pass, cold = samples.Count == 1,
                pair.ms, pair.allocatedBytes, overBudget = trace.OverBudget,
                createMs = sample.CreateMs,
                chartBytes = bytes?.Length, chartHash, atlasBytes = raw, phases, first = a, second = b, failedFits, errors,
                auditMs = sample.audit.ms, auditAllocatedBytes = sample.audit.allocatedBytes
            });
        }

        static void Summary(string scope, List<Sample> rows)
        {
            if (rows.Count == 0) return;
            object Stats(IEnumerable<(string seed, double value)> items)
            {
                var sorted = items.OrderBy(i => i.value).ToArray();
                if (sorted.Length == 0) return null;
                double Rank(int percentile) => sorted[(percentile * sorted.Length + 99) / 100 - 1].value;
                return new
                {
                    n = sorted.Length, p50 = Rank(50), p95 = Rank(95),
                    worst = sorted[^1].value, worstSeed = sorted[^1].seed
                };
            }
            var fits = rows.SelectMany(r => r.fits).ToList();
            var completed = fits.Where(f => f.scale.HasValue).ToList();
            var scaleCosts = rows.SelectMany(r => r.phases.Where(c => c.scale.HasValue)
                .GroupBy(c => (c.slot, c.scale)).Select(g =>
                {
                    string seed = g.Key.slot == 1 ? r.seed : Id(Rules.Successor(Rules.ParseSeed(r.seed)));
                    var fit = r.fits.FirstOrDefault(f => f.seed == seed);
                    return new
                    {
                        seed, g.Key.scale, accepted = fit == null ? (bool?)null : fit.scale == g.Key.scale,
                        ms = g.Sum(c => c.ms), bytes = g.Sum(c => c.allocatedBytes)
                    };
                })).GroupBy(s => (s.scale, s.accepted)).Select(group => new
                {
                    group.Key.scale, group.Key.accepted, ms = Stats(group.Select(s => (s.seed, s.ms))),
                    allocatedBytes = Stats(group.Select(s => (s.seed, (double)s.bytes)))
                });
            var replay = rows.SelectMany(r => r.replay).GroupBy(r => r.cost.phase)
                .Select(group => new
                {
                    phase = group.Key, ms = Stats(group.Select(r => (r.seed, r.cost.ms))),
                    allocatedBytes = Stats(group.Select(r => (r.seed, (double)r.cost.allocatedBytes)))
                });
            var phases = rows.SelectMany(r => r.phases.Select(c => (row: r, cost: c)))
                .GroupBy(x => x.cost.phase)
                .Select(group => new
                {
                    phase = group.Key, calls = group.Sum(g => g.cost.calls),
                    ms = Stats(group.GroupBy(g => g.row).Select(g => (g.Key.seed, g.Sum(x => x.cost.ms)))),
                    allocatedBytes = Stats(group.GroupBy(g => g.row).Select(g =>
                        (g.Key.seed, (double)g.Sum(x => x.cost.allocatedBytes))))
                });
            Report(new
            {
                type = "summary", scope, pairs = rows.Count, failed = rows.Count(r => r.failed),
                overruns = rows.Count(r => r.over), ms = Stats(rows.Select(r => (r.seed, r.pair.ms))),
                failedMs = Stats(rows.Where(r => r.failed).Select(r => (r.seed, r.pair.ms))),
                createMs = Stats(rows.Select(r => (r.seed, r.CreateMs))),
                allocatedBytes = Stats(rows.Select(r => (r.seed, (double)r.pair.allocatedBytes))),
                auditMs = Stats(rows.Select(r => (r.seed, r.audit.ms))),
                auditAllocatedBytes = Stats(rows.Select(r => (r.seed, (double)r.audit.allocatedBytes))),
                atlasBytes = Stats(rows.Where(r => r.atlasBytes.HasValue).Select(r => (r.seed, (double)r.atlasBytes))),
                chartBytes = Stats(rows.Where(r => r.chartBytes.HasValue).Select(r => (r.seed, (double)r.chartBytes))),
                completedLandfalls = completed.Count, exhaustedLandfalls = fits.Count - completed.Count,
                rejectedSites = fits.Sum(f => f.rejectedSites), rejectedInlets = fits.Sum(f => f.rejectedInlets),
                rejectedByScale = Enumerable.Range(0, Surveyor.LastScale + 1)
                    .Select(i => fits.Sum(f => f.rejectedByScale[i])),
                rejectionsPerLandfall = Stats(fits.Select(f => (f.seed, (double)f.rejectedSites))),
                worstFit = fits.OrderByDescending(f => f.rejectedSites).FirstOrDefault(),
                scales = completed.GroupBy(f => f.scale.Value).ToDictionary(g => g.Key, g => g.Count()),
                scaleCosts, phases, replay
            });
        }
    }
}
