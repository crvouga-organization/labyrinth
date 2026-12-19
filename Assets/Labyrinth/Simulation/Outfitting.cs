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
        // A won run already counts its new trophy in the hold.
        bool CommissionReady => Caught && (hold.Count <= (Won ? 1u : 0u) || Latched);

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
                if (!contacts.Clear(p.Position, p.Y + 1.5f, port.Counter, Floor(port.Counter) + 1.5f))
                    return default;
            }
            if (p.Selected == Outfitter.TalkSlot)
            {
                if (p.Commission == Commission.None && !CommissionReady) return new Interaction(UseAction.Talk, id);
                if (p.Commission == Commission.Accepted && CommissionReady) return new Interaction(UseAction.Report, id);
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
            else if (p.Purse + p.Credit < Outfitter.Price(p.Selected, port.Price)) status = OfferStatus.NeedCredit;
            else return new Interaction(spear ? UseAction.BuySpear : UseAction.BuyWraps);
            return default;
        }

        void Hire(int seat)
        {
            ref Sailor p = ref crew.Mutable(seat);
            Port port = Island.Port;
            byte cost = Outfitter.Price(p.Selected, port.Price);
            byte credit = Math.Min(p.Credit, cost);
            p.Credit -= credit;
            p.Purse -= (byte)(cost - credit);
            p.Gear |= p.Selected == Outfitter.SpearSlot ? Gear.Spear : Gear.Wraps;
            Notify(VoyageEventKind.Bought, port.Counter, seat, (int)port.Supplier, cost);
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
                Point box = Island.Port.Counter;
                Notify(VoyageEventKind.Impact, box, seat, value: 65, y: Floor(box) + 0.85f);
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
