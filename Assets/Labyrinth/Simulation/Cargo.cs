using System;
using Labyrinth.Contracts;

namespace Labyrinth.Simulation
{
    public sealed partial class Expedition
    {
        // One rail, one approaching pair of hands. The original owner and
        // command stay fixed even if another sailor moves into better range.
        UseAction reachAction;
        int reachSource = -1;
        ulong reachCommand;
        const float DrawSpeed = 1.2f; // m/s for the 16 kg load in the hands

        void CancelReach()
        {
            ReachingSeat = reachSource = -1;
            ReachTicks = 0;
            reachAction = UseAction.None;
            reachCommand = 0;
        }

        bool Reach(Body who, Body cargo, float limit = Harbor.Reach)
        {
            float dy = who.Y + 0.8f - cargo.Y - Harbor.CargoHalfHeight;
            return who.Active && who.Finite && cargo.Active &&
                (cargo.Position - who.Position).Squared + dy * dy < limit * limit &&
                contacts.Clear(who.Position, who.Y + 0.8f, cargo.Position, cargo.Y + Harbor.CargoHalfHeight);
        }

        // Metres from the middle of a carrier to the middle of the load, and
        // how near it lies when nobody has to face it any more.
        const float Grasp = 1.25f, Underfoot = .55f;

        // Test the two contacts in one stance. The carrier's bearing picks
        // the near arc of the continuous rail, independent of eye pitch.
        bool CanGrip(int seat, Body who, Body item)
        {
            // An expedition lets go of it on stairs, on banks and against
            // walls. Whoever reaches it there takes it as it lies, a step
            // lower or at their own feet.
            if (run != null)
                return plan.Lookout?.OccupiedBy(Of(seat)) != true &&
                       (item.Position - who.Position).Squared <= Grasp * Grasp;
            Point forward = Point.Forward(who.Yaw);
            var reach = new CrewReach((ulong)seat);
            float railY = item.Y + Harbor.CargoHalfHeight;
            bool Arm(int side, bool standing)
            {
                Point rail = item.Position + Harbor.RailOffset(forward, side);
                float y;
                Point shoulder = standing
                    ? reach.StandingShoulder(who.Position, who.Y, forward, side, out y)
                    : reach.LowShoulder(who.Position, who.Y, forward, side, out y);
                float dy = railY - y;
                return (rail - who.Position).Dot(forward) > 0 &&
                    (rail - shoulder).Squared + dy * dy <= reach.ArmReach * reach.ArmReach &&
                    contacts.Clear(shoulder, y, rail, railY);
            }
            return Arm(-1, false) && Arm(1, false) || Arm(-1, true) && Arm(1, true);
        }

        bool CanPass(int source, int target, Body item, out float alignment)
        {
            alignment = 0;
            if (source == target || !crew[source].Active || !crew[target].Active || Holder == target) return false;
            Body from = this[(BodyId)source], to = this[(BodyId)target];
            Point d = to.Position - from.Position;
            alignment = Point.Forward(from.Yaw).Dot(d.Unit);
            return alignment > 0.72f && d.Length < Harbor.Reach && Reach(to, item) &&
                CanGrip(source, from, item) && CanGrip(target, to, item) &&
                contacts.Clear(from.Position, from.Y + 0.8f, to.Position, to.Y + 0.8f);
        }

        bool ReachValid()
        {
            if (Wipe || Lid != Harbor.Open || Carrier != reachSource ||
                (uint)ReachingSeat >= Rules.Crew || !crew[ReachingSeat].Active || Holder == ReachingSeat) return false;
            Body item = this[BodyId.Tideglass];
            if (reachAction == UseAction.Pass)
                return Grip == Grip.Player && CanPass(Carrier, ReachingSeat, item, out _);
            Body who = this[(BodyId)ReachingSeat];
            return (reachAction == UseAction.Lift && Grip == Grip.Free ||
                    reachAction == UseAction.Reclaim && Grip == Grip.Resident) &&
                   Reach(who, item) && CanGrip(ReachingSeat, who, item);
        }

        void AdvanceReach()
        {
            if (ReachingSeat < 0) return;
            if (!ReachValid()) { CancelReach(); return; }
            if (++ReachTicks < Harbor.ReachDuration) return;

            // Commit only after this step's ordinary motion and survival.
            // The new hands drive for the first time on the following step.
            if (reachAction == UseAction.Pass)
                NotifyBody(VoyageEventKind.Passed, BodyId.Tideglass, Carrier, ReachingSeat, command: reachCommand);
            else NotifyBody(VoyageEventKind.Lifted, BodyId.Tideglass, ReachingSeat, Carrier, command: reachCommand);
            Grip = Grip.Player; Carrier = ReachingSeat; Found = true;
            CancelReach();
        }

        bool Aboard(Body b) => Phase == 0 && b.On(Support.Ship | Support.Cradle) &&
            MathF.Abs(b.Y - Harbor.Deck) < 0.34f && Harbor.OnShip(b.Position);

        Interaction Handling(int seat, out OfferStatus status)
        {
            status = OfferStatus.None;
            if (ReachingSeat >= 0) return default;
            Body me = this[(BodyId)seat], item = this[BodyId.Tideglass];
            Point facing = Point.Forward(me.Yaw);
            if (HeldBy(seat))
            {
                if (Grip == Grip.Stowing)
                {
                    status = OfferStatus.Lowering;
                    return default;
                }
                Point to = Harbor.Cradle - me.Position;
                if (Aboard(me) && to.Length < 1.65f && item.Position.Distance(Harbor.Cradle) < 1.45f &&
                    facing.Dot(to.Unit) > 0.15f && contacts.Clear(me.Position, me.Y + 0.8f,
                    Harbor.Cradle, Harbor.Deck + Harbor.Lip + Harbor.CargoHalfHeight))
                    return new Interaction(UseAction.Stow);
                int target = -1;
                float alignment = 0;
                for (int i = 0; i < Rules.Crew; i++)
                {
                    if (!CanPass(seat, i, item, out float score) || score <= alignment) continue;
                    alignment = score;
                    target = i;
                }
                return target < 0 ? default : new Interaction(UseAction.Pass, target);
            }
            Point off = item.Position - me.Position;
            bool underfoot = run != null && off.Squared < Underfoot * Underfoot;
            if ((Grip != Grip.Free && Grip != Grip.Resident) ||
                !underfoot && facing.Dot(off.Unit) < -0.12f || !Reach(me, item)) return default;
            if (Lid < Harbor.Open)
            {
                if (item.Position.Distance(Island.Works.Chest) >= 1) return default;
                if (Lid == 0) return run != null && !run.Knows(Mark.WardenDown) ? default : new Interaction(UseAction.Unseal);
                status = OfferStatus.Opening;
                return default;
            }
            if (!CanGrip(seat, me, item)) return default;
            return new Interaction(Grip == Grip.Free ? UseAction.Lift : UseAction.Reclaim);
        }

        void HandleCargo(int seat, Interaction use)
        {
            switch (use.Action)
            {
                case UseAction.Unseal:
                    Lid = 1;
                    Notify(VoyageEventKind.Unsealed, Island.Works.Chest, seat);
                    break;
                case UseAction.Lift:
                case UseAction.Reclaim:
                case UseAction.Pass:
                    reachAction = use.Action;
                    reachSource = Carrier;
                    reachCommand = crew.Intent(seat).Sequence;
                    ReachingSeat = use.Action == UseAction.Pass ? use.Target : seat;
                    break;
                case UseAction.Stow:
                    Grip = Grip.Stowing;
                    NotifyBody(VoyageEventKind.Stowing, BodyId.Tideglass, seat);
                    break;
                default:
                    throw new InvalidOperationException("Unknown handling action");
            }
        }

        void DropCargo()
        {
            CancelReach();
            NotifyBody(VoyageEventKind.Dropped, BodyId.Tideglass,
                   Grip == Grip.Resident ? -1 : Carrier, Carrier);
            Grip = Grip.Free; Carrier = -1;
        }

        bool TryCarrier(out Body who)
        {
            who = default;
            if (Grip == Grip.Resident)
                return life is IVoyageResidents residents && residents.TryCarrier(Carrier, out who) &&
                    who.Active && who.Finite;
            if (Grip != Grip.Player && Grip != Grip.Stowing || !crew[Carrier].Active) return false;
            who = this[(BodyId)Carrier];
            return true;
        }

        bool CloseCarry => plan != null && plan.Edition >= 3;
        Point CarryOffset(Point facing) => CloseCarry ? Harbor.CarryAt(facing) :
            facing * 0.89f + facing.Right * 0.19f;

        bool HandTarget(Body item, out Point at, out float bottom, out float liftSpeed)
        {
            at = default; bottom = 0; liftSpeed = 5.5f;
            if (!TryCarrier(out Body who) || !Reach(who, item, Harbor.Reach + 0.16f)) return false;
            if (Grip == Grip.Stowing)
            {
                at = Harbor.Cradle;
                bottom = Harbor.Deck + Harbor.Lip - 0.05f;
                return Aboard(who) && who.Position.Distance(at) < Harbor.StowReach;
            }
            Point face = Point.Forward(who.Yaw);
            Point hand = Grip == Grip.Resident ? face * 0.66f : CarryOffset(face);
            Point from = item.Position - who.Position;
            float turn = Angle(hand.Yaw - from.Yaw);
            // A half turn is an arc around the carrier, never a cut through the capsule.
            if (from.Length > Harbor.CargoRadius && MathF.Abs(turn) > 0.68f)
                hand = Point.Forward(from.Yaw + MathF.Sign(turn) * 0.68f) * hand.Length;
            at = who.Position + hand;
            bottom = who.Y + (Grip == Grip.Player && CloseCarry ? Harbor.CarryBottom : Harbor.GripHeight);

            bool braced = item.Support != Support.None;
            Point d = item.Position - Island.Works.Chest, forward = Island.Works.Sluice.Outward;
            if (MathF.Abs(d.Dot(forward.Right)) < Chest.Half.X + Harbor.CargoRadius &&
                MathF.Abs(d.Dot(forward)) < Chest.Half.Z + Harbor.CargoRadius)
            {
                float rim = Floor(Island.Works.Chest) + Chest.Rim;
                // Lift vertically inside the coffer. Keep the base above the
                // lip while withdrawing on a falling grade.
                if (item.Y < rim) { at = item.Position; braced = true; }
                bottom = MathF.Max(bottom, rim + 0.04f);
                liftSpeed = DrawSpeed;
            }
            // A step or turn can put a handle out of reach between the offer
            // and the first drive, or before the load has cleared its support.
            return Grip != Grip.Player || !braced || CanGrip(Carrier, who, item);
        }

        // A rail already above the hands can be gripped while the load
        // is still braced. Draw it with the carrier until the rim clears
        // the high shoulder. Reaching for the ordinary carry offset first
        // pushes it farther over the wood just as the sailor backs away.
        bool BracedOnTimber(Body item, float target)
        {
            if (item.Y <= target || !item.On(Support.Bridge)) return false;
            var logs = IslandRelief.For(Island).Timber;
            for (int i = 0; i < logs.Count; ++i)
                if (logs[i].Covers(item.Position, Harbor.CargoRadius)) return true;
            return false;
        }

        BodyDrive CargoDrive(bool advance)
        {
            Body item = this[BodyId.Tideglass];
            Point velocity = item.Velocity;
            float vertical = item.Vertical;
            if (advance && !Won)
            {
                if (HandTarget(item, out Point goal, out float y, out float liftSpeed))
                {
                    const float response = 16;
                    float speed = 7.6f, lowerSpeed = 3.2f;
                    if (Grip == Grip.Player)
                    {
                        // A transfer can put the rail on the other side of the
                        // new carrier. Allow the motion of the hands from a step
                        // or turn, but draw the weight across at the lift rate.
                        BodyDrive carrier = frame[(BodyId)Carrier];
                        Point turn = CarryOffset(Point.Forward(carrier.Start.Yaw)) -
                                     CarryOffset(Point.Forward(bodies[Carrier].Yaw));
                        // The palms travel with the feet. A spring aimed
                        // only at the current hands trails by v / response
                        // metres, enough to put the rim inside the runner.
                        if (CloseCarry) goal += carrier.Velocity * (1 / response);
                        // A step can end while the load is still catching up.
                        // Keep only existing speed towards the target.
                        float coast = item.Velocity.Dot((goal - item.Position).Unit);
                        float draw = (carrier.Velocity + turn * Rules.Hz).Length + DrawSpeed;
                        speed = MathF.Min(speed, MathF.Max(coast, draw));
                        float rise = MathF.Abs(carrier.Vertical) + DrawSpeed;
                        liftSpeed = MathF.Min(liftSpeed, MathF.Max(item.Vertical, rise));
                        lowerSpeed = MathF.Min(lowerSpeed, MathF.Max(-item.Vertical, rise));
                    }
                    bool braced = Grip == Grip.Player && BracedOnTimber(item, y);
                    velocity = braced ? frame[(BodyId)Carrier].Velocity : Towards(goal - item.Position, response, speed);
                    if (Grip == Grip.Player && CloseCarry && !braced)
                        velocity = AroundCarrier(item, velocity, speed);
                    vertical = Rules.Clamp((y - item.Y) * 15, -lowerSpeed, liftSpeed) + 0.19f;
                }
                else
                {
                    if (Grip != Grip.Free) DropCargo();
                    Float(item, ref velocity, ref vertical, true);
                }
                velocity = AroundWalkers(BodyId.Tideglass, item, velocity);
                velocity = AroundGuardians(BodyId.Tideglass, item, velocity);
                velocity = AroundRun(BodyId.Tideglass, item, velocity);
            }
            return new BodyDrive(item, Harbor.CargoKg, Harbor.CargoRadius, Harbor.CargoHalfHeight * 2,
                                 velocity, vertical, Won);
        }

        // A sudden turn can still send the rim across the sailor's body.
        // Preserve the angle of the proposed step and clear the capsule,
        // subject to the same draw speed and all ordinary contacts.
        Point AroundCarrier(Body item, Point velocity, float speed)
        {
            var carrier = frame[(BodyId)Carrier];
            Point relative = item.Position - carrier.Start.Position;
            Point end = relative + (velocity - carrier.Velocity) * Rules.Seconds;
            const float radius = Mechanics.SailorRadius + Harbor.CargoRadius + .012f;
            if (end.Squared >= radius * radius || relative.Squared <= .0001f) return velocity;
            Point front = end.Squared < .0001f ? relative.Unit : end.Unit;
            return Towards(carrier.Velocity + (front * radius - relative) * Rules.Hz, 1, speed);
        }

        void ResidentClaim()
        {
            if (Grip == Grip.Resident)
            {
                if (!TryCarrier(out Body carrier) || !Reach(carrier, this[BodyId.Tideglass], Harbor.Reach + 0.16f))
                    DropCargo();
                return;
            }
            if (Won || Wipe || Grip != Grip.Free || Lid < Harbor.Open || Island.Port.Abandoned ||
                !(life is IVoyageResidents residents) || !residents.TryClaim(Snapshot(), out int id) ||
                (uint)id > ushort.MaxValue || !residents.TryCarrier(id, out Body who) ||
                !Reach(who, this[BodyId.Tideglass])) return;
            CancelReach();
            Grip = Grip.Resident; Carrier = id;
            NotifyBody(VoyageEventKind.Claimed, BodyId.Tideglass, target: id);
        }

        void ResolveCargo()
        {
            if (Won || Wipe) return;
            Body item = this[BodyId.Tideglass];
            // A misplaced or floating vessel stays put. Only a numerical escape under
            // the surveyed bed warrants recovering the same body at the coffer.
            float bank = Island.Sample(item.Position).Y;
            float bed = IslandRelief.For(Island).Bed(item.Position, item.Y, bank);
            if (item.Y < bed - 1.5f)
            {
                Point q = Island.Works.Chest;
                bodies[(int)BodyId.Tideglass] = new Body(q, Floor(q) + Chest.Rest + 0.05f);
                CancelReach();
                Grip = Grip.Free; Carrier = -1;
                NotifyBody(VoyageEventKind.Recovered, BodyId.Tideglass);
                RefreshLoads();
                return;
            }
            if (Grip == Grip.Free) return;
            if (!TryCarrier(out Body who) || !Reach(who, item, Harbor.Reach + 0.16f) ||
                (Grip == Grip.Stowing && (!Aboard(who) || who.Position.Distance(Harbor.Cradle) >= Harbor.StowReach)))
            {
                DropCargo();
                return;
            }
            if (Grip != Grip.Stowing || !item.On(Support.Cradle) ||
                item.Position.Distance(Harbor.Cradle) >= Mechanics.SeatTolerance ||
                MathF.Abs(item.Y - Harbor.Deck - Harbor.Lip) >= 0.025f) return;

            // The only payout edge. Commit the physical grip, display and claims in
            // the same checkpoint. The session keys a claim by room, run and account.
            int winner = Carrier;
            Grip = Grip.Secured; Carrier = -1;
            bodies[(int)BodyId.Tideglass] = new Body(item.Position, item.Y, support: Support.Cradle);
            hold.Bank(Island.Seed);
            NotifyBody(VoyageEventKind.Banked, BodyId.Tideglass, winner);
            for (int i = 0; i < Rules.Crew; i++)
            {
                ref Sailor p = ref crew.Mutable(i);
                if (!p.Occupied) continue;
                PaidMask |= (byte)(1 << i);
                if (p.Trophies != uint.MaxValue) p.Trophies++;
                if (run == null) p.Credit = Outfitter.Earn(p.Credit, Outfitter.BankCredit);
                NotifyBody(VoyageEventKind.Paid, BodyId.Tideglass, i);
            }
        }
    }
}
