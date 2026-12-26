using System;
using Labyrinth.Contracts;

namespace Labyrinth.Life
{
    public sealed partial class Village
    {
        // The survey owns trade and the farm assignment. Physical carrying
        // abilities and temperament stay with the person when work changes.
        static readonly (float pace, float stride, int kg, int interest, int appetite)[] Skills =
        {
            (0.96f,1.10f,6,3,0), (1.39f,1.30f,4,6,1), (0.78f,0.96f,4,4,0),
            (1.08f,1.15f,10,3,0), (1.19f,1.23f,7,4,0), (1.42f,1.31f,0,12,10),
            (0.86f,1.05f,0,8,2), (1.04f,1.16f,0,4,0), (1.11f,1.19f,6,8,5),
            (1.19f,1.23f,7,4,0), (1.16f,1.21f,12,4,1), (1.07f,1.14f,5,5,0)
        };

        static readonly Errand[][] Trades =
        {
            new[] { Errand.Mill, Errand.Garden, Errand.Market },
            new[] { Errand.Inn, Errand.Market, Errand.Well },
            new[] { Errand.Quay, Errand.Market },
            new[] { Errand.Market, Errand.Inn, Errand.Mill, Errand.Quay, Errand.Well },
            new[] { Errand.Garden, Errand.Well, Errand.Mill, Errand.Market },
            new[] { Errand.Mill, Errand.Garden, Errand.Market }
        };

        const int Places = (int)Errand.Serve + 1;
        readonly Point[] sites = new Point[Places];

        sealed class Mind
        {
            public Workshop Site;
            public BenchVisit Bench;
            public readonly Footpath Path = new Footpath();
            public readonly int[] Since = new int[Places], Seen = new int[Places];
            public readonly float[] Interest = new float[Places];
            public ulong Random, Cooldown, LastAlarm, LastSeen, Caution;
            public float Pace, Stride, Tempo;
            public int Hunger, Fatigue, Wake, Work, Trips, Glance, FieldDone, Unload, Familiar = -1;
            public int Partner = -1;
            public bool Up, Visit, Cut, Alarm, Interrupted, Pursuing, Missed;
            public Point Attention, Spot, Treasure, Headward;
            public int Family = -1, Haunt = -1; // only for the rest of a household
        }

        // A district can have many more workshops than active households.
        // Reserve specialists first. Among eligible homes prefer the shorter
        // journey and the busier doorstep, with a stable tie break.
        static readonly (int id, Trade skill)[] Specialists =
        {
            (3, Trade.Mill), (11, Trade.Inn), (1, Trade.Market), (0, Trade.Garden),
            (4, Trade.Fish), (10, Trade.Grain), (8, Trade.Market), (9, Trade.Fish),
            (2, Trade.Inn), (7, Trade.Inn), (5, Trade.Market), (6, Trade.Garden)
        };

        int[] Addresses()
        {
            int[] plot = new int[people.Length];
            if (people.Length == 0 || island.Plots.Count == people.Length)
            {
                for (int i = 0; i < plot.Length; i++) plot[i] = i;
                return plot;
            }
            Port p = island.Port;
            var taken = new bool[island.Plots.Count];
            var accessible = new bool[taken.Length];
            for (int i = 0; i < taken.Length; i++)
            {
                var home = new Home(i, island);
                accessible[i] = ground.Clear(home.Bed, home.Approach, Shoulder, i, home);
            }
            void Match(int id, Trade skill)
            {
                Point work = skill switch
                {
                    Trade.Mill => p.Wheel,
                    Trade.Fish => p.Landing,
                    Trade.Garden => p.Well,
                    Trade.Grain => island.Farm.Gate,
                    Trade.Market => p.Seller,
                    _ => p.Market
                };
                int best = -1;
                (bool shut, bool otherTrade, float walk, ulong tie) cost = default;
                for (int i = 0; i < taken.Length; i++)
                {
                    if (taken[i]) continue;
                    Plot house = island.Plots[i];
                    float wear = Rules.Clamp(island.Sample(house.Door).Wear, 0, 1);
                    var bid = (!accessible[i], house.Use != skill, house.Door.Distance(work) / (1 + 0.12f * wear),
                               Rules.Stream(island.Seed ^ (ulong)id, (ulong)i));
                    if (best >= 0 && bid.CompareTo(cost) >= 0) continue;
                    best = i;
                    cost = bid;
                }
                plot[id] = best;
                taken[best] = true;
            }
            if (Farmer >= 0) Match(Farmer, Trade.Grain);
            foreach (var seat in Specialists)
                if (seat.id != Farmer && seat.id < plot.Length) Match(seat.id, seat.skill);
            for (int i = Skills.Length; i < plot.Length; i++)
                if (i != Farmer) Match(i, island.Plots[i].Use);
            return plot;
        }

        int Settle()
        {
            Port p = island.Port;
            var market = Market.For(island);
            int[] addresses = settlement == null ? Addresses() : null;
            int seller = households == 0 ? -1 : settlement?.Attendant ?? -1;
            if (seller < -1 || seller >= households) throw new ArgumentException("Missing counter attendant");
            float nearest = float.PositiveInfinity;
            for (int i = 0; i < households; i++)
            {
                Residence lease = settlement == null ? default : settlement.Homes[i];
                Home home = settlement == null ? new Home(addresses[i], island) : new Home(lease, island);
                var ability = Skills[i % Skills.Length];
                ulong random = Rules.Stream(island.Seed, 117 + (ulong)i);
                Trade trade = settlement != null ? lease.Work : i == Farmer ? Trade.Grain : island.Plots[home.Plot].Use;
                float pace = i == Farmer || trade == Trade.Grain ?
                    MathF.Max(ability.pace, ability.stride * 70 / 60) : ability.pace;
                ref Resident r = ref people[i];
                r = new Resident
                {
                    Id = i, Identity = new Identity(island.Seed, i), Home = home, Occupation = trade,
                    Role = settlement == null ? MarketRole.None : market.Role(i),
                    CapacityKg = i == Farmer ? Math.Max(ability.kg, 5) : ability.kg, Job = Job.Sleep,
                    Destination = home.Bed, Curiosity = ability.interest,
                    Patience = 0.65f + 0.7f * Rules.Unit(random, 79),
                    Motion = new Motion
                    {
                        Position = home.Bed, Y = home.Fitted ? home.Bedding.Top : home.Floor, Yaw = home.Outward.Right.Yaw,
                        Phase = (Rules.Stream(island.Seed, 72 + (ulong)i) % 500) / 500f,
                        Gaze = home.Door, Surface = Footing.Indoors, Pressure = 1
                    }
                };
                var m = minds[i] = new Mind
                {
                    Random = random, Pace = pace, Stride = ability.stride,
                    Headward = Interior.TryGet(island, i, out var room) ? room.Headward : -home.Outward,
                    Hunger = (int)(Rules.Stream(random, 41) % (64 * Hz)),
                    Tempo = 0.9f + (Rules.Stream(random, 39) % 200) * 0.001f
                };
                r.Hunger = m.Hunger / (85f * Hz);
                for (int j = 0; j < Places; j++)
                {
                    m.Interest[j] = 0.7f + (Rules.Stream(random, 90 + (ulong)j) % 660) * 0.001f;
                    m.Since[j] = (int)(Rules.Stream(random, 150 + (ulong)j) % (42 * Hz));
                    m.Seen[j] = -1;
                }
                // A trading boat brings its own crew. Prefer an occupied market
                // address, then the shortest walk from the other households.
                float walk = home.Approach.Distance(p.Seller) + (trade == Trade.Market ? 0 : 1000);
                if (settlement == null && i != Farmer && p.Supplier != Supplier.TradingBoat && walk < nearest)
                {
                    nearest = walk;
                    seller = i;
                }
                // A sailor's opening surplus is freight awaiting collection.
                if (r.Role == MarketRole.Sailor && p.Harbor.Wharf.Store)
                    stores[(int)Errand.Quay, (int)Goods.Meal]++;
                else OpenStore(trade);
            }
            MountWork(market);
            sites[(int)Errand.Mill] = Workplace(Trade.Mill, p.Wheel, p.Center);
            sites[(int)Errand.Garden] = Workplace(Trade.Garden, p.Well, p.Center);
            sites[(int)Errand.Inn] = Workplace(Trade.Inn, p.Market, p.Center);
            sites[(int)Errand.Market] = Stance(p.Market, p.Center);
            sites[(int)Errand.Well] = ground.Well.Stance;
            turns = Wellhead.Lift(island) / (2 * MathF.PI * Wellhead.Drum);
            sites[(int)Errand.Quay] = Stance(p.Landing, p.Center);
            sites[(int)Errand.Serve] = p.Seller;
            for (int i = 0; i < households; i++)
            {
                ref Resident r = ref people[i];
                var m = minds[i];
                Point work = i == Farmer ? island.Farm.Crop : i == seller ? p.Seller :
                             settlement != null ? settlement.Homes[i].Workplace :
                             sites[(int)Trades[(int)r.Occupation][0]];
                m.Wake = (int)(Hz * MathF.Max(0.5f, 10 - r.Position.Distance(work) / (8 * m.Pace)
                                              - m.Hunger / (15f * Hz)));
            }
            return seller;
        }

        Point Stance(Point site, Point facing) => ground.Stand(site, facing - site, Shoulder + Basket, 2.6f);

        static int Busiest(ISettlement town, Trade work)
        {
            int id = -1;
            if (town == null) return id;
            for (int i = 0; i < town.Homes.Count; ++i)
                if (town.Homes[i].Work == work && (id < 0 || town.Homes[i].Trips > town.Homes[id].Trips)) id = i;
            return id;
        }

        Point Workplace(Trade trade, Point near, Point fallback)
        {
            int busiest = Busiest(settlement, trade);
            if (busiest >= 0)
            {
                var h = settlement.Homes[busiest];
                Point station = trade == Trade.Garden || trade == Trade.Mill && Market.For(island).HasLedger
                    ? h.Workplace : h.Approach;
                return Stance(station, fallback);
            }
            Point best = fallback;
            float distance = float.PositiveInfinity;
            foreach (var r in people)
            {
                if (r.Occupation != trade || r.Home.Approach.Distance(near) >= distance) continue;
                best = r.Home.Approach + r.Home.Outward * 0.64f;
                distance = r.Home.Approach.Distance(near);
            }
            return Stance(best, fallback);
        }

        void Assign(ref Resident r, Mind m, Errand job, Point target)
        {
            r.Errand = job;
            r.Destination = target;
            m.Work = m.Unload = 0;
            m.Path.Reset();
            m.Missed = false;
            if (m.Site != null && job == Errand.Return && r.Position.Distance(m.Site.Lease.Workplace) <= 0.82f)
                m.Site.Depart(m.Path, target, true, 0.045f);
        }

        void Assign(ref Resident r, Mind m, Errand job) => Assign(ref r, m, job,
            job == Errand.Return ? r.Home.Approach : sites[(int)job]);

        bool Fits(Resident r, Mind m, Errand next, int kilograms)
        {
            float time = (Rules.Dusk - Clock) * Dt;
            Point site = sites[(int)next];
            float load = 1 + 0.026f * kilograms;
            float pace = m.Pace * m.Tempo * (1 - 0.13f * r.Fatigue);
            Point street = Street(r, pace, load, ref time);
            if (next == Errand.Well && r.CapacityKg > 0) return CanDraw(r, m, street, time, pace);
            if (next == Errand.Serve && counter != null)
                return (street.Distance(r.Home.Approach) + 2 * counter.Length) * 1.45f / pace + 21 < time;
            float lower = (street.Distance(site) * load + site.Distance(r.Home.Approach)) / pace;
            const float allowance = 1.28f;
            if (lower * allowance + 19 >= time) return false;
            // Routes around a river bend can take nearly four times the
            // straight-line round trip. Only skip the search with that much
            // slack or for a trip already under way. Two gardens may have
            // the same errand but stand on opposite banks.
            if (next == r.Errand && r.Destination.Equals(site) || 4 * lower + 52 < time) return true;
            float reach = next == Errand.Well ? Wellhead.Tolerance : next == Errand.Serve ? 0.17f : 0.82f;
            float there = search.Metres(street, site, reach, Shoulder + (kilograms > 0 ? Basket : 0));
            float back = search.Metres(site, r.Home.Approach, 0.045f, Shoulder);
            // Keep the allowance for turns, wet slopes and queues over
            // both measured legs before accepting a parcel. An empty
            // walker can still turn back. Earlier charts keep their hours.
            float margin = kilograms > 0 && m.Site != null ? allowance : 1.12f;
            return (there * load + back) * margin / pace + 21 < time;
        }

        void Next(ref Resident r, Mind m)
        {
            if (BeginShift(ref r, m)) return;
            if (r.Id == Farmer && !m.Visit && CanFarm(r, m))
            {
                m.Visit = true;
                m.FieldDone = 0;
                Point start = Trail(r.Position);
                if (start.Equals(island.Farm.Gate)) ChooseTask(ref r, m);
                else
                {
                    Assign(ref r, m, Errand.ToFarm, start);
                    m.Site?.Depart(m.Path, start, false, 0.175f);
                }
                return;
            }
            if (r.Id == Attendant && Stock > 0 && r.Errand != Errand.Serve && (m.Hunger < 85 * Hz ||
                m.Site != null && (!m.Visit || r.Errand == Errand.Inn))
                && m.Since[(int)Errand.Serve] > (m.Trips == 0 ? -1 : 25 * Hz) && Fits(r, m, Errand.Serve, 0))
            {
                if (counter == null) Assign(ref r, m, Errand.Serve);
                else Assign(ref r, m, Errand.Serve, counter.Steps[0]);
                return;
            }
            Errand choice = Errand.Return;
            float best = float.NegativeInfinity;
            if (m.Hunger > 85 * Hz && r.Errand != Errand.Inn && m.Since[(int)Errand.Inn] > 23 * Hz)
                choice = Errand.Inn;
            else
            {
                foreach (Errand candidate in Errands(r))
                {
                    if (candidate == r.Errand) continue;
                    int k = (int)candidate;
                    float score = m.Since[k] * Dt * m.Interest[k];
                    if (candidate == Errand.Market || candidate == Errand.Garden || candidate == Errand.Mill)
                        score += m.Seen[k] > 0 ? 8 : m.Seen[k] == 0 ? -12 : 0;
                    if (candidate == Errand.Inn) score += m.Hunger * Dt / 5;
                    if (candidate == Errand.Well && m.Seen[(int)Errand.Inn] == 0) score += 18;
                    score -= r.Position.Distance(sites[k]) / m.Pace * (0.5f + m.Fatigue / 32000f);
                    if (score > best) { best = score; choice = candidate; }
                }
            }
            if (choice != Errand.Return && !Fits(r, m, choice, 0)) choice = Errand.Return;
            Assign(ref r, m, choice);
        }

        void Pause(ref Resident r, Mind m, Job job, Point target)
        {
            if (r.Job != job) r.Motion.Phase = 0;
            Home shelter = job == Job.Sleep || r.Errand == Errand.Bed ? r.Home :
                hall != null && hall.Home.Inside(r.Position) ? hall.Home : default;
            Rest(ref r.Motion, shelter, r.LoadKg);
            Face(ref r.Motion, target, 3.6f);
            r.Job = job;
            if (job == Job.Tend && r.Errand == Errand.Well)
            {
                r.Motion.Phase = DrawPhase(r, m);
                return;
            }
            float cadence = job == Job.Rest ? 0.21f : job == Job.Sleep ? 0.085f :
                            job == Job.Tend && r.LoadKg == 0 ? WorkRate(r) : 0.58f;
            r.Motion.Phase = Wrap(r.Motion.Phase + cadence * m.Tempo * Dt);
        }

        bool Walk(ref Resident r, Mind m, Point target, float reach, bool threshold = false)
        {
            float pace = m.Pace * m.Tempo * (1 - 0.13f * r.Fatigue);
            if (Travel(Source.Resident, r.Id, ref r.Motion, m.Path, target, reach,
                       threshold ? MathF.Min(pace, 1.02f) : MathF.Min(pace, 1.72f), m.Stride,
                       r.LoadKg, threshold ? r.Home : default)) return true;
            r.Job = m.Path.Stalled == 0 ? Job.Walk : Job.Rest;
            if (m.Path.Stalled > 0)
            {
                r.DelayedTicks++;
                if (m.Path.Stalled >= 5 * Hz && r.LoadKg == 0 && r.Errand >= Errand.Well && r.Errand <= Errand.Serve &&
                    (!AtWorkshop(r, m) || m.Visit || m.Path.Stalled >= 30 * Hz))
                {
                    Miss(ref r, m);
                    Next(ref r, m);
                }
            }
            return false;
        }

        void Miss(ref Resident r, Mind m)
        {
            if (m.Missed) return;
            m.Missed = true;
            r.Misses++;
            Cue(Source.Resident, r.Id, LifeCue.Miss, r.Motion, 0, r.LoadKg, r.Load);
        }

        void Advance(ref Resident r, Mind m, CargoObservation cargo, bool dawn, ref bool cutting)
        {
            if (dawn)
            {
                m.Up = m.Visit = false;
                m.Wake = Math.Max(Hz / 2, m.Wake - Math.Min(2 * Hz, m.Hunger / 30));
            }
            m.Hunger = Math.Min(65535, m.Hunger + 1);
            m.Fatigue = r.Moving ? Math.Min(65535, m.Fatigue + 1 + r.LoadKg / 5) : Math.Max(0, m.Fatigue - 3);
            r.Fatigue = Rules.Clamp(m.Fatigue / 18000f, 0, 1);
            r.Hunger = Rules.Clamp(m.Hunger / (85f * Hz), 0, 1);
            for (int i = 0; i < Places; i++) m.Since[i] = Math.Min(65535, m.Since[i] + 1);
            if (!ServeHall(ref r, m)) AdvanceWork(ref r, m, cargo, ref cutting);
            r.Metres += r.Position.Distance(before[r.Id].Position);
        }

        // A stop on a bed can be an afternoon break, a wait for the
        // shared doorway or a return at dusk. Give the walker time to
        // stop and turn. Sitting on the roll does not count as sleep.
        void OnBedding(ref Resident r, Mind m, bool sleeping, Point across)
        {
            bool head = r.Id < households;
            if (sleeping || !r.Home.Fitted)
            {
                if (sleeping && r.Job != Job.Sleep) Cue(Source.Resident, r.Id, LifeCue.Sleep, r.Motion);
                Pause(ref r, m, sleeping ? Job.Sleep : Job.Rest, r.Position + across);
                return;
            }
            bool aligned = head || Point.Forward(r.Yaw).Dot(m.Headward) > .9998f;
            if (r.Posture != Job.Sit || !aligned)
            {
                Pause(ref r, m, Job.Rest, head ? r.Home.Door : r.Position + m.Headward);
                return;
            }

            ref readonly var last = ref before[r.Id];
            Pause(ref r, m, Job.Rest, r.Position + m.Headward);
            r.Motion.Phase = last.Phase;
            if (last.Posture == Job.Sit && (Tick + (ulong)r.Id * 3) % 7 != 0)
            {
                r.Motion.Gaze = last.Gaze;
                return;
            }
            // The foot of the mat is ahead when sitting up. A relative
            // or visitor passing in front can draw the eye, never through
            // a partition or up the stairs to another floor.
            var forward = -m.Headward;
            Point focus = r.Position + forward;
            float best = 3.6f;
            var self = r;
            void Observe(Point at, float floor, float eyes)
            {
                Point delta = at - self.Position;
                float range = delta.Length;
                if (range < .25f || range >= best || delta.Dot(forward) < -.04f ||
                    MathF.Abs(floor - self.Y) > .6f ||
                    !ground.Visible(self.Position, self.Y + .46f * self.Identity.Height, at, floor + eyes)) return;
                focus = at;
                best = range;
            }
            foreach (ref readonly var p in before.AsSpan())
                if (p.Id != r.Id && p.Job != Job.Sleep && r.Home.Inside(p.Position))
                    Observe(p.Position, p.Y, p.Identity.Height * (p.Posture == Job.Sit ? .46f : .86f));
            foreach (var visitor in visitors)
                if (visitor.Active && r.Home.Inside(visitor.Position))
                    Observe(visitor.Position, visitor.Y, 1.4f);
            r.Motion.Gaze = focus;
        }

        void AdvanceWork(ref Resident r, Mind m, CargoObservation cargo, ref bool cutting)
        {
            if (r.Errand == Errand.Bed)
            {
                if (AtBench(ref r, m)) return;
                if (!Walk(ref r, m, r.Home.Bed, 0.05f, true)) return;
                if (!m.Up && Clock >= m.Wake + (m.Site?.FieldDelay ?? 0) && Clock < Rules.Dusk / 2)
                {
                    m.Up = true;
                    Assign(ref r, m, Errand.Leave, r.Home.Approach);
                    Cue(Source.Resident, r.Id, LifeCue.Wake, r.Motion);
                }
                else
                {
                    bool sleeping = Clock >= Rules.Dusk || !m.Up;
                    OnBedding(ref r, m, sleeping, r.Home.Outward.Right);
                    return;
                }
            }
            if (r.Errand == Errand.Leave)
            {
                if (Walk(ref r, m, r.Home.Approach, 0.046f, true)) Next(ref r, m);
                return;
            }
            if (React(ref r, m) || Pursue(ref r, m, cargo)) return;
            // A gust or a long interruption can close a watch after
            // departure. Keep the miss and walk back along the pier.
            if (r.Role == MarketRole.Sailor && r.Errand == Errand.Quay && r.LoadKg == 0 &&
                r.Destination.Equals(WatchPost) && !CanKeepWatch(r, m))
            {
                Miss(ref r, m);
                Next(ref r, m);
            }
            if (r.Errand == Errand.Return)
            {
                if (HomeAgain(ref r, m)) ComeInside(ref r, m);
                return;
            }
            if (r.LoadKg > 0 && Clock >= Rules.Dusk) Miss(ref r, m);
            if (counter != null && r.Id == Attendant && (r.Errand == Errand.Serve || r.Errand == Errand.Close))
            {
                FollowCounter(ref r, m);
                return;
            }
            if (r.Errand >= Errand.ToFarm)
            {
                Field(ref r, m, ref cutting);
                return;
            }
            // Preserve a committed parcel through a queue or late arrival.
            if (r.LoadKg == 0 && (Clock >= Rules.Dusk ||
                (Clock > Rules.Dusk - 270 * Hz && (Tick + (ulong)r.Id) % Hz == 0 &&
                 !(AtWorkshop(r, m) ? TimeForWork(r, m) : Fits(r, m, r.Errand, 0)))))
            {
                if (AtWorkshop(r, m) && !m.Visit) Miss(ref r, m);
                Assign(ref r, m, Errand.Return);
                Walk(ref r, m, r.Home.Approach, 0.045f);
                return;
            }
            if (r.Errand == Errand.Well)
            {
                if (AtBucket(ref r, m)) Service(ref r, m);
                return;
            }
            bool table = AtTable(r, out var house);
            if (table && WaitForTable(ref r, m, house)) return;
            float reach = table || PierWork(r, m) && r.Destination.Equals(m.Site.Cast)
                ? WorkingReach : r.Errand == Errand.Serve ? 0.17f : 0.82f;
            if (!ApproachWork(ref r, m, r.Destination, reach, Collecting(r))) return;
            if (!Contact(r, r.Destination, reach))
            {
                Pause(ref r, m, Job.Rest, r.Destination);
                r.DelayedTicks++;
                return;
            }
            Service(ref r, m);
        }

        // Reaching a shelf with an empty hand doesn't guarantee there is
        // room for the basket. Step clear before moving any inventory.
        bool ApproachWork(ref Resident r, Mind m, Point target, float reach, bool collecting)
        {
            if (collecting && r.Position.Distance(target) <= reach &&
                ground.Blocked(r.Position, r.Position, Shoulder + Basket))
            {
                Point spot = ground.Stand(target, r.Position - target, Shoulder + Basket, reach);
                Walk(ref r, m, spot, 0.01f);
                return false;
            }
            // The nearest place in plan view can be down a steep bank or
            // behind a post. Close the last gap under the same shoulder
            // and traffic rules instead of waiting there with a full load.
            if (r.Position.Distance(target) <= reach && !Contact(r, target, reach))
            {
                reach = MathF.Min(reach, 0.045f);
                var path = m.Path;
                if (!path.Waiting && path.Points[path.Count - 1].Distance(target) > reach) path.Reset();
            }
            return Walk(ref r, m, target, reach);
        }

        bool Contact(Resident r, Point target, float reach)
        {
            float y = ground.Height(target);
            return r.Position.Distance(target) <= reach && MathF.Abs(y - r.Y) < 0.80f &&
                   ground.Visible(r.Position, r.Y + 0.70f, target, y + 0.70f);
        }
    }
}
