using System;
using System.Collections.Generic;
using Labyrinth.Contracts;

namespace Labyrinth.Life
{
    public sealed partial class Village
    {
        // The destination in the checkpoint is the next measured footway
        // point. Re-enter the walk there after a greeting or a detour.
        sealed class CounterWalk
        {
            public readonly IReadOnlyList<Point> Steps;
            public readonly float[] Distance;
            public readonly Dictionary<Point, int> Index = new Dictionary<Point, int>();
            public float Length => Distance[Steps.Count - 1];

            public CounterWalk(ISettlement town, Home home)
            {
                Steps = town.ToCounter;
                if (Steps.Count < 2 || !Steps[0].Equals(home.Approach) ||
                    !Steps[Steps.Count - 1].Equals(town.Port.Seller))
                    throw new ArgumentException("Counter route misses the attendant or seller");
                Distance = new float[Steps.Count];
                for (int i = 0; i < Steps.Count; i++)
                {
                    Index.Add(Steps[i], i);
                    if (i > 0) Distance[i] = Distance[i - 1] + Steps[i].Distance(Steps[i - 1]);
                }
            }
        }

        readonly CounterWalk counter;

        void FollowCounter(ref Resident r, Mind m)
        {
            int i = counter.Index[r.Destination];
            bool closing = r.Errand == Errand.Close;
            if (!closing)
            {
                // Leave time for the return journey on the seller's side of
                // the stall. A stocked box can still take a payment overnight.
                float left = (Rules.Dusk - Clock) * Dt;
                float home = counter.Distance[i] * 1.45f / (m.Pace * m.Tempo) + 12;
                if (Stock == 0 || left <= home)
                {
                    closing = true;
                    Assign(ref r, m, Errand.Close, r.Destination);
                }
            }
            int end = closing ? 0 : counter.Steps.Count - 1;
            int stride = closing ? -1 : 1;
            while (i != end && r.Position.Distance(counter.Steps[i]) < 0.23f) i += stride;
            r.Destination = counter.Steps[i];
            float reach = i == end && !closing ? 0.17f : 0.045f;
            if (!Walk(ref r, m, r.Destination, reach) || i != end) return;
            if (closing)
            {
                if (Stock > 0 && m.Hunger >= 20 * Hz && Fits(r, m, Errand.Inn, 0))
                    Assign(ref r, m, Errand.Inn);
                else if (Clock < Rules.Dusk && Fits(r, m, Errand.Market, 0))
                    Next(ref r, m);
                else Assign(ref r, m, Errand.Bed, r.Home.Bed);
            }
            else if (Contact(r, island.Port.Seller, reach)) Service(ref r, m);
        }
    }
}
