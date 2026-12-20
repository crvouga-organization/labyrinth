using System;
using System.Collections.Generic;
using Labyrinth.Contracts;
using static Labyrinth.World.Geometry;

namespace Labyrinth.World
{
    internal sealed partial class BeforeTime
    {
        // Retain the actual projecting blocks. A site's rock type follows
        // the source bed even when a stream deposited it a cell downstream.
        readonly List<(int Index, RockProfile Profile)> rocks = new List<(int, RockProfile)>();
        readonly List<Point> benches = new List<Point>();

        void SurveyStone()
        {
            for (int i = 0; i < land.Sites.Count; i++)
            {
                var s = land.Sites[i];
                if (s.Kind is not (Feature.Boulder or Feature.Outcrop)) continue;
                // Include the farthest corner of the building window,
                // the apron, and the entire search radius for the outposts.
                if (s.At.Distance(Frame.Origin) > 310 + s.Radius) continue;
                rocks.Add((i, new RockProfile(s, Frame, land)));
            }
        }

        // Charge for splitting and moving projecting stone in addition
        // to the soil cut. A tapered volume suffices for comparing bids.
        internal float Dressing(Point p)
        {
            float work = 0;
            foreach (var item in rocks)
            {
                var rock = item.Profile;
                if (!Intersects(rock, p, East, 6, 6)) continue;
                work += rock.Radius * rock.Width * rock.Height * 1.5f *
                        (1 + land[land.Sites[item.Index].Source].Resistance / 255f);
            }
            return work;
        }

        internal void Bench(Point p) => benches.Add(p);

        void Excavate()
        {
            foreach (var item in rocks)
            {
                var rock = item.Profile;
                bool foundation = false, access = false;
                foreach (Point p in benches)
                    if (Intersects(rock, p, East, 6, 6)) { foundation = true; break; }
                // Boundary walls straddle the edge of the level bench.
                // Include the projecting toe and the ends of short jambs.
                if (!foundation)
                    foreach (var wall in Plan.Walls)
                    {
                        if (!Intersects(rock, wall.Center, East, wall.Half.X, wall.Half.Z)) continue;
                        foundation = true;
                        break;
                    }
                if (!foundation)
                    foreach (var s in sites)
                    {
                        if (s.Kind is not (Feature.Bridge or Feature.Watchtower or Feature.Shrine)) continue;
                        var slab = new HistoricalSlab(s, Frame);
                        if (!slab.Pier && rock.Top < slab.Bottom) continue;
                        if (!Intersects(rock, slab.Center, slab.Along, slab.Half.X, slab.Half.Z)) continue;
                        foundation = true;
                        break;
                    }
                if (!foundation)
                    foreach (var road in roads)
                    {
                        Point d = road.B - road.A;
                        if (!Intersects(rock, (road.A + road.B) * 0.5f, d.Unit, d.Length / 2, 1.6f)) continue;
                        access = true;
                        break;
                    }
                if (!foundation && !access) continue;
                var cut = land.Sites[item.Index];
                cut.Kind = Feature.Quarry;
                cut.Why = foundation ? Cause.Foundation : Cause.Access;
                cut.Parent = item.Index + 1;
                cut.From = Epoch.Land;
                cut.Source = cut.Cell;
                sites.Add(cut);
            }
        }

        internal static bool Intersects(RockProfile rock, Point p, Point axis, float length, float width) =>
            rock.Intersects(p, axis, length, width);
    }
}
