using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;

namespace Labyrinth.Contracts
{
    // These are the recorded Workshop subtypes. Several share an older
    // six-way Trade schedule, which cannot tell a sailor from a fisher.
    public enum MarketRole : byte
    {
        Miller, Innkeeper, Fisher, Shopkeeper, Gardener, Farmer,
        Sailor, Hunter, Forester, Merchant, None = 255
    }

    public enum MarketPack : byte { Provisions, DriedFish, Flatbread, ShipBiscuit }
    public enum MarketRequest : byte { Waterworks, Access, Salvage, Seed, Protection }

    // A read-only index of the mounted history. One order for this port,
    // whoever takes the report. No copy of live stock or sailor progress.
    public sealed class Market
    {
        static readonly ConditionalWeakTable<IIsland, Market> charts = new ConditionalWeakTable<IIsland, Market>();
        static readonly ConditionalWeakTable<IIsland, Market>.CreateValueCallback mount = island => new Market(island);
        static readonly Market issued = new Market();
        readonly MarketRole[] roles = Array.Empty<MarketRole>();

        public bool HasLedger => Request != MarketRequest.Waterworks;
        public MarketPack Pack { get; }
        public MarketRequest Request { get; }
        public bool LocalShafts { get; }
        public bool LocalHides { get; }
        public int ForgePlot { get; } = -1;

        public static Market For(IIsland island) =>
            island is ILayeredIsland { Atlas: { Town: { }, Wildlife: { } } } ? charts.GetValue(island, mount) : issued;

        public MarketRole Role(int id) => (uint)id < roles.Length ? roles[id] : MarketRole.None;

        // A working camp can replace an imported part. On a dangerous
        // approach the port pays one coin towards a spear for protection.
        public static byte Price(IIsland island, byte slot)
        {
            int cost = Outfitter.Price(slot, island.Port.Price);
            var market = For(island);
            if (slot == Outfitter.SpearSlot)
                return (byte)(cost - (market.LocalShafts || market.Request == MarketRequest.Protection ? 1 : 0));
            return (byte)Math.Max(1, cost - (market.LocalHides ? 1 : 0));
        }

        Market() { }

        Market(IIsland island)
        {
            var atlas = ((ILayeredIsland)island).Atlas;
            var town = atlas.Town;
            var sites = town.Sites;
            var workers = new List<MarketRole>();
            Cause order = Cause.None;
            int fish = 0, garden = 0;
            bool grain = false, mill = false, exposed = false;
            for (int i = 0; i < sites.Count; i++)
            {
                var site = sites[i];
                if (site.Kind == Feature.Quest) order = site.Why;
                // Require a quarter of peak predator pressure and at least
                // an eighth of residual risk after clearing the road.
                if (site.Kind == Feature.Road)
                {
                    int cell = site.Cell;
                    exposed |= town[cell].Safety < 224 && atlas.Wildlife.Map[cell].Predators >= 64;
                }
                if (site.Kind != Feature.Resident) continue;

                // Count occupied workshops once, in resident id order. A
                // vacated house or an old camp cannot equip a traveller.
                if ((uint)(site.Parent - 1) >= i)
                    throw new InvalidDataException("Missing workshop for an occupied address.");
                var work = sites[site.Parent - 1];
                if (work.Kind != Feature.Workshop || work.Subtype != site.Subtype ||
                    work.Subtype > (byte)MarketRole.Merchant)
                    throw new InvalidDataException("Resident without its recorded occupation.");
                var role = (MarketRole)work.Subtype;
                workers.Add(role);
                var source = town[work.Source];
                switch (role)
                {
                    case MarketRole.Miller: mill = true; break;
                    case MarketRole.Fisher: fish = Math.Max(fish, (int)source.Fish); break;
                    case MarketRole.Gardener: garden = Math.Max(garden, (int)source.Cultivation); break;
                    case MarketRole.Farmer: grain |= source.Cultivation > 0; break;
                    case MarketRole.Forester:
                        // Charcoal comes from a worked wood with timber left
                        // in the same cell. An empty camp cannot fire a forge.
                        if (source.Timber == 0) break;
                        LocalShafts = true;
                        if (ForgePlot < 0 && island is ISettlement port && workers.Count <= port.Homes.Count)
                        {
                            var lease = port.Homes[workers.Count - 1];
                            if (ServiceBay.CanForge(lease, port)) ForgePlot = lease.Plot;
                        }
                        break;
                    case MarketRole.Hunter when source.Game > 0 && work.Parent > 0:
                        if (work.Parent > atlas.Wildlife.Map.Sites.Count)
                            throw new InvalidDataException("Hunting range without a colony.");
                        var prey = atlas.Wildlife.Map.Sites[work.Parent - 1];
                        LocalHides |= prey.Kind == Feature.Colony && FieldGuide.Animal(prey.Subtype).Form is
                            Creature.Hare or Creature.Deer or Creature.Goat or Creature.Boar;
                        break;
                }
            }
            if (order == Cause.None)
            {
                LocalShafts = LocalHides = false;
                ForgePlot = -1;
                return;
            }
            roles = workers.ToArray();
            // Kitchen plots under two-thirds cover need seed. Compare
            // usable capacity once even if several hands share a ground.
            bool flour = mill && grain;
            Pack = fish > 0 && (!flour || fish >= garden) ? MarketPack.DriedFish :
                   flour ? MarketPack.Flatbread : MarketPack.ShipBiscuit;
            Request = order == Cause.Access ? MarketRequest.Access :
                      island.Port.Abandoned ? MarketRequest.Salvage :
                      exposed ? MarketRequest.Protection :
                      garden > 0 && garden < 170 ? MarketRequest.Seed : MarketRequest.Salvage;
        }
    }
}
