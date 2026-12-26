using System;
using Labyrinth.Contracts;

namespace Labyrinth.Life
{
    // One per occupied island and authoritative clock. All observation spans
    // borrow buffers until the next Step. No camera, wall clock or engine time.
    public sealed partial class Village
    {
        const int Hz = Rules.Hz;
        const float Dt = Rules.Seconds;
        const int Ewes = 3, Martins = 7, Census = 64;
        readonly IIsland island;
        readonly ISettlement settlement;
        readonly Ground ground;
        readonly PedestrianSearch search;
        readonly float relief;
        readonly Resident[] people, before;
        readonly Mind[] minds;
        readonly Sheep[] sheep, priorSheep;
        readonly Ewe[] flock;
        readonly Bird[] birds = new Bird[Martins], priorBirds = new Bird[Martins];
        readonly Habit[] habits = new Habit[Martins];
        readonly Sailor[] visitors = new Sailor[Rules.Crew];
        readonly bool[] calls = new bool[Rules.Crew];
        readonly Neighbour[] neighbours;
        readonly LifeEvent[] events;
        int eventCount;

        public ulong Tick { get; private set; }
        public int Clock { get; private set; }
        public Conditions Weather { get; private set; }
        public int Farmer { get; }
        public int Attendant { get; }
        public int Claimant { get; private set; } = -1;
        public ReadOnlySpan<Resident> Residents => people;
        public ReadOnlySpan<Sheep> Sheep => sheep;
        public ReadOnlySpan<Bird> Birds => birds.AsSpan(0, martinCount);
        public ReadOnlySpan<LifeEvent> Events => events.AsSpan(0, eventCount);

        partial void PublishPopulation();

        // With families everybody the chart counts lives here, not only the
        // householder whose work it records.
        // Told once, before the first step or after a reload. Runs begun before
        // there were woods never are, and keep their old ways round the stems.
        public void Plant(Woods woods) => ground.Plant(woods ?? throw new ArgumentNullException(nameof(woods)));

        public Village(IIsland island, bool families = false)
        {
            this.island = island ?? throw new ArgumentNullException(nameof(island));
            settlement = island as ISettlement;
            int plots = island.Port.Abandoned ? 0 : island.Plots.Count;
            Farmer = plots > 0 && island.Farm.Outward.Squared > 0 ? island.Farm.Farmer : -1;
            int count = plots == 0 ? 0 : settlement?.Homes.Count ?? Math.Min(plots, Math.Max(Skills.Length, Farmer + 1));
            if (Farmer >= count || count > plots) throw new ArgumentException("Missing household address");
            if (count > Census) throw new ArgumentException("Village census exceeds the checkpoint budget");
            ground = new Ground(island, Farmer >= 0);
            search = new PedestrianSearch(ground, island);
            households = count;
            var kin = families && settlement != null && count > 0 ? Kin(settlement, Census - count) : null;
            count += kin?.Count ?? 0;
            relief = MathF.Abs(ground.Height(island.Port.Exit) - ground.Height(island.Port.Landing));
            Weather = new Conditions(island.Seed, island.Climate, relief, 0);
            people = new Resident[count];
            before = new Resident[count];
            minds = new Mind[count];
            sheep = new Sheep[Farmer < 0 ? 0 : Ewes];
            priorSheep = new Sheep[sheep.Length];
            flock = new Ewe[sheep.Length];
            neighbours = new Neighbour[count + Ewes + Rules.Crew];
            approaches = new (int, Point, float)[count];
            events = new LifeEvent[count * 6 + 64];
            Stock = island.Port.Stock;
            if (settlement != null)
            {
                WheelPhase = settlement.Drive.Start;
                WheelRadiansPerSecond = settlement.Drive.RadiansPerSecond;
            }
            Crop = Farmer >= 0 ? Rules.Day : 0;
            Attendant = Settle();
            hall = Taproom.Open(settlement);
            if (Attendant >= 0 && settlement != null)
                counter = new CounterWalk(settlement, people[Attendant].Home);
            if (kin != null) { Settle(kin); FindHaunts(kin); }
            for (int i = 0; i < households; i++) minds[i].Bench = SurveyBench(people[i]);
            if (Farmer >= 0) GrazeSites();
            Perch();
        }

        // Pass the same ordered observation used for other authority systems.
        // The owner skips this call on a paused or empty tick and supplies only
        // admitted commands. Use the overload below to offer a cargo sighting.
        public void Step(ulong tick, int clock, ReadOnlySpan<Sailor> crew, ReadOnlySpan<Command> intents = default)
            => Step(tick, clock, crew, intents, default);

        public void Step(ulong tick, int clock, ReadOnlySpan<Sailor> crew, ReadOnlySpan<Command> intents,
                         CargoObservation cargo)
        {
            if (tick == 0 || (Tick != 0 && tick != Tick + 1)) throw new ArgumentOutOfRangeException(nameof(tick));
            if ((uint)clock >= Rules.Day) throw new ArgumentOutOfRangeException(nameof(clock));
            if (crew.Length > Rules.Crew || intents.Length > Rules.Crew) throw new ArgumentException("Too many seats");
            for (int i = 0; i < visitors.Length; i++)
            {
                Sailor s = i < crew.Length ? crew[i] : default;
                if (s.Online && (!s.Position.Finite || !Rules.Finite(s.Y) || !Rules.Finite(s.Yaw)))
                    throw new ArgumentException("Invalid crew observation");
                visitors[i] = s;
                calls[i] = s.Active && i < intents.Length && intents[i].Action == Verb.Call;
            }
            bool dawn = clock < Clock;
            Clock = clock;
            Tick = tick;
            Weather = new Conditions(island.Seed, island.Climate, relief, tick);
            glass = cargo;
            eventCount = 0;
            Claimant = -1;
            Array.Copy(people, before, people.Length);
            Array.Copy(sheep, priorSheep, sheep.Length);
            TurnWheel();
            bool cutting = false;
            for (int i = 0; i < people.Length; i++)
                if (i < households) Advance(ref people[i], minds[i], cargo, dawn, ref cutting);
                else Abide(ref people[i], minds[i], dawn);
            Array.Clear(approaches, 0, approaches.Length);
            if (Farmer >= 0)
            {
                Grow(cutting);
                Husbandry();
            }
            Forage();
            PublishPopulation();
        }

        void Cue(Source source, int id, LifeCue cue, in Motion body, float strength = 1,
                 int amount = 0, Goods goods = Goods.None)
        {
            events[eventCount++] = new LifeEvent(Tick, source, id, cue, body.Position, body.Y, strength,
                                                  body.Wetness, body.Surface, amount, goods);
        }

        void Sound(Source source, int id, LifeCue cue, Point p, float y, float strength, int amount = 0)
        {
            Surface s = island.Sample(p);
            ground.Support(p, s, out var surface);
            events[eventCount++] = new LifeEvent(Tick, source, id, cue, p, y, strength,
                                                Weather.Wetness(s, surface), surface, amount, Goods.None);
        }
    }
}
