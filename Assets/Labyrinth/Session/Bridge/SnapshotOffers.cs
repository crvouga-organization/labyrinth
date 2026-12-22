using System;
using System.IO;
using Labyrinth.Contracts;
using Labyrinth.Simulation;

namespace Labyrinth.Session
{
    internal static partial class SnapshotCodec
    {
        // Each seat sees its own ordered set. A guest never tests range,
        // ownership, sight or affordability against an interpolated pose.
        static void WriteOffers(BinaryWriter w, Expedition game, int seat)
        {
            if (!game[seat].Online) { w.Write((byte)0); return; }
            Span<OfferKind> kinds = stackalloc OfferKind[4];
            int n = 0;
            var hint = game.Hint(seat, out var status);
            if (game.Won || game.Wipe || game.Deserted) kinds[n++] = game.Won ? OfferKind.Next : OfferKind.Retry;
            else if (status != OfferStatus.None)
                kinds[n++] = status switch
                {
                    OfferStatus.Opening => OfferKind.Opening, OfferStatus.Lowering => OfferKind.Lowering,
                    OfferStatus.SoldOut => OfferKind.SoldOut, OfferStatus.Packed => OfferKind.Packed,
                    OfferStatus.TooDear => OfferKind.TooDear,
                    OfferStatus.Equipped => OfferKind.Equipped, OfferStatus.NeedCredit => OfferKind.NeedCredit,
                    OfferStatus.Working => OfferKind.Working,
                    _ => throw new InvalidOperationException("Unknown voyage status.")
                };
            // A run explains its own offers, in the hunter's Hint.
            else if (hint.Action != UseAction.None && hint.Action != UseAction.Run)
                kinds[n++] = hint.Action switch
                {
                    UseAction.Ashore => OfferKind.Ashore, UseAction.Home => OfferKind.Home,
                    UseAction.Recall => OfferKind.CallBoat, UseAction.Buy => OfferKind.Buy,
                    UseAction.BuySpear => OfferKind.BuySpear, UseAction.BuyWraps => OfferKind.BuyWraps,
                    UseAction.Talk => OfferKind.Talk, UseAction.Report => OfferKind.Report,
                    UseAction.Strike => OfferKind.Strike,
                    UseAction.Guardian => OfferKind.Use,
                    UseAction.Rescue => OfferKind.Rescue, UseAction.TakeFruit => OfferKind.TakeFruit,
                    UseAction.TakeBarrel => OfferKind.GripWeight, UseAction.ReleaseBarrel => OfferKind.ReleaseWeight,
                    UseAction.Lever => game.Latched ? OfferKind.Pump : OfferKind.Latch,
                    UseAction.Unseal => OfferKind.OpenChest, UseAction.Lift => OfferKind.Lift,
                    UseAction.Reclaim => OfferKind.Reclaim, UseAction.Pass => OfferKind.Pass,
                    UseAction.Stow => OfferKind.Stow,
                    _ => throw new InvalidOperationException("Unknown voyage interaction.")
                };

            if (game.CanDrop(seat) && game.Holder != seat && (game.ReachingSeat == seat || game.HeldBy(seat) ||
                game.Hunt == null || !game.CanLay(seat)))
                kinds[n++] = game.ReachingSeat == seat ? OfferKind.CancelReach :
                    game.HeldBy(seat) ? OfferKind.DropCargo : OfferKind.DropFruit;
            if (game.CanResetWeight(seat)) kinds[n++] = OfferKind.RecoverWeight;
            if (game.CanSleep(seat)) kinds[n++] = OfferKind.Sleep;
            w.Write((byte)n);
            for (int i = 0; i < n; i++)
            {
                var kind = kinds[i];
                w.Write((byte)kind);
                if (kind == OfferKind.Pass || kind == OfferKind.Rescue) w.Write(checked((byte)hint.Target));
                if (kind == OfferKind.Talk || kind == OfferKind.Report) w.Write(checked((sbyte)hint.Target));
                if (Supply(kind)) { w.Write(game.Island.Port.Price); w.Write(game.Stock); }
                if (Equipment(kind)) w.Write(Market.Price(game.Island, game[seat].Selected));
            }
        }

        static bool Supply(OfferKind kind) => kind == OfferKind.Buy || kind == OfferKind.TooDear ||
            kind == OfferKind.Packed || kind == OfferKind.SoldOut;

        static bool Equipment(OfferKind kind) => kind == OfferKind.BuySpear || kind == OfferKind.BuyWraps ||
            kind == OfferKind.Equipped || kind == OfferKind.NeedCredit;

        static PlayOffer[] ReadOffers(BinaryReader r, int seat, PlaySnapshot view)
        {
            int count = r.ReadByte();
            if (count == 0) return Array.Empty<PlayOffer>();
            var sailor = view.Crew[seat];
            Check(sailor.Online && count <= 4);
            var offers = new PlayOffer[count];
            ulong seen = 0;
            for (int i = 0; i < count; i++)
            {
                var kind = (OfferKind)r.ReadByte();
                Check(kind <= OfferKind.Working && (seen & (1UL << (int)kind)) == 0);
                seen |= 1UL << (int)kind;
                int target = -1, price = 0, stock = 0;
                string item = null;
                if (kind == OfferKind.Pass || kind == OfferKind.Rescue)
                {
                    target = r.ReadByte();
                    Check(target < Rules.Crew && target != seat);
                }
                else if (kind == OfferKind.Talk || kind == OfferKind.Report)
                {
                    target = r.ReadSByte();
                    Check(target == -1 || (uint)target < view.Actors.Count && view.Actors[target].Kind == ActorKind.Resident);
                }
                else if (kind == OfferKind.Use)
                {
                    item = Guardians.Prompt(view.Island, sailor, out target);
                    Check(item != null);
                }
                else if (Supply(kind))
                {
                    price = r.ReadByte(); stock = r.ReadByte();
                    var port = view.Island.Port;
                    Check(sailor.Selected == Outfitter.FoodSlot && price == port.Price && stock <= port.Stock &&
                          (stock == 0) == (kind == OfferKind.SoldOut));
                    // A sailor may have picked up different food inland.
                    item = kind == OfferKind.Packed ? "provisions" : Market.For(view.Island).Pack switch
                    {
                        MarketPack.DriedFish => "dried fish",
                        MarketPack.Flatbread => "flatbread",
                        MarketPack.ShipBiscuit => "ship biscuit",
                        _ => "provisions"
                    };
                }
                else if (Equipment(kind))
                {
                    byte slot = sailor.Selected;
                    Check(slot == Outfitter.SpearSlot || slot == Outfitter.WrapsSlot);
                    Check((kind != OfferKind.BuySpear || slot == Outfitter.SpearSlot) &&
                          (kind != OfferKind.BuyWraps || slot == Outfitter.WrapsSlot));
                    price = r.ReadByte();
                    Check(price == Market.Price(view.Island, slot));
                    item = slot == Outfitter.SpearSlot ? "spear" : "foot wraps";
                }
                offers[i] = new PlayOffer(kind, target, price, stock, item);
            }
            return offers;
        }
    }
}
