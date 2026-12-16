using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using Labyrinth.Contracts;
using Labyrinth.World;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        sealed class BearingReport
        {
            public string Source { get; set; }
            public string Seed { get; set; }
            public string Controls { get; set; }
            public FoundationProbe.Section[] Parts { get; set; }
        }

        static void FoundationChecks(string[] args)
        {
            string charts = null, freeze = null, report = null, compare = null, index = null;
            bool extended = false;
            ulong? only = null;
            for (int k = 1; k < args.Length; ++k)
            {
                string Value() => ++k < args.Length ? args[k] : throw new ArgumentException("Missing option value");
                switch (args[k])
                {
                    case "--charts": charts = Value(); break;
                    case "--freeze": freeze = Value(); break;
                    case "--report": report = Value(); break;
                    case "--compare": compare = Value(); break;
                    case "--index": index = Value(); break;
                    case "--seed": only = Rules.ParseSeed(Value()); break;
                    case "--extended": extended = true; break;
                    default: throw new ArgumentException("Unknown foundation option " + args[k]);
                }
            }
            Require(charts == null || freeze == null, "Choose existing charts or a new freeze");
            Require(index == null || (charts == null && freeze == null && !extended), "Index or generated pairs");
            Require(!only.HasValue || !extended, "Choose one pair or the extended set");
            var previous = compare == null ? null :
                JsonSerializer.Deserialize<BearingReport[]>(File.ReadAllBytes(compare))
                    .ToDictionary(a => (a.Source, a.Seed));
            var all = new List<BearingReport>();
            int failures = 0;
            var steep = new HashSet<(string, string, int)>();
            var added = new HashSet<(string, string, int)>();

            void Inspect(string source, IIsland island)
            {
                string id = island.Seed.ToString(CultureInfo.InvariantCulture);
                var parts = new FoundationProbe(island).Inspect(out string controls);
                all.Add(new BearingReport { Source = source, Seed = id, Controls = controls, Parts = parts });
                BearingReport before = null;
                if (previous != null)
                {
                    Require(previous.Remove((source, id), out before), "No reference on these exact chart bytes");
                    Require(before.Controls == controls, "Other fields, distant terrain or bearing shifted on " + id);
                }
                foreach (var p in parts)
                {
                    // A tenth of a millimetre is well below the 12 mm plate lip.
                    bool bad = p.LowMm < -0.1 || p.HighMm > 0.1 || p.SeamMm > 2;
                    if (bad) failures++;
                    var old = before?.Parts.Single(a => a.Name == p.Name);
                    int gained = 0;
                    foreach (int face in p.Steep)
                    {
                        if (!steep.Add((id, p.Name, face))) continue;
                        if (old != null && !old.Steep.Contains(face))
                        {
                            added.Add((id, p.Name, face));
                            gained++;
                        }
                    }
                    if (bad || gained > 0)
                        Console.WriteLine($"{id} {p.Name} error [{p.LowMm:F3}, {p.HighMm:F3}] mm, " +
                            $"above top {p.AboveTopMm:F3} mm, seam {p.SeamMm:F3} mm, " +
                            $"peak grade {p.MaxGrade:F3} at ({p.GradeX:F2},{p.GradeZ:F2}), " +
                            $"{gained} new steep faces");
                }
            }

            if (index != null)
            {
                string path = Path.GetFullPath(index);
                if (Directory.Exists(path)) path = Path.Combine(path, "islands.index");
                string hash = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path)));
                CheckIndex(path, only, island => Inspect(hash, island));
            }
            else
            {
                ulong[] cases = { 7, 0, ulong.MaxValue, 18189983618122797855, 11818475212806224829 };
                if (extended) cases = cases.Concat(new[] { 6745047826038638357UL, 7679935856108734578UL }).ToArray();
                if (only.HasValue) cases = new[] { only.Value };
                if (freeze != null) Directory.CreateDirectory(freeze);
                foreach (ulong seed in cases)
                {
                    string file = seed.ToString(CultureInfo.InvariantCulture) + ".chart";
                    byte[] bytes;
                    if (charts == null)
                        bytes = Surveyor.Create(seed, null, default).Encode();
                    else
                    {
                        var path = Path.Combine(charts, file);
                        Require(new FileInfo(path).Length <= Rules.ChartLimit, "Oversize foundation chart");
                        bytes = File.ReadAllBytes(path);
                    }
                    var pair = Surveyor.Read(bytes, seed);
                    Require(pair.First.Seed == seed && pair.Second.Seed == Rules.Successor(seed) &&
                        bytes.AsSpan().SequenceEqual(pair.Encode()), "Changed foundation chart or successor");
                    if (freeze != null)
                    {
                        using var save = new FileStream(Path.Combine(freeze, file), FileMode.CreateNew);
                        save.Write(bytes);
                    }
                    string hash = Convert.ToHexStringLower(SHA256.HashData(bytes));
                    Inspect(hash, pair.First);
                    Inspect(hash, pair.Second);
                }
            }

            Require(all.Count > 0 && (previous == null || previous.Count == 0), "Missing island in foundation checks");
            if (report != null)
            {
                using var output = new FileStream(report, FileMode.CreateNew);
                JsonSerializer.Serialize(output, all, new JsonSerializerOptions { WriteIndented = true });
            }
            var readings = all.SelectMany(a => a.Parts).ToArray();
            Console.WriteLine($"{all.Count} island observations, {readings.Sum(r => r.Samples)} contact readings. " +
                $"Worst error {readings.Max(r => Math.Max(-r.LowMm, r.HighMm)):F3} mm, " +
                $"boundary step {readings.Max(r => r.SeamMm):F3} mm, grade {readings.Max(r => r.MaxGrade):F3}. " +
                $"{failures} failed sections, {steep.Count} steep faces, {added.Count} newly steep.");
            Require(failures == 0 && added.Count == 0, "Uneven bearing, discontinuity or newly lost ground support");
        }
    }
}
