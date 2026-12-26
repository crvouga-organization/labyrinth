using System;
using Labyrinth.Contracts;

namespace Labyrinth.Simulation
{
    // Session mounts the village for this chart. Stock and all changes to residents belong
    // to that village. Bind receives null for a new landfall, exact Save bytes on restore.
    public interface IVoyageLife : IDisposable
    {
        void Bind(IIsland island, byte[] saved);
        byte[] Save();
        byte Stock { get; }
        bool CanBuy(Sailor buyer);
        bool TryBuy(int seat, ref Sailor buyer);
        void Step(ulong tick, int clock, ReadOnlySpan<Sailor> crew, ReadOnlySpan<Command> intents);
    }

    // Optional capabilities of the same adapter. Any stateful weather and resident
    // decisions must be included in its Save. Perception never grants a grip by itself.
    public interface IVoyageResidents
    {
        bool TryCarrier(int id, out Body resident);
        bool TryClaim(in ExpeditionSnapshot observation, out int id);
    }

    public interface IVoyageCargoObserver
    {
        // A closed coffer or secured mount supplies an inactive body. Y denotes
        // the bottom, with the visible centre one Harbor.CargoHalfHeight higher.
        void ObserveCargo(Body cargo, Grip grip, int carrier);
    }

    // Told before each new island is bound. A saved village knows by itself
    // whether whole families live there, so runs begun earlier keep theirs.
    public interface IVoyageFamilies
    {
        void Invite(bool families);
    }

    // Told after each island is bound, when its run has woods: these are the
    // boles that everybody on it walks round.
    public interface IVoyageWoods
    {
        void Plant(Woods woods);
    }

    // A local seller returns true. Only an actionable offer has status None.
    public interface IVoyageCounter
    {
        bool AtCounter(Sailor buyer, out OfferStatus status);
    }

    public interface IVoyageWeather
    {
        Air At(uint run, ulong tick, int clock);
    }

    // The hour already recorded in the village's own checkpoint.
    public interface IVoyageCalendar
    {
        int Clock { get; }
    }

    public readonly struct Air
    {
        public readonly float DaylightHours, Rain, Wind;
        public Air(float daylightHours, float rain = 0, float wind = 0)
        {
            if (!(daylightHours > 0 && daylightHours <= 24 && rain >= 0 && rain <= 1 &&
                  wind >= 0 && wind <= 1)) throw new ArgumentOutOfRangeException(nameof(daylightHours));
            DaylightHours = daylightHours; Rain = rain; Wind = wind;
        }
    }

    public readonly struct VoyageTuning
    {
        public static readonly VoyageTuning Default = new VoyageTuning(44, 58);
        public readonly float GrazerKg, BarrelKg;

        public VoyageTuning(float grazerKg, float barrelKg)
        {
            if (!(grazerKg >= 0 && grazerKg <= 500 && barrelKg > 0 && barrelKg <= 500))
                throw new ArgumentOutOfRangeException(nameof(grazerKg));
            GrazerKg = grazerKg; BarrelKg = barrelKg;
        }
    }

    public enum UseAction : byte
    {
        None, Ashore, Home, Recall, Buy, Rescue, TakeFruit, TakeBarrel, ReleaseBarrel,
        Lever, Unseal, Lift, Reclaim, Pass, Stow, BuySpear, BuyWraps, Talk, Report, Strike, Guardian, Run
    }

    public enum OfferStatus : byte { None, Opening, SoldOut, Packed, TooDear, Lowering, Equipped, NeedCredit, Working }

    public readonly struct Interaction
    {
        public readonly UseAction Action;
        public readonly int Target;
        internal Interaction(UseAction action, int target = -1) { Action = action; Target = target; }
    }

    public enum VoyageEventKind : byte
    {
        CastOff, Docked, Bought, Call, FruitTaken, FruitDropped, BarrelHeld, BarrelReleased, WeightReset,
        PanChanged, PlateChanged, Caught, Pawl, Pump, Moving, Stopped, Unsealed, Opened,
        Lifted, Dropped, Passed, Claimed, Stowing, Recovered, Banked, Paid, Next,
        Dusk, Night, DawnWarning, Dawn, Asleep, Down, Rescued, Dead, Wipe, Feeding, Startled,
        Foot, Splash, Impact, Voice, Thrust,
        // Runs only
        Hit, Struck, Felled, Growl, Tell, Burst, Chimed, Gained, Used, Broke, Spiked, Clicked, Woke
    }

    public readonly struct VoyageEvent
    {
        public readonly VoyageEventKind Kind;
        public readonly uint Run;
        public readonly ulong Tick, Seed, Sequence, CommandSequence;
        public readonly int Seat, Target;
        public readonly Point At;
        public readonly float Y, Value;

        internal VoyageEvent(VoyageEventKind kind, uint run, ulong tick, ulong seed, ulong sequence,
                             ulong command, int seat, int target, Point at, float y, float value)
        {
            Kind = kind; Run = run; Tick = tick; Seed = seed; Sequence = sequence;
            CommandSequence = command; Seat = seat; Target = target; At = at; Y = y; Value = value;
        }
    }

    // The four older mounts and the current cradle. Preserve full IDs, including zero.
    public struct TrophyHold
    {
        ulong a, b, c, d, e;
        public uint Count { get; private set; }
        public int Visible => (int)Math.Min(Count, 5u);
        public ulong this[int index]
        {
            get
            {
                if ((uint)index >= Visible) throw new ArgumentOutOfRangeException(nameof(index));
                return (5 - Visible + index) switch { 0 => a, 1 => b, 2 => c, 3 => d, _ => e };
            }
        }

        internal void Bank(ulong seed)
        {
            a = b; b = c; c = d; d = e; e = seed;
            if (Count != uint.MaxValue) Count++;
        }

        internal void RestoreCount(uint count) => Count = count;
    }

    public readonly struct SeatMotion
    {
        public readonly Sailor Sailor;
        public readonly Body Body;
        public readonly int BleedTicks;
        internal SeatMotion(Sailor sailor, Body body, int bleedTicks)
        {
            Sailor = sailor; Body = body; BleedTicks = bleedTicks;
        }
    }

    // Value copy, independent of the following tick. No Entity, mutable collection or scene reference.
    public readonly struct ExpeditionSnapshot
    {
        public readonly ulong Seed, Tick;
        public readonly uint Run;
        public readonly int Clock, Phase, Lid, Holder, Carrier;
        public readonly int ReachingSeat, ReachTicks;
        public readonly byte Stock, PaidMask, HunterHealth, HunterStun;
        public readonly bool Found, Wipe, Caught, Latched, Feeding, Scared;
        public readonly Grip Grip;
        public readonly TrophyHold Hold;
        public readonly Body Cargo, Barrel, Ballast, Grazer, Hunter;
        public readonly Point? Fruit;
        public readonly Shutter Entrance, Lock, Shortcut, Sluice;
        public readonly Air Weather;
        readonly SeatMotion a, b, c, d;

        public bool Won => Grip == Grip.Secured;
        public bool Sailing { get; }
        public bool HeldBy(int seat) => (Grip == Grip.Player || Grip == Grip.Stowing) && Carrier == seat;
        public SeatMotion Seat(int seat) => seat switch
        {
            0 => a, 1 => b, 2 => c, 3 => d, _ => throw new ArgumentOutOfRangeException(nameof(seat))
        };
        public Sailor this[int seat] => Seat(seat).Sailor;

        internal ExpeditionSnapshot(Expedition game)
        {
            Seed = game.Island.Seed; Run = game.Run; Tick = game.Tick; Clock = game.Clock;
            Phase = game.Phase; Lid = game.Lid; Holder = game.Holder; Carrier = game.Carrier;
            Sailing = Phase != 0 && Phase != game.Harbor.Crossing;
            ReachingSeat = game.ReachingSeat; ReachTicks = game.ReachTicks;
            HunterHealth = game.HunterHealth; HunterStun = game.HunterStun;
            Stock = game.Stock; PaidMask = game.PaidMask; Grip = game.Grip; Hold = game.Hold;
            Found = game.Found; Wipe = game.Wipe; Caught = game.Caught; Latched = game.Latched;
            Scared = game.Scared; Feeding = game.Feeding; Weather = game.Weather; Fruit = game.Fruit;
            Cargo = game[BodyId.Tideglass]; Barrel = game[BodyId.Barrel]; Ballast = game[BodyId.Ballast];
            Grazer = game[BodyId.Grazer]; Hunter = game[BodyId.Hunter];
            Entrance = game[DoorId.Entrance]; Lock = game[DoorId.Lock];
            Shortcut = game[DoorId.Shortcut]; Sluice = game[DoorId.Sluice];
            a = game.Seat(0); b = game.Seat(1); c = game.Seat(2); d = game.Seat(3);
        }
    }
}
