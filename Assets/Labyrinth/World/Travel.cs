using System;
using System.Collections.Generic;
using System.Threading;
using Labyrinth.Contracts;
using static Labyrinth.World.Geometry;

namespace Labyrinth.World
{
    internal static partial class Travel
    {
        internal const float Load = 1.30f;
        internal const int RoadLimit = 1024, StreetLimit = 256;

        internal static void Connect(Plan plan, CancellationToken token, TownSurvey town = null)
        {
            var port = plan.Port;
            var farm = plan.Farm;
            var village = new Field(plan, port.Landing - new Point(150, 26),
                                    port.Landing + new Point(150, 172), 1, 0.54f, town);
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
            void Journey(IReadOnlyList<Point> path, float width, float traffic)
            {
                if (town == null) Walk(plan, path, width, traffic);
                else town.Walk(path, TownSurvey.Present, width, port.Abandoned ? 0.18f * traffic : traffic);
            }
            bool crossing = false;
            for (int i = 0; i < plan.Plots.Count; i++)
            {
                var path = village.To(plan.Plots[i].Door, "Doorstep");
                float traffic = plan.Plots[i].Use == Trade.Fish || i == farm.Farmer ? 0.82f : 0.58f;
                if (town == null || i < plan.History[Settlement.Generations - 1].Occupied || port.Abandoned)
                    Journey(path, 1.55f, traffic);
                if (town == null)
                    foreach (Point p in path) crossing |= port.Bridge.Contains(p);
            }
            if (town == null) SiteRejected.Unless(crossing, "No household journeys cross the bridge");
            foreach (Point to in stands)
                Journey(village.To(to, "Public stand"), 1.75f, 0.85f);
            var gate = village.To(farm.Gate, "Field gate");
            Journey(gate, 1.6f, 0.72f);
            Journey(village.To(farm.Pasture, "Pasture"), 1.48f, 0.61f);
            Journey(village.To(farm.Shelter, "Fold"), 1.48f, 0.55f);
            Journey(new[] { farm.Gate, farm.Near, farm.Crop, farm.Far }, 1.25f, 0.54f);
            Journey(new[] { farm.Shelter, farm.Pasture, farm.Drink }, 1.35f, 0.65f);
            Employment(plan, village, gate, token, town);

            // A separate freight search charges both shoulders and the turn.
            // The road ends at the entrance. No solution or treasure route
            // influences traffic, planting, a resident or a live mechanism.
            var lane = new Field(plan, port.Landing - new Point(72, 16),
                                 port.Landing + new Point(72, 105), 1, Load, town);
            Point start = port.Landing + North * 2;
            lane.Search(start, port.Exit, token);
            var city = lane.To(port.Exit, "Freight lane");
            plan.Road.Add(port.Landing);
            plan.Road.AddRange(city);
            var portal = plan.Works.Entrance;
            Point end = portal.Along(-6);
            var minimum = new Point(MathF.Min(end.X, port.Exit.X), MathF.Min(end.Z, port.Exit.Z));
            var maximum = new Point(MathF.Max(end.X, port.Exit.X), MathF.Max(end.Z, port.Exit.Z));
            var room = town == null ? new Point(112, 112) : new Point(180, 180);
            var country = new Field(plan, minimum - room, maximum + room, 2, Load, town);
            country.Search(port.Exit, end, token);
            var inland = country.To(end, "Loaded approach");
            for (int i = 1; i < inland.Count; i++) plan.Road.Add(inland[i]);
            plan.Road.Add(portal.Center);
            SiteRejected.Unless(plan.Road.Count <= RoadLimit, "Road exceeds chart budget");
            if (town == null) Walk(plan, plan.Road, 2.45f, 0.98f);
            else
            {
                town.Walk(plan.Road, TownSurvey.Present, 2.45f, port.Abandoned ? 0.32f : 0.98f);
                SiteRejected.Unless(town.FirstCrossing > 0, "No household or supply journey needed the span");
            }
        }

        static Point Approach(Plot plot) => plot.Door - Cardinal(plot.Door - plot.Walls.Center) * 0.22f;

        static void Employment(Plan plan, Field village, List<Point> gate, CancellationToken token, TownSurvey town)
        {
            Port p = plan.Port;
            Farm f = plan.Farm;
            var mill = plan.Plots[0];
            Point loading = mill.Door + East * (2 * Math.Sign(p.Wheel.X - mill.Walls.Center.X));
            var jobs = new[] { loading, p.Market, p.Landing, p.Seller, p.Well, f.Gate };
            int count = plan.History[plan.History.Count - 1].Occupied;
            var journeys = new List<Point>[count];
            Point Station(int id) => town == null ? jobs[(int)plan.Plots[id].Use] : town.Jobs[id].Station;
            IEnumerable<Point> Homes(Point stop)
            {
                for (int i = 0; i < count; i++)
                    if (Station(i).Equals(stop)) yield return Approach(plan.Plots[i]);
            }
            for (int first = 0; first < count; first++)
            {
                if (journeys[first] != null) continue;
                Point stop = Station(first);
                Field streets = village;
                if (!stop.Equals(p.Market))
                {
                    var room = new Point(18, 18);
                    Point min = p.Landing - new Point(55, 8), max = p.Landing + new Point(55, 80);
                    min = new Point(MathF.Min(min.X, stop.X), MathF.Min(min.Z, stop.Z));
                    max = new Point(MathF.Max(max.X, stop.X), MathF.Max(max.Z, stop.Z));
                    streets = new Field(plan, min - room, max + room, 1, 0.54f, town);
                    streets.Search(stop, null, token, Homes(stop));
                }
                for (int id = first; id < count; id++)
                {
                    if (!Station(id).Equals(stop)) continue;
                    List<Point> walk = streets.To(Approach(plan.Plots[id]), "Walk to work");
                    walk.Reverse();
                    if (stop.Equals(f.Gate))
                    {
                        walk.Add(f.Near);
                        walk.Add(f.Crop);
                    }
                    journeys[id] = walk;
                }
            }
            Households.Settle(plan, journeys, town);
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

        internal static Block Stall(Port p) => new TradeStand(p).Table;

        static void Walk(Plan plan, IReadOnlyList<Point> points, float width, float traffic)
        {
            for (int i = 1; i < points.Count; i++) plan.Tread(points[i - 1], points[i], width, traffic);
        }

        // Dijkstra from the market for many destinations. With a single
        // destination the same costs use an admissible distance lower bound.
        // A founding trip can only see structures raised so far. The pier,
        // farm, market and later houses are never routed through future streets.
        internal static List<Point> FoundingWalk(TownSurvey town, Point from, Point to, CancellationToken token)
        {
            var low = new Point(MathF.Min(from.X, to.X), MathF.Min(from.Z, to.Z));
            var high = new Point(MathF.Max(from.X, to.X), MathF.Max(from.Z, to.Z));
            var room = new Point(24, 24);
            var bridge = town.Plan.Site.Bridge.Center;
            if (town.Crossing)
            {
                low = new Point(MathF.Min(bridge.X, low.X), MathF.Min(bridge.Z, low.Z));
                high = new Point(MathF.Max(bridge.X, high.X), MathF.Max(bridge.Z, high.Z));
            }
            var field = new Field(town.Plan, low - room, high + room, 1, 0.54f, town);
            try
            {
                field.Search(from, to, token);
                return field.To(to, "Founding path");
            }
            catch (SiteRejected e)
            {
                throw new SiteRejected(FormattableString.Invariant(
                    $"{e.Message} ({town.Jobs.Count} households) from {from} to {to}"));
            }
        }

        // Before there is a bridge, only one bank can supply a well, lots
        // and gardens. Survey this bank once from the first landing.
        internal static Field Bank(TownSurvey town, CancellationToken token)
        {
            Point pier = town.Plan.Site.Landing;
            var field = new Field(town.Plan, pier - new Point(55, 6), pier + new Point(55, 84), 1, 0.54f, town);
            field.Search(pier, null, token);
            return field;
        }

        internal sealed partial class Field
        {
            readonly Plan plan;
            readonly TownSurvey town;
            readonly Block bridge;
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

            internal Field(Plan plan, Point min, Point max, int step, float radius, TownSurvey town = null)
            {
                this.plan = plan;
                this.town = town;
                bridge = town == null ? plan.Port.Bridge : town.Crossing ? plan.Site.Bridge : default;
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
                if (wheel.Radius > 0)
                    Obstacle(new Block(wheel.Center, new Point(wheel.HalfSpan + 0.25f, wheel.Radius + 0.1f), 0));
                if (town != null)
                    foreach (var pier in town.Piers) Obstacle(pier);
                if (plan.Port.Stock > 0)
                {
                    var stand = new TradeStand(plan.Port);
                    if (stand.Present)
                    {
                        Obstacle(stand.Table);
                        if (town != null)
                        {
                            Point half = new Point(TradeStand.PostHalf, TradeStand.PostHalf);
                            Obstacle(new Block(stand.Post(-1), half, TradeStand.Eave));
                            Obstacle(new Block(stand.Post(1), half, TradeStand.Eave));
                        }
                    }
                }
                if (town == null || town.Light.HasValue)
                    Obstacle(new Block(town?.Light ?? plan.Port.Beacon, new Point(2, 2), 0));
                if (town != null && !Freight)
                {
                    // A dry point immediately outside the deck is across a
                    // rail. Leave room for both shoulders around either end.
                    if (town.Crossing)
                    {
                        Point half = new Point(bridge.Half.X, 0.005f);
                        Point offset = North * bridge.Half.Z;
                        Obstacle(new Block(bridge.Center + offset, half, bridge.Top));
                        Obstacle(new Block(bridge.Center - offset, half, bridge.Top));
                    }
                    var farm = plan.Farm;
                    if (farm.Outward.Squared > 0)
                    {
                        // The fold is open between the four uprights.
                        for (int k = 0; k < 4; k++)
                        {
                            Point foot = farm.Shelter + farm.Outward.Right * ((k & 1) == 0 ? -1.4f : 1.4f) +
                                         farm.Outward * (k < 2 ? -2 : 2);
                            Obstacle(new Block(foot, new Point(0.11f, 0.11f), 0));
                        }
                        Obstacle(new Block(farm.Shelter + farm.Outward.Right * 1.24f,
                                           new Point(0.38f, 0.38f), 0));
                    }
                }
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
                if (state[i] != 0) return state[i] >= 2;
                state[i] = 1;
                if (i < width || i >= state.Length - width || i % width == 0 || i % width == width - 1)
                    return false;
                var p = PointAt(i);
                var ground = plan.Sample(p);
                if (bridge.Contains(p))
                {
                    if (MathF.Abs(p.Z - bridge.Center.Z) > bridge.Half.Z - radius) return false;
                    height[i] = bridge.Top;
                    effort[i] = 1;
                }
                else
                {
                    if (ground.Depth > 0 || ground.Y < Harbor.Sea + 0.14f) return false;
                    if (town != null && !Freight && bridge.Contains(p, radius) &&
                        MathF.Abs(p.Z - bridge.Center.Z) < bridge.Half.Z &&
                        MathF.Abs(ground.Y - bridge.Top) > 0.28f) return false;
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
                    effort[i] = town == null ? 1 + (1 - ground.Wear) *
                        (0.18f + ground.Cover * 0.67f + ground.Flood * 1.6f) : town.Access(p, ground.Wear);
                    if (!Rules.Finite(effort[i])) return false;
                }
                state[i] = town != null && !Freight &&
                    (ground.Water > ground.Y - 0.4f || bridge.Contains(p)) ? (byte)3 : (byte)2;
                return true;
            }

            // Triangular terrain can have a thin stream or a bank edge
            // between two dry nodes. Check the chosen edge before committing
            // it. Only the abutments admit a change of support on the span.
            bool Footing(Point a, Point b)
            {
                int count = Math.Max(1, (int)MathF.Ceiling(a.Distance(b) * 4));
                Point prior = a;
                bool deck = bridge.Contains(prior);
                for (int k = 0; k <= count; k++)
                {
                    Point at = k == count ? b : a + (b - a) * (k / (float)count);
                    bool span = bridge.Contains(at);
                    if (span)
                    {
                        if (MathF.Abs(at.Z - bridge.Center.Z) > bridge.Half.Z - 0.33f) return false;
                    }
                    else if (plan.Sample(at).Depth > 0.01f) return false;
                    if (deck != span)
                    {
                        Point bank = deck ? at : prior;
                        if (MathF.Abs(bank.X - bridge.Center.X) < bridge.Half.X ||
                            MathF.Abs(plan.Sample(bank).Y - bridge.Top) > 0.25f) return false;
                    }
                    prior = at;
                    deck = span;
                }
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
                    if (distance < best && Visit(i) &&
                        (town == null || Freight || Footing(p, PointAt(i)))) { result = i; best = distance; }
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
                        if ((state[n] == 3 || state[i] == 3) && !Footing(PointAt(i), PointAt(n))) continue;
                        previous[n] = i;
                        cost[n] = total;
                        int lower = destination < 0 ? 0 : (int)(PointAt(n).Distance(PointAt(destination)) * 999);
                        open.Offer(n, total + lower);
                    }
                }
                destinations = null;
                if (town != null && Freight && destination >= 0)
                {
                    if (step == 2 && Terrace(token)) return;
                    float nearest = float.MaxValue;
                    Point at = default;
                    for (int k = 0; k < state.Length; k++)
                    {
                        if (cost[k] == 0) continue;
                        float d = (PointAt(k) - PointAt(destination)).Squared;
                        if (d < nearest) { nearest = d; at = PointAt(k); }
                    }
                    throw new SiteRejected(FormattableString.Invariant(
                        $"Freight {step} m grid reached {at}, {MathF.Sqrt(nearest):F0} m short of {PointAt(destination)}"));
                }
                if (destination >= 0) throw new SiteRejected(!Freight ? "No footway to the new address" :
                    step == 1 ? "Impassable cart lane" : "No dry route into the hills");
            }

            // Indicative effort from the reached field, in level metres.
            // A river or a cliff in the last few steps cannot be skipped.
            internal float Reach(Point p)
            {
                int i = Index(p);
                if ((uint)i >= state.Length || cost[i] == 0) return float.PositiveInfinity;
                return cost[i] * 0.001f;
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
