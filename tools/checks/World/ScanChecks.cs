using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Labyrinth.Contracts;
using Labyrinth.Rendering;
using Labyrinth.World;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // Everybody downloads every part, so each one has to lie somewhere.
        static void ScanChecks(string[] args)
        {
            ulong first = 0; int count = 4; string charts = null;
            for (int i = 1; i < args.Length; i++)
                switch (args[i])
                {
                    case "--seed": first = Rules.ParseSeed(args[++i]); break;
                    case "--count": count = int.Parse(args[++i]); break;
                    case "--charts": charts = args[++i]; break;
                    default: throw new ArgumentException("Use scans [--seed ID] [--count N] [--charts DIRECTORY]");
                }
            var lies = new int[Scans.Count];
            for (int n = 0; n < count; n++)
            {
                ulong seed = unchecked(first + (ulong)n);
                string saved = charts == null ? null : Path.Combine(charts, seed + ".chart");
                var chart = saved != null && File.Exists(saved) ? Surveyor.Read(File.ReadAllBytes(saved), seed) : Surveyor.Create(seed, null, CancellationToken.None);
                Lay(chart.First, lies);
            }
            for (int i = 0; i < lies.Length; i++) Console.WriteLine($"{Scans.At(i).Name}\t{lies[i]}");
            var idle = Enumerable.Range(0, lies.Length).Where(i => lies[i] == 0).Select(i => Scans.At(i).Name).ToList();
            Require(idle.Count == 0, "nothing draws " + string.Join(", ", idle));
        }

        // Counts the props, all rocks, and what a walk up the road comes past.
        static void Lay(IIsland island, int[] lies)
        {
            var plan = RunPlan.For(island, 0);
            foreach (var t in Props.For(island, plan)) lies[t.Part]++;
            var stones = Stones.For(island, plan);
            foreach (var rock in stones.All) lies[rock.Part]++;
            // Two builds that print the same here stop everybody at the same rocks.
            ulong mark = 14695981039346656037UL;
            foreach (var body in stones.Bodies)
                foreach (float share in new[] { body.At.X, body.At.Z, body.Radius, body.Y, body.Top })
                    mark = unchecked((mark ^ BitConverter.SingleToUInt32Bits(share)) * 1099511628211UL);
            Console.WriteLine($"island {island.Seed}: {stones.Bodies.Count} rock contacts, {mark:x16}");
            var solid = new HashSet<(float, float)>(stones.All.Select(s => (s.At.X, s.At.Z)));
            var scatter = new CoverScatter(island, new CoverSurvey(island, plan), stones);
            var seen = new HashSet<(int, float, float)>();
            var last = new Point(float.MaxValue, 0);
            foreach (var at in island.Road.Prepend(island.Port.Landing))
            {
                if (last.Distance(at) < 40) continue;
                last = at;
                while (!scatter.Follow(at, 4096)) { }
                foreach (var t in scatter.All)
                    if (!t.Planted && !solid.Contains((t.At.X, t.At.Z)) && seen.Add((t.Part, t.At.X, t.At.Z))) lies[t.Part]++;
            }
        }
    }
}
