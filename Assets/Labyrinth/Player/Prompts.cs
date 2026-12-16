using Labyrinth.Contracts;

namespace Labyrinth.Player
{
    // The session decides what is visible, in reach, stocked and admissible.
    // Never probe the chart for hints or speculate about a pending command.
    public static class Prompts
    {
        public static string Status(PlaySnapshot view)
        {
            if (view.Wipe) return "Expedition lost";
            if (view.Won) return "Tideglass secured aboard";
            return view.Crew[view.Seat].Life switch
            {
                Condition.Down => "Down  /  A crewmate can help",
                Condition.Dead when ViewFrame.Watching(view) != view.Seat => "Watching a survivor until dawn",
                Condition.Dead => "Waiting for the crew",
                Condition.Asleep => "Resting  /  Waiting for the crew",
                _ => ""
            };
        }

        public static string Describe(PlayOffer offer, Sailor sailor)
        {
            string item = string.IsNullOrWhiteSpace(offer.Item) ? "provisions" : offer.Item;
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
                OfferKind.Pump => "E   Pump the return lever",
                OfferKind.Latch => "E   Secure the latch",
                OfferKind.TakeFruit => "E   Take apple",
                OfferKind.DropFruit => "Q   Set down apple",
                OfferKind.GripWeight => "E   Grip the weight",
                OfferKind.ReleaseWeight => "E   Let go",
                OfferKind.RecoverWeight => "R   Recover the weight",
                OfferKind.Sleep => "Z   Rest until dawn",
                OfferKind.Next => "N   Sail to the next island",
                OfferKind.Retry => "N   Begin again",
                OfferKind.Use => string.IsNullOrWhiteSpace(offer.Item) ? "E   Use" : "E   " + offer.Item,
                _ => ""
            };
        }
    }
}
