using Labyrinth.Contracts;

namespace Labyrinth.Player
{
    // Words for a confirmed port offer, or the sailor's accepted slip.
    // No proximity tests, local prediction or progress inferred from a pose.
    internal static class MarketDialogue
    {
        internal static string Order(MarketRequest job) => job switch
        {
            MarketRequest.Seed => "Show the apple for seed or secure the sluice",
            MarketRequest.Protection => "Secure the sluice or slay the cat",
            MarketRequest.Salvage => "Hold the sluice up for salvage",
            _ => "Catch the weight lock for the port"
        };

        internal static string Task(MarketRequest job) => job switch
        {
            MarketRequest.Seed => "Catch the lock. Show the pen apple in port or latch the sluice fully.",
            MarketRequest.Protection => "Catch the lock. Latch the sluice fully or slay the cat. Report in port.",
            MarketRequest.Salvage => "Catch the lock. Leave the barrel on the plate or latch the sluice fully.",
            _ => "Follow the road to the works. Catch the weight lock. Report in port."
        };

        internal static string Report(MarketRequest job) => job switch
        {
            MarketRequest.Seed => "Report on the seed run",
            MarketRequest.Protection => "Report the safer passage",
            MarketRequest.Salvage => "Report the sluice open",
            _ => "Report the lock caught"
        };

        internal static string Advice(Market market, PlayOffer offer, in Sailor sailor)
        {
            switch (offer.Kind)
            {
                case OfferKind.Buy:
                    return market.Pack switch
                    {
                        MarketPack.DriedFish => "From the quay. Two minutes of faster Tideglass carrying.",
                        MarketPack.Flatbread => "Flour from our mill. Carry the Tideglass faster for two minutes.",
                        _ => "From ship’s stores. Two minutes of faster Tideglass carrying."
                    };
                case OfferKind.SoldOut:
                    return market.Pack switch
                    {
                        MarketPack.DriedFish => "Fresh packs need a catch delivered from the quay.",
                        MarketPack.Flatbread => "Fresh packs need flour delivered from the mill.",
                        _ => "Out of ship’s biscuit. Gear and the job box are still here."
                    };
                case OfferKind.BuySpear:
                case OfferKind.BuyWraps:
                case OfferKind.NeedCredit:
                    if (sailor.Selected == Outfitter.SpearSlot)
                        return market.Request == MarketRequest.Protection
                            ? "The port pays a share. Select 2 and face the cat up close."
                            : market.LocalShafts
                            ? "Local shafts. Select 2 and face the cat up close."
                            : "Imported shafts. Select 2 and face the cat up close.";
                    return market.LocalHides
                        ? "Local hides soften your steps in every slot. Stay out of sight."
                        : "Imported wraps soften every step. Stay out of sight.";
                case OfferKind.Talk:
                case OfferKind.Report:
                    if (offer.Target >= 0)
                        return Voice(market.Role(offer.Target), offer.Kind == OfferKind.Report, market.Request);
                    if (offer.Kind == OfferKind.Report) return "Job box  /  Leave your report here.";
                    return market.Request switch
                    {
                        MarketRequest.Seed => "Job box  /  Thin plots. We need seed from beyond the lock.",
                        MarketRequest.Protection => "Job box  /  Dangerous road. We need safe passage at the works.",
                        MarketRequest.Salvage => "Job box  /  A clear passage would let us salvage the ruins.",
                        _ => "Job box  /  Follow the road to the works. Report here."
                    };
                case OfferKind.Working when sailor.Commission == Commission.Accepted:
                    return market.Request switch
                    {
                        MarketRequest.Seed => "Take the road to the works. Set the far lever if the apple’s gone.",
                        MarketRequest.Protection => "Take the road to the works. The far lever lets you spare the cat.",
                        MarketRequest.Salvage => "Take the road to the works. Raise it fully and report in port.",
                        _ => "The weight lock opens a second way home. Bring word back."
                    };
                default: return null;
            }
        }

        static string Voice(MarketRole role, bool report, MarketRequest request) => (role, report) switch
        {
            (MarketRole.Miller, false) => "Miller   “Follow the road. Mind the weights in the old works.”",
            (MarketRole.Innkeeper, false) => "Innkeeper   “Come back and tell me over supper.”",
            (MarketRole.Fisher, false) => "Fisher   “I’d go myself, but I’ve nets to mend.”",
            (MarketRole.Shopkeeper, false) => "Shopkeeper   “Leave word in the box if I’ve shut up.”",
            (MarketRole.Gardener, false) when request == MarketRequest.Seed =>
                "Gardener   “Thin beds this year. Look for fruit near the pen.”",
            (MarketRole.Gardener, false) => "Gardener   “I can mind the beds. Can you see to the works?”",
            (MarketRole.Farmer, false) => "Farmer   “Try the road out of town. It goes to the works.”",
            (MarketRole.Sailor, false) => "Sailor   “Give us a way back with a load.”",
            (MarketRole.Hunter, false) => "Hunter   “Mind the cat’s den near the pen, especially at dusk.”",
            (MarketRole.Forester, false) => "Forester   “Beyond the lock. Watch your footing.”",
            (MarketRole.Merchant, false) => "Merchant   “I travel. Anyone here can settle up.”",
            (MarketRole.Miller, true) => "Miller   “Did the old lock catch?”",
            (MarketRole.Innkeeper, true) => "Innkeeper   “Well, what news for my guests?”",
            (MarketRole.Fisher, true) => "Fisher   “Back in one piece, then?”",
            (MarketRole.Shopkeeper, true) => "Shopkeeper   “Ready to settle the account?”",
            (MarketRole.Gardener, true) => "Gardener   “Tell me what you found beyond the lock.”",
            (MarketRole.Farmer, true) => "Farmer   “What news from the works?”",
            (MarketRole.Sailor, true) => "Sailor   “How’s the passage?”",
            (MarketRole.Hunter, true) => "Hunter   “What did you see at the pen?”",
            (MarketRole.Forester, true) => "Forester   “Can we get through now?”",
            (MarketRole.Merchant, true) => "Merchant   “Shall I enter it in the book?”",
            _ => "Resident"
        };

        // A stale quote or restored purse says nothing about who paid.
        // Check the room's contact, exact split and resulting inventory.
        internal static string Purchase(PlaySnapshot view, PlayOffer quote, in Sailor before, in Sailor after, ulong since)
        {
            bool delivered = quote.Kind switch
            {
                OfferKind.Buy => before.Provisions == 0 && after.Provisions > 0,
                OfferKind.BuySpear => (after.Gear & ~before.Gear) == Gear.Spear,
                OfferKind.BuyWraps => (after.Gear & ~before.Gear) == Gear.Wraps,
                _ => false
            };
            if (!delivered) return null;
            bool food = quote.Kind == OfferKind.Buy;
            int credit = food ? 0 : System.Math.Min(quote.Price, before.Credit);
            int coins = quote.Price - credit;
            if (quote.Price <= 0 || after.Credit + credit != before.Credit || after.Purse + coins != before.Purse)
                return null;
            for (int i = 0; i < view.Contacts.Count; i++)
            {
                var e = view.Contacts[i];
                if (e.Kind != ContactKind.Trade || e.Source != view.Seat || e.Tick <= since || e.Tick > view.Tick) continue;
                string cash = coins == 1 ? "1 coin" : $"{coins} coins";
                string cost = credit == 0 ? cash : coins == 0 ? $"{credit} credit" : $"{credit} credit and {cash}";
                return food ? $"Bought {quote.Item} for {cost}" : $"Hired {quote.Item} for {cost}";
            }
            return null;
        }
    }
}
