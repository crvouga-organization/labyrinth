using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Numerics;
using Labyrinth.Art;
using Labyrinth.Contracts;
using Labyrinth.Player;
using Labyrinth.Rendering;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // Half a step in each spatial axis is at most 0.106 mm in space.
        // The normal must stay within a tenth of a degree.
        static void CheckPacking(FoeKind kind, Flesh near, Flesh far)
        {
            var runs = FoesStock.Pack(near, far);
            Require(runs.Length == FoesStock.Columns && runs.All(run => run != null), $"{kind} has {runs.Length} runs");
            int[] Run(int run) => runs[run - (int)kind * FoesStock.Columns];
            var close = FoesStock.Near(Run, kind);
            Alike(kind.ToString(), near, close);
            Alike(kind + " far off", far, FoesStock.Far(Run, kind, close));
            for (int run = 0; run < FoesStock.Columns; run++)
                Reject(() => FoesStock.Far(Lacking(run), kind, FoesStock.Near(Lacking(run), kind)), $"{kind} without run {run}");
            Func<int, int[]> Lacking(int gone) => run => run - (int)kind * FoesStock.Columns == gone ? Array.Empty<int>() : Run(run);

            // A damaged value may still fit the width of its column.
            foreach (var (run, bad) in new[] { (0, BitConverter.SingleToInt32Bits(float.NaN)), (4, FoesStock.Way + 1),
                (8, 256), (11, 256 + (int)Hide.Fur), (12, near.Joints.Length), (14, FoesStock.Part),
                (15, 1), (18, near.Corners.Length), (20, -FoesStock.Way - 1), (21, 1) })
            {
                int kept = runs[run][0];
                runs[run][0] = bad;
                Reject(() => FoesStock.Far(Run, kind, FoesStock.Near(Run, kind)), $"{kind} with a damaged run {run}");
                runs[run][0] = kept;
            }
        }

        static void Alike(string who, Flesh grown, Flesh read)
        {
            Require(read.Joints.SequenceEqual(grown.Joints), who + " has other joints");
            Require(read.Corners.Length == grown.Corners.Length && read.Indices.Length == grown.Indices.Length, who + " has another skin");
            // Which corner a face begins with makes no difference. Which way round does.
            for (int i = 0; i < read.Indices.Length; i += 3)
                Require(Enumerable.Range(0, 3).Any(k => Enumerable.Range(0, 3).All(n => read.Indices[i + n] == grown.Indices[i + (n + k) % 3])), $"{who} has another face at {i / 3}");
            for (int i = 0; i < read.Corners.Length; i++)
            {
                ref readonly var a = ref grown.Corners[i]; ref readonly var b = ref read.Corners[i];
                Require((a.At - b.At).Length() < .000107f && (a.Cloth - b.Cloth).Length() < .000174f && Vector3.Distance(Vector3.Normalize(a.Normal), b.Normal) < .0013f,
                    $"{who} moved at corner {i}: {a.At} to {b.At}, {a.Normal} to {b.Normal}, {a.Cloth} to {b.Cloth}");
                Require((a.Dye & 0xffffff) == b.Dye && a.Hide == b.Hide && a.One == b.One && a.Two == b.Two && MathF.Abs(a.Share - b.Share) < .0005f && b.Share <= .5f,
                    $"{who} is of another make at corner {i}");
            }
        }

        // foes --baked STREAMING_ASSETS INDEX_SHA256
        static void CheckBakedFoes(string root, string digest)
        {
            CheckBakedFoes(PlayerAssets.Load(Path.GetFullPath(root), digest, PeopleBytes, default).Library);
            CheckRefusals(root, digest);
        }

        // No family is worth less than another. Without one of them, or with a
        // damaged one, nobody gets as far as an island with foes nobody can see.
        static void CheckRefusals(string root, string digest)
        {
            var files = new Dictionary<string, byte[]>();
            byte[] Read(string name) => files.TryGetValue(name, out var bytes) ? bytes : files[name] = File.ReadAllBytes(Path.Combine(root, name));
            var whole = IngredientLibrary.Open(Read, digest);
            foreach (var entry in whole.Entries)
            {
                byte[] torn = (byte[])Read(entry.Path).Clone();
                torn[torn.Length / 2] ^= 1;
                foreach (var (what, bytes) in new[] { ("without its ", null), ("with damaged ", torn), ("with half of its ", torn.Take(torn.Length / 2).ToArray()) })
                {
                    var game = IngredientLibrary.Open(name => name == entry.Path ? bytes ?? throw new InvalidDataException(name) : Read(name), digest);
                    Reject(() => game.Load(entry.Family), $"a library {what}{entry.Family}");
                    if (entry.Family == "foes") Reject(() => PlayerAssets.Preload(game, PeopleBytes, default), $"a game {what}{entry.Family}");
                }
            }
        }

        // What lies in the content is what the forms describe today. Somebody
        // who changes a form, and gets by without a new bake, ends here.
        static void CheckBakedFoes(IngredientLibrary library)
        {
            var baked = library.Load("foes");
            var clock = Stopwatch.StartNew();
            double read = 0, grew = 0;
            for (var kind = (FoeKind)0; kind < FoeKind.Count; kind++)
            {
                clock.Restart();
                Flesh near = FoesForms.Grown(kind), far = FoesForms.Distant(kind);
                read += clock.Elapsed.TotalMilliseconds;
                Require((near != null) == FoesForms.Has(kind) && (far != null) == FoesForms.Has(kind), $"{kind} has no body in the content");
                if (near == null) continue;
                clock.Restart();
                var fresh = FoesForms.Make(kind);
                var runs = FoesStock.Pack(fresh, FoesForms.Off(fresh));
                grew += clock.Elapsed.TotalMilliseconds;
                for (int run = 0; run < runs.Length; run++)
                {
                    int[] kept = baked.Runs[(int)kind * FoesStock.Columns + run];
                    // Another processor may round the last step the other way.
                    bool same = kept.Length == runs[run].Length;
                    for (int i = 0; same && i < kept.Length; i++) same = Math.Abs((long)kept[i] - runs[run][i]) <= 1;
                    Require(same, $"the content has another {kind} than FoesForms grows (run {run}). Bake again: ./lab content NEW_DIRECTORY, or compare on the computer that baked");
                }
            }
            Console.WriteLine($"Read every foe from {library.Entries.Single(e => e.Family == "foes").Bytes / 1024} KB in {read:F0} ms. Growing them takes {grew:F0} ms.");
        }
    }
}
