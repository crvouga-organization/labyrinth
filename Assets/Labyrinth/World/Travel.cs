using System;
using System.Collections.Generic;
using System.Threading;
using Labyrinth.Contracts;
using static Labyrinth.World.Geometry;

namespace Labyrinth.World
{
    internal static class Travel
    {
        internal const float Load = 1.30f;
        internal const int RoadLimit = 1024, StreetLimit = 256;

        internal static void Connect(Plan plan, CancellationToken token)
        {
            var port = plan.Port;
            var farm = plan.Farm;
            var village = new Field(plan, port.Landing - new Point(150, 26),
                                    port.Landing + new Point(150, 172), 1, 0.54f);
            var stands = new[] { port.Counter, port.Seller, port.Well, port.Landing, port.Exit };
            IEnumerable<Point> Destinations()
            {
                foreach (var plot in plan.Plots)
                {
                    yield return plot.Door;
                    yield return Approach(plot); // The market shares this field for work trips.
                }
                foreach (var stand in stands) yield return stand;
                yield return farm.Gate;
                yield return farm.Pasture;
                yield return farm.Shelter;
            }
            village.Search(port.Market, null, token, Destinations());
            bool crossing = false;
            for (int i = 0; i < plan.Plots.Count; i++)
            {
                var path = village.To(plan.Plots[i].Door, "Doorstep");
                float traffic = plan.Plots[i].Use == Trade.Fish || i == farm.Farmer ? 0.82f : 0.58f;
                Walk(plan, path, 1.55f, traffic);
                foreach (Point p in path) crossing |= port.Bridge.Contains(p);
            }
            SiteRejected.Unless(crossing, "No household journeys cross the bridge");
            foreach (Point to in stands)
                Walk(plan, village.To(to, "Public stand"), 1.75f, 0.85f);
            var gate = village.To(farm.Gate, "Field gate");
            Walk(plan, gate, 1.6f, 0.72f);
            Walk(plan, village.To(farm.Pasture, "Pasture"), 1.48f, 0.61f);
            Walk(plan, village.To(farm.Shelter, "Fold"), 1.48f, 0.55f);
            Walk(plan, new[] { farm.Gate, farm.Near, farm.Crop, farm.Far }, 1.25f, 0.54f);
            Walk(plan, new[] { farm.Shelter, farm.Pasture, farm.Drink }, 1.35f, 0.65f);
            Employment(plan, village, gate, token);

            // A separate freight search charges both shoulders and the turn.
            // The road ends at the entrance. No solution or treasure route
            // influences traffic, planting, a resident or a live mechanism.
            var lane = new Field(plan, port.Landing - new Point(72, 16),
                                 port.Landing + new Point(72, 105), 1, Load);
            Point start = port.Landing + North * 2;
            lane.Search(start, port.Exit, token);
            var city = lane.To(port.Exit, "Freight lane");
            plan.Road.Add(port.Landing);
            plan.Road.AddRange(city);
            var portal = plan.Works.Entrance;
            Point end = portal.Along(-6);
            var minimum = new Point(MathF.Min(end.X, port.Exit.X), MathF.Min(end.Z, port.Exit.Z));
            var maximum = new Point(MathF.Max(end.X, port.Exit.X), MathF.Max(end.Z, port.Exit.Z));
            var room = new Point(112, 112);
            var country = new Field(plan, minimum - room, maximum + room, 2, Load);
            country.Search(port.Exit, end, token);
            var inland = country.To(end, "Loaded approach");
            for (int i = 1; i < inland.Count; i++) plan.Road.Add(inland[i]);
            plan.Road.Add(portal.Center);
            SiteRejected.Unless(plan.Road.Count <= RoadLimit, "Road exceeds chart budget");
            Walk(plan, plan.Road, 2.45f, 0.98f);
        }

        static Point Approach(Plot plot) => plot.Door - Cardinal(plot.Door - plot.Walls.Center) * 0.22f;

        static void Employment(Plan plan, Field village, List<Point> gate, CancellationToken token)
        {
            Port p = plan.Port;
            Farm f = plan.Farm;
            var mill = plan.Plots[0];
            Point loading = mill.Door + East * (2 * Math.Sign(p.Wheel.X - mill.Walls.Center.X));
            var jobs = new[] { loading, p.Market, p.Landing, p.Seller, p.Well, f.Gate };
            int count = plan.History[plan.History.Count - 1].Occupied;
            var journeys = new List<Point>[count];
            IEnumerable<Point> Homes(int trade)
            {
                for (int i = 0; i < count; i++)
                    if ((int)plan.Plots[i].Use == trade) yield return Approach(plan.Plots[i]);
            }
            for (int trade = 0; trade < jobs.Length; trade++)
            {
                Field streets = null;
                for (int id = 0; id < count; id++)
                {
                    Plot plot = plan.Plots[id];
                    if ((int)plot.Use != trade) continue;
                    if (streets == null)
                    {
                        if (jobs[trade].Equals(p.Market)) streets = village;
                        else
                        {
                            var room = new Point(18, 18);
                            Point min = p.Landing - new Point(55, 8), max = p.Landing + new Point(55, 80);
                            Point stop = jobs[trade];
                            min = new Point(MathF.Min(min.X, stop.X), MathF.Min(min.Z, stop.Z));
                            max = new Point(MathF.Max(max.X, stop.X), MathF.Max(max.Z, stop.Z));
                            streets = new Field(plan, min - room, max + room, 1, 0.54f);
                            streets.Search(stop, null, token, Homes(trade));
                        }
                    }
                    List<Point> walk = streets.To(Approach(plot), "Walk to work");
                    walk.Reverse();
                    if (plot.Use == Trade.Grain)
                    {
                        walk.Add(f.Near);
                        walk.Add(f.Crop);
                    }
                    journeys[id] = walk;
                }
            }
            Households.Settle(plan, journeys);
            // The field path starts where the route leaves the final street
            // frontage. A deserted holding keeps its track from the square.
            var track = count == 0 ? gate : journeys[f.Farmer];
            plan.FarmTrailhead = track[0];
            foreach (var point in track)
            {
                if (point.Equals(f.Gate)) break;
                foreach (var plot in plan.Plots)
                    if (plot.Walls.Contains(point, 5)) { plan.FarmTrailhead = point; break; }
            }
        }

        internal static Block Stall(Port p)
        {
            bool shop = p.Supplier == Supplier.Shop;
            Point axis = (p.Counter - p.Seller).Unit;
            return new Block(p.Seller + axis * (shop ? 0.74f : 0.65f),
                             new Point(shop ? 0.228f : 0.332f, 0.487f), 0);
        }

        static void Walk(Plan plan, IReadOnlyList<Point> points, float width, float traffic)
        {
            for (int i = 1; i < points.Count; i++) plan.Tread(points[i - 1], points[i], width, traffic);
        }

        // Dijkstra from the market for many destinations. With a single
        // destination the same costs use an admissible distance lower bound.
        sealed class Field
        {
            readonly Plan plan;
            readonly Point origin;
            readonly int step, width, rows;
            readonly float radius;
            readonly int[] delta, previous, cost;
            readonly byte[] state;
            readonly float[] height, effort;
            Point source;
            int destination = -1;
            Dictionary<Point, int> destinations;
            bool Freight => radius >= 1;

            internal Field(Plan plan, Point min, Point max, int step, float radius)
            {
                this.plan = plan;
                this.step = step;
                this.radius = radius;
                origin = new Point(MathF.Floor(min.X / step), MathF.Floor(min.Z / step)) * step;
                width = (int)MathF.Ceiling((max.X - origin.X) / step) + 1;
                rows = (int)MathF.Ceiling((max.Z - origin.Z) / step) + 1;
                int length = width * rows;
                state = new byte[length];
                height = new float[length];
                effort = new float[length];
                previous = new int[length];
                cost = new int[length];
                delta = new[] { 1, width, -1, -width, width + 1, width - 1, -width - 1, 1 - width };
                foreach (var p in plan.Plots) Obstacle(p.Walls);
                foreach (var b in plan.Walls) Obstacle(b);
                var wheel = plan.Drive;
                Obstacle(new Block(wheel.Center, new Point(wheel.HalfSpan + 0.25f, wheel.Radius + 0.1f), 0));
                if (plan.Port.Supplier != Supplier.TradingBoat) Obstacle(Stall(plan.Port));
                Obstacle(new Block(plan.Port.Beacon, new Point(2, 2), 0));
                if (Freight)
                {
                    Obstacle(new Block(plan.Port.Well, new Point(1, 1), 0));
                    Obstacle(new Block(plan.Port.Market, new Point(1.5f, 1.5f), 0));
                    Obstacle(new Block(plan.Farm.Shelter, new Point(3, 3), 0));
                    Point d = plan.Farm.Near - plan.Farm.Crop;
                    Obstacle(new Block(plan.Farm.Crop, new Point(MathF.Abs(d.X) + 4, MathF.Abs(d.Z) + 4), 0));
                }
            }

            void Obstacle(Block b)
            {
                var center = (b.Center - origin) * (1f / step);
                float a = (b.Half.X + radius) / step, c = (b.Half.Z + radius) / step;
                int x0 = Math.Max(0, (int)MathF.Ceiling(center.X - a));
                int z0 = Math.Max(0, (int)MathF.Ceiling(center.Z - c));
                for (int z = z0; z < rows && z <= center.Z + c; z++)
                for (int x = x0; x < width && x <= center.X + a; x++)
                    state[z * width + x] = 1;
            }

            Point PointAt(int index) => origin + new Point(index % width, index / width) * step;
            int Index(Point p) => Round((p.X - origin.X) / step) + Round((p.Z - origin.Z) / step) * width;

            bool Visit(int i)
            {
                if (state[i] != 0) return state[i] == 2;
                state[i] = 1;
                if (i < width || i >= state.Length - width || i % width == 0 || i % width == width - 1)
                    return false;
                var p = PointAt(i);
                var ground = plan.Sample(p);
                var bridge = plan.Port.Bridge;
                if (bridge.Contains(p))
                {
                    if (MathF.Abs(p.Z - bridge.Center.Z) > bridge.Half.Z - radius) return false;
                    height[i] = bridge.Top;
                    effort[i] = 1;
                }
                else
                {
                    if (ground.Depth > 0 || ground.Y < Harbor.Sea + 0.14f) return false;
                    if (Freight)
                    {
                        foreach (var axis in Axes)
                        {
                            var q = p + axis * radius;
                            var s = plan.Sample(q);
                            if (!bridge.Contains(q) && (s.Depth > 0 || MathF.Abs(s.Y - ground.Y) > radius * 0.6f))
                                return false;
                        }
                    }
                    height[i] = ground.Y;
                    effort[i] = 1 + (1 - ground.Wear) * (0.18f + ground.Cover * 0.67f + ground.Flood * 1.6f);
                }
                state[i] = 2;
                return true;
            }

            int Closest(Point p, bool reached)
            {
                int center = Index(p), result = -1;
                float best = 2.6f * 2.6f;
                for (int z = -2; z <= 2; z++)
                for (int x = -2; x <= 2; x++)
                {
                    int i = center + x + z * width;
                    if ((uint)i >= state.Length || (reached && cost[i] == 0)) continue;
                    float distance = (p - PointAt(i)).Squared;
                    if (distance < best && Visit(i)) { result = i; best = distance; }
                }
                return result;
            }

            internal void Search(Point from, Point? to, CancellationToken token, IEnumerable<Point> stops = null)
            {
                source = from;
                int start = Closest(from, false);
                if (to.HasValue) destination = Closest(to.Value, false);
                SiteRejected.Unless(start >= 0 && (!to.HasValue || destination >= 0), "No clear route shoulder");
                // Positive edge costs make each popped Dijkstra path final.
                // If a nearest legal point cannot be reached, exhaust the field
                // so Closest still sees every reachable alternative in order.
                HashSet<int> remaining = null;
                if (stops != null)
                {
                    destinations = new Dictionary<Point, int>();
                    foreach (Point stop in stops) destinations[stop] = Closest(stop, false);
                    remaining = new HashSet<int>(destinations.Values);
                }
                var open = new Frontier(state.Length);
                open.Offer(start, 0);
                previous[start] = -1;
                cost[start] = 1;
                int visited = 0;
                while (open.Count != 0)
                {
                    if ((visited++ & 1023) == 0) token.ThrowIfCancellationRequested();
                    int i = open.Take();
                    if (i == destination) return;
                    if (remaining != null && remaining.Remove(i) && remaining.Count == 0) return;
                    for (int d = 0; d < delta.Length; d++)
                    {
                        int n = i + delta[d];
                        if (!Visit(n)) continue;
                        if (d >= 4 && (!Visit(i + delta[d - 4]) || !Visit(i + delta[(d - 3) % 4]))) continue;
                        float length = d < 4 ? step : step * 1.41421356f;
                        float rise = MathF.Abs(height[i] - height[n]);
                        if (rise > (Freight ? 0.43f : 0.62f) * length) continue;
                        int total = cost[i] + Round(1000 * (length * effort[n] + 3.8f * rise * rise / length + 0.64f * rise));
                        if (cost[n] != 0 && total >= cost[n]) continue;
                        previous[n] = i;
                        cost[n] = total;
                        int lower = destination < 0 ? 0 : (int)(PointAt(n).Distance(PointAt(destination)) * 999);
                        open.Offer(n, total + lower);
                    }
                }
                destinations = null;
                if (destination >= 0) throw new SiteRejected(step == 1 ? "Impassable cart lane" : "No dry route into the hills");
            }

            internal List<Point> To(Point target, string name)
            {
                int i = destination >= 0 ? destination :
                    destinations != null ? destinations[target] : Closest(target, true);
                if (i < 0) throw new SiteRejected(name + " disconnected");
                var path = new List<Point> { target };
                while (i >= 0)
                {
                    var q = PointAt(i);
                    if (!q.Equals(path[path.Count - 1])) path.Add(q);
                    i = previous[i];
                }
                if (!source.Equals(path[path.Count - 1])) path.Add(source);
                path.Reverse();
                // Reduce only collinear samples. A bend may be holding an
                // entire loaded shoulder clear of a wet bank or a building.
                int keep = 1;
                for (int j = 1; j + 1 < path.Count; j++)
                    if (Segment(path[j], path[keep - 1], path[j + 1]) > 0.015f)
                        path[keep++] = path[j];
                if (path.Count > 1) path[keep++] = path[path.Count - 1];
                if (path.Count > keep) path.RemoveRange(keep, path.Count - keep);
                return path;
            }
        }
    }
}
