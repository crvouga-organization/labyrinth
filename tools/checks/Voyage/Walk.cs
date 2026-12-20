using System;
using Labyrinth.Contracts;
using Labyrinth.Simulation;
using static Labyrinth.Checks.Program;

namespace Labyrinth.Checks.Voyage
{
    // The walker observes public state. Every step goes through the same bounded input
    // API as the player. No ticks, ownership, body poses or constraints are edited.
    internal sealed class Walk : IDisposable
    {
        public readonly MeasuredIsland First, Second;
        readonly VoyageTuning? tuning;
        readonly Command[] inputs = new Command[Rules.Crew];
        public Expedition Game { get; private set; }
        public BenchContacts Contacts { get; private set; }
        public BenchVillage Village { get; private set; }
        public MeasuredIsland Site => (MeasuredIsland)Game.Island;
        public Harbor Harbor => Game.Harbor;
        public Point At(float x, float z) => Site.At(x, z);
        public int Reloads { get; private set; }
        public float LargestCargoStep { get; private set; }

        public Walk(MeasuredIsland first, MeasuredIsland second, VoyageTuning? tuning = null, byte[] saved = null)
        {
            First = first; Second = second; this.tuning = tuning;
            Load(saved);
        }
        public Walk(Supplier channel = Supplier.Shop, VoyageTuning? tuning = null, ulong seed = 9145876236402753497UL)
            : this(new MeasuredIsland(seed, new Point(74, -420), channel),
                   new MeasuredIsland(Rules.Successor(seed), new Point(-186, -354), Supplier.TradingBoat, true),
                   tuning) { }

        void Load(byte[] saved)
        {
            Contacts = new BenchContacts(); Village = new BenchVillage();
            Game = saved == null ? new Expedition(First, Second, Contacts, Village, tuning)
                                 : Expedition.Restore(saved, First, Second, Contacts, Village, tuning);
        }

        public Walk Fork() => new Walk(First, Second, tuning, Game.Checkpoint());

        public void Reload()
        {
            byte[] checkpoint = Game.Checkpoint();
            LargestCargoStep = MathF.Max(LargestCargoStep, Contacts.MaxCargoStep);
            Game.Dispose();
            Require(Contacts.Disposed && Village.Disposed, "world lifetime");
            Load(checkpoint);
            Require(checkpoint.AsSpan().SequenceEqual(Game.Checkpoint()), "checkpoint round trip");
            Reloads++;
        }

        public Command Input(int seat = 0, Point walk = default, Point? look = null,
                             Verb verb = Verb.None, byte? slot = null, byte loud = 0)
        {
            Sailor p = Game[seat];
            var command = new Command(p.Ack + 1, walk, look?.Yaw ?? p.Yaw, p.Pitch, verb, slot ?? p.Selected, loud);
            Require(command.Valid, "walker emitted invalid input");
            return command;
        }

        public void Step(Command command, int seat = 0)
        {
            Array.Clear(inputs, 0, inputs.Length);
            inputs[seat] = command;
            Game.Step(inputs);
        }

        public Command Press(Verb verb, int seat = 0, Point? look = null, byte? slot = null)
        {
            var c = Input(seat, look: look, verb: verb, slot: slot);
            Step(c, seat);
            return c;
        }

        public void Wait(int ticks)
        {
            for (int i = 0; i < ticks; i++) Game.Step(ReadOnlySpan<Command>.Empty);
        }

        public void Until(Func<bool> predicate, int budget, string what)
        {
            for (int i = 0; i < budget && !predicate(); i++) Wait(1);
            Require(predicate(), $"timeout at tick {Game.Tick} for {what}, seated {Game[0].Position}, " +
                $"lock {Game[DoorId.Lock].Lift} / {Game[DoorId.Lock].Load}, " +
                $"sluice {Game[DoorId.Sluice].Lift} / {Game[DoorId.Sluice].Load}, " +
                $"goat {Game[BodyId.Grazer].Position}, grip {Game.Grip}, cargo {Game[BodyId.Tideglass].Position}");
        }

        public void Go(Point goal, int seat = 0, Point? look = null, DoorId? through = null)
        {
            bool person = false, glass = false;
            Portal gate = through == DoorId.Lock ? Site.Works.Lock : Site.Works.Shortcut;
            bool Crossed(Point from, Point to, float radius, float top)
            {
                float a = (from - gate.Center).Dot(gate.Outward), b = (to - gate.Center).Dot(gate.Outward);
                if ((a < 0) == (b < 0)) return false;
                Point crossing = from + (to - from) * (a / (a - b));
                Require(crossing.Distance(gate.Center) + radius < gate.HalfWidth &&
                        top < gate.Base + Game[through.Value].Lift, "clipped a loaded passage");
                return true;
            }
            int budget = (int)(Game[seat].Position.Distance(goal) * Rules.Hz) + Rules.Hz;
            for (int i = 0; i < budget; i++)
            {
                Point before = Game[seat].Position;
                Point d = goal - before;
                if (d.Length < 0.035f)
                {
                    Require(!through.HasValue || person && glass, "loaded crossing missed an opening");
                    return;
                }
                Point cargo = Game[BodyId.Tideglass].Position;
                Command input = Input(seat, d.Unit * MathF.Min(1, d.Length * 7.5f), look ?? d);
                Step(input, seat);
                Require(Game[seat].Ack == input.Sequence && before.Distance(Game[seat].Position) < 0.14f,
                    "unexpected step, invalid ack or unbounded displacement");
                if (through.HasValue)
                {
                    Require(Game.HeldBy(seat), "lost grip in opening");
                    Body item = Game[BodyId.Tideglass];
                    person |= Crossed(before, Game[seat].Position, Mechanics.SailorRadius,
                                      Game[seat].Y + Mechanics.SailorHeight);
                    glass |= Crossed(cargo, item.Position, Harbor.CargoRadius, item.Y + 2 * Harbor.CargoHalfHeight);
                }
            }
            throw new InvalidOperationException($"seat {seat} blocked at {Site.Local(Game[seat].Position)} " +
                $"towards {Site.Local(goal)} tick {Game.Tick}, life {Game[seat].Life} grip {Game.Grip}, " +
                $"lift {Game[DoorId.Lock].Lift} sluice {Game[DoorId.Sluice].Lift}");
        }

        public void Use(UseAction expected, int seat = 0, Point? look = null)
        {
            if (look.HasValue) Press(Verb.None, seat, look);
            var action = Game.Hint(seat, out var status);
            Require(action.Action == expected && status == OfferStatus.None, $"expected {expected}, got {action.Action} at " +
                $"{Site.Local(Game[seat].Position)}, tick {Game.Tick}, grip {Game.Grip} holder {Game.Holder}");
            var barrel = Game[BodyId.Barrel];
            Press(Verb.Use, seat);
            if (expected is UseAction.TakeBarrel or UseAction.ReleaseBarrel)
            {
                var kind = expected == UseAction.TakeBarrel ? VoyageEventKind.BarrelHeld : VoyageEventKind.BarrelReleased;
                int heard = 0;
                foreach (var e in Game.Events)
                    if (e.Kind == kind && e.At.Equals(barrel.Position) && e.Y == barrel.Y) heard++;
                Require(heard == 1, $"{expected} sound left the cask");
            }
            if (expected == UseAction.Pass || expected == UseAction.Lift || expected == UseAction.Reclaim)
                FinishReach(expected == UseAction.Pass ? action.Target : seat);
        }

        public void FinishReach(int receiving)
        {
            for (int tick = 1; tick < Harbor.ReachDuration; tick++)
            {
                Require(Game.ReachingSeat == receiving && Game.ReachTicks == tick && !Game.HeldBy(receiving),
                        $"lost reach to seat {receiving} after {tick} ticks at {Game.Tick}");
                Wait(1);
            }
            Require(Game.HeldBy(receiving) && Game.ReachingSeat == -1 && Game.ReachTicks == 0,
                    "missing or incomplete grip");
        }

        public void Status(OfferStatus expected, int seat = 0)
        {
            var interaction = Game.Hint(seat, out var status);
            Require(interaction.Action == UseAction.None && status == expected && !Game.CanBuy(seat),
                $"expected {expected}, got {interaction.Action} {status} at {Site.Local(Game[seat].Position)}");
        }

        public void Board(int seat = 0)
        {
            Game.Join(seat);
            Require(Harbor.OnShip(Game[seat].Position), "did not start on the home ship");
            Go(Harbor.Boat(0) + new Point(seat == 0 ? 0 : 0.8f, 0), seat);
            Require(Game.Seat(seat).Body.On(Support.Boat), "board without launch contact");
        }

        public void Land(bool pair = false, bool reload = false)
        {
            Board();
            if (pair) Board(1);
            Use(UseAction.Ashore);
            Wait(Rules.Hz - 1);
            Require(Game.Phase == Rules.Hz, "departure phase");
            if (reload) Reload();
            Wait(Harbor.Journey - Rules.Hz);
            Require(Game.Phase == Harbor.Journey && !Game[0].Moving, "arrival and drift");
            Go(Harbor.Landing);
            if (pair) Go(Harbor.Landing + Site.Side(0.85f), 1);
        }

        public void Late(int seat)
        {
            Game.Join(seat);
            Go(Harbor.Ship + new Point(0, Harbor.ShipHalfLength - 0.58f), seat);
            Use(UseAction.Recall, seat);
            Wait(Harbor.Journey - 1);
            Go(Harbor.Boat(0), seat);
            Use(UseAction.Ashore, seat);
            Wait(Harbor.Journey - 1);
            Go(Harbor.Landing, seat);
            Approach(seat);
        }

        public void Supply(int seat = 0)
        {
            Go(Site.Port.Counter, seat);
            Point face = Site.Port.Seller - Site.Port.Counter;
            Press(Verb.None, seat, -face);
            Require(!Game.CanBuy(seat), "looking away from seller");
            Use(UseAction.Buy, seat, face);
            Require(Game[seat].Purse == 5 - Site.Port.Price && Game[seat].Provisions == 120 &&
                Game.Stock == Site.Port.Stock - 1 && !Game.CanBuy(seat), "local supply");
        }

        public void Approach(int seat = 0)
        {
            Go(At(0, 12), seat);
            Go(At(0, 72), seat);
        }

        public void Push()
        {
            Go(At(21, 72));
            Go(At(21, 81.5f));
            Require(Game[DoorId.Lock].Load == 114 && !Game.Caught, "ballast and sailor");
        }

        public void Catch(bool reload)
        {
            Until(() => Game[DoorId.Lock].Lift > 0.1f, 90, "lift");
            if (reload) Reload();
            Until(() => Game.Caught, 8 * Rules.Hz, "physical catch");
            Require(Game[DoorId.Shortcut].Lift == 0, "shortcut released early");
            Until(() => Game[DoorId.Shortcut].Lift > 0.1f, 90, "moving shortcut");
            if (reload) Reload();
            Until(() => Game[DoorId.Shortcut].Lift == Mechanics.LockTravel, 6 * Rules.Hz, "raised shortcut");
        }

        public void Enter(int seat = 0)
        {
            Go(At(28, 81), seat);
            Go(At(28, 94), seat);
            Go(At(0, 94), seat);
            Go(At(0, 142), seat);
        }

        public void Yard(bool pair = false)
        {
            Land(pair); Approach();
            if (pair) Approach(1);
            Push(); Catch(false); Enter();
            if (pair) Enter(1);
        }

        public void TakeFruit()
        {
            Go(At(-4, 145));
            Use(UseAction.TakeFruit, look: -Site.Side(1));
            Go(At(0, 149));
            Go(Site.Works.Plate - Site.Side(Mechanics.FruitDrop));
            Require(Game.CanDrop(0) && Game[DoorId.Sluice].Load == 0, "apple held away from plate");
        }

        public void Offer()
        {
            Press(Verb.Drop, look: Site.Side(1));
            Require(Game.Fruit.HasValue && Game.Fruit.Value.Distance(Site.Works.Plate) < 0.04f, "fruit drop");
            Go(At(0, 149));
            Until(() => Game.Feeding && Game[DoorId.Sluice].Lift == Mechanics.SluiceTravel,
                  10 * Rules.Hz, "grazer opens sluice");
            Require(Game[DoorId.Sluice].Load == 44, "only the grazer");
        }

        public void MoveBarrel()
        {
            Point side = Site.Side(1.55f);
            Go(Site.Works.Barrel - side);
            Use(UseAction.TakeBarrel, look: side);
            Go(Site.Works.Plate - side, look: side);
            Wait(12);
            Use(UseAction.ReleaseBarrel);
            Go(At(0, 149));
            Until(() => Game[DoorId.Sluice].Lift == Mechanics.SluiceTravel, 5 * Rules.Hz, "barrel opens sluice");
            Require(Game[DoorId.Sluice].Load == 58 && Game.Holder == -1, "barrel supported");
        }

        public void Chest(bool reload = false)
        {
            Go(At(0, 157));
            Use(UseAction.Lever);
            Require(Game.Latched && Game[DoorId.Sluice].Stop == Mechanics.SluiceTravel, "far latch");
            Go(At(0, 161.9f));
            Use(UseAction.Unseal);
            Status(OfferStatus.Opening);
            Require(Game.Lid == 2 && Game.Grip == Grip.Free && !Game.Found && !Village.Seen.Active, "coffer priority");
            if (reload) Reload();
            Wait(Harbor.Open);
            Require(Village.Seen.Active && Village.Grip == Grip.Free, "open coffer hidden from residents");
        }

        public void Retrieve(bool reload = false)
        {
            Use(UseAction.Lift);
            Require(Game.HeldBy(0) && Village.Carrier == 0 && Village.Grip == Grip.Player && Game.Found && !Game.Won &&
                Game[BodyId.Tideglass].Position.Distance(Site.Works.Chest) < 0.28f, "physical lift");
            Wait(Rules.Hz - (Harbor.ReachDuration - 1));
            if (reload) Reload();
        }

        public void Home(bool reload = false, bool stow = true)
        {
            Go(Harbor.Landing);
            Go(Harbor.Berth);
            Require(Game.HeldBy(0) && !Game.Won, "cargo returned to boat only");
            Use(UseAction.Home);
            Wait(Rules.Hz - 1);
            if (reload) Reload();
            int food = Game[0].Provisions, work = Game[0].WorkTicks;
            Wait(Harbor.Journey - Rules.Hz);
            Require(Game.Phase == 0 && Game.HeldBy(0) && !Game.Won && food == Game[0].Provisions &&
                work == Game[0].WorkTicks, "sailing consumed food or banked cargo");
            Go(Harbor.Ship + new Point(0.58f, 4));
            Point target = Harbor.Cradle - Game[0].Position;
            Press(Verb.None, look: target);
            Wait(Rules.Hz);
            if (!stow) return;
            Use(UseAction.Stow);
            Require(Game.Grip == Grip.Stowing && !Game.Won, "no instant bank");
            Status(OfferStatus.Lowering);
        }

        public void Dispose() => Game.Dispose();
    }
}
