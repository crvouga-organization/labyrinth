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
            if (game.Won || game.Wipe) kinds[n++] = game.Won ? OfferKind.Next : OfferKind.Retry;
            else if (status != OfferStatus.None)
                kinds[n++] = status switch
                {
                    OfferStatus.Opening => OfferKind.Opening, OfferStatus.Lowering => OfferKind.Lowering,
                    OfferStatus.SoldOut => OfferKind.SoldOut, OfferStatus.Packed => OfferKind.Packed,
                    OfferStatus.TooDear => OfferKind.TooDear,
                    _ => throw new InvalidOperationException("Unknown voyage status.")
                };
            else if (hint.Action != UseAction.None)
                kinds[n++] = hint.Action switch
                {
                    UseAction.Ashore => OfferKind.Ashore, UseAction.Home => OfferKind.Home,
                    UseAction.Recall => OfferKind.CallBoat, UseAction.Buy => OfferKind.Buy,
                    UseAction.Rescue => OfferKind.Rescue, UseAction.TakeFruit => OfferKind.TakeFruit,
                    UseAction.TakeBarrel => OfferKind.GripWeight, UseAction.ReleaseBarrel => OfferKind.ReleaseWeight,
                    UseAction.Lever => game.Latched ? OfferKind.Pump : OfferKind.Latch,
                    UseAction.Unseal => OfferKind.OpenChest, UseAction.Lift => OfferKind.Lift,
                    UseAction.Reclaim => OfferKind.Reclaim, UseAction.Pass => OfferKind.Pass,
                    UseAction.Stow => OfferKind.Stow,
                    _ => throw new InvalidOperationException("Unknown voyage interaction.")
                };

            if (game.CanDrop(seat) && game.Holder != seat)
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
                if (Supply(kind)) { w.Write(game.Island.Port.Price); w.Write(game.Stock); }
            }
        }

        static bool Supply(OfferKind kind) => kind == OfferKind.Buy || kind == OfferKind.TooDear ||
            kind == OfferKind.Packed || kind == OfferKind.SoldOut;

        static PlayOffer[] ReadOffers(BinaryReader r, int seat, bool online)
        {
            int count = r.ReadByte();
            if (count == 0) return Array.Empty<PlayOffer>();
            Check(online && count <= 4);
            var offers = new PlayOffer[count];
            uint seen = 0;
            for (int i = 0; i < count; i++)
            {
                var kind = (OfferKind)r.ReadByte();
                Check(kind <= OfferKind.Use && (seen & (1u << (int)kind)) == 0);
                seen |= 1u << (int)kind;
                int target = -1, price = 0, stock = 0;
                if (kind == OfferKind.Pass || kind == OfferKind.Rescue)
                {
                    target = r.ReadByte();
                    Check(target < Rules.Crew && target != seat);
                }
                if (Supply(kind))
                {
                    price = r.ReadByte(); stock = r.ReadByte();
                    Check(price >= 1 && price <= 5 && (kind != OfferKind.Buy || stock != 0));
                }
                offers[i] = new PlayOffer(kind, target, price, stock, Supply(kind) ? "provisions" : null);
            }
            return offers;
        }
    }
}
