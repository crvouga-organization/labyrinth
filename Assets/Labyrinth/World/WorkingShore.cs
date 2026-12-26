using System;
using Labyrinth.Contracts;

namespace Labyrinth.World
{
    internal static class WorkingShore
    {
        // On a short, sheltered landing a fisherman can land and split
        // the catch in one place. Price the exposed side and the extra
        // pile length against the depth alongside the unloading shutter.
        internal static Wharf Fit(Terrain terrain, Offer site)
        {
            var h = site.Harbor;
            if (h.Bays == Harbor.IssuedBays) return default;
            float best = float.NegativeInfinity;
            Wharf result = default;
            for (int side = -1; side <= 1; side += 2)
            {
                var fish = new PierHouse(h, side, true);
                if (!Seat(fish, out float bed)) continue;
                var freight = new PierHouse(h, -side, false);
                bool store = site.Shelter + .45f * site.Fisheries >= .46f && Seat(freight, out _) &&
                             (!h.Davits || Coast.FreightClear(terrain, site, freight));
                float lee = (site.Frame.North.Right * terrain.Wind.X + site.Frame.North * terrain.Wind.Z).X * side;
                float depth = Harbor.Sea - terrain.Sample(site.Frame.ToGeographic(fish.At(PierHouse.Depth + 1)), true).Y;
                float score = (store ? 1.4f : 0) + lee * .65f + MathF.Min(1.35f, depth) - .12f * bed;
                if (score <= best) continue;
                best = score;
                result = new Wharf(side, store);
            }
            return result;

            bool Seat(PierHouse house, out float depth)
            {
                var pad = house.Floor;
                float deepest = 0;
                bool fits = Settlement.Footprint(site.Frame, pad.Center, pad.Half, p =>
                {
                    var s = terrain.Sample(site.Frame.ToGeographic(p), true);
                    deepest = MathF.Max(deepest, Harbor.Deck - s.Y);
                    // The yard cannot span a raised bank or dam a stream.
                    // Deeper seams need piles longer than the local spars.
                    return deepest <= 14 && s.Y <= Harbor.Deck - .29f && s.Water <= Harbor.Deck - .25f;
                });
                depth = deepest;
                return fits;
            }
        }
    }
}
