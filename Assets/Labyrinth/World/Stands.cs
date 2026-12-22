using System;
using System.Collections.Generic;
using Labyrinth.Contracts;

namespace Labyrinth.World
{
    // The district observer walks half-metre cells and will not step more than
    // 0.34 m. A route search on one-metre cells can stop 2.6 m short of a stand
    // and still call it connected. Reject that landing before it is sealed.
    static class Stands
    {
        const byte Blocked = 1;
        const float Clearance = 0.48f, Rise = 0.34f;

        internal static void Require(ISettlement town)
        {
            var points = new List<Point>();
            foreach (var plot in town.Plots) points.Add(plot.Door);
            var port = town.Port;
            var farm = town.Farm;
            points.Add(port.Landing);
            var well = new Wellhead(town);
            points.Add(well.Stance);
            points.Add(port.Exit);
            points.Add(port.Counter);
            points.Add(port.Seller);
            points.Add(port.Market);
            points.Add(farm.Gate);
            points.Add(farm.Near);
            points.Add(farm.Crop);
            points.Add(farm.Far);
            points.Add(farm.Pasture);
            points.Add(farm.Shelter);
            points.Add(farm.Drink);
            points.Add(town.FarmTrailhead);
            foreach (var at in town.Grazing) points.Add(at);
            foreach (var home in town.Homes)
            {
                points.Add(home.Approach);
                points.Add(home.Workplace);
            }

            float minX = points[0].X, maxX = minX, minZ = points[0].Z, maxZ = minZ;
            for (int i = 1; i < points.Count; i++)
            {
                Point p = points[i];
                minX = Scalar.Min(minX, p.X); maxX = Scalar.Max(maxX, p.X);
                minZ = Scalar.Min(minZ, p.Z); maxZ = Scalar.Max(maxZ, p.Z);
            }
            var origin = new Point(MathF.Floor(minX) - 12, MathF.Floor(minZ) - 12);
            int width = (int)MathF.Ceiling(2 * (maxX - origin.X + 12));
            int rows = (int)MathF.Ceiling(2 * (maxZ - origin.Z + 12));
            int n = checked(rows * width);
            var height = new float[n];
            var obstacles = new byte[n];
            var bridge = port.Bridge;
            var rails = new BridgeRails(bridge);
            for (int i = 0; i < n; i++)
            {
                Point p = origin + new Point(i % width, i / width) * 0.5f;
                if (rails.Crosses(p, p, Clearance)) { obstacles[i] = Blocked; continue; }
                if (bridge.Contains(p))
                {
                    height[i] = bridge.Top;
                    if (Scalar.Abs(p.Z - bridge.Center.Z) + Clearance > bridge.Half.Z) obstacles[i] = Blocked;
                    continue;
                }
                var s = town.Sample(p);
                height[i] = s.Y;
                if (s.Depth > 0.01f) obstacles[i] = Blocked;
            }
            foreach (var b in town.Walls) Block(origin, width, rows, obstacles, b.Center, b.Half);
            foreach (var home in town.Plots) Block(origin, width, rows, obstacles, home.Walls.Center, home.Walls.Half);
            foreach (var stem in town.Trees) Block(origin, width, rows, obstacles, stem.At, new Point(0.35f, 0.35f));
            foreach (var part in MillShaft.Contacts(town))
                Block(origin, width, rows, obstacles, part.Box.Center, part.Box.Half);
            if (port.Supplier != Supplier.TradingBoat)
            {
                bool shop = port.Supplier == Supplier.Shop;
                Point axis = (port.Counter - port.Seller).Unit;
                Block(origin, width, rows, obstacles,
                    port.Seller + axis * (shop ? 0.74f : 0.65f),
                    new Point(shop ? 0.228f : 0.332f, 0.487f));
            }
            Block(origin, width, rows, obstacles, well.Center, Wellhead.Bounds);
            Block(origin, width, rows, obstacles, port.Beacon, QuayFitting.LightHalf);
            for (int i = 0; i <= QuayFitting.Piles; i++)
            {
                var foot = Travel.PierFoot(port.Landing, i);
                Block(origin, width, rows, obstacles, foot.Center, foot.Half);
            }
            Door(origin, width, rows, obstacles, town.Works.Lock);
            Door(origin, width, rows, obstacles, town.Works.Shortcut);
            Door(origin, width, rows, obstacles, town.Works.Sluice);

            int Index(Point p) => (int)MathF.Round((p.X - origin.X) * 2) +
                                  (int)MathF.Round((p.Z - origin.Z) * 2) * width;
            var walked = new int[n];
            Array.Fill(walked, -1);
            var queue = new int[n];
            int first = Index(port.Landing + new Point(0, 1));
            SiteRejected.Unless((uint)first < (uint)n && obstacles[first] == 0, "Footing blocked at the landing");
            walked[first] = 0;
            queue[0] = first;
            int count = 1;
            for (int k = 0; k < count; k++)
            {
                int i = queue[k];
                if (i < width || i >= n - width || i % width == 0 || i % width == width - 1) continue;
                foreach (int delta in new[] { 1, -1, width, -width })
                {
                    int j = i + delta;
                    if (walked[j] < 0 && obstacles[j] == 0 && Scalar.Abs(height[i] - height[j]) <= Rise)
                    {
                        walked[j] = walked[i] + 1;
                        queue[count++] = j;
                    }
                }
            }
            bool Stand(Point p)
            {
                int i = Index(p);
                if ((uint)i >= (uint)n) return false;
                if (walked[i] >= 0) return true;
                int col = i % width;
                return col < width - 1 && walked[i + 1] >= 0 || col > 0 && walked[i - 1] >= 0 ||
                       i + width < n && walked[i + width] >= 0 || i >= width && walked[i - width] >= 0;
            }
            // A dry neighbour on the flood is only useful if the final
            // step onto the apron clears the lip with a full basket.
            var apron = town.Sample(well.Stance);
            bool reached = false;
            foreach (int delta in new[] { 0, 1, -1, width, -width })
            {
                int i = Index(well.Stance) + delta;
                if (walked[i] < 0 || Scalar.Abs(height[i] - apron.Y) > Rise) continue;
                Point at = origin + new Point(i % width, i / width) * .5f;
                if (!well.Crosses(at, well.Stance, Clearance) && town.Sample((at + well.Stance) * .5f).Depth <= 0)
                {
                    reached = true;
                    break;
                }
            }
            SiteRejected.Unless(reached && apron.Depth <= 0 && well.InReach(well.Stance, apron.Y),
                                "No dry reach to the bucket");
            for (int j = 0; j < points.Count; j++)
                SiteRejected.Unless(Stand(points[j]),
                    FormattableString.Invariant($"Disconnected address {j}/{town.Plots.Count} at {points[j]}"));
        }

        static void Door(Point origin, int width, int rows, byte[] obstacles, Portal portal)
        {
            var half = portal.Outward.X == 0 ? new Point(portal.HalfWidth, 0.2f) : new Point(0.2f, portal.HalfWidth);
            Block(origin, width, rows, obstacles, portal.Center, half);
        }

        static void Block(Point origin, int width, int rows, byte[] obstacles, Point at, Point size)
        {
            var center = (at - origin) * 2;
            var half = (size + new Point(Clearance, Clearance)) * 2;
            int left = Scalar.Max(1, (int)MathF.Ceiling(center.X - half.X));
            int right = Scalar.Min(width - 2, Scalar.Floor(center.X + half.X));
            if (left > right) return;
            int bottom = Scalar.Max(1, (int)MathF.Ceiling(center.Z - half.Z));
            int top = Scalar.Min(rows - 2, Scalar.Floor(center.Z + half.Z));
            for (int z = bottom; z <= top; z++)
            for (int x = left; x <= right; x++) obstacles[z * width + x] = Blocked;
        }
    }
}
