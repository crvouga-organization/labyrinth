using System;
using Labyrinth.World;
using static Labyrinth.Checks.Program;

namespace Labyrinth.Checks
{
    internal static partial class WorldSuite
    {
        static partial void CheckRouteFrontier()
        {
            // Fill past several heap growths. Compare with an independent
            // tuple sort, including dry routes tied at the same cost and
            // drainage cells whose beds are below the datum.
            const int count = 4099;
            var open = new Frontier(count);
            var expected = new (int priority, int vertex)[count];
            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = count - 1; i >= 0; i--)
                {
                    int band = (i + pass) % 17;
                    int price = band == 0 ? int.MinValue : band == 1 ? int.MaxValue : band - 9;
                    open.Offer(i, int.MaxValue);
                    open.Offer(i, price);
                    open.Offer(i, int.MaxValue);
                    expected[i] = (price, i);
                }
                Require(open.Count == count, "A repeated offer duplicated or lost a vertex");
                Array.Sort(expected);
                // Early arrival leaves a partly filled frontier to reuse.
                int take = pass == 0 ? count / 3 : count;
                for (int i = 0; i < take; i++)
                    Require(open.Take() == expected[i].vertex, "Changed priority or tie order");
                Require(open.Count == count - take, "Lost a pending vertex");
                open.Clear();
                Require(open.Count == 0, "Stale route frontier");
            }
        }
    }
}
