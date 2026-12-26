using System;
using Labyrinth.Contracts;

namespace Labyrinth.Simulation
{
    // Single writer. The session supplies the ordered, verified pair from the chart and
    // calls Step once per 30 Hz deadline, for both local and dedicated play.
    public sealed partial class Expedition : IDisposable
    {
        readonly IIsland first, second;
        readonly IVoyageContacts contacts;
        readonly IVoyageLife life;
        readonly VoyageTuning tuning;
        readonly byte[] chartIdentity;
        readonly Body[] bodies = new Body[(int)BodyId.Count];
        readonly Shutter[] doors = new Shutter[(int)DoorId.Count];
        readonly int[] bleed = new int[Rules.Crew];
        readonly float[] stride = new float[Rules.Crew];
        readonly MotionFrame frame = new MotionFrame();
        readonly ContactReport report = new ContactReport();
        readonly VoyageEvent[] events = new VoyageEvent[64];
        Crew crew;
        TrophyHold hold;
        int fear, eventCount;
        bool disposed, pump;
        ulong eventTick, eventSequence;

        public IIsland Island => (Run & 1u) == 0 ? first : second;
        public Harbor Harbor => crew.Harbor;
        public uint Run { get; private set; }
        public ulong Tick => crew.Tick;
        public int Clock => crew.Clock;
        public int Phase => crew.Phase;
        public int Lid { get; private set; }
        public byte Stock => life.Stock;
        // Some old saves already sent the town home in daylight. Keep
        // that evening until the sun catches up, without a second dawn.
        bool earlyEvening;
        int TownClock => earlyEvening || run != null && plan.Edition < 3 && run.Awake
            ? Math.Max(Clock, Rules.Dusk) : Clock;
        public byte HunterHealth { get; private set; } = Rules.HunterHealth;
        public byte HunterStun { get; private set; }
        public byte PaidMask { get; private set; }
        public TrophyHold Hold => hold;
        public int Holder { get; private set; }
        public Grip Grip { get; private set; }
        public int Carrier { get; private set; }
        public int ReachingSeat { get; private set; } = -1;
        public int ReachTicks { get; private set; }
        public bool Found { get; private set; }
        public bool Won => Grip == Grip.Secured;
        public bool Wipe { get; private set; }
        public bool Caught => this[DoorId.Lock].Stop >= Mechanics.LockTravel;
        public bool Latched { get; private set; }
        public bool Scared => fear > 0;
        public bool Feeding { get; private set; }
        public Point? Fruit { get; private set; }
        // The apple rests on the same surface as the drop or pickup.
        // The pressure plates stand one lip above their level foundations.
        bool alternateFruitBed;
        public float FruitBottom
        {
            get
            {
                if (!(Fruit is Point at)) return 0;
                FruitBed(at, null, out float y, out _);
                return FruitSeat(at, y);
            }
        }

        // A cut, a lodged tree or a span can leave two possible levels
        // at one address. Select at release, then follow that surface even
        // when the sailor moves away. The open apron has only one floor.
        bool FruitBed(Point at, float? feet, out float y, out bool alternate)
        {
            alternate = false;
            y = Floor(at);
            var relief = IslandRelief.For(Island);
            if (Harbor.OnShip(at))
            {
                Point local = at - Harbor.Ship;
                // Keep the selected level across saves, as at a bridge.
                // A round apple cannot be left on a sloping companionway.
                if (feet.HasValue && ShipLayout.InHatch(local) && local.Z > ShipLayout.Toe) return false;
                y = ShipLayout.Bearing(local, feet ?? (alternateFruitBed ? ShipLayout.Floor : Harbor.Deck));
                alternate = y == ShipLayout.Floor;
                return true;
            }
            if (Harbor.OnBoat(at, Phase))
                return !Harbor.Davits || Harbor.Passage(Phase).Local(at).Z <= Tender.Toe;
            if (Harbor.OnPier(at) || Island.Port.Bridge.Contains(at)) return true;
            // A fitted room has one walking surface over its foundation.
            // The sill overlaps the boards, and the pallet sits on top of them.
            if (Island is ISettlement town)
            {
                for (int i = 0; i < town.Plots.Count; i++)
                {
                    // The outside edge of a fitted threshold projects 288 mm.
                    var plot = town.Plots[i];
                    if (!plot.Walls.Contains(at, .3f) || !Interior.Shell(Island, plot, out var room)) continue;
                    const float margin = Interior.SupportTolerance;
                    if (room.Loft.Built)
                    {
                        // The sloping stair has no stable resting place.
                        if (room.Loft.OnStair(at)) return false;
                        float level = room.Loft.Bearing(at, feet ?? (alternateFruitBed ? room.Loft.Level : room.Floor));
                        if (level > room.Floor)
                        {
                            y = level;
                            alternate = true;
                            return true;
                        }
                    }
                    if (room.Furnished && room.Bedding.Contains(at, margin))
                    {
                        y = room.MatY;
                        // The rounded pillow has no flat resting place.
                        Point offset = at - room.Pillow;
                        return MathF.Abs(offset.Dot(room.Headward)) >= Interior.PillowLength * .5f + Mechanics.FruitRadius ||
                               MathF.Abs(offset.Dot(room.Headward.Right)) >= Interior.PillowWidth * .5f + Mechanics.FruitRadius;
                    }
                    bool boards = room.Boards.Contains(at, margin);
                    bool sill = room.Threshold.Contains(at, margin);
                    if (!boards && !sill) continue;
                    y = boards ? room.Floor : room.Sill;
                    if (sill) y = MathF.Max(y, room.Sill);
                    return true;
                }
            }
            var tower = relief.Watch;
            if (tower != null && tower.Inside(at))
            {
                // As at a bridge, the stored choice distinguishes the two
                // flat surfaces. A point on a flight has no stable seat.
                alternate = feet.HasValue ? feet.Value >= tower.Deck - .22f : alternateFruitBed;
                y = alternate ? tower.Deck : tower.Floor;
                if (!feet.HasValue) return true;
                if (alternate && !tower.OnLanding(at, Mechanics.FruitRadius)) return false;
                if (!alternate && feet.Value > tower.Floor + .22f) return false;
                return !tower.Screens(at, y + Mechanics.FruitRadius + .001f,
                    at, y + Mechanics.FruitRadius + .001f, Mechanics.FruitRadius);
            }
            if (!relief.Cut(at, out var cave))
            {
                if (!feet.HasValue && !alternateFruitBed) return true;
                // Take the same step up as a walking body. The upper face
                // can be reached from a bank even if the bed is far below.
                float top = y;
                if (relief.OnTimber(at, out float timber)) top = MathF.Max(top, timber);
                for (int i = 0; i < relief.Masonry.Count; i++)
                {
                    var slab = relief.Masonry[i];
                    if (slab.Top > top && slab.Contains(at)) top = slab.Top;
                }
                if (top > y && (feet.HasValue ? feet.Value >= top - .22f : alternateFruitBed))
                {
                    y = top;
                    alternate = true;
                }
                return !feet.HasValue || !relief.Blocked(at, y + .001f, at, y + .001f,
                    Mechanics.FruitRadius, Mechanics.FruitHeight - .001f);
            }

            float bank = y, roof = cave.Roof(at);
            if (cave.Along(at) >= 0 && bank > roof)
            {
                alternate = feet.HasValue ? feet.Value < roof : alternateFruitBed;
                if (!alternate) return true;
            }
            y = cave.FloorAt(at, bank, Mechanics.FruitRadius);
            return cave.Open(at, y, Mechanics.FruitRadius, Mechanics.FruitHeight, bank);
        }

        float FruitSeat(Point at, float floor)
        {
            bool On(Point d, float half) => MathF.Abs(d.X) <= half && MathF.Abs(d.Z) <= half;
            bool raised = On(at - Island.Works.Plate, Mechanics.PlateHalf) ||
                          On(at - Island.Works.Pan, Mechanics.PanHalf);
            return floor + (raised ? Mechanics.PanLip : 0);
        }

        public Air Weather { get; private set; }
        public Sailor this[int seat]
        {
            get
            {
                var person = crew[seat];
                if (person.Active && person.Moving && bodies[seat].Support != Support.None)
                    person.FootPhase = Walking.Pack(stride[seat] / Cycle);
                return person;
            }
        }
        public Shutter this[DoorId door] => doors[(int)door];
        public Body this[BodyId id]
        {
            get
            {
                Body b = bodies[(int)id];
                if ((int)id >= Rules.Crew) return b;
                Sailor p = crew[(int)id];
                return new Body(p.Position, p.Y, p.Yaw, b.Velocity, b.Vertical, b.Support,
                                p.Online && p.Life != Condition.Dead);
            }
        }
        public bool HeldBy(int seat) => (Grip == Grip.Player || Grip == Grip.Stowing) && Carrier == seat;
        public bool Participated(int seat) => crew[seat].Occupied;
        public SeatMotion Seat(int seat) => new SeatMotion(this[seat], this[(BodyId)seat], bleed[seat]);
        public ExpeditionSnapshot Snapshot() => new ExpeditionSnapshot(this);
        public ReadOnlySpan<VoyageEvent> Events => events.AsSpan(0, eventCount);

        // A hunt is one permadeath run. Without it the older voyage rules apply.
        public Expedition(IIsland first, IIsland second, IVoyageContacts contacts, IVoyageLife life,
                          VoyageTuning? tuning = null, byte[] chartDigest = null, bool hunt = false)
            : this(first, second, contacts, life, tuning, chartDigest, null, hunt) { }

        Expedition(IIsland first, IIsland second, IVoyageContacts contacts, IVoyageLife life,
                   VoyageTuning? tuning, byte[] chartDigest, byte[] saved, bool hunt)
        {
            bool restoring = saved != null;
            hunting = restoring ? Hunted(saved) : hunt;
            this.contacts = contacts == null ? throw new ArgumentNullException(nameof(contacts)) : hunting ? new MazeContacts(contacts, this) : contacts;
            this.life = life ?? throw new ArgumentNullException(nameof(life));
            try
            {
                this.first = first ?? throw new ArgumentNullException(nameof(first));
                this.second = second ?? throw new ArgumentNullException(nameof(second));
                if (first.Seed == second.Seed) throw new ArgumentException("Duplicate landfall");
                this.tuning = tuning ?? VoyageTuning.Default;
                if (!(this.tuning.BarrelKg > 0)) throw new ArgumentException("Missing barrel mass");
                chartIdentity = ChartIdentity(first, second, chartDigest);
                if (restoring) ReadCheckpoint(saved);
                else Begin(null);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        void Begin(Crew previous)
        {
            if (previous != null && contacts is IVoyageWorldLifetime world) world.Unbind();
            crew = new Crew(Island.Port.Harbor);
            eventSequence = 0;
            Array.Clear(stride, 0, stride.Length);
            Array.Clear(bleed, 0, bleed.Length);
            Array.Clear(bodies, 0, bodies.Length);
            Array.Clear(doors, 0, doors.Length);
            if (previous != null)
            {
                for (int i = 0; i < Rules.Crew; i++)
                {
                    ref Sailor p = ref crew.Mutable(i);
                    p.Ack = previous[i].Ack;
                    p.Trophies = previous[i].Trophies;
                    // Nothing but knowledge carries over between runs.
                    p.Credit = hunting ? (byte)0 : previous[i].Credit;
                    if (previous[i].Online) crew.Join(i);
                }
            }
            PaidMask = 0; Holder = Carrier = -1; Grip = Grip.Free;
            CancelReach();
            Found = Wipe = Feeding = Latched = pump = false;
            Lid = fear = 0;
            HunterHealth = Rules.HunterHealth;
            HunterStun = 0;
            var w = Island.Works;
            Fruit = w.Fruit;
            alternateFruitBed = false;
            bodies[(int)BodyId.Ballast] = new Body(w.Ballast, w.Lock.Base + Mechanics.PanLip);
            bodies[(int)BodyId.Barrel] = Rest(w.Barrel);
            bodies[(int)BodyId.Grazer] = tuning.GrazerKg > 0 ? Rest(w.Pen) : default;
            bodies[(int)BodyId.Hunter] = Rest(w.Den);
            bodies[(int)BodyId.Tideglass] = new Body(w.Chest, Floor(w.Chest) + Chest.Rest + 0.015f);
            doors[(int)DoorId.Entrance] = new Shutter(Mechanics.EntranceTravel);
            (life as IVoyageFamilies)?.Invite(hunting);
            life.Bind(Island, null);
            earlyEvening = false;
            BeginRun(null);
            Weather = Conditions();
            BindContacts();
        }

        void BindContacts(WildEncounter[] waiting = null)
        {
            BindWalkers(waiting);
            guardians = Guardians.For(Island);
            stall = TradeStand.Fit(Island);
            Prepare(Phase, Lid, default, default, false);
            frame.Woods = plan?.Edition >= 2 ? plan.Woods : null;
            if (frame.Woods != null) (life as IVoyageWoods)?.Plant(frame.Woods);
            contacts.Bind(Island, frame);
        }

        Body Rest(Point q) => new Body(q, Floor(q) + 0.02f);

        float Floor(Point q)
        {
            if (Harbor.OnBoat(q, Phase)) return Harbor.BoatStanding(q, Phase);
            if (Harbor.OnShip(q) || Harbor.OnPier(q)) return Harbor.Deck;
            Block bridge = Island.Port.Bridge;
            return bridge.Contains(q) ? bridge.Top : MathF.Max(Island.Sample(q).Y, Ice(q));
        }

        Air Conditions()
        {
            var weather = life is IVoyageWeather climate ? climate.At(Run, Tick, TownClock)
                                                        : new Air(Island.Climate.DaylightHours);
            if (!(weather.DaylightHours > 0)) throw new InvalidOperationException("Invalid daylight");
            return Skies(weather);
        }

        public void Join(int seat)
        {
            CheckSeat(seat);
            eventCount = 0;
            // Whoever comes back to a run finds it loading. It waits for their first step.
            if (run != null && !crew[seat].Occupied) run.Crew[seat] = new Vital();
            else if (run != null && !crew[seat].Online && crew[seat].Life == Condition.Awake) run.Crew[seat].Mercy = RunRules.Returning;
            crew.Join(seat);
        }

        public void Leave(int seat)
        {
            CheckSeat(seat);
            eventCount = 0; eventTick = Tick;
            crew.Leave(seat);
            Release(seat);
            stride[seat] = 0;
            // Clear pressure immediately, retaining a confirmed place on the launch.
            bodies[seat] = bodies[seat].On(Support.Boat) && Harbor.OnBoat(crew[seat].Position, Phase) &&
                           MathF.Abs(crew[seat].Y - Harbor.BoatStanding(crew[seat].Position, Phase)) < 0.2f
                ? new Body(default, 0, support: Support.Boat, active: false) : default;
            RefreshLoads();
        }

        // Only a session retiring an account forgets a seat. A lost socket calls Leave.
        public void Forget(int seat)
        {
            Leave(seat);
            if (crew[seat].Items != 0) Fruit = Island.Works.Fruit;
            crew.Mutable(seat) = default;
            bleed[seat] = 0;
            stride[seat] = 0;
            bodies[seat] = default;
        }

        void CheckSeat(int seat)
        {
            if (disposed) throw new ObjectDisposedException(nameof(Expedition));
            if ((uint)seat >= Rules.Crew) throw new ArgumentOutOfRangeException(nameof(seat));
        }

        public bool Step(ReadOnlySpan<Command> inputs)
        {
            if (disposed) throw new ObjectDisposedException(nameof(Expedition));
            eventCount = 0;
            int speaking = 0;
            for (int i = 0; i < Rules.Crew; i++)
                if (crew[i].Voice > 0) speaking |= 1 << i;
            int quotes = GuardianQuotes(inputs);
            if (!crew.Observe(inputs)) return false;
            if (Wipe || Won || Deserted)
            {
                for (int i = 0; i < Rules.Crew; i++)
                {
                    if (crew.Intent(i).Action != Verb.New) continue;
                    if (Run == uint.MaxValue) throw new InvalidOperationException("Voyage counter exhausted");
                    ulong command = crew.Intent(i).Sequence;
                    Run++;
                    Begin(crew);
                    eventTick = Tick;
                    Notify(VoyageEventKind.Next, Harbor.Ship, i, command: command);
                    return true;
                }
                if (Wipe) return false;
            }

            eventTick = checked(Tick + 1);
            int oldPhase = Phase, oldLid = Lid, oldClock = Clock;
            bool castOff = false;
            pump = false;
            // All fresh commands and all poses are visible before resolving a contested action.
            RecoverStrikes();
            if (run != null) BreatheRun();
            DecideAnimals(out Body grazer, out Body hunter);
            int receiving = ReachingSeat;
            Span<int> helpers = stackalloc int[Rules.Crew];
            helpers.Fill(-1);
            Span<Interaction> offers = stackalloc Interaction[Rules.Crew];
            int carrying = 0;
            for (int i = 0; i < Rules.Crew; i++)
            {
                offers[i] = crew.Intent(i).Action == Verb.Use ? Offer(i, out _, 0) : default;
                if (offers[i].Action == UseAction.Guardian && (quotes & (1 << i)) == 0 &&
                    guardians[offers[i].Target].CanTrade(crew[i])) offers[i] = default;
                if (HeldBy(i) || Holder == i) carrying |= 1 << i;
            }
            for (int i = 0; i < Rules.Crew; i++)
            {
                if (!crew[i].Active || crew.Intent(i).Sequence == 0) continue;
                if (crew[i].Voice > 0 && (speaking & (1 << i)) == 0)
                    Notify(VoyageEventKind.Voice, crew[i].Position, i, value: crew[i].Voice, y: crew[i].Y + 1.5f);
                Act(i, offers[i], (carrying & (1 << i)) != 0, receiving == i, ref castOff, helpers);
            }
            ListenAtRefuges();

            if (Lid > 0 && Lid < Harbor.Open && ++Lid == Harbor.Open)
                Notify(VoyageEventKind.Opened, Island.Works.Chest);
            Point drift = crew.Sail(castOff, Weather.DaylightHours);
            // The drop happened before sailing. Test support against that same deck.
            if (oldPhase != Phase && Fruit is Point apple && Harbor.OnBoat(apple, oldPhase))
                Fruit = apple + (Harbor.Davits ? Harbor.Passage(oldPhase).DriftTo(Harbor.Passage(Phase), apple) : drift);
            if (oldPhase != Phase && run != null && run.Piles.Count > 0) CarryPiles(oldPhase);
            if (oldPhase != Phase && !crew.Sailing) Notify(VoyageEventKind.Docked, Harbor.Boat(Phase));
            if (oldClock < Rules.Dusk && Clock >= Rules.Dusk) Notify(VoyageEventKind.Dusk, Island.Works.Entrance.Center);
            if (oldClock < Rules.Night && Clock >= Rules.Night) Notify(VoyageEventKind.Night, Island.Works.Entrance.Center);
            const int warning = Rules.Day - (Rules.Night - Rules.Dusk);
            if (oldClock < warning && Clock >= warning) Notify(VoyageEventKind.DawnWarning, Island.Works.Entrance.Center);

            FindWalkers(oldClock);
            Prepare(oldPhase, oldLid, grazer, hunter, true);
            report.Begin();
            contacts.Solve(frame, report);
            CommitMotion();
            if (run != null) StepFoes();
            Survive(helpers);
            AdvanceWalkers(oldClock);
            ResolveCargo();
            AdvanceReach();
            if (life is IVoyageCargoObserver observer)
                observer.ObserveCargo(Lid == Harbor.Open && !Won ? this[BodyId.Tideglass] : default, Grip, Carrier);
            if (Clock >= Rules.Dusk || Clock < oldClock) earlyEvening = false;
            life.Step(Tick, TownClock, crew.Sailors, crew.Commands);
            Weather = Conditions();
            if (run == null) ResidentClaim();
            else PublishHints();
            return true;
        }

        // Use the same pose for all three coordinates. A release can
        // precede motion, while a completed reach follows the contact solve.
        void NotifyBody(VoyageEventKind kind, BodyId id, int seat = -1, int target = -1,
                        ulong? command = null)
        {
            Body b = this[id];
            Notify(kind, b.Position, seat, target, y: b.Y, command: command);
        }

        void Notify(VoyageEventKind kind, Point at, int seat = -1, int target = -1,
                    float value = 0, float? y = null, ulong? command = null)
        {
            events[eventCount++] = new VoyageEvent(kind, Run, eventTick, Island.Seed, checked(++eventSequence),
                command ?? (seat < 0 ? 0 : crew.Intent(seat).Sequence), seat, target, at, y ?? Floor(at), value);
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            try { contacts.Dispose(); }
            finally { life.Dispose(); }
        }
    }
}
