using System;
using Labyrinth.Contracts;

namespace Labyrinth.Life
{
    public enum SupplyOffer : byte { None, Buy, SoldOut, Packed, TooDear }

    public sealed partial class Village
    {
        public const byte ProvisionSeconds = 120;
        public byte Stock { get; private set; }
        public byte Price => island.Port.Price;
        public Supplier Supplier => island.Port.Supplier;
        public int Meals { get; private set; }
        public int GroundKg { get; private set; }
        public int GardenHarvests { get; private set; }
        public float WheelPhase { get; private set; }
        public float WheelRadiansPerSecond { get; private set; }
        readonly int[,] stores = new int[Places, (int)Goods.Fish + 1];
        int ripening;
        public int Inventory(Errand site, Goods goods) => stores[(int)site, (int)goods];

        // Caller already owns action admission and exclusions (occupied hands,
        // victory, wipe). The seller's stall has a box for unattended trade.
        public SupplyOffer Offer(Sailor buyer)
        {
            if (!buyer.Active) return SupplyOffer.None;
            Port port = island.Port;
            var stand = ground.Stall;
            bool counter = stand.AtCounter(port, buyer);
            if (!counter && !stand.AtSlot(buyer)) return SupplyOffer.None;
            float y = counter ? ground.Height(port.Counter) : stand.Floor(island, stand.Center);
            if (!(MathF.Abs(buyer.Y - y) <= 1) ||
                counter && !ground.Visible(buyer.Position, buyer.Y + 1.50f, port.Counter, y + 1.50f) ||
                stand.Exchange && !ground.Visible(buyer.Position, buyer.Y + 1.50f, stand.Slot, stand.SlotY(island)))
                return SupplyOffer.None;
            if (Stock == 0) return SupplyOffer.SoldOut;
            if (buyer.Provisions != 0) return SupplyOffer.Packed;
            return buyer.Purse < Price ? SupplyOffer.TooDear : SupplyOffer.Buy;
        }

        public bool CanBuy(Sailor buyer) => Offer(buyer) == SupplyOffer.Buy;

        public bool TryBuy(int seat, ref Sailor buyer)
        {
            if ((uint)seat >= Rules.Crew || !CanBuy(buyer)) return false;
            Stock--;
            buyer.Purse -= Price;
            buyer.Provisions = ProvisionSeconds;
            buyer.WorkTicks = 0;
            var stand = ground.Stall;
            Point sale = stand.Exchange ? stand.Slot : island.Port.Seller;
            float y = stand.Exchange ? stand.SlotY(island) : ground.Height(sale);
            Sound(Source.Crew, seat, LifeCue.Sale, sale, y, 0.70f, Price);
            return true;
        }

        // Release a kilogram of local surplus per occupied address. Fresh water
        // still has to be brought to the kitchen or garden through the streets.
        void OpenStore(Trade trade)
        {
            switch (trade)
            {
                case Trade.Mill: stores[(int)Errand.Mill, (int)Goods.Meal]++; break;
                case Trade.Grain: stores[(int)Errand.Mill, (int)Goods.Grain]++; break;
                case Trade.Garden: stores[(int)Errand.Garden, (int)Goods.Grain]++; break;
                case Trade.Inn: stores[(int)Errand.Inn, (int)Goods.Meal]++; break;
                case Trade.Market: stores[(int)Errand.Market, (int)Goods.Meal]++; break;
                case Trade.Fish: stores[(int)Errand.Market, (int)Goods.Fish]++; break;
            }
        }

        void TurnWheel()
        {
            if (Clock < Rules.Dusk && Inventory(Errand.Garden, Goods.Water) >= 2)
                ripening = Math.Min(ushort.MaxValue, ripening + 1);
            Point wheel = island.Port.Wheel;
            Surface current = island.Sample(wheel);
            float drive;
            int entries;
            if (settlement != null)
            {
                MillDrive mill = settlement.Drive;
                double before = mill.Phase((Tick - 1) / (double)Hz);
                WheelPhase = (float)mill.Phase(Tick / (double)Hz);
                entries = (int)Math.Floor(before + Math.Abs((double)mill.RadiansPerSecond) / (Hz * mill.Pitch));
                drive = mill.Flow.Length;
            }
            else
            {
                // Estimate a 1.6 m, twelve-paddle wheel from the race.
                drive = current.Flow.Length * Rules.Clamp(current.Depth / 0.22f, 0, 1);
                WheelRadiansPerSecond = MathF.Min(drive / 1.6f, 2.4f) * (current.Flow.Z < 0 ? -1 : 1);
                WheelPhase += MathF.Abs(WheelRadiansPerSecond) * (12 / (2 * MathF.PI)) * Dt;
                entries = (int)WheelPhase;
                WheelPhase -= entries;
            }
            if (entries <= 0) return;
            ref int grain = ref stores[(int)Errand.Mill, (int)Goods.Grain];
            int kg = Math.Min(grain, entries);
            if (kg != 0)
            {
                grain -= kg;
                stores[(int)Errand.Mill, (int)Goods.Meal] += kg;
                GroundKg += kg;
            }
            Sound(Source.Wheel, 0, LifeCue.Grind, wheel, current.Water, MathF.Min(1, drive), kg);
        }

        const int HandlingSeconds = 2;
        static int HandlingTicks(in Resident r, Mind m, int seconds) =>
            seconds * Hz + (int)(m.Random % 101) + r.LoadKg * 5;

        // Only a moving rim strikes the surface. A hail suspends this service,
        // so neither the soaked interval nor the return steps can sound twice.
        void Lift(ref Resident r, Mind m)
        {
            float step = 1f / HandlingTicks(r, m, ShiftSeconds(r, m.Site));
            float phase = Rules.Clamp(1 - m.Work * step, 0, 1);
            r.Motion.Phase = phase;
            if (!LiftNet.Station(island.Port.Harbor, r.Position, out var edge)) return;
            var net = new LiftNet(island, edge, phase, Tick * Dt, Weather.Rain);
            if (!net.Active || net.Lowered <= 0 || net.Paying == 1 && net.Hauling == 0) return;
            var before = new LiftNet(island, edge, phase - step, (Tick - 1) * Dt, Weather.Rain);
            float height = r.Identity.Height;
            bool entry = net.Hauling == 0 && before.Foot(height) > before.Surface && net.Foot(height) <= net.Surface;
            bool clear = net.Hauling > 0 && before.Rim(height) < before.Surface && net.Rim(height) >= net.Surface;
            if (entry || clear)
            {
                float strike = entry ? .44f : .27f;
                Sound(Source.Resident, r.Id, LifeCue.NetWater, net.Contact, net.Surface, net.Angling ? strike * .56f : strike);
            }
        }

        void Service(ref Resident r, Mind m)
        {
            Errand here = r.Errand;
            int site = (int)here;
            bool shift = AtWorkshop(r, m);
            bool table = AtTable(r, out var house);
            bool fishing = !table && PierWork(r, m);
            bool casting = fishing && r.Destination.Equals(m.Site.Cast);
            if (m.Work == 0)
            {
                // A keeper returning with water is unloading a parcel.
                // Only empty hands can begin the full shift behind the bar.
                int seconds = shift || casting ? ShiftSeconds(r, m.Site) :
                    r.LoadKg == 0 && hall != null && r.Destination.Equals(hall.Room.Host) ?
                    Math.Max(HandlingSeconds, TimeAtBar(r, m, true)) :
                    here == Errand.Quay ? 6 : HandlingSeconds;
                m.Random = Rules.Stream(m.Random, 392);
                m.Work = here == Errand.Well ? DrawTicks(r, m) :
                         HandlingTicks(r, m, seconds);
                if (fishing && !casting) m.Work = Hz + 1; // check the lines at the landing
                if (here == Errand.Serve)
                {
                    m.Work = Math.Max(1, (int)Stock * (r.Role == MarketRole.Merchant ? 3 : 2) * Hz);
                    if (m.Site != null) m.Visit = true;
                }
                if (shift) m.Visit = true;
                if (here == Errand.Well)
                    Sound(Source.Resident, r.Id, LifeCue.Work, ground.Well.Grip,
                          ground.Well.Base + Wellhead.GripHeight, .45f);
                else if (!shift || r.Role != MarketRole.Hunter)
                    Cue(Source.Resident, r.Id, LifeCue.Work, r.Motion, 0.45f, r.LoadKg, r.Load);
            }
            bool lookout = r.Role == MarketRole.Sailor && here == Errand.Quay;
            Point face = table ? house.Bench :
                         casting ? LiftNet.Look(r.Position, Math.Sign(r.Position.X - island.Port.Landing.X)) :
                         here == Errand.Well ? ground.Well.Grip :
                         hall != null && r.Destination.Equals(hall.Room.Host) ? hall.Room.Caller :
                         hall != null && r.Destination.Equals(hall.Room.Caller) ? hall.Room.Host :
                         shift || lookout ? Lookout(r, m) : here == Errand.Serve ? island.Port.Counter :
                         here == Errand.Quay ? island.Port.Landing - new Point(0, 2) : r.Destination;
            // Short pauses between bouts stay at the same place and leave
            // enough time for the final handling before a collection.
            bool breathe = shift && m.Work > 2 * Hz && m.Work <= (2 + r.Patience) * Hz;
            Pause(ref r, m, breathe ? Job.Rest : Job.Tend, face);
            if (casting) Lift(ref r, m);
            // The catch is set down, sorted and lifted during this one
            // service. Keep its phase tied to the saved work remaining.
            if (table && house.Fish)
                r.Motion.Phase = Rules.Clamp(1 - m.Work / (float)HandlingTicks(r, m, HandlingSeconds), 0, 1);
            if (here == Errand.Serve)
            {
                if (m.Work > 1) m.Work--;
                bool waiting = false;
                foreach (Sailor s in visitors)
                    if (s.Active && s.Position.Distance(island.Port.Counter) < 0.82f &&
                        MathF.Abs(s.Y - r.Y) < 1 && ground.Visible(r.Position, r.Y + 1.4f, s.Position, s.Y + 1.4f))
                        waiting = true;
                if (Stock > 0 && (waiting || m.Work > 1 || m.Hunger < 85 * Hz)) return;
            }
            else if (--m.Work > 0) return;

            if (table && house.Fish)
            {
                // The parcel is still in hand. Neither a sale nor a new trip.
                bool missed = m.Missed;
                Assign(ref r, m, Errand.Market);
                m.Missed = missed;
                return;
            }
            // The guild shares freight. A returning fisher checking lines
            // or a market hand at the landing can relieve a non-carrier.
            if (here == Errand.Quay && !table && !casting && (!shift || fishing && m.Trips > 0) &&
                island.Port.Harbor.Wharf.Store && r.CapacityKg > 0 &&
                Inventory(here, Goods.Meal) > 0 && Fits(r, m, Errand.Market, 1))
            {
                ToTable(ref r, m, 1);
                return;
            }
            if (fishing && !casting)
            {
                if (CanKeepWatch(r, m) && !m.Site.Cast.Equals(default(Point)))
                    Assign(ref r, m, Errand.Quay, m.Site.Cast);
                else
                {
                    m.Since[site] = 0;
                    Next(ref r, m);
                }
                return;
            }
            m.Trips++;
            m.Since[site] = 0;
            if (here == Errand.Serve && counter != null)
            {
                Assign(ref r, m, Errand.Close, island.Port.Seller);
                return;
            }
            if (FieldStop(r, m))
            {
                // Checking sign, inspecting timber or tending a neighbour's
                // crop moves no shelf stock. Finish the trip in town.
                if (Fits(r, m, here, 0)) Assign(ref r, m, here);
                else Assign(ref r, m, Errand.Return);
                return;
            }
            if (shift && r.Role == MarketRole.Sailor && CanKeepWatch(r, m) &&
                ground.Clear(island.Port.Landing, WatchPost, Shoulder))
            {
                Assign(ref r, m, Errand.Quay, WatchPost);
                return;
            }
            if (r.LoadKg > 0)
            {
                stores[site, (int)r.Load] += r.LoadKg;
                // Only a finished delivery can refill a space on the shelf.
                // Preserve at least a kilogram for the kitchen and account
                // for the whole shipment in the carrier's delivery cue.
                if (here == Errand.Market && Stock < island.Port.Stock && stores[site, (int)r.Load] > 1)
                {
                    var pack = Market.For(island).Pack;
                    if (r.Load == Goods.Fish && pack == MarketPack.DriedFish ||
                        r.Load == Goods.Meal && pack == MarketPack.Flatbread)
                    {
                        stores[site, (int)r.Load]--;
                        Stock++;
                    }
                }
                r.Deliveries++;
                Cue(Source.Resident, r.Id, LifeCue.Deliver, r.Motion, 0.7f, r.LoadKg, r.Load);
                if (r.Load == Goods.Meal || r.Load == Goods.Grain)
                {
                    Spill(r.Position, r.LoadKg * 3);
                    Cue(Source.Resident, r.Id, LifeCue.Spill, r.Motion, 0.25f, r.LoadKg * 3, r.Load);
                }
                r.Load = Goods.None;
                r.LoadKg = 0;
            }
            else
            {
                if (here == Errand.Garden && (Collecting(r) || r.Role == MarketRole.Gardener))
                    GatherGarden();
                if (Collecting(r)) Collect(ref r, m);
            }

            if (here == Errand.Inn && m.Hunger > 20 * Hz)
            {
                Goods food = Inventory(here, Goods.Fish) > 0 ? Goods.Fish : Goods.Meal;
                if (Inventory(here, food) > 0 && Inventory(here, Goods.Water) > 0)
                {
                    stores[site, (int)food]--;
                    stores[site, (int)Goods.Water]--;
                    Meals++;
                    r.Meals++;
                    r.Hunger = m.Hunger = 0;
                    Cue(Source.Resident, r.Id, LifeCue.Eat, r.Motion, 0.28f, 1, food);
                }
            }
            m.Seen[site] = here switch
            {
                Errand.Garden => Inventory(here, Goods.Grain),
                Errand.Mill => Inventory(here, Goods.Grain) + Inventory(here, Goods.Meal),
                Errand.Market => Inventory(here, Goods.Fish) + Inventory(here, Goods.Meal),
                Errand.Inn => Inventory(here, Goods.Water),
                _ => 0
            };
            if (r.LoadKg != 0 || KitchenDuty(ref r, m)) return;
            if (here == Errand.Inn && m.Hunger > 85 * Hz && r.CapacityKg > 0 && m.Site != null)
            {
                // A hungry diner just saw the kitchen fail. Water first,
                // then a market parcel. Do not divert a garden bucket or
                // immediately revisit a shelf we just found bare.
                Errand source = m.Seen[site] == 0 ? Errand.Well : Errand.Market;
                bool available = source == Errand.Well ? WaterFor(r, m) == Errand.Inn :
                    m.Seen[(int)source] != 0 || m.Since[(int)source] > 23 * Hz;
                if (available && Fits(r, m, source, 0))
                {
                    Assign(ref r, m, source);
                    return;
                }
            }
            Next(ref r, m);
        }

        void GatherGarden()
        {
            if (ripening < 190 * Hz || Inventory(Errand.Garden, Goods.Water) < 2 ||
                Inventory(Errand.Garden, Goods.Grain) >= 10) return;
            ripening = 0;
            stores[(int)Errand.Garden, (int)Goods.Water] -= 2;
            stores[(int)Errand.Garden, (int)Goods.Grain] += 15;
            GardenHarvests++;
        }

        // A visit with water left but hunger unrelieved means the
        // kitchen lacked food. Both clocks and the observation survive
        // interruption. Eating resets hunger and ends the extra work.
        static bool MissedMeal(Mind m) => m.Site != null && m.Seen[(int)Errand.Inn] > 0 &&
            m.Hunger - m.Since[(int)Errand.Inn] > 85 * Hz;

        bool Collecting(in Resident r) => r.LoadKg == 0 && r.CapacityKg > 0 && Clock < Rules.Dusk &&
            !FieldStop(r, minds[r.Id]) &&
            (r.Errand == Errand.Well || r.Errand == Errand.Garden || r.Errand == Errand.Mill ||
             r.Errand == Errand.Quay && (AtTable(r, out _) || r.Occupation == Trade.Fish && r.Role != MarketRole.Sailor) ||
             r.Errand == Errand.Market && (r.Occupation == Trade.Inn || r.Occupation == Trade.Market ||
                                          MissedMeal(minds[r.Id])));

        void Collect(ref Resident r, Mind m)
        {
            Errand here = r.Errand;
            Goods goods;
            Errand destination;
            int count = r.CapacityKg;
            bool shelf = true;
            switch (here)
            {
                case Errand.Well:
                    goods = Goods.Water; shelf = false;
                    destination = WaterFor(r, m);
                    break;
                case Errand.Quay:
                    if (AtTable(r, out _))
                    {
                        goods = Goods.Meal;
                        destination = Errand.Market;
                        break;
                    }
                    goods = Goods.Fish; shelf = false;
                    destination = Errand.Market;
                    count = Math.Min(count, (int)(Rules.Stream(m.Random, (ulong)m.Trips) % 8));
                    if (r.Role == MarketRole.Fisher)
                    {
                        if (!OpenWater(m.Site, r.Position)) return;
                        count = Math.Min(count, (m.Site.Supply.Fish + 31) / 32);
                    }
                    break;
                case Errand.Garden:
                    goods = Goods.Grain;
                    destination = Errand.Mill;
                    break;
                case Errand.Mill: goods = Goods.Meal; destination = Errand.Market; break;
                case Errand.Market:
                    goods = Inventory(here, Goods.Fish) > Inventory(here, Goods.Meal) ? Goods.Fish : Goods.Meal;
                    destination = Errand.Inn;
                    // A diner carries a serving. Regular kitchen carriers
                    // continue taking bulk loads for the whole house.
                    if (r.Occupation != Trade.Inn && r.Occupation != Trade.Market) count = 1;
                    break;
                default: return;
            }
            if (shelf) count = Math.Min(count, Inventory(here, goods));
            if (count == 0 || !Fits(r, m, destination, count)) return;
            if (shelf) stores[(int)here, (int)goods] -= count;
            r.Load = goods;
            r.LoadKg = count;
            if (here == Errand.Quay && goods == Goods.Fish && PierWork(r, m))
                ToTable(ref r, m, 0);
            else Assign(ref r, m, destination);
            Cue(Source.Resident, r.Id, LifeCue.Collect, r.Motion, 0.55f, count, goods);
        }
    }
}
