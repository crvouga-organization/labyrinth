using System.Text;
using Labyrinth.Contracts;

namespace Labyrinth.Player
{
    // The session decides what is visible, in reach, stocked and admissible.
    // Never probe the chart for hints or speculate about a pending command.
    public static class Prompts
    {
        internal static bool Service(OfferKind kind) => kind is
            OfferKind.Buy or OfferKind.Packed or OfferKind.SoldOut or OfferKind.TooDear or
            OfferKind.BuySpear or OfferKind.BuyWraps or OfferKind.NeedCredit or
            OfferKind.Equipped or OfferKind.Talk or OfferKind.Report or OfferKind.Working or OfferKind.Use;

        public static string Status(PlaySnapshot view)
        {
            if (view.Wipe) return "Expedition lost";
            if (view.Won) return "Tideglass secured aboard";
            var sailor = view.Crew[view.Seat];
            return sailor.Life switch
            {
                Condition.Down => "Down  /  A crewmate can help",
                Condition.Dead when ViewFrame.Watching(view) != view.Seat => "Watching a survivor until dawn",
                Condition.Dead => "Waiting for the crew",
                Condition.Asleep => "Resting  /  Waiting for the crew",
                Condition.Awake when sailor.StrikeTicks > 0 => view.HunterHealth == 0
                    ? "Cat slain  /  Recovering"
                    : view.HunterStun > 0 ? "Cat stunned  /  Recovering" : "Recovering",
                _ => BedStatus(view)
            };
        }

        // Label a confirmed offer, or identify the other occupant from
        // the same snapshot, even if they disconnected while resting.
        // Range alone must never advertise a place as free.
        internal static string BedStatus(PlaySnapshot view)
        {
            for (int i = 0; i < view.Offers.Count; i++)
                if (view.Offers[i].Kind == OfferKind.Sleep)
                    return GuestBed.Beside(view.Island, view.Crew[view.Seat], out _) ? "Free inn bed" : "";
            for (int i = 0; i < view.Crew.Count; i++)
                if (i != view.Seat && view.Crew[i].Life == Condition.Asleep &&
                    GuestBed.Beside(view.Island, view.Crew[view.Seat], out var bed) &&
                    bed.TakenBy(view.Island, view.Crew[i])) return "Inn bed in use";
            return "";
        }

        public static string Describe(PlayOffer offer, Sailor sailor, bool returning = false,
                                      MarketRequest request = MarketRequest.Waterworks)
        {
            string item = !string.IsNullOrWhiteSpace(offer.Item) ? offer.Item : offer.Kind switch
            {
                OfferKind.BuySpear => "spear",
                OfferKind.BuyWraps => "foot wraps",
                _ => "provisions"
            };
            string coins = offer.Price == 1 ? "coin" : "coins";
            return offer.Kind switch
            {
                OfferKind.Ashore => "E   Take the launch ashore",
                OfferKind.Home => "E   Return to the ship",
                OfferKind.CallBoat => "E   Call the launch",
                OfferKind.OpenChest => "E   Open the chest",
                OfferKind.Opening => "Unlocking the chest",
                OfferKind.Lift => "E   Lift the Tideglass",
                OfferKind.Reclaim => "E   Take back the Tideglass",
                OfferKind.Pass => "E   Pass to crewmate",
                OfferKind.Stow => "E   Secure aboard",
                OfferKind.Lowering => "Lowering into the cradle",
                OfferKind.DropCargo => "Q   Set down the Tideglass",
                OfferKind.CancelReach => "Q   Cancel reach",
                OfferKind.Rescue => "E   Help up",
                OfferKind.SoldOut => $"Sold out  /  {item}",
                OfferKind.TooDear => $"Need {offer.Price} {coins} for {item}  /  Purse {sailor.Purse}",
                OfferKind.Packed => $"Packed {item}  /  {sailor.Provisions} s of easier carrying",
                OfferKind.Buy => $"E   Buy {item} for {offer.Price} {coins}  /  {offer.Stock} left  /  Purse {sailor.Purse}",
                OfferKind.BuySpear or OfferKind.BuyWraps =>
                    $"E   Hire {item} for {offer.Price}  /  Credit {sailor.Credit} first  /  Purse {sailor.Purse}",
                OfferKind.NeedCredit => $"Need {offer.Price} for {item}  /  Credit {sailor.Credit}  /  Purse {sailor.Purse}",
                OfferKind.Equipped => sailor.Selected == Outfitter.SpearSlot
                    ? $"Spear in hand  /  Credit {sailor.Credit}  /  Purse {sailor.Purse}"
                    : $"Foot wraps on  /  Credit {sailor.Credit}  /  Purse {sailor.Purse}",
                OfferKind.Talk when request != MarketRequest.Waterworks =>
                    $"E   Take job  /  {MarketDialogue.Order(request)}  /  {JobPay(sailor.Credit)}",
                OfferKind.Report when request != MarketRequest.Waterworks =>
                    $"E   {MarketDialogue.Report(request)}  /  {JobPay(sailor.Credit)}",
                OfferKind.Talk => returning
                    ? $"E   Take job  /  Set the return lever  /  {JobPay(sailor.Credit)}"
                    : $"E   Take job  /  Catch the weight lock  /  {JobPay(sailor.Credit)}",
                OfferKind.Report => returning
                    ? $"E   Report the lever set  /  {JobPay(sailor.Credit)}"
                    : $"E   Report the lock caught  /  {JobPay(sailor.Credit)}",
                OfferKind.Working => sailor.Commission switch
                {
                    Commission.Accepted => Task(returning, request),
                    Commission.Reported => Reported(sailor),
                    _ when request != MarketRequest.Waterworks => "No open request  /  Work already done",
                    _ => "Waterworks in order  /  No work today"
                },
                OfferKind.Strike => "E   Thrust spear",
                OfferKind.Pump => "E   Pump the return lever",
                OfferKind.Latch => "E   Set the return lever",
                OfferKind.TakeFruit => "E   Take apple",
                OfferKind.DropFruit => "Q   Set down apple",
                OfferKind.GripWeight => "E   Grip the weight",
                OfferKind.ReleaseWeight => "E   Let go",
                OfferKind.RecoverWeight => "R   Recover the weight",
                OfferKind.Sleep => "Z   Rest until dawn",
                OfferKind.Next => $"N   Sail to the next island  /  Credit {sailor.Credit}",
                OfferKind.Retry => "N   Begin again",
                OfferKind.Use => string.IsNullOrWhiteSpace(offer.Item) ? "E   Use" : "E   " + offer.Item,
                _ => ""
            };
        }

        static string Task(bool returning, MarketRequest request) => request != MarketRequest.Waterworks
            ? MarketDialogue.Task(request) : returning
            ? "Catch the lock and set the return lever. Bring word to port."
            : "Get the weight lock to catch. Bring word to port.";

        static string JobPay(byte credit)
        {
            int amount = Outfitter.Earn(credit, Outfitter.JobCredit) - credit;
            return amount == Outfitter.JobCredit ? $"+{amount} credit" : $"+{amount} credit (limit {Rules.MaxCredit})";
        }

        static string Reported(Sailor sailor) => $"Job reported  /  Credit {sailor.Credit}";

        internal static string Key(int slot, Sailor sailor, bool choices)
        {
            bool apple = (sailor.Items & (1 << slot)) != 0;
            if (!choices) return (slot + 1) + (apple ? "  Apple" : "  -");
            string name = slot switch
            {
                Outfitter.FoodSlot => "1  Food",
                Outfitter.SpearSlot => "2  Spear",
                Outfitter.WrapsSlot => (sailor.Gear & Gear.Wraps) != 0 ? "3  Wraps on" : "3  Foot wraps",
                _ => "4  Talk"
            };
            return apple ? name + "\nApple" : name;
        }

        // Only the room can identify the person addressed. A counter has a
        // written slip, even when another resident happens to be close.
        internal static string Aside(PlaySnapshot view, PlayOffer offer)
        {
            var market = Market.For(view.Island);
            if (market.HasLedger)
            {
                string words = MarketDialogue.Advice(market, offer, view.Crew[view.Seat]);
                if (words != null) return words;
            }
            switch (offer.Kind)
            {
                case OfferKind.Buy: return "Provisions make the Tideglass easier to carry.";
                case OfferKind.BuySpear:
                case OfferKind.BuyWraps:
                case OfferKind.NeedCredit:
                case OfferKind.Equipped:
                    return view.Crew[view.Seat].Selected == Outfitter.SpearSlot
                        ? "Keep 2 selected. Face the cat at close range."
                        : "Softer steps in every slot. Keep out of sight.";
                case OfferKind.Talk:
                case OfferKind.Report:
                    if (offer.Target < 0) return offer.Kind == OfferKind.Report
                        ? "Job box  /  Leave your report here."
                        : "Job box  /  Report here or to anyone in port.";
                    var trade = view.Actors[offer.Target].Appearance?.Occupation;
                    return (trade, offer.Kind == OfferKind.Report) switch
                    {
                        (Trade.Mill, false) => "Miller   “I need a hand at the old works.”",
                        (Trade.Inn, false) => "Innkeeper   “Bring us word of the old works.”",
                        (Trade.Fish, false) => "Fisher   “I’d go myself, but I’ve nets to mend.”",
                        (Trade.Market, false) => "Trader   “There’s credit in it for you.”",
                        (Trade.Garden, false) => "Gardener   “Will you see to the old works?”",
                        (Trade.Grain, false) => "Grower   “I’ve a job beyond the fields.”",
                        (Trade.Mill, true) => "Miller   “Does it hold now?”",
                        (Trade.Inn, true) => "Innkeeper   “Well, what news?”",
                        (Trade.Fish, true) => "Fisher   “Back in one piece, then?”",
                        (Trade.Market, true) => "Trader   “Come to settle up?”",
                        (Trade.Garden, true) => "Gardener   “How did you fare?”",
                        (Trade.Grain, true) => "Grower   “What news from the works?”",
                        _ => "Resident"
                    };
                default: return "";
            }
        }

        internal static string Pocket(Sailor sailor, bool returning, MarketRequest request) => sailor.Selected switch
        {
            Outfitter.SpearSlot => (sailor.Gear & Gear.Spear) != 0
                ? "Spear in hand  /  Face the cat at close range." : "Hire a spear at the counter.",
            Outfitter.WrapsSlot => (sailor.Gear & Gear.Wraps) != 0
                ? "Foot wraps on  /  Stay out of sight." : "Hire foot wraps for quieter steps.",
            Outfitter.TalkSlot => sailor.Commission switch
            {
                Commission.Accepted => Task(returning, request),
                Commission.Reported => Reported(sailor),
                _ => "Face a resident or the counter to ask about work."
            },
            _ => $"Purse {sailor.Purse}  /  Credit {sailor.Credit}  /  Provisions {sailor.Provisions} s"
        };
    }

    // Keep the displayed offer and its terms together, even when the local
    // selection runs ahead of a guest's acknowledgement.
    internal sealed class PromptLines
    {
        readonly StringBuilder line = new StringBuilder(160);
        readonly PlayOffer[] shown = new PlayOffer[4];
        Sailor previous;
        ulong shownAt;
        uint run;
        int seat = -1, count;
        byte selected;
        double remindUntil;
        bool returning;
        string aside, receipt;
        GuardianReply reply;

        public string Action { get; private set; } = "";
        public string Detail { get; private set; } = "";
        public bool Choices { get; private set; }

        public void Reset() => seat = -1;

        public void Update(PlaySnapshot view, byte slot, double now, bool prompts)
        {
            var sailor = view.Crew[view.Seat];
            var request = Market.For(view.Island).Request;
            bool cut = seat != view.Seat || run != view.Run;
            if (cut) { remindUntil = 0; reply = default; }
            else if (selected != slot || previous.Commission != sailor.Commission) remindUntil = now + 3;
            bool active = prompts && sailor.Active && !view.Won && !view.Wipe;
            bool pending = active && sailor.Selected != slot;
            bool job = active && !pending && slot == Outfitter.TalkSlot && sailor.Commission == Commission.Accepted;
            if (job && view.Offers.Count > 0 && view.Offers[0].Kind == OfferKind.Lift &&
                (count == 0 || shown[0].Kind != OfferKind.Lift)) remindUntil = now + 3;
            // A restored balance alone cannot tell us what this job earned.
            string lastReceipt = receipt;
            if (cut || !active || pending || selected != slot || now >= remindUntil) receipt = null;
            if (!cut && active && !pending && slot == Outfitter.TalkSlot &&
                previous.Commission == Commission.Accepted && sailor.Commission == Commission.Reported &&
                sailor.Credit == Outfitter.Earn(previous.Credit, Outfitter.JobCredit))
                receipt = $"Job reported  /  +{sailor.Credit - previous.Credit} credit  /  Credit {sailor.Credit} of {Rules.MaxCredit}";
            else if (!cut && active && !pending && request != MarketRequest.Waterworks &&
                     count != 0 && slot == selected && (previous.Purse > sailor.Purse || previous.Credit > sailor.Credit))
            {
                receipt = MarketDialogue.Purchase(view, shown[0], previous, sailor, shownAt);
                if (receipt != null) remindUntil = now + 3;
            }
            bool remind = active && now < remindUntil;
            bool dirty = cut || receipt != lastReceipt || selected != slot ||
                previous.Purse != sailor.Purse || previous.Credit != sailor.Credit ||
                previous.Provisions != sailor.Provisions || previous.Selected != sailor.Selected ||
                previous.Gear != sailor.Gear || previous.Commission != sailor.Commission ||
                returning != (view.EarlierVoyages.Count > 0);
            int n = 0;
            bool shop = false;
            string context = "";
            for (int i = 0; prompts && i < view.Offers.Count && n < shown.Length; ++i)
            {
                var offer = view.Offers[i];
                bool service = Prompts.Service(offer.Kind);
                shop |= service && offer.Target < 0;
                if (pending && (service || offer.Kind is OfferKind.Strike or OfferKind.TakeFruit or OfferKind.DropFruit))
                    continue;
                if (offer.Kind == OfferKind.Use) context = reply.Read(view, offer.Target);
                else if (service) context = Prompts.Aside(view, offer);
                else if (job && remind)
                {
                    // Cargo keeps priority over speaking. A pocketed apple leaves both hands free.
                    if (offer.Kind == OfferKind.DropCargo)
                        context = n > 0 && shown[0].Kind == OfferKind.Pass
                            ? "Pass it or set it aside. Report in port before banking."
                            : "Set it aside. Report in port before banking.";
                    else if (offer.Kind == OfferKind.Lift)
                        context = "Step away from it. Report in port before banking.";
                    else if (n == 0 && offer.Kind == OfferKind.DropFruit)
                        context = Prompts.Pocket(sailor, view.EarlierVoyages.Count > 0, request);
                }
                var old = shown[n];
                dirty |= old.Kind != offer.Kind || old.Price != offer.Price || old.Stock != offer.Stock ||
                         old.Item != offer.Item || old.Target != offer.Target;
                shown[n++] = offer;
            }
            bool choices = active && (shop || remind);
            dirty |= Choices != choices || count != n || aside != context;
            selected = slot;
            // A contact already visible on an unchanged quote cannot
            // acknowledge a later order.
            shownAt = view.Tick;
            if (!dirty) return;
            Choices = choices;
            seat = view.Seat;
            run = view.Run;
            previous = sailor;
            count = n;
            returning = view.EarlierVoyages.Count > 0;
            aside = context;
            line.Clear();
            for (int i = 0; i < count; ++i)
            {
                if (line.Length != 0) line.Append("      ");
                line.Append(receipt != null && shown[i].Kind == OfferKind.Working
                    ? receipt : Prompts.Describe(shown[i], sailor, returning, request));
            }
            Action = count == 0 && receipt != null ? receipt : line.ToString();
            Detail = count > 0 && receipt != null && slot != Outfitter.TalkSlot &&
                     shown[0].Kind is OfferKind.Packed or OfferKind.SoldOut or OfferKind.Equipped
                ? receipt : !pending && remind && count == 0 && receipt == null
                ? Prompts.Pocket(sailor, returning, request) : context;
        }
    }
}
