using System;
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
        // Barrels, crates and gear are drawn by every player for himself. Two
        // players see the same ones, nobody walks through a tall one, and none
        // stands in a door, on a way or in the air.
        static void PropChecks(string[] args)
        {
            ulong first = 0; int count = 1; string charts = null;
            for (int i = 1; i < args.Length; i++)
                switch (args[i])
                {
                    case "--seed": first = Rules.ParseSeed(args[++i]); break;
                    case "--count": count = int.Parse(args[++i]); break;
                    case "--charts": charts = args[++i]; break;
                    default: throw new ArgumentException("Use props [--seed ID] [--count N] [--charts DIRECTORY]");
                }
            for (int n = 0; n < count; n++)
            {
                ulong seed = unchecked(first + (ulong)n);
                string saved = charts == null ? null : Path.Combine(charts, seed + ".chart");
                var chart = saved != null && File.Exists(saved) ? Surveyor.Read(File.ReadAllBytes(saved), seed) : Surveyor.Create(seed, null, CancellationToken.None);
                CheckProps(chart.First, 0);
                CheckProps(chart.Second, 1);
            }
        }

        static void CheckProps(IIsland island, int page)
        {
            var plan = RunPlan.For(island, 0);
            var laid = Props.For(island, plan);
            Require(laid.SequenceEqual(Props.For(island, plan)), "the props were laid twice and differ");
            var yards = Props.Yards(laid);
            for (int i = 0; i < laid.Count; i++) Require((laid[i].At - laid[Array.IndexOf(yards, yards[i])].At).Length() <= 9, "a yard reaches too far for its lamps");
            var cask = QuayFitting.Cask(island.Port.Landing);
            int low = 0, tall = 0;
            float floats = 0, sinks = 0;
            string high = "nothing", deep = "nothing";
            for (int i = 0; i < laid.Count; i++)
                for (int k = 0; k < i; k++)
                    Require(laid[i].Part != laid[k].Part || (laid[i].At - laid[k].At).Length() > 1.2f || MathF.Abs(MathF.IEEERemainder(laid[i].Yaw - laid[k].Yaw, 2 * MathF.PI)) > .05f,
                        $"two of {Scans.At(laid[i].Part).Name} stand side by side and turn the same way");
            foreach (var t in laid)
            {
                ref readonly var scan = ref Scans.At(t.Part);
                var at = new Point(t.At.X, t.At.Z);
                string who = $"{scan.Name} at {at.X:F1},{at.Z:F1}";
                float reach = scan.Radius * t.Size, ground = island.Sample(at).Y;
                bool quay = MathF.Abs(t.At.Y - Harbor.Deck) < .02f && island.Port.Landing.Distance(at) < Harbor.PierLength + 1;
                var host = plan.Spots.Where(s => s.Solid > 0).OrderBy(s => s.At.Distance(at) - s.Solid).First();
                bool guarded = host.At.Distance(at) + .7f * reach < host.Solid + .01f || cask.Center.Distance(at) < .05f;
                float foot = quay ? Harbor.Deck : ground, top = t.At.Y + scan.Height * t.Size - foot;
                Require(top < Stones.Knee * 1.05f || guarded, $"{who} is {top:F2} m high and nobody but the renderer knows");
                bool carried = guarded && t.At.Y - host.Y > .5f;    // on a counter
                Require(quay || carried || MathF.Abs(t.At.Y - ground) < .25f, $"{who} stands {t.At.Y - ground:F2} m off the ground");
                Require(quay || island.Sample(at).Depth <= 0, $"{who} lies in water");
                if (!quay && !carried)
                    for (int k = 0; k < 8; k++)
                    {
                        // Where the box meets the ground, and how far the ground is from it there.
                        float c = MathF.Cos(k * MathF.PI / 4), s = MathF.Sin(k * MathF.PI / 4);
                        float x = .8f * t.Size * (c > 0 ? c * scan.MaxX : -c * scan.MinX), z = .8f * t.Size * (s > 0 ? s * scan.MaxZ : -s * scan.MinZ);
                        float gap = t.At.Y - island.Sample(at + new Point(x * MathF.Cos(t.Yaw) + z * MathF.Sin(t.Yaw), z * MathF.Cos(t.Yaw) - x * MathF.Sin(t.Yaw))).Y;
                        if (gap > floats) { floats = gap; high = who; }
                        if (-gap > sinks) { sinks = -gap; deep = who; }
                    }
                if (top >= Stones.Knee * 1.05f || carried) { tall++; continue; }
                low++;
                foreach (var plot in island.Plots) Require(plot.Door.Distance(at) > reach + .4f, $"{who} stands in a door");
                if (quay || host.At.Distance(at) < host.Solid + 1) continue;
                for (int i = 1; i < island.Road.Count; i++) Require(Gap(at, island.Road[i - 1], island.Road[i]) > reach + .7f, $"{who} lies on the road");
            }
            Require(floats < .06f, $"{high} hangs {100 * floats:F0} cm over the ground");
            Require(sinks < .27f, $"{deep} is {100 * sinks:F0} cm deep in the ground");
            Console.WriteLine($"island {island.Seed} page {page}: {laid.Count} props, {tall} where something solid stands, {low} below the knee, in {yards.Max()} yards, a rim up to {100 * floats:F0} cm over the ground ({high}) or {100 * sinks:F0} cm under it ({deep}), " +
                              $"{laid.Sum(t => (long)Scans.At(t.Part).Triangles(0))} triangles if all were near");
        }
    }
}
