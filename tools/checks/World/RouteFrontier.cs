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
            var scratch = new Travel.Workspace();
            var open = scratch.Open(count);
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
                open = scratch.Open(count);
                Require(open.Count == 0, "Stale route frontier");
            }
            open.Offer(count - 1, 0);
            open = scratch.Open(3);
            Require(open.Count == 0, "A smaller route inherited a pending vertex");
            open.Offer(1, -1);
            open = scratch.Open(count + 1);
            open.Offer(count, 1);
            Require(open.Count == 1 && open.Take() == count, "A larger route lost its last vertex");

            // A shorter walk can temporarily put a dirty cell outside
            // the active rectangle. It must be clear when it reappears.
            var fields = new[] { scratch.Bank, scratch.Market, scratch.Walk, scratch.Country, scratch.Reverse };
            foreach (var field in fields)
            {
                field.Prepare(9);
                field.State[8] = 3;
                field.Height[8] = field.Effort[8] = 1;
                field.Previous[8] = field.Cost[8] = 7;
            }
            foreach (var field in fields)
            {
                Require(field.State[8] == 3, "One route overwrote a different field");
                field.Prepare(4);
                field.Prepare(9);
                Require(field.State[8] == 0 && field.Height[8] == 0 && field.Effort[8] == 0 &&
                        field.Cost[8] == 0 && field.Previous[8] == 0, "Stale route measurement or predecessor");
            }
        }
    }
}
