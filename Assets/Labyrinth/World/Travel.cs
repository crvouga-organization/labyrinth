using System;
using System.Collections.Generic;
using System.Threading;
using Labyrinth.Contracts;
using static Labyrinth.World.Geometry;

namespace Labyrinth.World
{
    internal static partial class Travel
    {
        internal const float Load = Rules.FreightRadius, RoadRadius = 2.45f;
        internal const int RoadLimit = 1024, StreetLimit = 256;

        // Only the pile heads and the cask occupy the walking
        // surface. Reserve these before the port has issued its addresses.
        internal static Block PierFoot(Harbor harbor, int index)
        {
            if (index == harbor.Piles)
            {
                var cask = QuayFitting.Cask(harbor.Landing);
                return new Block(cask.Center, new Point(cask.Radius, cask.Radius), Harbor.Deck + QuayFitting.CaskHeight);
            }
            int side = index <= harbor.Bays ? -1 : 1;
            var at = QuayFitting.Station(harbor, side, index % (harbor.Bays + 1));
            return new Block(at, new Point(QuayFitting.PileRadius, QuayFitting.PileRadius), Harbor.Deck);
        }

        static bool AcrossPier(Harbor harbor, Point a, Point b, float radius)
        {
            if (!QuayFitting.NearPier(harbor, a, b, radius)) return false;
            for (int i = 0; i <= harbor.Piles; i++)
            {
                var foot = PierFoot(harbor, i);
                if (Segment(foot.Center, a, b) < radius + foot.Half.X) return true;
            }
            return false;
        }

        internal static void Connect(Plan plan, CancellationToken token, TownSurvey town)
        {
            var port = plan.Port;
            var farm = plan.Farm;
            var village = new Field(plan, port.Landing - new Point(150, 26),
                                    port.Landing + new Point(150, 172), 1, 0.54f, town, town.Routes.Market);
            var well = new Wellhead(port.Well, port.Landing, plan.Sample);
            SiteRejected.Unless(town.Headwall is Wellhead built && built.Base == well.Base &&
                                built.Stance.Equals(well.Stance), "Grading moved the well or its approach");
            var stands = new[] { port.Counter, port.Seller, well.Stance, port.Landing, port.Exit };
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
            void Journey(IReadOnlyList<Point> path, float width, float traffic) =>
                town.Walk(path, TownSurvey.Present, width, port.Abandoned ? 0.18f * traffic : traffic);
            for (int i = 0; i < plan.Plots.Count; i++)
            {
                var path = village.To(plan.Plots[i].Door, "Doorstep");
                float traffic = plan.Plots[i].Use == Trade.Fish || i == farm.Farmer ? 0.82f : 0.58f;
                if (i < plan.History[Settlement.Generations - 1].Occupied || port.Abandoned)
                    Journey(path, 1.55f, traffic);
            }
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
                                 port.Landing + new Point(72, 105), 1, Load, town, town.Routes.Walk);
            Point start = port.Landing + North * 2;
            lane.Search(start, port.Exit, token);
            var city = lane.To(port.Exit, "Freight lane");
            plan.Road.Add(port.Landing);
            plan.Road.AddRange(city);
            var portal = plan.Works.Entrance;
            Point end = portal.Along(-6);
            var minimum = new Point(MathF.Min(end.X, port.Exit.X), MathF.Min(end.Z, port.Exit.Z));
            var maximum = new Point(MathF.Max(end.X, port.Exit.X), MathF.Max(end.Z, port.Exit.Z));
            var room = new Point(180, 180);
            var country = new Field(plan, minimum - room, maximum + room, 2, Load, town, town.Routes.Country);
            var inland = country.Approach(country.Haul(port.Exit, end, token), portal.Center, token);
            for (int i = 1; i < inland.Count; i++) plan.Road.Add(inland[i]);
            SiteRejected.Unless(plan.Road.Count <= RoadLimit, "Road exceeds chart budget");
            town.Walk(plan.Road, TownSurvey.Present, RoadRadius, port.Abandoned ? 0.32f : 0.98f);
            inland.RemoveAt(inland.Count - 1); // The portal itself needs no woodland clearing.
            town.WoodlandRide(inland);
            SiteRejected.Unless(town.FirstCrossing > 0, "No household or supply journey needed the span");
        }

        static Point Approach(Plot plot) => plot.Door - Cardinal(plot.Door - plot.Walls.Center) * 0.22f;

        static void Employment(Plan plan, Field village, List<Point> gate, CancellationToken token, TownSurvey town)
        {
            Port p = plan.Port;
            Farm f = plan.Farm;
            int count = plan.History[plan.History.Count - 1].Occupied;
            var journeys = new List<Point>[count];
            Point Station(int id) => town.Jobs[id].Station;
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
                    streets = new Field(plan, min - room, max + room, 1, 0.54f, town, town.Routes.Walk);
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

        // Dijkstra from the market for many destinations. With a single
        // destination the same costs use an admissible distance lower bound.
        // A founding trip can only see structures raised so far. The pier,
        // farm, market and later houses are never routed through future streets.
        internal static List<Point> FoundingWalk(TownSurvey town, Point from, Point to, CancellationToken token)
        {
            var low = new Point(MathF.Min(from.X, to.X), MathF.Min(from.Z, to.Z));
            var high = new Point(MathF.Max(from.X, to.X), MathF.Max(from.Z, to.Z));
            var room = new Point(24, 24);
            var bridge = town.Bridge.Center;
            if (town.Crossing)
            {
                low = new Point(MathF.Min(bridge.X, low.X), MathF.Min(bridge.Z, low.Z));
                high = new Point(MathF.Max(bridge.X, high.X), MathF.Max(bridge.Z, high.Z));
            }
            var field = new Field(town.Plan, low - room, high + room, 1, 0.54f, town, town.Routes.Walk);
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
        // and gardens. Survey again from the first landing once the
        // chosen well is built. Its stone can cut the earlier shortest way.
        internal static Field Bank(TownSurvey town, CancellationToken token)
        {
            Point pier = town.Plan.Site.Landing;
            var field = new Field(town.Plan, pier - new Point(55, 6), pier + new Point(55, 84),
                                  1, 0.54f, town, town.Routes.Bank);
            field.Search(pier, null, token);
            return field;
        }

        internal sealed partial class Field
        {
            readonly Plan plan;
            readonly TownSurvey town;
            readonly Block bridge;
            readonly BridgeRails rails;
            readonly int laneStart, laneCount;
            readonly MillShaft shaft;
            readonly MillPart rotor;
            readonly Point origin;
            readonly int step, width, rows, count;
            readonly float radius;
            readonly int[] delta, previous, cost;
            readonly byte[] state;
            readonly float[] height, effort;
            readonly Point[] grades;
            readonly List<Block> limits;
            Point source;
            int destination = -1;
            Dictionary<Point, int> destinations;
            bool Freight => radius >= 1;
            // The footway already reserves a dry half-metre shoulder.
            // Sweep the actual walker as well as each loaded turn.
            float RailRoom => Freight ? radius : .315f;

            internal Field(Plan plan, Point min, Point max, int step, float radius, TownSurvey town, Buffers cells)
            {
                this.plan = plan;
                this.town = town;
                bridge = town.Bridge;
                if (town.Crossing) rails = new BridgeRails(bridge);
                this.step = step;
                this.radius = radius;
                origin = new Point(MathF.Floor(min.X / step), MathF.Floor(min.Z / step)) * step;
                width = (int)MathF.Ceiling((max.X - origin.X) / step) + 1;
                rows = (int)MathF.Ceiling((max.Z - origin.Z) / step) + 1;
                count = width * rows;
                // A usable span can fall between whole metre grid lines.
                // In that case survey the centreline out to both shoulders,
                // keeping the bank and all other road samples in place.
                if (town.Crossing && Freight && BridgeRails.ClearWidth(bridge.Half.Z * 2) >= radius * 2)
                {
                    int middle = Index(bridge.Center);
                    int reach = (int)MathF.Ceiling((bridge.Half.X + radius) / step);
                    if (middle - reach >= 0 && middle + reach < count && middle % width >= reach &&
                        middle % width < width - reach &&
                        rails.Crosses(PointAt(middle - reach), PointAt(middle + reach), RailRoom))
                    {
                        laneStart = middle - reach;
                        laneCount = 2 * reach + 1;
                    }
                }
                cells.Prepare(count);
                if (step == 2 && Freight)
                {
                    grades = cells.Grades();
                    limits = new List<Block>(plan.Walls.Count + town.Trunks.Count + plan.Plots.Count + 24);
                }
                state = cells.State;
                height = cells.Height;
                effort = cells.Effort;
                previous = cells.Previous;
                cost = cells.Cost;
                delta = new[] { 1, width, -1, -width, width + 1, width - 1, -width - 1, 1 - width };
                foreach (var p in plan.Plots) Obstacle(p.Walls);
                foreach (var b in plan.Walls) Obstacle(b);
                var wheel = plan.Drive;
                if (wheel.Radius > 0)
                {
                    rotor = MillShaft.Wheel(wheel);
                    Obstacle(rotor.Box);
                    shaft = MillShaft.Find(wheel, plan.Plots);
                    if (shaft.Connected)
                    {
                        Obstacle(shaft.Timber.Box);
                        Obstacle(shaft.Sleeve.Box);
                    }
                }
                foreach (var refuge in town.Refuges) Obstacle(refuge);
                foreach (var pier in town.Piers) Obstacle(pier);
                foreach (var trunk in town.Trunks) Obstacle(trunk);
                for (int i = 0; i <= plan.Site.Harbor.Piles; i++) Obstacle(PierFoot(plan.Site.Harbor, i));
                if (town.Headwall is Wellhead well) Obstacle(new Block(well.Center, Wellhead.Bounds, 0));
                if (plan.Port.Stock > 0)
                {
                    var stand = new TradeStand(plan.Port);
                    if (stand.Present)
                    {
                        Obstacle(stand.Table);
                        Point half = new Point(TradeStand.PostHalf, TradeStand.PostHalf);
                        Obstacle(new Block(stand.Post(-1), half, TradeStand.Eave));
                        Obstacle(new Block(stand.Post(1), half, TradeStand.Eave));
                    }
                }
                if (town.Light.HasValue)
                    Obstacle(new Block(town.Light.Value, QuayFitting.LightHalf, 0));
                if (!Freight)
                {
                    // Keep both feet on the boards. The walking lane needs
                    // the same dry margin even where the rail is recessed.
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
                        var post = new Point(Farmstead.PostRadius, Farmstead.PostRadius);
                        for (int k = 0; k < 4; k++)
                            Obstacle(new Block(Farmstead.Post(farm, k), post, 0));
                        var manger = new Point(Farmstead.MangerRadius, Farmstead.MangerRadius);
                        Obstacle(new Block(Farmstead.Manger(farm), manger, 0));
                    }
                }
                if (Freight)
                {
                    Obstacle(new Block(plan.Port.Market, new Point(1.5f, 1.5f), 0));
                    Obstacle(new Block(plan.Farm.Shelter, new Point(3, 3), 0));
                    Point d = plan.Farm.Near - plan.Farm.Crop;
                    Obstacle(new Block(plan.Farm.Crop, new Point(MathF.Abs(d.X) + 4, MathF.Abs(d.Z) + 4), 0));
                }
            }

            void Obstacle(Block b)
            {
                limits?.Add(b);
                var center = (b.Center - origin) * (1f / step);
                float a = (b.Half.X + radius) / step, c = (b.Half.Z + radius) / step;
                int x0 = Math.Max(0, (int)MathF.Ceiling(center.X - a));
                int z0 = Math.Max(0, (int)MathF.Ceiling(center.Z - c));
                for (int z = z0; z < rows && z <= center.Z + c; z++)
                for (int x = x0; x < width && x <= center.X + a; x++)
                    if (!Centered(z * width + x)) state[z * width + x] = 1;
                // Test the displaced row at its true distance from the
                // existing plots, embankments and field margins.
                if (laneCount == 0 || MathF.Abs(b.Center.Z - bridge.Center.Z) > b.Half.Z + radius) return;
                for (int i = laneStart; i < laneStart + laneCount; ++i)
                    if (MathF.Abs(b.Center.X - PointAt(i).X) <= b.Half.X + radius) state[i] = 1;
            }

            bool Centered(int index) => (uint)(index - laneStart) < laneCount;

            Point PointAt(int index)
            {
                Point p = origin + new Point(index % width, index / width) * step;
                return Centered(index) ? new Point(p.X, bridge.Center.Z) : p;
            }
            int Index(Point p) => Round((p.X - origin.X) / step) + Round((p.Z - origin.Z) / step) * width;

            Surface Levels(Point p) => plan.Ground.Apply(plan.NaturalLevels(p), p, levelsOnly: true);

            bool Visit(int i) => state[i] != 0 ? state[i] >= 2 : Measure(i);

            bool Measure(int i)
            {
                state[i] = 1;
                if (i < width || i >= count - width || i % width == 0 || i % width == width - 1)
                    return false;
                var p = PointAt(i);
                if (bridge.Contains(p))
                {
                    if (MathF.Abs(p.Z - bridge.Center.Z) > bridge.Half.Z - radius) return false;
                    height[i] = bridge.Top;
                    if (grades != null) grades[i] = default;
                    effort[i] = 1;
                    state[i] = Freight ? (byte)2 : (byte)3;
                    return true;
                }
                // Only the centre pays for wear. Shoulders and footfalls
                // need the same bed and water, including occupation edits.
                var ground = plan.Ground.Apply(plan.NaturalLevels(p), p);
                if (ground.Depth > 0 || ground.Y < Harbor.Sea + 0.14f) return false;
                if (!Freight && bridge.Contains(p, radius) &&
                    MathF.Abs(p.Z - bridge.Center.Z) < bridge.Half.Z &&
                    MathF.Abs(ground.Y - bridge.Top) > 0.28f) return false;
                if (Freight)
                {
                    Point rise = default;
                    foreach (var axis in Axes)
                    {
                        var q = p + axis * radius;
                        if (bridge.Contains(q)) continue;
                        var s = Levels(q);
                        if (s.Depth > 0 || MathF.Abs(s.Y - ground.Y) > radius * 0.6f) return false;
                        if (grades != null) rise += axis * (s.Y - ground.Y);
                    }
                    if (grades != null) grades[i] = rise * (.5f / radius);
                }
                height[i] = ground.Y;
                effort[i] = town.Access(p, ground.Wear);
                if (grades != null) effort[i] += town.CountryCost(p, ground.Wear);
                if (!Rules.Finite(effort[i])) return false;
                state[i] = !Freight && ground.Water > ground.Y - 0.4f ? (byte)3 : (byte)2;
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
                    else if (Levels(at).Depth > 0.01f) return false;
                    if (deck != span)
                    {
                        Point bank = deck ? at : prior;
                        if (MathF.Abs(bank.X - bridge.Center.X) < bridge.Half.X ||
                            MathF.Abs(Levels(bank).Y - bridge.Top) > 0.25f) return false;
                    }
                    prior = at;
                    deck = span;
                }
                return true;
            }

            // On the apron the street narrows to one loaded carrier
            // taking the final step up to the grip. Freight never does.
            bool ThroughWell(Point a, Point b) => town.Headwall is Wellhead well &&
                well.Crosses(a, b, !Freight && (a.Equals(well.Stance) || b.Equals(well.Stance)) ? .315f : radius);

            int Closest(Point p, bool reached)
            {
                int center = Index(p), result = -1;
                float best = 2.6f * 2.6f;
                for (int z = -2; z <= 2; z++)
                for (int x = -2; x <= 2; x++)
                {
                    int i = center + x + z * width;
                    if ((uint)i >= count || (reached && cost[i] == 0)) continue;
                    float distance = (p - PointAt(i)).Squared;
                    // The unsnapped last metres can cross an axle even
                    // when the grid node itself has clear shoulders.
                    if (distance < best && Visit(i) && !shaft.Obstructs(p, PointAt(i), radius) &&
                        !AcrossPier(plan.Site.Harbor, p, PointAt(i), radius) &&
                        (rotor.Box.Half.X == 0 || !rotor.Crosses(p, plan.Drive.Axle, PointAt(i), plan.Drive.Axle, radius, 0)) &&
                        !ThroughWell(p, PointAt(i)) && !town.ThroughRefuge(p, PointAt(i), radius) &&
                        !rails.Crosses(p, PointAt(i), RailRoom) &&
                        (Freight || Footing(p, PointAt(i)))) { result = i; best = distance; }
                }
                return result;
            }

            internal void Search(Point from, Point? to, CancellationToken token,
                                 IEnumerable<Point> stops = null, bool projected = false)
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
                var open = town.Routes.Open(count);
                Point target = destination < 0 ? default : PointAt(destination);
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
                    int current = cost[i];
                    // Even on a flat deck or a fully worn path, Access
                    // charges at least one level metre per horizontal metre.
                    int cheapest = current + (laneCount == 0 ? 1000 : 500) * step;
                    for (int d = 0; d < delta.Length; d++)
                    {
                        int n = i + delta[d];
                        int known = cost[n];
                        if (known != 0 && known <= cheapest) continue;
                        if (!Visit(n)) continue;
                        // The four cardinal neighbours have all been visited.
                        if (d >= 4 && (state[i + delta[d - 4]] < 2 || state[i + delta[(d - 3) % 4]] < 2)) continue;
                        float length = d < 4 ? step : step * 1.41421356f;
                        if (Centered(i) != Centered(n)) length = PointAt(i).Distance(PointAt(n));
                        float rise = MathF.Abs(height[i] - height[n]);
                        if (rise > (Freight ? 0.43f : 0.62f) * length) continue;
                        // The centre grade already charges the climb.
                        // Add only the slope across the load. A bend also
                        // needs room to swing its tail around the corner.
                        float extra = 0;
                        if (grades != null)
                        {
                            Point q = PointAt(i), along = (PointAt(n) - q).Unit;
                            float cross = grades[n].Dot(along.Right);
                            extra = 3.8f * length * cross * cross;
                            int k = previous[i];
                            if (k >= 0)
                            {
                                var before = q - PointAt(k);
                                if (projected) extra += radius * (1 - before.Unit.Dot(along));
                                else
                                {
                                    var entry = new BearingLine(before, height[i] - height[k]);
                                    var exit = new BearingLine(PointAt(n) - q, height[n] - height[i]);
                                    extra += entry.Swing(exit, radius);
                                }
                            }
                        }
                        int total = current + Round(1000 * (Carry(length, rise, effort[n]) + extra));
                        if (known != 0 && total >= known) continue;
                        if (rails.Crosses(PointAt(i), PointAt(n), RailRoom)) continue;
                        if ((state[n] == 3 || state[i] == 3) &&
                            !(Freight ? Loaded(PointAt(i), PointAt(n)) : Footing(PointAt(i), PointAt(n)))) continue;
                        previous[n] = i;
                        cost[n] = total;
                        int lower = destination < 0 ? 0 : (int)(PointAt(n).Distance(target) * 999);
                        open.Offer(n, total + lower);
                    }
                }
                destinations = null;
                if (Freight && destination >= 0)
                {
                    if (projected || step == 2 && Terrace(token)) return;
                    float nearest = float.MaxValue;
                    Point at = default;
                    for (int k = 0; k < count; k++)
                    {
                        if (cost[k] == 0) continue;
                        float d = (PointAt(k) - target).Squared;
                        if (d < nearest) { nearest = d; at = PointAt(k); }
                    }
                    double metres = Math.Round(MathF.Sqrt(nearest), MidpointRounding.ToEven);
                    throw new SiteRejected(FormattableString.Invariant(
                        $"Freight {step} m grid reached {at}, {metres:F0} m short of {target}"));
                }
                if (destination >= 0) throw new SiteRejected(!Freight ? "No footway to the new address" :
                    step == 1 ? "Impassable cart lane" : "No dry route into the hills");
            }

            // Indicative effort from the reached field, in level metres.
            // A river or a cliff in the last few steps cannot be skipped.
            internal float Reach(Point p)
            {
                int i = Index(p);
                if ((uint)i >= count || cost[i] == 0) return float.PositiveInfinity;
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
                    if (Segment(path[j], path[keep - 1], path[j + 1]) > 0.015f ||
                        rails.Crosses(path[keep - 1], path[j + 1], RailRoom))
                        path[keep++] = path[j];
                if (path.Count > 1) path[keep++] = path[path.Count - 1];
                if (path.Count > keep) path.RemoveRange(keep, path.Count - keep);
                for (int j = 1; j < path.Count; j++)
                {
                    SiteRejected.Unless(!AcrossPier(plan.Site.Harbor, path[j - 1], path[j], radius),
                                        "Route strikes the pier fittings");
                    SiteRejected.Unless(!rails.Crosses(path[j - 1], path[j], RailRoom), "Route strikes the bridge rail");
                    SiteRejected.Unless(!ThroughWell(path[j - 1], path[j]), "Route cuts the well");
                    SiteRejected.Unless(!town.ThroughRefuge(path[j - 1], path[j], radius), "Route crosses a refuge");
                }
                return path;
            }
        }
    }
}
