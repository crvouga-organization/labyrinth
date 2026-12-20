using System;
using System.Collections.Generic;
using System.Linq;
using Labyrinth.Contracts;
using static Labyrinth.Checks.Program;

namespace Labyrinth.Checks
{
    internal static partial class WorldSuite
    {
        // A second observer sees only v1 player-space facts. Half-metre
        // samples and different body margins exercise both ends of each
        // stroke without consulting the survey's construction graph.
        sealed class Walks
        {
            const byte Blocked = 1, Lock = 2, Shortcut = 4, Sluice = 8;
            readonly int width;
            readonly Point origin;
            readonly float[] height;
            readonly byte[] obstacles;
            readonly int[] queue, walked;
            readonly float clearance;
            readonly int[] step;

            internal Walks(IIsland land, List<Point> bounds, float clearance)
            {
                this.clearance = clearance;
                origin = new Point(MathF.Floor(bounds.Min(p => p.X)) - 12, MathF.Floor(bounds.Min(p => p.Z)) - 12);
                width = (int)MathF.Ceiling(2 * (bounds.Max(p => p.X) - origin.X + 12));
                int rows = (int)MathF.Ceiling(2 * (bounds.Max(p => p.Z) - origin.Z + 12));
                step = new[] { 1, -1, width, -width };
                int n = checked(rows * width);
                height = new float[n];
                obstacles = new byte[n];
                queue = new int[n];
                walked = new int[n];
                var bridge = land.Port.Bridge;
                var rails = new BridgeRails(bridge);
                for (int i = 0; i < n; i++)
                {
                    Point p = origin + new Point(i % width, i / width) * 0.5f;
                    if (rails.Crosses(p, p, clearance)) { obstacles[i] = Blocked; continue; }
                    if (bridge.Contains(p))
                    {
                        height[i] = bridge.Top;
                        if (MathF.Abs(p.Z - bridge.Center.Z) + clearance > bridge.Half.Z) obstacles[i] = Blocked;
                        continue;
                    }
                    var s = land.Sample(p);
                    height[i] = s.Y;
                    if (s.Depth > 0.01f) obstacles[i] = Blocked;
                }
                foreach (var b in land.Walls) Add(b.Center, b.Half, Blocked);
                foreach (var home in land.Plots) Add(home.Walls.Center, home.Walls.Half, Blocked);
                foreach (var stem in land.Trees) Add(stem.At, new Point(0.35f, 0.35f), Blocked);
                if (land is ISettlement town)
                {
                    foreach (var part in MillShaft.Contacts(town))
                        Add(part.Box.Center, part.Box.Half, Blocked);
                    var p = town.Port;
                    if (p.Supplier != Supplier.TradingBoat)
                    {
                        bool shop = p.Supplier == Supplier.Shop;
                        Add(p.Seller + (p.Counter - p.Seller).Unit * (shop ? 0.74f : 0.65f),
                            new Point(shop ? 0.228f : 0.332f, 0.487f), Blocked);
                    }
                }
                else Add(land.Port.Wheel, new Point(1, 1), Blocked);
                Add(land.Port.Well, Wellhead.Bounds, Blocked);
                Add(land.Port.Beacon, QuayFitting.LightHalf, Blocked);
                Door(land.Works.Lock, Lock);
                Door(land.Works.Shortcut, Shortcut);
                Door(land.Works.Sluice, Sluice);
            }

            void Door(Portal p, byte state)
            {
                var half = p.Outward.X == 0 ? new Point(p.HalfWidth, 0.2f) : new Point(0.2f, p.HalfWidth);
                Add(p.Center, half, state);
            }

            void Add(Point at, Point size, byte flags)
            {
                var center = (at - origin) * 2;
                var half = (size + new Point(clearance, clearance)) * 2;
                int left = Math.Max(1, (int)MathF.Ceiling(center.X - half.X));
                int right = Math.Min(width - 2, (int)MathF.Floor(center.X + half.X));
                if (left > right) return;
                int bottom = Math.Max(1, (int)MathF.Ceiling(center.Z - half.Z));
                int top = Math.Min(height.Length / width - 2, (int)MathF.Floor(center.Z + half.Z));
                for (int z = bottom; z <= top; z++)
                for (int x = left; x <= right; x++) obstacles[z * width + x] |= flags;
            }

            int Index(Point p) => (int)MathF.Round((p.X - origin.X) * 2) +
                                  (int)MathF.Round((p.Z - origin.Z) * 2) * width;

            void Depart(Point start, byte open)
            {
                int first = Index(start);
                Require((obstacles[first] & ~open) == 0, $"Footing blocked at {start}");
                Array.Fill(walked, -1);
                queue[0] = first;
                walked[first] = 0;
                int count = 1;
                for (int k = 0; k < count; k++)
                {
                    int i = queue[k];
                    if (i < width || i >= height.Length - width || i % width == 0 || i % width == width - 1) continue;
                    foreach (int delta in step)
                    {
                        int j = i + delta;
                        if (walked[j] < 0 && (obstacles[j] & ~open) == 0 && MathF.Abs(height[i] - height[j]) <= 0.34f)
                        {
                            walked[j] = walked[i] + 1;
                            queue[count++] = j;
                        }
                    }
                }
            }

            int Steps(Point p) => walked[Index(p)];

            bool CanStand(Point p)
            {
                int i = Index(p);
                return walked[i] >= 0 || step.Any(d => walked[i + d] >= 0);
            }

            internal static int District(IIsland island)
            {
                var work = island.Works;
                var ring = new Walks(island, island.Walls.Select(b => b.Center).ToList(), 0.81f);
                Point apron = work.Entrance.Along(-4);
                ring.Depart(apron, 0);
                Require(ring.CanStand(work.Pan) && ring.CanStand(work.Ballast) &&
                        !ring.CanStand(work.Plate) && !ring.CanStand(work.Chest),
                        $"Failed lower court on {island.Seed}");
                int before = ring.walked.Count(n => n >= 0);
                ring.Depart(apron, Lock);
                int added = (ring.walked.Count(n => n >= 0) - before) / 4;
                Require(ring.CanStand(work.Plate) && ring.CanStand(work.Barrel) && ring.CanStand(work.Fruit) &&
                        !ring.CanStand(work.Latch) && !ring.CanStand(work.Chest), $"Failed upper court on {island.Seed}");
                ring.Depart(apron, Lock | Sluice);
                int full = ring.Steps(work.Chest);
                ring.Depart(work.Chest, Shortcut | Sluice);
                int direct = ring.Steps(apron);
                ring.Depart(apron, Shortcut | Sluice);
                Require(full > direct && direct > 0 && direct == ring.Steps(work.Chest),
                        $"Failed two-way shortcut on {island.Seed} ({full}/{direct} steps)");

                var farm = island.Farm;
                var port = island.Port;
                var publicWay = island.Plots.Select(x => x.Door).ToList();
                publicWay.AddRange(new[] { port.Landing, new Wellhead(island).Stance, port.Exit, port.Counter, port.Seller, port.Market,
                    farm.Gate, farm.Near, farm.Crop, farm.Far, farm.Pasture, farm.Shelter, farm.Drink });
                if (island is ISettlement settled)
                {
                    publicWay.Add(settled.FarmTrailhead);
                    publicWay.AddRange(settled.Grazing);
                    publicWay.AddRange(settled.Homes.Select(r => r.Approach));
                    publicWay.AddRange(settled.Homes.Select(r => r.Workplace));
                }
                var town = new Walks(island, publicWay, 0.48f);
                town.Depart(port.Landing + new Point(0, 1), 0);
                for (int j = 0; j < publicWay.Count; j++)
                    Require(town.CanStand(publicWay[j]), $"Disconnected address {j}/{island.Plots.Count} " +
                        $"on {island.Seed} at {publicWay[j]}");
                return added;
            }
        }
    }
}
