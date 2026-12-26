using System;
using Labyrinth.Contracts;

namespace Labyrinth.Simulation
{
    public sealed partial class Expedition
    {
        static bool WithinReach(Sailor p, Point q, float y)
        {
            float dy = y - p.Y;
            return (q - p.Position).Squared + dy * dy < 2.05f * 2.05f;
        }

        bool Near(Sailor p, Point q, float y) => WithinReach(p, q, y) &&
            contacts.Clear(p.Position, p.Y + 1.35f, q, y + 1.15f);

        // The fruit must fit on the return. Lift it one radius off its
        // support before drawing it towards the hand. Casting to the resting
        // centre would count contact with the floor as a blocked pickup.
        bool NearFruit(Sailor p, Point fruit)
        {
            float bottom = FruitBottom;
            if (!WithinReach(p, fruit, bottom)) return false;
            float lift = bottom + Mechanics.FruitHeight * .5f + Mechanics.FruitRadius;
            if (contacts.Clear(p.Position, p.Y + 1.35f, fruit, lift, Mechanics.FruitRadius))
                return true;
            // A returning hand need only catch the near side of the fruit.
            const float reach = Mechanics.FruitDrop + Mechanics.FruitRadius;
            return (fruit - p.Position).Squared <= reach * reach && FruitPath(p, fruit, bottom);
        }

        bool FruitPath(Sailor p, Point q, float y) => MathF.Abs(p.Y - y) < 1.25f &&
            contacts.Clear(p.Position, p.Y + 0.25f, q, y + 0.25f, 0.18f);

        bool Near(Sailor p, Point q) => Near(p, q, Floor(q));

        public bool CanSleep(int seat) => run != null && !Wipe && !Won ? CanCamp(seat) : crew[seat].Active && !Wipe && !Won &&
            Holder != seat && !HeldBy(seat) && (Near(crew[seat], Harbor.Landing) || AtBerth(seat));

        bool AtBerth(int seat)
        {
            var p = crew[seat];
            var feet = this[(BodyId)seat];
            if (feet.On(Support.Other) && GuestBed.Beside(Island, p, out var guest))
            {
                for (int i = 0; i < Rules.Crew; ++i)
                    if (i != seat && guest.TakenBy(Island, crew[i])) return false;
                return contacts.Clear(p.Position, p.Y + 1.35f, guest.Lip, guest.MatY + .055f, .025f);
            }
            if (!feet.On(Support.Ship) || !ShipBerth.Beside(Harbor, p, out var bed)) return false;
            for (int i = 0; i < Rules.Crew; ++i)
            {
                if (i == seat || !crew[i].Occupied || crew[i].Life != Condition.Asleep) continue;
                if (ShipBerth.Beside(Harbor, crew[i], out var other) && other.Number == bed.Number) return false;
            }
            return contacts.Clear(p.Position, p.Y + 1.35f, bed.Lip, bed.MatY + .055f, .025f);
        }

        public bool CanResetWeight(int seat)
        {
            if (!crew[seat].Active || Won || Wipe || Holder != -1 || HeldBy(seat)) return false;
            Point at = Island.Works.Barrel;
            if (!Near(crew[seat], at)) return false;
            if (Fruit is Point fruit && FruitTouches(fruit, FruitBottom, BodyId.Barrel, Rest(at))) return false;
            for (int i = 0; i < bodies.Length; i++)
            {
                if (i == (int)BodyId.Barrel) continue;
                Body body = this[(BodyId)i];
                if (body.Active && body.Position.Distance(at) < Foundations.CaskRadius + frame.Bodies[i].Radius) return false;
            }
            return true;
        }

        public bool CanDrop(int seat) => CanDrop(seat, out _);

        bool CanDrop(int seat, out bool alternate)
        {
            alternate = false;
            Sailor p = crew[seat];
            if (!p.Active || Won || Wipe) return false;
            if (ReachTicks > 0 && ReachingSeat == seat) return true;
            if (HeldBy(seat) || Holder == seat || CanLay(seat)) return true;
            if ((p.Items & (1 << p.Selected)) == 0) return false;
            Point q = p.Position + Point.Forward(p.Yaw) * Mechanics.FruitDrop;
            if (!FruitBed(q, p.Y, out float y, out alternate) || !FruitPath(p, q, y)) return false;

            // Sight covers the fixed world. Reserve the whole resting apple
            // against bodies at their current positions after the last solve.
            float bottom = FruitSeat(q, y);
            if (AcrossGuardian(p, q, bottom)) return false;
            for (BodyId id = 0; id < BodyId.Count; id++)
                if (FruitTouches(q, bottom, id, this[id])) return false;

            // The apple cannot hold a shutter open. Keep its skin outside
            // every remaining stroke, including an unloaded descent. A
            // caught lock or a raised pawl permanently frees the sill below.
            for (int i = 0; i < doors.Length; i++)
            {
                Guide guide = frame[(DoorId)i];
                Portal opening = guide.Opening;
                if (bottom + Mechanics.FruitHeight <= opening.Base + doors[i].Stop ||
                    bottom >= opening.Base + guide.Maximum + guide.Height) continue;
                Point d = q - opening.Center;
                float across = MathF.Abs(d.Dot(opening.Outward.Right));
                float along = MathF.Abs(d.Dot(opening.Outward));
                if (across < opening.HalfWidth - Mechanics.Jamb + Mechanics.FruitRadius &&
                    along < guide.Depth * .5f + Mechanics.FruitRadius) return false;
            }
            return true;
        }

        bool FruitTouches(Point at, float bottom, BodyId id, Body body)
        {
            BodyDrive drive = frame[id];
            if (!body.Active || bottom >= body.Y + drive.Height ||
                bottom + Mechanics.FruitHeight <= body.Y) return false;
            // The ballast slides on fixed axes. Use its square footprint
            // and the full radius of upright bodies down to their soles.
            Point d = at - body.Position;
            float reach = Mechanics.FruitRadius;
            if (id == BodyId.Ballast)
                d = new Point(MathF.Max(0, MathF.Abs(d.X) - drive.Radius),
                              MathF.Max(0, MathF.Abs(d.Z) - drive.Radius));
            else reach += drive.Radius;
            return d.Squared < reach * reach;
        }

        public bool CanBuy(int seat) =>
            Hint(seat).Action is UseAction.Buy or UseAction.BuySpear or UseAction.BuyWraps;

        // Use and the contextual prompt follow exactly the same priority and reach tests.
        public Interaction Hint(int seat) => Hint(seat, out _);

        // The prompt is for the next command. Its timers will have advanced
        // by one when we take offers, including the last tick of a stun.
        public Interaction Hint(int seat, out OfferStatus status) => Offer(seat, out status, 1);

        Interaction Offer(int seat, out OfferStatus status, int recovery)
        {
            status = OfferStatus.None;
            CheckSeat(seat);
            Sailor p = crew[seat];
            if (!p.Active || Won || Wipe) return default;
            if (ReachingSeat == seat || ReachingSeat >= 0 && HeldBy(seat)) return default;
            if (Holder == seat) return new Interaction(UseAction.ReleaseBarrel);
            Interaction cargo = Handling(seat, out status);
            if (status != OfferStatus.None) return default;
            if (run != null)
            {
                var hint = HuntOffer(seat, out int arg);
                if (Acts(hint) && (cargo.Action == UseAction.None || cargo.Action == UseAction.Pass))
                    return new Interaction(UseAction.Run, Code(hint, arg));
            }
            if (cargo.Action != UseAction.None && cargo.Action != UseAction.Pass) return cargo;
            Body b = this[(BodyId)seat];
            if (crew.CanCastOff(seat))
            {
                if (b.On(Support.Boat) && Harbor.OnBoat(p.Position, Phase, 0.42f, 0.95f))
                    return new Interaction(Phase == 0 ? UseAction.Ashore : UseAction.Home);
                Point bell = Phase == 0 ? Harbor.Berth + new Point(0, Harbor.BoatHalfLength + 0.64f)
                                        : Harbor.Ship + new Point(0, Harbor.ShipHalfLength - 0.58f);
                if (b.On(Phase == 0 ? Support.Pier : Support.Ship) && Near(p, bell, Harbor.Deck))
                    return new Interaction(UseAction.Recall);
            }
            if (HeldBy(seat)) return cargo;
            for (int i = 0; i < Rules.Crew; i++)
                if (crew[i].Online && crew[i].Life == Condition.Down && (Near(p, crew[i].Position, crew[i].Y) || OverEdge(p, crew[i])))
                {
                    // With an aimed spear, a helper can drive the hunter off
                    // their companion. Once stunned, offer aid at the same aim.
                    if (run == null && Hunting(recovery) && WithinPounce(crew[i]) && CanStrike(seat, recovery))
                        return new Interaction(UseAction.Strike);
                    return new Interaction(UseAction.Rescue, i);
                }
            if (run == null)
            {
                if (CanStrike(seat, recovery)) return new Interaction(UseAction.Strike);
                Interaction harbor = HarborOffer(p, out status);
                if (harbor.Action != UseAction.None || status != OfferStatus.None) return harbor;
            }
            Works w = Island.Works;
            float along = (p.Position - w.Sluice.Center).Dot(w.Sluice.Outward);
            if (along > 0.3f && this[DoorId.Sluice].Stop < Mechanics.SluiceTravel && Near(p, w.Latch))
                return new Interaction(UseAction.Lever);
            if (Fruit is Point fruit && (p.Items & (1 << p.Selected)) == 0 && NearFruit(p, fruit))
                return new Interaction(UseAction.TakeFruit);
            Body barrel = this[BodyId.Barrel];
            if (Holder < 0 && Near(p, barrel.Position, barrel.Y)) return new Interaction(UseAction.TakeBarrel);
            return GuardianOffer(p);
        }

        void Act(int seat, Interaction requested, bool carrying, bool receiving, ref bool castOff, Span<int> helpers)
        {
            ref Sailor p = ref crew.Mutable(seat);
            switch (crew.Intent(seat).Action)
            {
                case Verb.Use:
                    // Losing a race can invalidate an offer, never redirect the same
                    // command to another object or pass a newly received item back.
                    if (requested.Action == UseAction.None) break;
                    Interaction available = Offer(seat, out _, 0);
                    if (available.Action == requested.Action && available.Target == requested.Target)
                        Use(seat, requested, ref castOff, helpers);
                    break;
                case Verb.Call:
                    Notify(VoyageEventKind.Call, p.Position, seat, value: 100, y: p.Y + 1.5f);
                    break;
                case Verb.Attack when run != null && p.Active: Swing(seat); break;
                case Verb.Dodge when run != null && p.Active: Dodge(seat); break;
                case Verb.Consume when run != null && p.Active: Consume(seat); break;
                case Verb.Lamp when run != null && p.Active:
                    Of(seat).Lit = !Of(seat).Lit && Of(seat).Oil > 0;
                    break;
                case Verb.Sleep when CanSleep(seat):
                    if (seat == ReachingSeat) CancelReach();
                    p.Life = Condition.Asleep;
                    Notify(VoyageEventKind.Asleep, p.Position, seat, y: p.Y);
                    break;
                case Verb.ResetWeight when CanResetWeight(seat):
                    ResetWeight(seat);
                    break;
                case Verb.Drop when receiving:
                    // Cancel only the reach present when this input arrived.
                    // A simultaneous source drop must not discard a slot too.
                    if (seat == ReachingSeat) CancelReach();
                    break;
                case Verb.Drop when carrying == (HeldBy(seat) || Holder == seat) && CanDrop(seat, out bool alternate):
                    if (HeldBy(seat) || Holder == seat) Release(seat);
                    else if (CanLay(seat)) LayPocket(seat);
                    else
                    {
                        p.Items &= (byte)~(1 << p.Selected);
                        Fruit = p.Position + Point.Forward(p.Yaw) * Mechanics.FruitDrop;
                        alternateFruitBed = alternate;
                        Notify(VoyageEventKind.FruitDropped, Fruit.Value, seat, y: FruitBottom);
                    }
                    break;
            }
        }

        void Use(int seat, Interaction use, ref bool castOff, Span<int> helpers)
        {
            ref Sailor p = ref crew.Mutable(seat);
            Works w = Island.Works;
            switch (use.Action)
            {
                case UseAction.None: return;
                case UseAction.Run: UseRun(seat, use.Target); break;
                case UseAction.Ashore:
                case UseAction.Home:
                case UseAction.Recall:
                    if (!castOff) Notify(VoyageEventKind.CastOff, Harbor.Boat(Phase), seat, (int)use.Action);
                    castOff = true;
                    break;
                case UseAction.Rescue:
                    // A second helper cannot claim the same rescue.
                    if (helpers[use.Target] < 0) helpers[use.Target] = seat;
                    break;
                case UseAction.Strike:
                    Strike(seat);
                    break;
                case UseAction.Guardian:
                    AnswerGuardian(seat, use.Target);
                    break;
                case UseAction.BuySpear:
                case UseAction.BuyWraps:
                    Hire(seat);
                    break;
                case UseAction.Talk:
                case UseAction.Report:
                    Discuss(seat, use);
                    break;
                case UseAction.Buy:
                    Sailor buyer = p;
                    byte before = Stock;
                    if (!life.TryBuy(seat, ref buyer)) return;
                    if (before != Stock + 1 || buyer.Purse + Island.Port.Price != p.Purse ||
                        buyer.Provisions == 0 || buyer.Provisions > 120)
                        throw new InvalidOperationException("Inconsistent village sale");
                    p.Purse = buyer.Purse;
                    p.Provisions = buyer.Provisions;
                    p.WorkTicks = 0;
                    Purchase(seat, Island.Port.Price);
                    break;
                case UseAction.Lever:
                    Latched = true;
                    if (!pump) Notify(VoyageEventKind.Pump, w.Latch, seat);
                    pump = true;
                    break;
                case UseAction.TakeFruit:
                    p.Items |= (byte)(1 << p.Selected);
                    Notify(VoyageEventKind.FruitTaken, Fruit.Value, seat, y: FruitBottom);
                    Fruit = null;
                    alternateFruitBed = false;
                    break;
                case UseAction.TakeBarrel:
                    Holder = seat;
                    NotifyBody(VoyageEventKind.BarrelHeld, BodyId.Barrel, seat);
                    break;
                case UseAction.ReleaseBarrel:
                    ReleaseBarrel();
                    break;
                default:
                    HandleCargo(seat, use);
                    break;
            }
        }

        void ReleaseBarrel()
        {
            if (Holder < 0) return;
            NotifyBody(VoyageEventKind.BarrelReleased, BodyId.Barrel, Holder);
            Holder = -1;
        }

        void ResetWeight(int seat)
        {
            bodies[(int)BodyId.Barrel] = Rest(Island.Works.Barrel);
            NotifyBody(VoyageEventKind.WeightReset, BodyId.Barrel, seat);
            RefreshLoads();
        }

        void Release(int seat)
        {
            if (ReachingSeat == seat) CancelReach();
            if (HeldBy(seat)) DropCargo();
            if (Holder == seat) ReleaseBarrel();
        }
    }
}
