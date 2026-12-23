using System;
using System.Threading.Tasks;
using Labyrinth.Art;
using Labyrinth.Contracts;
using Labyrinth.Rendering;

namespace Labyrinth.Baking
{
    // Grows the body of every kind of foe, near and from far off, and writes
    // what the game reads. No seed and no island has a say in it.
    internal static class FoeNursery
    {
        internal static IngredientFamily Grow()
        {
            var runs = new int[FoesStock.Runs][];
            Array.Fill(runs, Array.Empty<int>());
            Parallel.For(0, (int)FoeKind.Count, new ParallelOptions { MaxDegreeOfParallelism = 4 }, k =>
            {
                var near = FoesForms.Make((FoeKind)k);
                if (near != null) FoesStock.Pack(near, FoesForms.Off(near)).CopyTo(runs, k * FoesStock.Columns);
            });
            return new IngredientFamily(runs: Packing.Runs(runs));
        }
    }
}
