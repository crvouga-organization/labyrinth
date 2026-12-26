using System;
using System.Collections.Generic;
using System.Threading;
using Labyrinth.Contracts;
using static Labyrinth.World.Geometry;
using static Labyrinth.World.SiteRejected;

namespace Labyrinth.World
{
    // Independent of the construction graph. In particular check the entire
    // exterior with terrain and vegetation removed. An impassable hillside or
    // a temporary prop must never be what keeps a closed district secure.
    internal static partial class Proof
    {
        internal const int MinimumFloor = 64 * 8 * 8;
        internal static (int Long, int Short, int Added) Verify(SurveyedIsland island, CancellationToken token,
                                                              bool checkArea = true)
        {
            PortFacts(island);
            if (island is ISettlement town) Residents(island, town);
            PierBeds(island);
            if (island.Atlas != null)
                Unless(Guardians.For(island).Count == 2, "Obstructed guardian refuge");
            Road(island, token);
            var w = island.Works;
            foreach (var p in new[] { w.Entrance, w.Lock, w.Shortcut, w.Sluice })
            {
                Unless(MathF.Abs(p.Outward.X) + MathF.Abs(p.Outward.Z) == 1 &&
                       p.HalfWidth == 2 && p.Center.Equals(Snap(p.Center)) &&
                       MathF.Abs(p.Base - island.Sample(p.Center).Y) < 0.02f, "Invalid aperture");
                for (int x = -1; x <= 1; x++)
                for (int z = -2; z <= 2; z++)
                {
                    Point q = p.Along(z) + p.Outward.Right * (x * 0.98f);
                    Unless(!Blocked(island, q, 0.9f) && island.Sample(q).Depth == 0, "Occupied aperture");
                }
            }
            Unless(w.Lock.Center.Distance(w.Shortcut.Center) >= 24, "Return crossing too close");
            Runway(island, w.Lock, w.Pan, w.Ballast, true);
            Runway(island, w.Sluice, w.Plate, w.Barrel, false);
            Unless((w.Latch - w.Sluice.Center).Dot(w.Sluice.Outward) > 0 &&
                   (w.Chest - w.Sluice.Center).Dot(w.Sluice.Outward) > Harbor.Reach, "Wrong side of sluice");
            token.ThrowIfCancellationRequested();
            var field = new Passage(island);
            var walk = field.Check(token);
            Unless(!checkArea || walk.Added >= MinimumFloor, "Insufficient newly reachable dry floor");
            return walk;
        }

        static void PortFacts(SurveyedIsland i)
        {
            var p = i.Port;
            var f = i.Farm;
            Unless(i.Bays.Count >= Reservation.Required && i.CountryMetres >= 90, "Missing country");
            foreach (var b in i.Bands)
                Unless(b.Connected >= 60 && b.Branches >= 12 && b.Courts >= 2 && b.Crossing >= 24 &&
                       b.Depth >= 80, "Insufficient band capacity");
            Unless(i.Plots.Count >= 6 && i.Plots[0].Use == Trade.Mill && i.Plots[1].Use == Trade.Inn &&
                   (uint)f.Farmer < i.Plots.Count && i.Plots[f.Farmer].Use == Trade.Grain, "Missing work address");
            Unless(i.History.Count == Settlement.Generations &&
                   i.History[i.History.Count - 1].Houses == i.Plots.Count &&
                   p.Abandoned == (i.History[i.History.Count - 1].Occupied == 0) &&
                   (!p.Abandoned || p.Supplier == Supplier.TradingBoat), "Settlement census mismatch");
            Unless(i.MillKilowatts > 0 && i.Sample(p.Wheel).Flow.Length > 0.05f &&
                   i.Sample(p.Wheel).Depth > 0.14f && i.Sample(p.Bridge.Center).Depth > 0.05f &&
                   i.Sample(p.Bridge.Center).Water < p.Bridge.Top, "Lost current or crossing");
            Unless(MathF.Abs(i.Natural(p.Landing).Y - Harbor.Deck) < 0.02f &&
                   MathF.Abs(i.Sample(p.Landing).Y - Harbor.Deck) < 0.09f &&
                   Coast.Sound(i.Land, i.Frame.ToGeographic(p.Landing),
                               new Point(-i.Frame.North.X, i.Frame.North.Z), 0.5f, p.Harbor), "Unsafe harbor");
            for (int n = 0; n < p.Harbor.Wharf.Count; n++)
            {
                var house = p.Harbor.Wharf.House(p.Harbor, n);
                var pad = house.Floor;
                Unless(Settlement.Footprint(i.Frame, pad.Center, pad.Half, at =>
                {
                    var bed = i.Sample(at);
                    return MathF.Max(bed.Water, bed.Y) < Harbor.Deck - .17f && Harbor.Deck - bed.Y <= 14.01f;
                }), "Wet or buried wharf");
                // Straight through the doorway with room for both hands.
                // Reserve a complete turning circle inside, before the bench.
                Point street = house.At(-Harbor.PierHalfWidth), turn = house.At((PierHouse.Front + PierHouse.Back) * .5f);
                foreach (var part in Wharf.Parts(p.Harbor))
                {
                    var solid = new MillPart(part.Box, part.Bottom);
                    Unless(!solid.Crosses(street, Harbor.Deck, turn, Harbor.Deck, 2 * Harbor.CargoRadius, 2.05f) &&
                           !solid.Crosses(turn, Harbor.Deck, turn, Harbor.Deck, Rules.FreightRadius, 2.05f),
                           "Blocked unloading bay");
                }
            }
            Unless(p.Seller.Distance(p.Counter) < Harbor.Reach && p.Seller.Distance(p.Counter) > 1 &&
                   i.Sample(p.Seller).Depth == 0 && i.Sample(p.Counter).Depth == 0, "Unusable supplier");
            for (int j = 0; j < i.Plots.Count; j++)
            {
                var plot = i.Plots[j];
                Point d = plot.Door - plot.Walls.Center;
                float gap = MathF.Max(MathF.Abs(d.X) - plot.Walls.Half.X, MathF.Abs(d.Z) - plot.Walls.Half.Z);
                Unless(MathF.Abs(gap - 1) < 0.01f && i.Sample(plot.Door).Depth == 0 &&
                       MathF.Abs(i.Sample(plot.Door).Y - i.Sample(plot.Walls.Center).Y) < 0.3f &&
                       !plot.Walls.Contains(p.Counter, 0.6f) && !plot.Walls.Contains(p.Seller, 0.6f),
                       "Unusable doorstep");
                for (int k = 0; k < j; k++)
                {
                    var other = i.Plots[k];
                    Point separation = plot.Walls.Center - other.Walls.Center;
                    Unless(MathF.Abs(separation.X) >= plot.Walls.Half.X + other.Walls.Half.X + 1.4f ||
                           MathF.Abs(separation.Z) >= plot.Walls.Half.Z + other.Walls.Half.Z + 1.4f,
                           "Overlapping addresses");
                }
            }
            var feet = i.Sample(f.Drink);
            var water = i.Sample(f.Water);
            Unless(feet.Depth == 0 && water.Depth >= 0.02f && water.Water > Harbor.Sea + 0.4f &&
                   f.Drink.Distance(f.Water) <= 0.68f && MathF.Abs(feet.Y - water.Water) <= 0.14f &&
                   f.Outward.Dot((f.Pasture - f.Shelter).Unit) > 0.999f, "Livestock cannot drink");
            foreach (Point q in new[] { f.Gate, f.Near, f.Crop, f.Far, f.Shelter, f.Pasture })
                Unless(i.Sample(q).Depth == 0, "Flooded holding");
            var stems = new HashSet<ulong>();
            foreach (var tree in i.Trees)
                Unless(stems.Add(tree.Identity) && Woodland.Supported(i, tree), "Invalid tree inventory");
        }

        internal static float Support(IIsland island, Point p)
        {
            var deck = island.Port.Bridge;
            if (deck.Contains(p)) return deck.Top;
            var ground = island.Sample(p);
            return ground.Depth > 0.012f ? float.NaN : ground.Y;
        }

        // The occupied ground can differ from the construction bank. The
        // full seat still needs support after weathering and later grading.
        static void PierBeds(IIsland island)
        {
            foreach (var slab in IslandRelief.For(island).Masonry)
            {
                if (!slab.Pier && slab.Kind != Feature.Bridge) continue;
                for (int side = -1; side <= 1; side += 2)
                for (int k = -4; k <= 4; k++)
                {
                    Point seat = slab.Along * (side * slab.Half.X) + slab.Along.Right * (k * slab.Half.Z / 4);
                    void Check(Point p)
                    {
                        var floor = island.Sample(p);
                        Unless(floor.Depth <= 0.01f && slab.Bottom - floor.Y < 0.1f && (slab.Pier ||
                               MathF.Abs(slab.Top - floor.Y) < 0.1f), "Unsupported pier or bridge bearing");
                    }
                    Check(slab.Center + seat);
                    if (slab.Pier) Check(slab.Center + seat.Right);
                }
            }
        }

        internal static void Road(IIsland island, CancellationToken token)
        {
            var road = island.Road;
            var masonry = IslandRelief.For(island).Masonry;
            Unless(road.Count >= 3 && road.Count <= Travel.RoadLimit && road[0].Equals(island.Port.Landing) &&
                   road[road.Count - 1].Equals(island.Works.Entrance.Center), "Wrong road endpoints");
            bool exit = false;
            float distance = 0;
            for (int k = 1; k < road.Count; k++)
            {
                token.ThrowIfCancellationRequested();
                Point a = road[k - 1], b = road[k];
                // A tower or roadside altar can stand well beyond the
                // 130 m wall window. Sweep the entire loaded segment.
                for (int j = 0; j < masonry.Count; j++)
                {
                    var pier = masonry[j];
                    if (pier.Pier)
                        Unless(!pier.Blocks(a, pier.Bottom, b, pier.Bottom, 1.05f, 2), "Pier on the road");
                }
                if (b.Equals(island.Port.Exit)) exit = true;
                float length = a.Distance(b);
                distance += length;
                Unless(length > 0 && distance <= 2000, "Invalid road length");
                int steps = (int)MathF.Ceiling(length * 4);
                Point shoulder = (b - a).Unit.Right * 0.85f;
                float last = Support(island, a);
                for (int j = 1; j <= steps; j++)
                {
                    Point p = a + (b - a) * (j / (float)steps);
                    float y = Support(island, p);
                    Unless(MathF.Abs(y - last) <= 0.58f * length / steps + 0.055f, "Wet or steep road");
                    Unless(MathF.Abs(Support(island, p - shoulder) - y) < 0.59f &&
                           MathF.Abs(Support(island, p + shoulder) - y) < 0.59f, "Lost road shoulder");
                    if (p.Squared <= 130 * 130) Unless(!Blocked(island, p, 1.05f), "Masonry on the road");
                    if (p.Distance(island.Port.Landing) < 140)
                        foreach (var lot in island.Plots) Unless(!lot.Walls.Contains(p, 1.05f), "Lot on the road");
                    last = y;
                }
            }
            Unless(exit, "Lost inland connection");
        }

        static bool Blocked(IIsland i, Point p, float radius)
        {
            foreach (var b in i.Walls) if (b.Contains(p, radius)) return true;
            return false;
        }

        static void Runway(IIsland island, Portal gate, Point pan, Point load, bool sled)
        {
            bool seated = false;
            foreach (Point start in Masonry.Berths(gate, pan, sled))
                if (start.Distance(load) < .01f) seated = true;
            Unless(seated, "Wrong stroke");
            for (int j = 0; j <= 32; j++)
            {
                Point p = pan + (load - pan) * (j / 32f);
                Unless(!Blocked(island, p, 1.2f) && MathF.Abs(island.Sample(p).Y - gate.Base) < 0.08f,
                       "Obstructed load path");
            }
        }

        sealed class Passage
        {
            const int Half = 106, Size = 2 * Half + 1, Count = Size * Size;
            const byte Entrance = 1, Lock = 2, Shortcut = 4, Sluice = 8, Solid = 16;
            static readonly int[] Step = { 1, Size, -1, -Size };
            readonly byte[] barriers = new byte[Count];
            readonly int[] queue = new int[Count], distance = new int[Count];
            readonly float[] ground = new float[Count];
            readonly IIsland world;
            readonly Works works;

            static int At(Point p) => (Round(p.Z) + Half) * Size + Round(p.X) + Half;
            internal Passage(IIsland island)
            {
                world = island;
                works = world.Works;
                Door(works.Entrance, Entrance);
                Door(works.Lock, Lock);
                Door(works.Shortcut, Shortcut);
                Door(works.Sluice, Sluice);
                foreach (var wall in world.Walls) Stamp(wall, Solid);
            }

            void Stamp(Block b, byte mask)
            {
                Point a = b.Center - b.Half, c = b.Center + b.Half;
                int x0 = Math.Max(-Half, (int)MathF.Ceiling(a.X));
                int z0 = Math.Max(-Half, (int)MathF.Ceiling(a.Z));
                for (int z = z0; z <= Half && z <= c.Z; z++)
                for (int x = x0; x <= Half && x <= c.X; x++)
                    barriers[(z + Half) * Size + x + Half] |= mask;
            }

            void Door(Portal p, byte flag)
            {
                Point size = p.Outward.X == 0 ? new Point(p.HalfWidth, 0.2f) : new Point(0.2f, p.HalfWidth);
                Stamp(new Block(p.Center, size, 0), flag);
            }

            void Flood(Point p, byte open)
            {
                Array.Fill(distance, -1);
                int start = At(p);
                Unless((barriers[start] & ~open) == 0, "Blocked court");
                distance[start] = 0;
                queue[0] = start;
                int tail = 1;
                for (int j = 0; j < tail; j++)
                {
                    int i = queue[j];
                    if (i < Size || i >= Count - Size || i % Size == 0 || i % Size == Size - 1) continue;
                    foreach (int d in Step)
                    {
                        int n = i + d;
                        if (distance[n] >= 0 || (barriers[n] & ~open) != 0 ||
                            MathF.Abs(ground[i] - ground[n]) > 0.59f) continue;
                        distance[n] = distance[i] + 1;
                        queue[tail++] = n;
                    }
                }
            }

            int To(Point p) => distance[At(p)];

            internal (int Long, int Short, int Added) Check(CancellationToken token)
            {
                Point exterior = new Point(Half - 2, Half - 2);
                Flood(exterior, 0);
                Unless(To(works.Pan) < 0 && To(works.Plate) < 0 && To(works.Chest) < 0, "Broken perimeter");
                Flood(exterior, Entrance);
                Unless(To(works.Plate) < 0 && To(works.Chest) < 0, "Lock bypass");
                Flood(exterior, Entrance | Lock | Shortcut);
                Unless(To(works.Latch) < 0 && To(works.Chest) < 0, "Sluice bypass");
                // Tag just the enclosed side of the sill. This removes the
                // entire approach, outside country and cistern from the
                // floor budget before putting any terrain restrictions back.
                Flood(works.Lock.Along(4), 0);
                Unless(To(works.Shortcut.Along(4)) >= 0 && To(exterior) < 0, "Disconnected upper crossing");
                var candidate = new bool[Count];
                for (int i = 0; i < Count; i++) candidate[i] = distance[i] >= 0;

                // Re-run on the finished floor with one metre of body, carried
                // load and turning clearance on each side. Check each opening
                // independently so the other cannot hide an obstructed return.
                foreach (var b in world.Walls)
                    Stamp(new Block(b.Center, b.Half + new Point(0.96f, 0.96f), b.Top), Solid);
                // Keep the no-bypass test above independent of freestanding
                // objects. Only the loaded walk may lose floor to a pier.
                foreach (var slab in IslandRelief.For(world).Masonry)
                    if (slab.Pier) Stamp(new Block(slab.Center, slab.Half + new Point(0.96f, 0.96f), slab.Top), Solid);
                foreach (var tree in world.Trees)
                    if (tree.At.Squared < 156 * 156)
                        Stamp(new Block(tree.At, new Point(1.25f, 1.25f), tree.Height), Solid);
                for (int i = 0; i < Count; i++)
                {
                    if ((i & 4095) == 0) token.ThrowIfCancellationRequested();
                    var s = world.Sample(new Point(i % Size - Half, i / Size - Half));
                    if (s.Depth > 0.01f) barriers[i] |= Solid;
                    ground[i] = s.Y;
                }
                Point start = works.Entrance.Along(-3);
                Flood(start, Entrance);
                Unless(To(works.Pan) > 0 && To(works.Ballast) > 0 && To(works.Plate) < 0 &&
                       To(works.Chest) < 0, "Pressure court unavailable");
                for (int i = 0; i < Count; i++) candidate[i] &= distance[i] < 0;
                Flood(start, Entrance | Lock);
                Unless(To(works.Plate) > 0 && To(works.Barrel) > 0 && To(works.Fruit) > 0 &&
                       To(works.Pen) > 0 && To(works.Den) > 0 && To(works.Chest) < 0, "Sluice court unavailable");
                int added = 0;
                for (int i = 0; i < Count; i++)
                    if (candidate[i] && distance[i] >= 0 && ground[i] >= Harbor.Sea + 0.5f) added++;
                int full = Return(start, Lock);
                int direct = Return(start, Shortcut);
                Unless(full - direct >= 24, "Shortcut saves less than 24 m");
                return (full, direct, added);
            }

            int Return(Point start, byte way)
            {
                byte open = (byte)(Entrance | Sluice | way);
                Flood(start, open);
                int length = To(works.Chest);
                Unless(length > 0 && To(works.Latch) > 0, "Unreachable coffer or latch");
                Flood(works.Chest, open);
                Unless(To(start) == length, "Loaded return blocked");
                return length;
            }
        }
    }
}
