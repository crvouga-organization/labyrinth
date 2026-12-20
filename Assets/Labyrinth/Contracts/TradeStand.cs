using System;

namespace Labyrinth.Contracts
{
    // The buyer looks across the table from Counter toward Seller.
    // The awning hangs from a rear frame. The front and both ends
    // of the table stay open for approaching hands, faces and loads.
    public readonly struct TradeStand
    {
        public const float PostHalf = .066f, Eave = 2.13f, Ridge = 2.84f;
        public const float HalfWidth = 1.14f, HalfDepth = .925f, HalfCounter = .487f;
        public readonly Point Center, Forward;
        public readonly Block Table;
        public readonly float TableDepth, Lift;
        public readonly bool Present, Exchange, Outboard;
        public readonly int MailSide;

        // During founding only the permanent stalls are in place. An
        // unattended delivery has to fit beside the *finished* freight lane.
        public TradeStand(Port port)
        {
            Center = port.Seller;
            Point d = port.Counter - Center;
            Present = port.Supplier != Supplier.TradingBoat && d.Squared > .9f * .9f;
            Forward = Present ? d.Unit : new Point(0, -1);
            bool shop = port.Supplier == Supplier.Shop;
            TableDepth = shop ? .456f : .664f;
            Table = Counter(Center + Forward * (shop ? .74f : .65f), Forward, TableDepth, shop ? .84f : .70f);
            Exchange = Outboard = false;
            MailSide = 0;
            Lift = 0;
        }

        static Block Counter(Point center, Point forward, float depth, float height)
        {
            Point u = new Point(MathF.Abs(forward.X), MathF.Abs(forward.Z));
            Point size = u * (depth * .5f) + new Point(u.Z, u.X) * HalfCounter;
            return new Block(center, size, height);
        }

        const float LockerDepth = .56f;
        public Point Slot => Present
            ? Center + Forward * .30f + Forward.Right * (MailSide * .255f)
            : Center - Forward * .074f + Forward.Right * (MailSide * .176f);
        public float SlotY(IIsland site) => Present ? Level(site) + 1.12f : Floor(site, Slot) + .057f;
        public float Level(IIsland site) => Floor(site, Center) + Lift;
        public float Floor(IIsland site, Point at) => Outboard ? Harbor.Deck : site.Sample(at).Y;
        public bool Installed(IIsland site) => Present && (Exchange || site is ILayeredIsland { Atlas: { } });

        // Retain the recorded side of the lane even when the chest
        // needs to sit back from it. A customer can also step up to the
        // actual mouth from the front. The box must be in view either way.
        public bool AtCounter(in Port port, in Sailor buyer)
        {
            Point d = port.Seller - buyer.Position;
            return buyer.Position.Distance(port.Counter) <= 1.12f && d.Length <= 2.25f &&
                   d.Unit.Dot(Point.Forward(buyer.Yaw)) >= .22f &&
                   (!Exchange || (Slot - buyer.Position).Unit.Dot(Point.Forward(buyer.Yaw)) >= .22f);
        }

        public bool AtSlot(in Sailor buyer)
        {
            if (!Exchange) return false;
            Point d = Slot - buyer.Position;
            return d.Length <= 1.12f && (!Present || d.Dot(Forward) < 0) &&
                   d.Unit.Dot(Point.Forward(buyer.Yaw)) >= .22f;
        }

        TradeStand(Point center, Point forward, Point buyer, bool outboard, bool raised, float lift = 0)
        {
            Center = center;
            Forward = forward;
            Exchange = true;
            Outboard = outboard;
            Present = raised;
            TableDepth = LockerDepth;
            Lift = lift;
            Table = Counter(center, forward, LockerDepth, 1.26f + Lift);
            MailSide = (buyer - center).Dot(forward.Right) < 0 ? -1 : 1;
        }

        public static TradeStand Fit(IIsland site)
        {
            Port p = site.Port;
            Point delta = p.Counter - p.Seller;
            if (p.Supplier != Supplier.TradingBoat || delta.Squared < .81f) return new TradeStand(p);
            Point n = delta.Unit;
            var best = new TradeStand(p.Seller, n, p.Counter, false, false);
            // A fixed installation needs a surveyed freight path to clear.
            if (site.Road.Count < 2) return best;
            if (new Harbor(p.Landing).OnPier(p.Counter))
            {
                // Hang from the stringer outside the headrope. The old
                // charts put Seller in the water and Counter on the pier.
                float edge = Harbor.PierHalfWidth + .34f + LockerDepth * .5f;
                Point rail = new Point(p.Landing.X - n.X * edge, p.Counter.Z);
                return new TradeStand(rail, n, p.Counter, true, true);
            }

            // Set the chest on the nearest usable shoulder. If the lane
            // fills both sides, leave the flat, walkable oilskin and hatch.
            // The width carried through the gate is the swept load
            // allowance on the road. Earlier surveys have no gate record.
            float load = Rules.FreightRadius;
            if (site is ILayeredIsland { Atlas: { } atlas })
            {
                var sites = atlas.Town.Sites;
                for (int i = 0; i < sites.Count; ++i)
                {
                    var gate = sites[i];
                    if (gate.Kind != Feature.Gate || gate.Why != Cause.Access || gate.Radius <= 0) continue;
                    load = gate.Radius;
                    break;
                }
            }
            float cost = float.PositiveInfinity, floor = site.Sample(p.Counter).Y;
            for (int i = -2; i <= 12; ++i)
            for (int j = -16; j <= 16; ++j)
            {
                Point center = p.Seller - n * (.125f * i) + n.Right * (.125f * j);
                float distance = (center - p.Seller).Squared;
                if (distance >= cost) continue;
                var fit = new TradeStand(center, n, p.Counter, false, true);
                // Stay within a fixed arc of the recorded sightline and
                // one step of reaching the mouth from the old counter.
                Point aim = fit.Slot - p.Counter;
                if (aim.Length > 1.5f * Harbor.Reach || aim.Unit.Dot(n) > -.6f) continue;
                if (!fit.Clear(site, load, out float height, out float lift)) continue;
                float score = distance + 3 * MathF.Abs(height + lift - floor);
                if (score >= cost) continue;
                cost = score;
                best = new TradeStand(center, n, p.Counter, false, true, lift);
            }
            return best;
        }

        bool Clear(IIsland site, float load, out float level, out float lift)
        {
            level = lift = 0;
            var road = site.Road;
            for (int i = 1; i < road.Count; ++i)
                if (Span(road[i - 1], road[i], HalfCounter, LockerDepth * .5f, load)) return false;
            if (Span(site.Port.Landing, site.Port.Counter, HalfCounter + .60f, LockerDepth * .5f + .60f)) return false;
            // Cut each leg to bed and lift the lower rails together. The
            // uphill foot needs at least 7 cm below the crosspiece.
            var center = site.Sample(Center);
            if (center.Depth > .01f) return false;
            level = center.Y;
            float low = level;
            for (int side = -1; side <= 1; side += 2)
            for (int end = -1; end <= 1; end += 2)
            {
                Point corner = Center + Forward.Right * (side * HalfCounter) + Forward * (end * LockerDepth * .5f);
                var bed = site.Sample(corner);
                if (bed.Depth > .01f) return false;
                low = MathF.Min(low, bed.Y);
                lift = MathF.Max(lift, bed.Y - level - .20f);
            }
            if (lift > .30f || level + lift - low > .62f) return false;
            // A customer needs dry footing at both ends of the front,
            // including a shoulder width to either side of the letter slot.
            for (int side = -1; side <= 1; side++)
            {
                var foot = site.Sample(Center + Forward * (LockerDepth * .5f + .75f)
                                       + Forward.Right * ((HalfCounter + .20f) * side));
                if (foot.Depth > .01f || MathF.Abs(foot.Y - level) > .8f) return false;
            }
            var plots = site.Plots;
            for (int i = 0; i < plots.Count; ++i)
                if (plots[i].Walls.Contains(Center, HalfWidth)) return false;
            var trees = site.Trees;
            for (int i = 0; i < trees.Count; ++i)
                if ((trees[i].At - Center).Squared < HalfWidth * HalfWidth) return false;
            return !IslandRelief.For(site).InsideRock(Center, low, HalfWidth);
        }

        // Swept horizontal clearance for flight under the awning.
        // The table and the two post bases remain the walking contacts.
        public bool Crosses(Point a, Point b, float pad) =>
            Present && Span(a, b, HalfWidth + pad, HalfDepth + pad);

        bool Span(Point a, Point b, float w, float h, float radius = 0)
        {
            Point d = (b - a) * .5f, offset = a + d - Center;
            float x = offset.Dot(Forward.Right), z = offset.Dot(Forward);
            float dx = d.Dot(Forward.Right), dz = d.Dot(Forward);
            return MathF.Abs(x) < w + radius + MathF.Abs(dx) && MathF.Abs(z) < h + radius + MathF.Abs(dz) &&
                   MathF.Abs(x * dz - z * dx) <= w * MathF.Abs(dz) + h * MathF.Abs(dx) +
                                                 (radius > 0 ? radius * d.Length : 0);
        }

        public Point Post(int side) => Exchange
            ? Center - Forward * .21f + Forward.Right * (.413f * side)
            : Center - Forward * .694f + Forward.Right * (.922f * side);
    }
}
