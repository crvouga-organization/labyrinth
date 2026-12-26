using System;
using Labyrinth.Contracts;
using Labyrinth.Life;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // Check the mounted list against the full survey on each side of
        // the lip. A ruin with the same height still cannot carry a boot.
        static void CheckOldSpans(IIsland map, Ground ground)
        {
            var relief = IslandRelief.For(map);
            foreach (var slab in relief.Masonry)
            foreach (float offset in new[] { 0, slab.Half.Z - .01f, slab.Half.Z + .01f })
            {
                Point at = slab.Center + slab.Along.Right * offset;
                if (map.Port.Bridge.Contains(at) || map.Port.Harbor.OnPier(at)) continue;
                var s = map.Sample(at);
                float expected = relief.OnTimber(at, out float log) && log > s.Y ? log : s.Y;
                foreach (var span in relief.Masonry)
                    if (span.Kind == Feature.Bridge && span.Contains(at)) { expected = span.Top; break; }
                Require(ground.Support(at, s, out _) == expected && ground.Height(at) == expected,
                        $"Island {map.Seed} changed support at {slab.Kind} {at}");
            }
        }

        // Run on a mounted survey. The crew remains on deck. After dawn the
        // changed-cause check reopens the actual lift, using the uninterrupted
        // walk to select a point where a bystander could have stood.
        internal static bool WatchVillage(IIsland map, bool replayAfternoon = false)
        {
            var village = new Village(map);
            CheckPasture(map, village);
            var ground = new Ground(map, village.Farmer >= 0);
            CheckOldSpans(map, ground);
            var p = map.Port;
            var crew = new[] { LifeWitness(map, p.Harbor.Seat(0)) };
            var customer = LifeWitness(map, p.Counter, (p.Seller - p.Counter).Yaw);
            customer.Y = ground.Height(p.Counter);
            Require(village.Offer(customer) == SupplyOffer.Buy, "no offer at the public counter");
            var purchase = Reload(map, village);
            Require(purchase.TryBuy(0, ref customer) && Reload(map, purchase).Stock == p.Stock - 1,
                    "local sale did not survive reload");
            int count = village.Residents.Length;
            var market = Market.For(map);
            var previous = village.Residents.ToArray();
            int inn = ServingInn(map as ISettlement, out _);
            const float parcelRadius = .3149f;

            bool ClearDelivery(Point from, Point to, Errand errand)
            {
                if (!ground.Blocked(from, to, parcelRadius)) return true;
                // Public routes reserve the whole lot. Check a delivery to
                // the serving kitchen through its actual door, with the
                // jambs, counter, furniture and change of level in place.
                if (inn < 0 || errand != Errand.Inn) return false;
                Home door = village.Residents[inn].Home;
                return !ground.Blocked(from, to, parcelRadius, owner: door.Plot) &&
                       ground.Clear(from, to, parcelRadius, door.Plot, door);
            }
            var water = new WellWatch(map, ground, village);
            var bed = new int[count];
            var worked = new bool[count];
            var duty = new int[count];
            var stalled = new int[count];
            int longestWait = 0, roles = 0, onStation = 0;
            float shortest = float.PositiveInfinity, longest = 0;
            var outwards = new bool[count];
            var inwards = new bool[count];
            var sheltered = new bool[village.Sheep.Length];
            int trades = 0;
            if (map is ISettlement town)
            {
                Require(count == (p.Abandoned ? 0 : town.Homes.Count) && village.Attendant == town.Attendant,
                        "different household or merchant assignment");
                foreach (var r in previous)
                {
                    var h = town.Homes[r.Id];
                    Require(r.Role == market.Role(r.Id) && market.HasLedger == (r.Role != MarketRole.None),
                            "resident and market disagree about work");
                    if (market.HasLedger) roles |= 1 << (int)r.Role;
                    Require(h.Plot == r.Home.Plot && h.Door.Equals(r.Home.Door) && h.Approach.Equals(r.Home.Approach) &&
                            h.Outward.Equals(r.Home.Outward) && h.Bed.Equals(r.Home.Bed) &&
                            h.Sill == r.Home.Sill && h.Floor == r.Home.Floor && r.Occupation == h.Work,
                            "surveyed address or livelihood changed");
                }
                foreach (var ewe in village.Sheep)
                {
                    bool matched = false;
                    foreach (Point tuft in town.Grazing) matched |= ewe.Position.Equals(tuft);
                    Require(matched, "flock started outside the surveyed grazing sites");
                }
            }
            foreach (var r in previous)
            {
                trades |= 1 << (int)r.Occupation;
                Require(r.InBed && r.Home.Walls.Equals(map.Plots[r.Home.Plot].Walls), "unhoused resident");
                foreach (var earlier in previous)
                    if (earlier.Id < r.Id)
                        Require(r.Home.Plot != earlier.Home.Plot && r.Identity.Face != earlier.Identity.Face &&
                                r.Identity.People == earlier.Identity.People, "repeated address or mixed census");
            }
            Require(p.Abandoned == (count == 0), "settlement occupancy");
            int fed = 0, load = 0, cut = 0, mill = 0, deliveries = 0, incidents = 0, meetings = 0;
            int attended = 0, loaded = 0, visible = 0, witnessed = 0, restarts = 0, night = 0;
            bool footway = map is ISettlement && village.Attendant >= 0;
            int counterStep = 0, shopRestart = 0;
            Village shopReplay = null;
            float closest = float.PositiveInfinity;
            var checkpoint = Array.Empty<byte>();
            Point obstacle = default;
            float centre = float.PositiveInfinity;
            Village replay = null;
            Village afternoon = null;
            bool returning = false;
            do
            {
                LifeTick(map, village, crew);
                water.Sample(village, previous);
                if (replay != null)
                {
                    LifeTick(map, replay, crew);
                    SameLifeEvents(village, replay);
                }
                int tick = (int)village.Tick;
                if (replayAfternoon && village.Clock == Rules.Dusk / 2) afternoon = Reload(map, village);
                else if (afternoon != null)
                {
                    LifeTick(map, afternoon, crew);
                    SameLifeEvents(village, afternoon);
                    if (village.Clock == Rules.Night)
                    {
                        Require(village.Save().AsSpan().SequenceEqual(afternoon.Save()), "homeward decisions after reload");
                        afternoon = null;
                    }
                }
                if (shopReplay != null)
                {
                    LifeTick(map, shopReplay, crew);
                    SameLifeEvents(village, shopReplay);
                    if (tick >= shopRestart + 3 * Rules.Hz)
                    {
                        Require(village.Save().AsSpan().SequenceEqual(shopReplay.Save()), "counter walk replay");
                        shopReplay = null;
                    }
                }
                if (map is ISettlement villageSite)
                    Require(village.WheelPhase == (float)villageSite.Drive.Phase(tick / (double)Rules.Hz) &&
                            village.WheelRadiansPerSecond == villageSite.Drive.RadiansPerSecond, "wheel drift");
                foreach (var e in village.Events)
                {
                    if (e.Cue == LifeCue.Rack && fed == 0) fed = tick;
                    if (e.Cue == LifeCue.Cut && cut == 0) cut = tick;
                    if (e.Cue == LifeCue.Deliver)
                    {
                        deliveries++;
                        if (e.Id == village.Farmer && e.Goods == Goods.Grain && mill == 0) mill = tick;
                    }
                    if (e.Cue == LifeCue.Blocked || e.Cue == LifeCue.Miss) incidents++;
                    if (e.Cue == LifeCue.Greet) meetings++;
                }
                foreach (var r in village.Residents)
                {
                    Resident old = previous[r.Id];
                    Require(r.Position.Distance(old.Position) <= 1.76f / Rules.Hz &&
                            MathF.Abs(r.Y - old.Y) < 0.34f, "discontinuous resident step");
                    if (old.Home.Inside(old.Position) && !r.Home.Inside(r.Position)) outwards[r.Id] = true;
                    if (!old.Home.Inside(old.Position) && r.Home.Inside(r.Position)) inwards[r.Id] = true;
                    // Count settled work at the resident's own station. A
                    // delivery or a meal at a different desk cannot pass.
                    if (village.Clock < Rules.Dusk && r.Job == Job.Tend)
                    {
                        if (!market.HasLedger) worked[r.Id] = true;
                        else
                        {
                            var home = ((ISettlement)map).Homes[r.Id];
                            Point site = home.Workplace;
                            // The last tick of a service may already name
                            // the next destination. Use the committed trip.
                            if (old.Destination.Equals(site) && r.Destination.Equals(site) &&
                                old.LoadKg == 0 && r.LoadKg == 0 && !r.Moving)
                            {
                                float reach = r.Id == village.Attendant ? 0.17f : r.Id == village.Farmer ? 0.39f : 0.82f;
                                Require(r.Position.Distance(site) <= reach, $"remote work at {map.Seed}/{r.Id}");
                                if (duty[r.Id]++ == 0)
                                {
                                    float y = ground.Height(site);
                                    Require(outwards[r.Id] && r.Metres + reach >= home.Bed.Distance(site) &&
                                            MathF.Abs(r.Y - y) < 0.8f &&
                                            ground.Visible(r.Position, r.Y + 0.7f, site, y + 0.7f),
                                            $"work without a walk and contact at {map.Seed}/{r.Id}");
                                    shortest = MathF.Min(shortest, r.Metres);
                                    longest = MathF.Max(longest, r.Metres);
                                }
                                onStation++;
                                worked[r.Id] = duty[r.Id] >= Rules.Hz;
                            }
                        }
                    }
                    if (r.Errand != Errand.Bed && r.Errand == old.Errand && r.Destination.Equals(old.Destination) &&
                        (r.Position.Distance(r.Destination) > 0.82f || r.DelayedTicks > old.DelayedTicks) &&
                        r.Position.Distance(old.Position) < 0.0002f)
                        longestWait = Math.Max(longestWait, ++stalled[r.Id]);
                    else stalled[r.Id] = 0;
                    if (r.Id == village.Attendant && r.Job == Job.Tend && r.Position.Distance(p.Seller) <= 0.2f)
                        attended++;
                    if (footway && r.Id == village.Attendant && attended == 0)
                    {
                        var trail = ((ISettlement)map).ToCounter;
                        if (counterStep < trail.Count && r.Position.Distance(trail[counterStep]) < 0.25f)
                            counterStep++;
                        if (counterStep >= trail.Count / 2 && shopRestart == 0)
                        {
                            shopReplay = Reload(map, village);
                            shopRestart = tick;
                        }
                    }
                    if (village.Clock >= Rules.Dusk && r.InBed && bed[r.Id] == 0)
                    {
                        bed[r.Id] = tick;
                        if (map is ISettlement lodging) CheckRestObservation(lodging, r);
                    }
                    if (r.LoadKg > 0 && old.LoadKg == 0)
                        Require(ClearDelivery(r.Position, r.Position, r.Errand),
                                $"basket overlapped a solid on pickup at tick {tick}, resident {r.Id}");
                    if (r.LoadKg > 0 && r.Moving)
                    {
                        loaded++;
                        Require(ClearDelivery(old.Position, r.Position, old.Errand) && r.Pressure > 1,
                                $"parcel clipped a solid on tick {tick}, resident {r.Id}");
                        if (r.Position.Distance(p.Counter) < 13 &&
                            ground.Visible(p.Counter, customer.Y + 1.5f, r.Position, r.Y + 1.2f)) visible++;
                    }
                    foreach (var other in village.Residents)
                        if (other.Id < r.Id) closest = MathF.Min(closest, r.Position.Distance(other.Position));
                    if (r.Id == village.Farmer)
                    {
                        if (r.Load == Goods.Hay)
                        {
                            if (load == 0)
                            {
                                load = tick;
                                checkpoint = village.Save();
                                replay = Reload(map, village);
                                restarts++;
                            }
                            float d = r.Position.Distance(map.Farm.Shelter);
                            float diff = MathF.Abs(d - map.Farm.Pasture.Distance(map.Farm.Shelter) * 0.5f);
                            if (diff < centre && d > 1.5f && ground.Dry(r.Position, 0.34f))
                            {
                                centre = diff;
                                obstacle = r.Position;
                            }
                        }
                        if (r.Load == Goods.Grain && !returning) returning = true;
                    }
                    previous[r.Id] = r;
                }
                if (fed == tick && replay != null)
                {
                    Require(village.Save().AsSpan().SequenceEqual(replay.Save()), "changed loaded replay");
                    replay = null;
                    witnessed++;
                }
                foreach (var ewe in village.Sheep)
                    if (ewe.Pose == SheepPose.Rest && village.Clock >= Rules.Dusk && ewe.Position.Distance(ewe.Bed) < 0.15f)
                        sheltered[ewe.Id] = true;
                if (village.Clock == Rules.Night && night == 0)
                {
                    night = tick;
                    village = Reload(map, village);
                    restarts++;
                }
                if (returning && restarts == 1 && village.Farmer >= 0 && village.Residents[village.Farmer].Moving)
                {
                    village = Reload(map, village);
                    restarts++;
                }
            } while (village.Clock != 0 && village.Tick < 3 * Rules.Day);
            water.Finish(crew);
            int misses = 0, meals = 0, latest = 0, wait = 0, hay = 0, drank = 0, rest = 0, atWork = 0;
            bool safe = true;
            foreach (var r in village.Residents)
            {
                latest = Math.Max(latest, bed[r.Id]);
                wait = Math.Max(wait, r.DelayedTicks);
                if (r.Meals > 0) meals++;
                misses += r.Misses;
                if (worked[r.Id]) atWork++;
                if (bed[r.Id] > 0 && bed[r.Id] <= night && worked[r.Id] && outwards[r.Id] && inwards[r.Id]) continue;
                safe = false;
                Console.WriteLine($"  worker {r.Id} {r.Role}/{r.Occupation} {r.Errand} at {r.Position} for {r.Destination}, " +
                                  $"worked {worked[r.Id]} bed {bed[r.Id]} delayed {r.DelayedTicks} misses {r.Misses}");
            }
            foreach (var ewe in village.Sheep)
            {
                if (sheltered[ewe.Id]) rest++;
                if (ewe.Drinks > 0) drank++;
                hay += ewe.FedGrams;
                if (sheltered[ewe.Id] && ewe.Drinks > 0) continue;
                Console.WriteLine($"  ewe {ewe.Id} {ewe.Pose} at {ewe.Position}, drank {ewe.Drinks}, shelter {sheltered[ewe.Id]}");
            }
            int delay = 0, calls = 0;
            float passing = 0;
            bool active = count != 0;
            bool shop = !footway || counterStep == ((ISettlement)map).ToCounter.Count && shopRestart > 0 &&
                        shopReplay == null;
            if (active && load > 0 && fed > load && Rules.Finite(centre))
            {
                (delay, passing) = PassWithHay(map, obstacle, checkpoint, fed);
                calls = StartledEwes(map, ground);
            }
            bool ok = village.Clock == 0 && night > 0 && safe && shop && longestWait < 45 * Rules.Hz &&
                      (village.Attendant < 0 || attended >= Rules.Hz) &&
                      (!active || count >= 6 && loaded > 0 && deliveries > 0 && village.Meals > 0 &&
                       closest >= 0.585f && load > 0 && fed > load && fed < cut && cut < mill && mill < Rules.Dusk &&
                       rest == sheltered.Length && drank == sheltered.Length && hay > 0 &&
                       restarts == 3 && witnessed > 0 && calls > 0 && passing >= 0.65f);
            if (market.HasLedger && active)
                Console.WriteLine($"  duty {map.Seed} roles={roles:X3} reached={atWork}/{count} " +
                    $"bedToWork={shortest:F1}..{longest:F1}m tending={onStation} ticks longestStop={longestWait}");
            Console.WriteLine($"day {map.Seed} {p.Supplier} n={count} trades={trades:X2} worked={atWork} staffed={attended} " +
                $"load={load} fed={fed} cut={cut} mill={mill} bed={latest} drinks={drank} shelter={rest} hay={hay} " +
                $"bleats={calls} visible={visible}/{loaded} meetings={meetings} deliveries={deliveries} ate={meals} " +
                $"incidents={incidents} misses={misses} wait={wait} closest={closest:F3} gap={passing:F3} " +
                $"delay={delay} restarts={restarts} merchantSteps={counterStep} shopRestart={shopRestart} ok={ok}");
            return ok;
        }

        static (int, float) PassWithHay(IIsland island, Point at, byte[] lift, int fed)
        {
            var village = Village.Restore(island, lift);
            var crew = new[] { LifeWitness(island, at) };
            float closest = float.PositiveInfinity;
            while (village.Tick < (ulong)(fed + 20 * Rules.Hz))
            {
                LifeTick(island, village, crew);
                var farmer = village.Residents[village.Farmer];
                closest = MathF.Min(closest, farmer.Position.Distance(at));
                if (village.FodderGrams > 0) return ((int)village.Tick - fed, closest);
                Require(farmer.Load == Goods.Hay, "lost the interrupted parcel");
            }
            return (-1, 0);
        }

        static int StartledEwes(IIsland island, Ground ground)
        {
            var quiet = new Village(island);
            var loud = Reload(island, quiet);
            var ewe = quiet.Sheep[0];
            Point at = ground.Stand(ewe.Position + Point.Forward(ewe.Yaw) * 3, Point.Forward(ewe.Yaw), 0.35f, 1.1f);
            var crew = new[] { LifeWitness(island, at) };
            var call = new[] { new Command(1, default, 0, action: Verb.Call) };
            LifeTick(island, quiet, crew);
            LifeTick(island, loud, crew, call);
            int voices = 0;
            foreach (var e in loud.Events)
                if (e.Cue == LifeCue.Bleat) voices++;
            foreach (var e in quiet.Events)
                if (e.Cue == LifeCue.Bleat) voices--;
            for (int i = 1; i < Rules.Hz; i++)
            {
                LifeTick(island, quiet, crew);
                LifeTick(island, loud, crew);
            }
            for (int i = 0; i < quiet.Sheep.Length; i++)
                if (loud.Sheep[i].Position.Distance(quiet.Sheep[i].Position) > 0.20f) return voices;
            return 0;
        }
    }
}
