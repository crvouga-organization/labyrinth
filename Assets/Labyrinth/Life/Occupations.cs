using System;
using System.Collections.Generic;
using System.IO;
using Labyrinth.Contracts;

namespace Labyrinth.Life
{
    public sealed partial class Village
    {
        // An errand names the public stop. A household can have a field
        // stop on that trip, e.g. checking the grove before reporting to
        // market. Keep both the destination and the remaining bends in the
        // existing checkpoint. Only the mounted chart supplies the work.
        sealed class Workshop
        {
            public readonly Residence Lease;
            public Point Cast;
            public int FieldDelay; // ticks of overlap at a shared drill
            public readonly Point Resource;
            public readonly Errand Stop;
            public readonly TownCell Supply;
            public readonly float Exposure, Risk, Depth;
            public readonly List<Point> Trail = new List<Point>();

            public Workshop(Residence lease, MarketRole role, SiteRecord job, ILayeredIsland map)
            {
                Lease = lease;
                Stop = role switch
                {
                    MarketRole.Miller => Errand.Mill,
                    MarketRole.Gardener or MarketRole.Farmer => Errand.Garden,
                    MarketRole.Fisher or MarketRole.Sailor => Errand.Quay,
                    MarketRole.Merchant or MarketRole.Shopkeeper => Errand.Serve,
                    _ => Errand.Market
                };
                var atlas = map.Atlas;
                Supply = atlas.Town[job.Source];
                var land = atlas.Land[job.Source];
                Depth = land.Depth;
                Exposure = land.Wind / 255f;
                Risk = (1 - Supply.Safety / 255f) * (atlas.Wildlife.Map[job.Source].Predators / 255f);
                // Read the edge of the range. Its colony record is evidence
                // of habitat, never a sighting of a live animal at its den.
                Point where = role == MarketRole.Forester ? atlas.Regrowth.Sites[job.Parent - 1].At :
                              SurveyGrid.At(job.Source);
                Resource = map.Frame.ToWorld(where);
            }

            // Leave the last arm's length open for another hand at a
            // shared wharf or drill. Ordinary local avoidance still checks
            // each step and can divert round an occupied kerb.
            public void Depart(Footpath path, Point goal, bool reverse, float reach)
            {
                int end = reverse ? 0 : Trail.Count - 1;
                if (!goal.Equals(Trail[end]))
                {
                    for (end = 0; end < Trail.Count; end++)
                        if (goal.Distance(Trail[end]) < 0.001f) break;
                    if (end == 0 || end == Trail.Count) return;
                }
                int first = reverse ? Trail.Count - 1 : 0;
                if (Math.Abs(first - end) > path.Points.Length) return;
                int step = reverse ? -1 : 1;
                path.Goal = goal;
                for (int i = first; i != end; i += step)
                {
                    Point to = Trail[i + step];
                    if (i + step == end)
                    {
                        Point d = Trail[i] - goal;
                        to += d.Unit * MathF.Min(d.Length, 0.80f * reach);
                    }
                    path.Points[path.Count++] = to;
                }
            }
        }

        void MountWork(Market market)
        {
            if (!market.HasLedger || households == 0 || settlement == null) return;
            var map = (ILayeredIsland)island;
            var bank = map.Atlas.Town.Sites;
            int count = 0;
            var assigned = new int[households];
            for (int i = 0; i < bank.Count; i++)
            {
                var record = bank[i];
                if (record.Kind == Feature.Resident)
                {
                    if (count >= households) throw new InvalidDataException("Extra work assignment");
                    var job = bank[record.Parent - 1];
                    var lease = settlement.Homes[count];
                    if (map.Frame.ToWorld(job.At).Distance(lease.Workplace) > 0.001f)
                        throw new InvalidDataException("Household and workshop disagree");
                    minds[count].Site = new Workshop(lease, people[count].Role, job, map);
                    assigned[count++] = i + 1;
                }
                if (record.Kind != Feature.Trail || record.Why != Cause.Occupation) continue;
                int id = record.Subtype - 1;
                if ((uint)id >= count || record.Parent != assigned[id])
                    throw new InvalidDataException("Unassigned work trail");
                minds[id].Site.Trail.Add(map.Frame.ToWorld(record.At));
            }
            if (count != households) throw new InvalidDataException("Missing work assignments");
            for (int i = 0; i < households; i++)
            {
                var m = minds[i];
                var points = m.Site.Trail;
                var home = m.Site.Lease;
                if (points.Count < 2 || points[0].Distance(home.Approach) > 0.001f ||
                    points[points.Count - 1].Distance(home.Workplace) > 0.001f)
                    throw new InvalidDataException("Work trail misses door or station");
                // Replace geographic round-trip error at known destinations.
                points[0] = home.Approach;
                points[points.Count - 1] = home.Workplace;
            }
            ShareDrills();
            ShareRails();
        }

        // Cast between piles on the open side of the walk. Keep the
        // centre clear for through traffic, including a loaded return.
        void ShareRails()
        {
            var harbor = island.Port.Harbor;
            if (harbor.Wharf.Count == 0) return;
            var rails = new List<Point>();
            for (int bay = 0; bay < harbor.Bays; bay++)
            for (int side = -1; side <= 1; side += 2)
            {
                Point rail = LiftNet.Between(harbor, side, bay);
                bool covered = false;
                for (int j = 0; j < harbor.Wharf.Count; j++)
                    covered |= harbor.Wharf.House(harbor, j).Floor.Contains(rail);
                Point at = LiftNet.Stand(rail, side);
                if (covered || !ground.Clear(new Point(harbor.Landing.X, at.Z), at, Shoulder + Basket)) continue;
                // Earlier charts keep their original assignment order.
                if (!harbor.Davits || LiftNet.CanWork(island, side, bay)) rails.Add(at);
            }
            int next = 0;
            for (int i = 0; i < households && rails.Count > 0; i++)
                if (people[i].Role == MarketRole.Fisher)
                    minds[i].Site.Cast = rails[next++ % rails.Count];
        }

        bool PierWork(in Resident r, Mind m) => island.Port.Harbor.Wharf.Count > 0 &&
            r.Errand == Errand.Quay && r.Role == MarketRole.Fisher && m.Site != null;

        // The slab projects .56 m from its centre. Stand .77 m from
        // its near edge with room to turn a basket back into the aisle.
        static Point TableStance(PierHouse house) => house.Bench - new Point(house.Side * 1.33f, 0);

        bool AtTable(in Resident r, out PierHouse house)
        {
            house = default;
            var harbor = island.Port.Harbor;
            if (harbor.Wharf.Count == 0) return false;
            bool fish = r.Load == Goods.Fish && r.Errand == Errand.Market && r.Role == MarketRole.Fisher;
            if (!fish && !(harbor.Wharf.Store && r.Errand == Errand.Quay))
                return false;
            house = harbor.Wharf.House(harbor, fish ? 0 : 1);
            return r.Destination.Equals(TableStance(house));
        }

        const float WorkingReach = LiftNet.Reach;

        bool WaitForTable(ref Resident r, Mind m, PierHouse house)
        {
            if (m.Work > 0) return false;
            // Leave room for someone turning with a basket in the
            // doorway. The next observation can clear the entrance.
            if ((r.Position.X - house.Door.X) * house.Side <= 0)
            {
                float radius = Shoulder + (r.LoadKg > 0 ? Basket : 0);
                var crowd = Nearby(Source.Resident, r.Id, r.Motion, radius);
                foreach (var other in crowd)
                {
                    if (other.Moving) continue;
                    Point d = other.At - house.Door;
                    // At the narrowest cross-section of the padded
                    // doorway, both edges must be blocked. Leave even
                    // a slim side passage to the walking search.
                    float across = MathF.Max(0, MathF.Abs(d.X) - (PierHouse.Wall + radius));
                    float along = PierHouse.Jamb - radius + MathF.Abs(d.Z);
                    float space = other.Space + PedestrianSearch.Extra;
                    if (across * across + along * along >= space * space) continue;
                    Pause(ref r, m, Job.Rest, other.At);
                    r.DelayedTicks++;
                    return true;
                }
                return false;
            }

            // Two full baskets opposite each other can close the last
            // step for both. The farther carrier takes the free end of
            // the slab while the nearer one works.
            const float wait = 2 * (Shoulder + Basket) + Spacing + PedestrianSearch.Extra + WorkingReach + .09f;
            Point offset = r.Position - r.Destination;
            if (offset.Squared > (wait + WorkingReach) * (wait + WorkingReach)) return false;
            foreach (var other in before)
            {
                if (other.Id == r.Id || other.LoadKg == 0) continue;
                float gap = (other.Position - r.Destination).Squared;
                if (gap > offset.Squared || gap == offset.Squared && other.Id > r.Id) continue;
                if (!ground.Visible(r.Position, r.Y + .85f, other.Position, other.Y + .85f)) continue;
                Point at = r.Destination + new Point(0, offset.Z >= 0 ? wait : -wait);
                if (Walk(ref r, m, at, .06f))
                {
                    Pause(ref r, m, Job.Rest, other.Position);
                    r.DelayedTicks++;
                }
                return true;
            }
            return false;
        }

        void ToTable(ref Resident r, Mind m, int index)
        {
            var harbor = island.Port.Harbor;
            var house = harbor.Wharf.House(harbor, index);
            Assign(ref r, m, house.Fish ? Errand.Market : Errand.Quay, TableStance(house));
            m.Path.Goal = r.Destination;
            m.Path.Points[m.Path.Count++] = new Point(harbor.Landing.X, house.Rail.Z);
            m.Path.Points[m.Path.Count++] = r.Destination;
        }

        // Estimate when each helper could first reach the drill. Let
        // shorter trips use it first. Leave only the overlap at home,
        // so distance already separating two arrivals costs no extra wait.
        // This is a household plan, never a reservation or movement cue.
        void ShareDrills()
        {
            var arrivals = new List<(int tick, int id)>();
            for (int i = 0; i < households; i++)
            {
                var m = minds[i];
                if (m.Site == null || i == Farmer || people[i].Role != MarketRole.Farmer) continue;
                int walk = (int)(Hz * m.Site.Lease.WorkMetres / (m.Pace * m.Tempo));
                arrivals.Add((walk, i));
            }
            arrivals.Sort();
            var free = new Dictionary<Point, int>();
            foreach (var (walk, id) in arrivals)
            {
                var site = minds[id].Site;
                Point at = site.Lease.Workplace;
                free.TryGetValue(at, out int next);
                // Preserve daylight for the shift and a loaded return.
                int slack = Math.Max(0, Rules.Dusk - 3 * walk - 60 * Hz);
                site.FieldDelay = Math.Min(slack, Math.Max(0, next - walk));
                free[at] = walk + site.FieldDelay + DrillSeconds * Hz;
            }
        }

        const int DrillSeconds = 4;

        bool AtWorkshop(in Resident r, Mind m) => m.Site != null && r.Id != Farmer && r.Id != Attendant &&
            r.LoadKg == 0 && r.Errand == m.Site.Stop && r.Destination.Equals(m.Site.Lease.Workplace);

        static readonly Errand[] Helpers = { Errand.Well, Errand.Garden, Errand.Mill };
        static readonly Errand[] Ashore = { Errand.Market, Errand.Inn };
        static readonly Errand[] Camp = { Errand.Well, Errand.Inn };

        static Errand[] Errands(in Resident r) => r.Role switch
        {
            MarketRole.Farmer => Helpers,
            MarketRole.Sailor => Ashore,
            MarketRole.Forester or MarketRole.Hunter => Camp,
            _ => Trades[(int)r.Occupation]
        };

        // Full cycles per second. A quiet scan and a repeated sifting
        // motion need different tempos even for the same person.
        static float WorkRate(in Resident r) => r.Role switch
        {
            MarketRole.Hunter => 0.18f,
            MarketRole.Forester => 0.32f,
            MarketRole.Sailor => 0.44f,
            MarketRole.Miller => 0.82f,
            MarketRole.Farmer when r.Errand == Errand.Reap => 0.72f,
            MarketRole.Gardener => 0.63f,
            MarketRole.Merchant => 0.36f,
            MarketRole.Shopkeeper => 0.30f,
            _ => 0.58f
        };

        bool TimeForWork(in Resident r, Mind m)
        {
            var site = m.Site;
            float pace = m.Pace * m.Tempo * (1 - 0.13f * r.Fatigue);
            float seconds = (Rules.Dusk - Clock) * Dt;
            Point street = Street(r, pace, 1, ref seconds);
            float there = street.Distance(site.Lease.Workplace);
            if (r.Errand == Errand.Leave) there = site.Lease.WorkMetres;
            float home = site.Lease.WorkMetres;
            // The measured return stays in the budget while working. In
            // exposed country leave an extra margin before losing light.
            float reserve = 22 + 60 * site.Risk;
            if (seconds >= (home + 4 * there) * 1.35f / pace + reserve) return true;
            if (seconds < (home + there) * 1.20f / pace + reserve) return false;
            float walk = search.Metres(street, site.Lease.Workplace, 0.82f, Shoulder);
            return seconds >= (home + walk) * 1.25f / pace + reserve;
        }

        bool BeginShift(ref Resident r, Mind m)
        {
            var site = m.Site;
            if (site == null || r.Id == Farmer || r.Id == Attendant) return false;
            if (m.Visit)
            {
                // Seasonal journey frequency influences how soon another
                // visit pays. Hunger and actual travel still take priority.
                int interval = Rules.Dusk / Math.Max(1, (int)site.Lease.Trips);
                if (r.Errand == site.Stop || m.Since[(int)site.Stop] < interval ||
                    m.Hunger > 85 * Hz && r.Errand != Errand.Inn) return false;
            }
            if (!TimeForWork(r, m)) return false;
            bool leaving = r.Errand == Errand.Leave;
            Assign(ref r, m, site.Stop, site.Lease.Workplace);
            if (leaving) site.Depart(m.Path, r.Destination, false, 0.82f);
            return true;
        }

        // A landing links two different kinds of work. The watch can
        // secure lines ashore even when the fishing ground is closed.
        bool OpenWater(Workshop site, Point at) => site.Depth > 0 &&
            Weather.WindAt(at).Length * site.Exposure < 5.5f && Weather.Rain < 0.85f;

        Point WatchPost => island.Port.Landing - new Point(0, island.Port.Harbor.PierLength - 0.90f);

        bool CanKeepWatch(in Resident r, Mind m)
        {
            // The household walk ends at the landing. Budget both extra
            // legs on the boards, the watch itself and the walk home.
            float pace = m.Pace * m.Tempo * (1 - 0.13f * r.Fatigue);
            float walk = r.Position.Distance(WatchPost) + WatchPost.Distance(island.Port.Landing) +
                         m.Site.Lease.WorkMetres;
            return OpenWater(m.Site, r.Position) && (Rules.Dusk - Clock) * Dt > walk * 1.35f / pace + 28;
        }

        bool FieldStop(in Resident r, Mind m) => AtWorkshop(r, m) &&
            r.Role is MarketRole.Farmer or MarketRole.Forester or MarketRole.Hunter;

        int ShiftSeconds(in Resident r, Workshop site)
        {
            var supply = site.Supply;
            return r.Role switch
            {
                MarketRole.Sailor => OpenWater(site, r.Position) ? 14 : 24,
                MarketRole.Fisher => 8 + supply.Fish / 32,
                MarketRole.Hunter => 8 + (int)(supply.Game / 7f * (1 - site.Risk)),
                MarketRole.Forester => 7 + supply.Timber / 16,
                MarketRole.Farmer => DrillSeconds + (Crop > Rules.Day / 2 ? 3 : 0),
                MarketRole.Gardener => 8 + (255 - supply.Cultivation) / 14,
                MarketRole.Miller => 5 + Math.Min(8, Inventory(Errand.Mill, Goods.Meal)),
                _ => 5
            };
        }

        Point Lookout(in Resident r, Mind m)
        {
            var site = m.Site;
            Point here = r.Position;
            Point toward = (site.Resource - here).Unit;
            float sweep = MathF.Sin(m.Work * Dt * 0.94f);
            switch (r.Role)
            {
                case MarketRole.Sailor:
                    // Watch the sea lane, then turn across the moorings.
                    return here + toward * 6 + toward.Right * (sweep * 3);
                case MarketRole.Fisher:
                    return here + toward * 2;
                case MarketRole.Hunter:
                    // Alternate sign underfoot with a scan across cover.
                    if (site.Supply.Game == 0 || m.Work % (6 * Hz) < 2 * Hz)
                        return here + toward * 0.65f;
                    return here + toward * 3 + toward.Right * (sweep * (1 + 4 * site.Risk));
                case MarketRole.Forester:
                    // Sight along the retained seed tree and check the
                    // downwind side. A cleared yard has no standing timber.
                    if (site.Supply.Timber == 0) return site.Lease.Workplace;
                    return site.Resource + Weather.WindAt(here) * (0.20f + 0.18f * sweep);
                case MarketRole.Miller:
                    return island.Port.Wheel;
                default:
                    return r.Destination;
            }
        }
    }
}
