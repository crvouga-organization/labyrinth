using System;
using Labyrinth.Contracts;

namespace Labyrinth.Simulation
{
    // The village owns availability, attention and memory. The expedition
    // checks reach and world obstructions against the same body as cargo.
    public interface IVoyageSpeakers : IVoyageResidents
    {
        int ResidentCount { get; }
        bool CanAnswer(int id, Sailor visitor);
        void Answer(int id, int seat, Point at);
    }

    public sealed partial class Expedition
    {
        TradeStand stall;

        bool SluiceSecured => Latched && this[DoorId.Sluice].Stop >= Mechanics.SluiceTravel;

        // Only permanent evidence can be required of an already paid report
        // on restore. The apple and barrel can be moved again immediately.
        // A won run on an issued chart already counts its new trophy.
        bool CommissionReady => Caught && (Market.For(Island).Request switch
        {
            MarketRequest.Waterworks => hold.Count <= (Won ? 1u : 0u) || Latched,
            MarketRequest.Protection => HunterHealth == 0 || SluiceSecured,
            _ => true
        });

        // Check the actual evidence again at handover. Opening a permanent
        // passage lets the workers go in themselves even if a crewmate has
        // the apple, the barrel moved or nobody brought a spear.
        bool CanReport(in Sailor p)
        {
            if (!CommissionReady) return false;
            if (SluiceSecured) return true;
            return Market.For(Island).Request switch
            {
                MarketRequest.Seed => p.Items != 0,
                MarketRequest.Salvage => Holder < 0 && this[BodyId.Barrel].On(Support.Plate) &&
                                         this[DoorId.Sluice].Lift >= Mechanics.SluiceTravel - Mechanics.Bevel,
                _ => true
            };
        }

        int Speaker(Sailor p)
        {
            if (!(life is IVoyageSpeakers village)) return -1;
            int closest = -1;
            float best = float.PositiveInfinity;
            Point face = Point.Forward(p.Yaw);
            for (int id = 0; id < village.ResidentCount; id++)
            {
                if (!village.TryCarrier(id, out Body person) || !person.Active) continue;
                Point d = person.Position - p.Position;
                float dy = person.Y - p.Y;
                float range = d.Squared + dy * dy;
                if (range >= best || d.Dot(face) <= 0.5f * d.Length ||
                    !Near(p, person.Position, person.Y) || !village.CanAnswer(id, p)) continue;
                closest = id;
                best = range;
            }
            return closest;
        }

        Interaction HarborOffer(Sailor p, out OfferStatus status)
        {
            status = OfferStatus.None;
            Port port = Island.Port;
            int id = p.Selected == Outfitter.TalkSlot ? Speaker(p) : -1;
            OfferStatus food = OfferStatus.None;
            if (id < 0)
            {
                // A sold-out stall still has a job box and equipment.
                if (life is IVoyageCounter counter)
                {
                    if (!counter.AtCounter(p, out food)) return default;
                }
                else if (!life.CanBuy(p)) return default;
                if ((!stall.Exchange || stall.AtCounter(port, p)) &&
                    !contacts.Clear(p.Position, p.Y + 1.5f, port.Counter, Floor(port.Counter) + 1.5f))
                    return default;
                if (stall.Exchange && !contacts.Clear(p.Position, p.Y + 1.5f, stall.Slot, stall.SlotY(Island)))
                    return default;
            }
            if (p.Selected == Outfitter.TalkSlot)
            {
                bool ready = CanReport(p);
                if (p.Commission == Commission.None && !ready) return new Interaction(UseAction.Talk, id);
                if (p.Commission == Commission.Accepted && ready) return new Interaction(UseAction.Report, id);
                status = OfferStatus.Working;
                return default;
            }
            if (p.Selected == Outfitter.FoodSlot)
            {
                status = food;
                return food == OfferStatus.None ? new Interaction(UseAction.Buy) : default;
            }

            bool spear = p.Selected == Outfitter.SpearSlot;
            if ((p.Gear & (spear ? Gear.Spear : Gear.Wraps)) != 0) status = OfferStatus.Equipped;
            else if (p.Purse + p.Credit < Market.Price(Island, p.Selected)) status = OfferStatus.NeedCredit;
            else return new Interaction(spear ? UseAction.BuySpear : UseAction.BuyWraps);
            return default;
        }

        void Hire(int seat)
        {
            ref Sailor p = ref crew.Mutable(seat);
            byte cost = Market.Price(Island, p.Selected);
            byte credit = Math.Min(p.Credit, cost);
            p.Credit -= credit;
            p.Purse -= (byte)(cost - credit);
            p.Gear |= p.Selected == Outfitter.SpearSlot ? Gear.Spear : Gear.Wraps;
            Purchase(seat, cost);
        }

        void Purchase(int seat, int cost)
        {
            var port = Island.Port;
            Point at = stall.Exchange ? stall.Slot : port.Counter;
            Notify(VoyageEventKind.Bought, at, seat, (int)port.Supplier, cost,
                   stall.Exchange ? stall.SlotY(Island) : Floor(at));
        }

        void Discuss(int seat, Interaction use)
        {
            ref Sailor p = ref crew.Mutable(seat);
            if (use.Target >= 0)
            {
                var village = (IVoyageSpeakers)life;
                if (!village.TryCarrier(use.Target, out Body person)) return;
                village.Answer(use.Target, seat, p.Position);
                Notify(VoyageEventKind.Voice, person.Position, seat, use.Target, 55, person.Y + 1.4f);
            }
            else
            {
                Point box = stall.Exchange ? stall.Slot : Island.Port.Counter;
                float y = stall.Exchange ? stall.SlotY(Island) : Floor(box) + .85f;
                Notify(VoyageEventKind.Impact, box, seat, value: 65, y: y);
            }
            if (use.Action == UseAction.Talk) p.Commission = Commission.Accepted;
            else
            {
                p.Commission = Commission.Reported;
                p.Credit = Outfitter.Earn(p.Credit, Outfitter.JobCredit);
            }
        }
    }
}
