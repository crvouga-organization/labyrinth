using System.Collections.Generic;
using System.Numerics;
using System.Threading;
using Labyrinth.Art;
using Labyrinth.Contracts;

namespace Labyrinth.Rendering
{
    // A sound an animal made just now, for whoever plays it.
    public readonly struct AnimalCry
    {
        public readonly AnimalKind Kind;
        public readonly Vector3 At;
        public readonly float Loud;
        public AnimalCry(AnimalKind kind, Vector3 at, float loud) { Kind = kind; At = at; Loud = loud; }
    }

    // Every small animal of an island together: those the authority moves,
    // those the survey has settled, and those that only live here, in what
    // each player sees. The last follow from the seed, the clock and whoever
    // is near, so all players see nearly the same. None of them can be met,
    // hurt or stood on, and none knows more than what is there to be noticed.
    public sealed class AnimalField
    {
        public readonly AnimalPlaces Places;
        public readonly AnimalNews News = new AnimalNews();
        readonly AnimalHerd herd;
        readonly AnimalWild wild;
        readonly Flock gulls, crows, herons;
        readonly Yard yard;
        readonly Swarms swarms;
        public readonly ApiaryFlight Bees;
        public readonly FlightCalls Flights;
        readonly AnimalCry[] cries = new AnimalCry[24];
        readonly ulong seed;
        ulong tick = ulong.MaxValue;

        public int Cries { get; private set; }
        public AnimalCry Cry(int i) => cries[i];
        // 1 where nothing dares to sing, because a foe is by.
        public float Hush { get; private set; }
        public float Song => (1 - Hush) * (Places.Fate.Snow > .5f ? 0 : Places.Plenty);

        public AnimalField(IIsland island, RunPlan plan, WildlifeRoutes routes, WildSupports supports, IReadOnlyList<Vector3> lamps, CancellationToken token = default)
        {
            seed = Rules.Stream(island.Seed, 0xbea57);
            Places = new AnimalPlaces(island, plan, token);
            if (routes != null) Flights = new FlightCalls(island, News, Places.Quay, routes);
            if (routes != null) wild = new AnimalWild(island, routes, supports, seed);
            float Ground(Point p) => System.MathF.Max(Harbor.Sea, island.Sample(p).Y);
            herd = new AnimalHerd(island.Seed, Ground);
            gulls = new Flock(AnimalKind.Gull, Places.Gulls, Most(14), 4, 15, 9, new Flock.Nerve(5.5f, 14), Rules.Stream(seed, 1), Ground, Places.Quay);
            crows = new Flock(AnimalKind.Crow, Places.Crows, Most(16), 5, 9, 5, new Flock.Nerve(3.2f, 8.5f), Rules.Stream(seed, 2), Ground);
            herons = new Flock(AnimalKind.Heron, Places.Waders, 6, 2, 26, 9, new Flock.Nerve(11, 16), Rules.Stream(seed, 5), Ground);
            yard = new Yard(Places, Rules.Stream(seed, 3));
            swarms = new Swarms(Places, lamps, Rules.Stream(seed, 4));
            var apiary = Apiary.For(island, plan);
            if (apiary != null && apiary.Flights.Count != 0) Bees = new ApiaryFlight(apiary, seed);
        }

        // Where the lamps of an island hang.
        public static List<Vector3> Lamps(IEnumerable<Chunk> chunks)
        {
            var found = new List<Vector3>();
            foreach (var chunk in chunks) if (chunk.Group == 0) foreach (var lamp in Lantern.In(chunk.Vertices)) found.Add(lamp.Center);
            return found;
        }

        int Most(int usual) => System.Math.Max(3, (int)(usual * (.35f + .65f * Places.Plenty)));

        // Fill in News first: the time, the weather, the eye and whoever is about.
        public void Step()
        {
            Bees?.Observe(News);
            Flights?.Clear();
            Cries = 0;
            if (News.Tick == tick) return;
            tick = News.Tick;
            gulls.Step(News); crows.Step(News); herons.Step(News); yard.Step(News); swarms.Step(News);
            Hush = News.Hush(News.Eye);
            for (int i = 0; i < gulls.Called; i++) Say(AnimalKind.Gull, gulls.Calls[i], .8f);
            for (int i = 0; i < crows.Called; i++) Say(AnimalKind.Crow, crows.Calls[i], 1);
            if (yard.Barks) Say(AnimalKind.Dog, yard.Muzzle, 1.1f);
            if (yard.Clucks) Say(AnimalKind.Hen, yard.Clucker, .4f);
            Idle();
        }

        // Now and then one of them says something for no reason at all, but
        // not within hearing of what would come for it.
        void Idle()
        {
            for (int kind = 0; kind < 2; kind++)
            {
                var flock = kind == 0 ? gulls : crows;
                if (kind == 1 && News.Night > .5f || News.Rain > .6f) continue;
                for (int i = 0; i < flock.Count; i++)
                {
                    if (flock.Visitor == i) continue;
                    ulong own = Rules.Stream(seed, (ulong)(kind * 100 + i + 50));
                    ulong every = (ulong)(Rules.Hz * (11 + 17 * Rules.Unit(own, 1)));
                    if (News.Tick % every != (ulong)(Rules.Unit(own, 2) * every)) continue;
                    var at = flock.At(i, News, out float air);
                    if (kind == 0 && air < .5f && i % 3 != 0 || News.Hush(at) > .3f) continue;
                    Say(flock.Kind, at, .45f);
                }
            }
        }

        void Say(AnimalKind kind, Vector3 at, float loud)
        {
            if (Cries < cries.Length) cries[Cries++] = new AnimalCry(kind, at, loud);
        }

        public void Show(IReadOnlyList<ActorPose> before, IReadOnlyList<ActorPose> after, in WildPassage passage, AnimalSheet sheet)
        {
            if (after != null) herd.Show(before, after, News.Alpha, (float)(News.Seconds % 3600), sheet);
            wild?.Show(News, passage, sheet, Flights);
            gulls.Show(News, sheet); crows.Show(News, sheet); herons.Show(News, sheet); yard.Show(News, sheet); swarms.Show(News, sheet);
        }

        // For a picture that has no time before it.
        public void Settle() => swarms.Settle(News.Eye);

        internal Flock Gulls => gulls;
        internal Flock Crows => crows;
        internal Flock Herons => herons;
        internal Yard Yard => yard;
        internal Swarms Swarms => swarms;
        internal int Wild => wild?.Count ?? 0;
    }
}
