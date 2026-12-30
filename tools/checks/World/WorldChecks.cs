using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using Labyrinth.Contracts;
using Labyrinth.World;
using static Labyrinth.Checks.Program;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        static void WorldChecks(string[] args) => WorldSuite.Run(args);
    }

    internal static partial class WorldSuite
    {
        const ulong FreshA = 6745047826038638357, FreshB = 7679935856108734578;
        const ulong ReviewA = 18189983618122797855, ReviewB = 11818475212806224829;
        // The successor's rear course was hidden behind another sheltered wall.
        const ulong ShelteredPair = 1537956816260202373;
        // All separated shortlists failed. An adjacent heart meets every
        // dry-bay and crossing requirement on the final resurvey.
        const ulong NarrowUplands = 104;
        static readonly ulong[] Islands = Enumerable.Range(0, 34).Select(i => (ulong)i)
            .Concat(new ulong[] { 8071651, 12031197, 6182856564822687579, 16662648413935325156 }).ToArray();

        static void UpliftWeights()
        {
            // Exercise negative coordinates, lattice boundaries and the last row
            // at both the original scale and a later reservation attempt.
            foreach (float scale in new[] { 1f, 1f / 1.4f })
            foreach (float period in new[] { 12f, 39f, 192f })
            {
                var grid = new Geometry.NoiseGrid(FreshB, period, scale);
                for (int i = 0; i < Terrain.Length; i++)
                {
                    float single = Geometry.Noise(FreshB, Terrain.At(i) * scale, period);
                    float cached = grid[i % Terrain.Size, i / Terrain.Size];
                    Require(BitConverter.SingleToInt32Bits(cached) == BitConverter.SingleToInt32Bits(single),
                            "Cached uplift changed a lattice sample");
                }
            }
        }

        internal static void Run(string[] args)
        {
            if (args.Contains("--maps")) { MapExport(args); return; }
            if (args.Contains("--epochs")) { Epochs(args); return; }
            bool sweep = args.Contains("--sweep"), study = args.Contains("--study");
            int seedAt = Array.IndexOf(args, "--seed"), stageAt = Array.IndexOf(args, "--stage");
            string stage = stageAt >= 0 ? args[stageAt + 1] : "chart";
            ulong[] seeds = seedAt >= 0 ? new[] { Rules.ParseSeed(args[seedAt + 1]) } :
                sweep ? Islands.Concat(new[] { ulong.MaxValue, FreshA, FreshB, ReviewA, ReviewB,
                                               8147427626743219372UL, ShelteredPair, NarrowUplands }).ToArray() :
                new ulong[] { 0, 32, 7, ulong.MaxValue, ReviewA, ReviewB };
            int range = Array.IndexOf(args, "--count");
            bool recorded = args.Contains("--recorded");
            Require(!recorded || (seedAt >= 0 && range < 0 && stage == "chart" && args.Contains("--sight")),
                    "Use --recorded with --sight and one --seed");
            int mountAt = Array.IndexOf(args, "--mount");
            if (mountAt >= 0)
            {
                Require(seedAt >= 0, "Use --mount with --seed and a local study chart");
                string path = mountAt + 1 < args.Length && !args[mountAt + 1].StartsWith("--", StringComparison.Ordinal)
                    ? args[mountAt + 1] : $".local/survey/{seeds[0]}.chart";
                Require(new FileInfo(path).Length <= Rules.ChartLimit, "Oversize study chart");
                byte[] cached = File.ReadAllBytes(path);
                var chart = Surveyor.Read(cached, seeds[0]);
                Require(cached.SequenceEqual(chart.Encode()), "Mounted bytes changed");
                Walks.District(chart.First);
                Walks.District(chart.Second);
                if (study)
                {
                    foreach (SurveyedIsland island in new[] { chart.First, chart.Second })
                        Export(island.Land, island.Region, island, island.Rejections);
                }
                if (recorded) RecordedViews(chart, cached);
                if (args.Contains("--sight"))
                {
                    var hidden = new List<ulong>();
                    foreach (var island in new[] { chart.First, chart.Second })
                        if (!ReviewApproach(island)) hidden.Add(island.Seed);
                    // A wood may hide the maze from the road. Say so, and let it stand.
                    if (hidden.Count > 0) Console.WriteLine("No confirmed three-course view on " + string.Join(", ", hidden));
                }
                Console.WriteLine($"Mounted {chart.First.Seed} and {chart.Second.Seed}. " +
                                  $"SHA256={Convert.ToHexString(SHA256.HashData(cached))}");
                return;
            }
            if (range >= 0)
            {
                int count = int.Parse(args[range + 1], CultureInfo.InvariantCulture);
                Require(count >= 1 && count <= 512 && seedAt >= 0, "Use --count 1..512 with --seed");
                seeds = Enumerable.Range(0, count).Select(j => unchecked(seeds[0] + (ulong)j)).ToArray();
            }
            if (stage == "water" || stage == "reserve" || stage == "coast")
            {
                BareSurvey(seeds, stage, study || seedAt >= 0);
                return;
            }
            Require(stage == "chart", "Use --stage water, reserve, coast or chart");
            UpliftWeights();
            DrivenWheel();
            Crossings();
            RetainingCourses();
            var masks = new List<(ulong Seed, bool[] Mask)>();
            var layouts = new HashSet<(Point Landing, Point Exit, Point Lock)>();
            var failures = new List<ulong>();
            var missed = new List<ulong>();
            var costs = new List<long>();
            int largest = 0, homes = 0, boats = 0, rightBank = 0;
            double longest = 0;
            ulong worst = 0;
            int rejects = -1;
            foreach (ulong seed in seeds)
            {
                try
                {
                    var messages = new List<string>();
                    long start = GC.GetTotalAllocatedBytes();
                    var clock = Stopwatch.StartNew();
                    var chart = Surveyor.Create(seed, messages.Add, CancellationToken.None);
                    long elapsed = clock.ElapsedMilliseconds;
                    costs.Add(elapsed);
                    long allocated = GC.GetTotalAllocatedBytes() - start;
                    byte[] bytes = chart.Encode();
                    largest = Math.Max(largest, bytes.Length);
                    Require(messages.Count >= 15 && messages.Any(s => s.Contains("1/2")) &&
                            messages.Any(s => s.Contains("2/2")), "Missing creation progress");
                    clock.Restart();
                    var guest = Surveyor.Read(bytes, seed);
                    long mount = clock.ElapsedMilliseconds;
                    Require(guest.First.Seed == seed && guest.Second.Seed == Rules.Successor(seed) &&
                            bytes.SequenceEqual(guest.Encode()), "Wrong chart order or guest bytes");
                    if (recorded) RecordedViews(guest, bytes);
                    Console.WriteLine($"chart {seed} + {guest.Second.Seed} bytes={bytes.Length}, " +
                        $"create={elapsed} ms, read={mount} ms, allocated={allocated:N0} B, " +
                        $"SHA256={Convert.ToHexString(SHA256.HashData(bytes))}");
                    if (seed == seeds[0]) CheckGroundFacts((SurveyedIsland)guest.First);
                    if (seed is 7 or 12) { CheckSurfaces(guest.First); CheckSurfaces(guest.Second); }
                    foreach (SurveyedIsland island in new[] { guest.First, guest.Second })
                    {
                        if (masks.Any(m => m.Seed == island.Seed)) continue;
                        if (args.Contains("--mill-demand") || seedAt < 0 && seed == seeds[0])
                            CheckMillOrders(island);
                        var town = (ISettlement)island;
                        DutyWalk(town);
                        Turning(town);
                        homes += town.Homes.Count;
                        if (town.Attendant < 0) boats++;
                        // Measure along the axle to the actual bank wall.
                        // In a bend, projecting the centre of the room onto
                        // a local cross-current can place it over the wheel.
                        var shaft = MillShaft.For(town);
                        float run = (shaft.Wall - shaft.Start).Dot(shaft.Axis);
                        Require(run > .256f && shaft.Connected, $"Mill shaft ends short on {island.Seed}, span {run:F3} m");
                        if (shaft.Axis.Dot(town.Drive.Flow.Unit.Right) > 0) rightBank++;
                        var w = island.Works;
                        var travel = Proof.Verify(island, CancellationToken.None);
                        int halfMetreArea = Walks.District(island);
                        Require(halfMetreArea >= 4096, $"Only {halfMetreArea} m² opened on {island.Seed}");
                        if (args.Contains("--sight") && !ReviewApproach(island)) missed.Add(island.Seed);
                        var road = island.Road.Zip(island.Road.Skip(1), (p, q) => p.Distance(q)).Sum();
                        longest = Math.Max(longest, road);
                        if (island.Rejections.Count > rejects) { worst = island.Seed; rejects = island.Rejections.Count; }
                        masks.Add((island.Seed, island.Land.Cells.Select(e => !e.Wet).ToArray()));
                        Require(layouts.Add((island.Port.Landing, island.Port.Exit, w.Lock.Center)), "Repeated layout");
                        Console.WriteLine($"  {island.Seed} scale={island.Scale:F1} offers={island.Offers} " +
                            $"rejected={island.Rejections.Count} bays={island.Bays.Count} " +
                            $"join={island.NarrowestMetres:F1}m depth={island.DepthMetres}m gap={island.CountryMetres:F1}m " +
                            $"plots={island.Plots.Count} homes={town.Homes.Count} {island.Port.Supplier} " +
                            $"shaft={town.Drive.RadiansPerSecond:F3}rad/s trees={island.Trees.Count} " +
                            $"walls={island.Walls.Count} road={road:F1}m ring={travel.Long}/{travel.Short}m " +
                            $"added={travel.Added}/{halfMetreArea}m² (1m/0.5m)");
                    }
                    if (study)
                    {
                        var selected = (SurveyedIsland)guest.First;
                        Export(selected.Land, selected.Region, selected, selected.Rejections);
                        if (seedAt >= 0 && range < 0) File.WriteAllBytes($".local/survey/{seed}.chart", bytes);
                    }
                    if (seed == seeds[0] && range < 0)
                    {
                        Damage(chart);
                        Cancel(chart);
                        if (seedAt < 0) Rainfall((SurveyedIsland)guest.First);
                    }
                    if (seed == ReviewA || seed == ReviewB || (seeds.Length == 1 && range < 0))
                        Repeat(chart);
                }
                catch (InvalidDataException e) when (sweep || range >= 0)
                {
                    failures.Add(seed);
                    Console.WriteLine($"FAILED {seed} {string.Join(", ", e.Message.Split('\n').TakeLast(4))}");
                }
            }
            Require(costs.Count > 0, "No successful charts");
            Overlap(masks);
            Console.WriteLine($"{homes} occupied homes, {boats} visiting crews, mills on left/right bank {masks.Count - rightBank}/{rightBank}.");
            if (args.Contains("--sight"))
                Console.WriteLine($"Walking-height study {missed.Count}/{masks.Count} missed. " + string.Join(", ", missed));
            costs.Sort();
            Console.WriteLine($"{layouts.Count} distinct islands. Most rejections {rejects} on {worst}. " +
                $"Longest road {longest:F1}m, largest chart {largest} bytes, " +
                $"median creation {costs[costs.Count / 2]}ms, slowest {costs.Last()}ms.");
            Require(failures.Count == 0, "Rejected requested seeds " + string.Join(", ", failures));
        }

        static void Repeat(Chart chart)
        {
            CultureInfo previous = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
                Chart again = Surveyor.Create(chart.First.Seed, null, CancellationToken.None);
                Require(again.Encode().SequenceEqual(chart.Encode()), "Independent generation differed");
            }
            finally { CultureInfo.CurrentCulture = previous; }
        }

        static void Damage(Chart chart)
        {
            byte[] bytes = chart.Encode();
            var guest = Surveyor.Read(bytes);
            bytes[0] ^= 1;
            Require(guest.Encode().SequenceEqual(chart.Encode()), "Chart aliases supplied bytes");
            byte[] lent = chart.Encode();
            var (near, far) = ChartCodec.Islands(lent, chart.First.Seed);
            Array.Clear(lent);
            Require(ChartCodec.Encode(near, far).SequenceEqual(chart.Encode()), "Unpacked islands still read from the file");
            var pair = ChartCodec.Unpack(bytes, chart.First.Seed, new CancellationToken(true));
            try { pair.GetAwaiter().GetResult(); throw new InvalidDataException("Read a cancelled chart."); }
            catch (OperationCanceledException) { }

            void ReadPage(byte[] data) =>
                Surveyor.IslandsAsync(data, chart.First.Seed, CancellationToken.None).GetAwaiter().GetResult();
            Reject(() => Surveyor.Read(bytes), "mutated magic");
            Reject(() => ReadPage(bytes), "broken file digest on the browser path");
            bytes[0] ^= 1;
            var copy = chart.Encode();
            var opened = ChartCodec.Unpack(copy, chart.First.Seed, CancellationToken.None).GetAwaiter().GetResult();
            Array.Clear(copy);
            Require(ChartCodec.Encode(opened.First, opened.Second).SequenceEqual(bytes),
                    "resumed chart changed a bank or retained the source");
            Reject(() => Surveyor.Read(bytes, chart.Second.Seed), "unexpected first seed");
            Reject(() => Surveyor.Read(Array.Empty<byte>()), "empty chart");
            Reject(() => Surveyor.Read(bytes[..^1]), "truncated digest");
            Reject(() => Surveyor.Read(new byte[ChartCodec.MaxBytes + 1]), "oversize chart");
            foreach (int index in new[] { 8, 10, 14, 22, 30, 62, 66, 74, 124, bytes.Length - 33 })
            {
                byte[] damaged = chart.Encode();
                damaged[index] ^= 0x80;
                SHA256.HashData(damaged.AsSpan(0, damaged.Length - 32), damaged.AsSpan(damaged.Length - 32));
                Reject(() => Surveyor.Read(damaged), $"changed chart byte {index} with renewed outer digest");
                if (index == bytes.Length - 33) Reject(() => ReadPage(damaged), "broken final bank on the browser path");
            }
            // Renew both digests so these exercise the bounded reader itself.
            int at = 62;
            int banks = chart.First is ILayeredIsland layered && layered.Atlas != null ? 5 : 4;
            for (int bank = 0; bank < 2 * banks; bank++)
            {
                int size = BitConverter.ToInt32(bytes, at + 12);
                int first = at + 16;
                var damaged = chart.Encode();
                if (bank % banks == 0) damaged[first] = 255;
                else if (bank % banks == 1) Array.Fill(damaged, (byte)255, first, 4);
                else if (bank % banks == 2) Array.Fill(damaged, (byte)255, first + 40, 4);
                else if (bank % banks == banks - 1) Array.Fill(damaged, (byte)255, first + 48, 4);
                else Array.Fill(damaged, (byte)255, first, 4); // geographic sample count
                SHA256.HashData(damaged.AsSpan(first, size), damaged.AsSpan(first + size));
                SHA256.HashData(damaged.AsSpan(0, damaged.Length - 32), damaged.AsSpan(damaged.Length - 32));
                Reject(() => Surveyor.Read(damaged), $"unbounded count or scale in bank {bank}");
                if (bank == 0)
                {
                    // Keep a valid directory, both digests and all the
                    // following banks. The last word now straddles a boundary.
                    int cut = first + size - 1;
                    var shortBank = new byte[bytes.Length - 1];
                    Array.Copy(bytes, shortBank, cut);
                    Array.Copy(bytes, cut + 1, shortBank, cut, shortBank.Length - cut);
                    BitConverter.TryWriteBytes(shortBank.AsSpan(at + 12), size - 1);
                    SHA256.HashData(shortBank.AsSpan(first, size - 1), shortBank.AsSpan(cut));
                    SHA256.HashData(shortBank.AsSpan(0, shortBank.Length - 32), shortBank.AsSpan(shortBank.Length - 32));
                    Reject(() => Surveyor.Read(shortBank), "read into the next bank");
                    Reject(() => ReadPage(shortBank), "read into the next bank after a pause");
                }
                at = first + size + 32;
            }
            Require(at + 32 == bytes.Length, "Unexpected chart directory");
            Require(guest.First is ISettlement town && town.Homes is IList<Residence> roster && roster.IsReadOnly &&
                    town.ToCounter is IList<Point> work && work.IsReadOnly &&
                    town.Grazing is IList<Point> grazing && grazing.IsReadOnly, "Mutable settlement facts");
            Require(guest.First.Plots is IList<Plot> homes && homes.IsReadOnly &&
                    guest.First.Walls is IList<Block> stone && stone.IsReadOnly &&
                    guest.First.FittedWalls() is IList<Block> caps && caps.IsReadOnly &&
                    guest.First.FittedWalls().SequenceEqual(chart.First.FittedWalls()) &&
                    guest.First.Road is IList<Point> route && route.IsReadOnly &&
                    guest.First.Trees is IList<Stem> stems && stems.IsReadOnly, "Mutable island bank");
        }

        static void BareSurvey(ulong[] seeds, string stage, bool study)
        {
            var masks = new List<(ulong Seed, bool[] Mask)>();
            foreach (ulong seed in seeds)
            {
                var grid = Watershed.Build(seed, 0, 1, _ => { }, CancellationToken.None);
                var mask = grid.Cells.Select(e => !e.Wet).ToArray();
                masks.Add((seed, mask));
                int streams = grid.Cells.Count(e => e.Running);
                int ponds = grid.Cells.Count(e => e.Catchment > 0 && e.Wet && !e.Running);
                var reserve = stage == "water" ? null : Reservation.Find(grid, CancellationToken.None);
                var offers = reserve != null && stage == "coast" ? Coast.Rank(grid, reserve, CancellationToken.None) : null;
                Console.WriteLine($"bare {seed} dry={mask.Count(x => x) * 16} m² " +
                    $"river={streams} pond={ponds} samples bays={reserve?.Bays.Length} offers={offers?.Count}");
                if (study) Export(grid, reserve, null, Array.Empty<string>(), offers);
            }
            Overlap(masks);
        }

        static void Overlap(List<(ulong Seed, bool[] Mask)> masks)
        {
            double closest = 0;
            string pair = "";
            for (int a = 0; a < masks.Count; a++)
            for (int b = a + 1; b < masks.Count; b++)
            {
                int common = 0, union = 0;
                for (int i = 0; i < masks[a].Mask.Length; i++)
                {
                    if (masks[a].Mask[i] && masks[b].Mask[i]) common++;
                    if (masks[a].Mask[i] || masks[b].Mask[i]) union++;
                }
                double overlap = common / (double)union;
                if (overlap > closest) { closest = overlap; pair = $"{masks[a].Seed}/{masks[b].Seed}"; }
                if (masks[b].Seed is 32 or 33 && masks[a].Seed == masks[b].Seed - 32)
                    Console.WriteLine($"{masks[a].Seed}/{masks[b].Seed} overlap={overlap:P2}");
            }
            if (masks.Count < 2) return;
            Console.WriteLine($"closest {pair} overlap={closest:P2}");
            Require(closest < 1, "duplicate coastline " + pair);
        }
    }
}
