using System;
using System.Collections.Generic;
using System.Numerics;
using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.Rendering
{
    // Somebody on foot: goes to where it wants to be, turning and gathering
    // pace as its legs allow. Moved once an observation, drawn in between.
    internal struct Wayfarer
    {
        public Point At, Was;
        public float Yaw, YawWas, Stride, StrideWas, Pace;
        public bool Set;

        public void Put(Point at, float yaw) { At = Was = at; Yaw = YawWas = yaw; Stride = StrideWas = 0; Pace = 0; Set = true; }

        // Returns how far there is still to go. A crab goes sideways.
        public float Go(Point to, float pace, float gather, float turn, float step, bool sideways = false)
        {
            const float dt = 1f / Rules.Hz;
            Was = At; YawWas = Yaw; StrideWas = Stride;
            var way = to - At;
            float gap = way.Length, slow = Min(pace, gap * 3.2f);
            if (gap < .02f) { Pace = 0; return gap; }
            float want = way.Yaw;
            if (sideways)
            {
                float left = want + PI / 2, right = want - PI / 2;
                want = Cos(left - Yaw) > Cos(right - Yaw) ? left : right;
            }
            float off = want - Yaw; off = Atan2(Sin(off), Cos(off));
            Yaw += Rules.Clamp(off, -turn * dt, turn * dt);
            // It turns on the spot before it sets off the other way.
            float aligned = Rules.Clamp(1.3f - Abs(off) * 1.1f, 0, 1);
            Pace += Rules.Clamp(slow * aligned - Pace, -gather * 2 * dt, gather * dt);
            float moved = Min(gap, Max(0, Pace) * dt);
            At += way * (moved / gap);
            Stride += moved / step;
            return gap - moved;
        }

        public void Stay() { Was = At; YawWas = Yaw; StrideWas = Stride; Pace = 0; }

        // Turns on the spot.
        public void Face(float yaw, float turn)
        {
            Stay();
            float off = yaw - Yaw; off = Atan2(Sin(off), Cos(off));
            Yaw += Rules.Clamp(off, -turn / Rules.Hz, turn / Rules.Hz);
        }

        public Point Between(float alpha) => Was + (At - Was) * alpha;
        public float YawBetween(float alpha) { float d = Yaw - YawWas; return YawWas + Atan2(Sin(d), Cos(d)) * alpha; }
        public float StrideBetween(float alpha) => StrideWas + (Stride - StrideWas) * alpha;
    }

    // Hens about a door, behind which they sleep, the town's dog, crabs on the wet sand and frogs by
    // what a flood has left. Where each
    // means to be follows from the clock, so that after any alarm every guest
    // sees them come back to the same spot.
    internal sealed class Yard
    {
        struct Hen { public Wayfarer Walk; public float Own, Feed, Heed, Haste, Rest; public uint Tint; public float[] Forage; public int Flees; public ulong Until; }
        struct Crab { public Wayfarer Walk; public float Own, Heed, Feed; public ulong Until; public bool Down; }

        readonly AnimalPlaces places;
        readonly IIsland island;
        readonly Func<Point, float> ground;
        readonly ulong seed;
        readonly Hen[] hens;
        readonly Crab[] crabs;
        Wayfarer dog;
        float sit, lie, heed, bark, barking, haste, go;
        ulong tick = ulong.MaxValue;
        int along;

        public bool Dog => places.Stops.Count > 1;
        public bool Barks { get; private set; }     // this very moment
        public int BarksAt { get; private set; } = -1;
        public bool Clucks { get; private set; }
        public Vector3 Clucker { get; private set; }
        public Vector3 Muzzle => new Vector3(dog.At.X, island.Sample(dog.At).Y + .6f, dog.At.Z);
        // What the dog will not have in its town, and from how far it knows.
        public const float Watch = 46;

        public Yard(AnimalPlaces places, ulong seed)
        {
            this.places = places; this.seed = seed; island = places.Island; ground = q => island.Sample(q).Y;
            hens = new Hen[places.Yards.Count];
            for (int i = 0; i < hens.Length; i++)
            {
                ulong own = Rules.Stream(seed, (ulong)(i + 40));
                if (island is ILayeredIsland { Atlas: { RegionalFlora: true } atlas })
                {
                    var spots = places.Yards[i];
                    var weights = hens[i].Forage = new float[spots.Length];
                    float total = 0;
                    for (int k = 0; k < spots.Length; ++k)
                    {
                        int cell = SurveyGrid.Index(island.Frame.ToGeographic(spots[k]));
                        float weight = 1; // grain scattered by the household
                        if (cell >= 0)
                        {
                            var town = atlas.Town[cell];
                            float wild = (atlas.Regrowth[cell].Seeds + atlas.Wildlife.Map[cell].Insects) / 255f;
                            weight += town.Cultivation / 255f + wild * (1 - town.Clearing / 255f);
                        }
                        total += weight;
                        weights[k] = total;
                    }
                }
                float shade = Rules.Unit(own, 2);
                hens[i].Own = Rules.Unit(own, 1);
                hens[i].Tint = shade < .5f ? 0x808080u : shade < .72f ? 0xf0f8ffu : shade < .88f ? 0x4a4038u : 0xa09070u;
            }
            crabs = new Crab[places.Burrows.Count + places.Banks.Count];    // the frogs live the same way
            for (int i = 0; i < crabs.Length; i++) crabs[i].Own = Rules.Unit(Rules.Stream(seed, (ulong)(i + 900)), 1);
        }

        float Draw(int who, long turn, ulong tag) => Rules.Unit(Rules.Stream(seed, (ulong)(who * 16) + tag), (ulong)turn);

        public void Step(AnimalNews news)
        {
            Barks = Clucks = false;
            if (news.Tick == tick) return;
            tick = news.Tick;
            for (int i = 0; i < hens.Length; i++) Peck(ref hens[i], i, news);
            for (int i = 0; i < crabs.Length; i++) Scuttle(ref crabs[i], i, news);
            if (Dog) Trot(news);
        }

        void Peck(ref Hen h, int i, AnimalNews news)
        {
            var spots = places.Yards[i];
            double block = 5.5 + 4 * h.Own;
            long turn = (long)Math.Floor(news.Seconds / block + h.Own);
            // The bird rests where she walked. A passing camera cannot
            // put her inside a closed house or hold her there until noon.
            bool late = news.Night > .3f + .3f * h.Own;
            var home = places.Nests[i];
            if (!late)
            {
                float pick = Draw(i, turn, 1);
                int place = (int)(pick * spots.Length);
                if (h.Forage != null)
                {
                    pick *= h.Forage[spots.Length - 1];
                    place = 0;
                    while (place + 1 < spots.Length && pick >= h.Forage[place]) ++place;
                }
                home = spots[place];
            }
            if (!h.Walk.Set) { h.Walk.Put(home, h.Own * 2 * PI); h.Rest = late ? 1 : 0; }
            float ground = island.Sample(h.Walk.At).Y, alarm = news.Alarm(new Vector3(h.Walk.At.X, ground + .3f, h.Walk.At.Z), 2.1f, 9, out int whom);
            if (alarm > 1 && whom >= 0)
            {
                if (news.Tick >= h.Until && !Clucks) { Clucks = true; Clucker = new Vector3(h.Walk.At.X, ground + .3f, h.Walk.At.Z); }
                // Away from whoever it is, to the farthest place she knows.
                float best = -1;
                for (int k = 0; k < spots.Length; k++)
                {
                    var way = (spots[k] - h.Walk.At).Unit;
                    float clear = spots[k].Distance(news.At[whom]) - 2 * Max(0, way.Dot((news.At[whom] - h.Walk.At).Unit));
                    if (clear > best) { best = clear; h.Flees = k; }
                }
                h.Until = news.Tick + Rules.Hz * 2;
            }
            bool flees = news.Tick < h.Until;
            h.Haste += ((flees ? 1 : 0) - h.Haste) * .3f;
            float gap = h.Walk.Go(flees ? spots[h.Flees] : home, flees ? 2.2f : .34f, flees ? 9 : 1.4f, flees ? 11 : 4, AnimalMotion.Stride(AnimalKind.Hen, h.Haste));
            h.Heed += ((alarm > .7f ? 1 : 0) - h.Heed) * .2f;
            h.Rest += ((late && gap < .05f && !flees ? 1 : 0) - h.Rest) * .06f;
            bool busy = gap < .05f && !flees && alarm < .7f && !late && Sin((float)(news.Seconds % 1000) * (2.2f + h.Own) + 9 * h.Own) > -.25f;
            h.Feed += ((busy ? 1 : 0) - h.Feed) * .45f;
        }

        void Scuttle(ref Crab c, int i, AnimalNews news)
        {
            bool frog = Frog(i);
            var (sand, water) = frog ? places.Banks[i - places.Burrows.Count] : places.Burrows[i];
            double block = 11 + 9 * c.Own;
            long turn = (long)Math.Floor(news.Seconds / block + c.Own);
            // About its hole, never far from the straight way down.
            var home = sand + (water - sand).Unit * ((frog ? .3f : 1.1f) * Draw(i, turn, 5));
            if (!c.Walk.Set) c.Walk.Put(home, c.Own * 2 * PI);
            float y = island.Sample(c.Walk.At).Y, alarm = news.Alarm(new Vector3(c.Walk.At.X, y + .3f, c.Walk.At.Z), frog ? 2.4f : 4.6f, frog ? 6 : 9, out _);
            if (alarm > 1) c.Until = news.Tick + (ulong)(Rules.Hz * (9 + 16 * c.Own));
            bool flees = news.Tick < c.Until;
            c.Heed += ((alarm > .75f && alarm <= 1 ? 1 : 0) - c.Heed) * .25f;
            float gap = c.Walk.Go(flees ? water : home, flees ? 1.7f : .16f, flees ? 12 : 2, flees ? 14 : 5, AnimalMotion.Stride(frog ? AnimalKind.Frog : AnimalKind.Crab), !frog);
            c.Feed += ((gap < .03f && !flees ? 1 : 0) - c.Feed) * .1f;
            c.Down = frog ? c.Walk.At.Distance(water) < .12f : y < Harbor.Sea - .34f;
        }

        // Along the road between the places it likes, and at night at the end
        // of it that lies towards the maze.
        void Trot(AnimalNews news)
        {
            var beat = places.Beat;
            const double block = 34;
            long turn = (long)Math.Floor(news.Seconds / block);
            bool night = news.Night > .5f;
            // The last of its stops is where the road goes up to the maze.
            int goal = places.Stops[night ? places.Stops.Count - 1 : (int)(Draw(3000, turn, 1) * (places.Stops.Count - .01f))];
            if (!dog.Set) { along = goal; dog.Put(beat[goal], (beat[Math.Min(goal + 1, beat.Count - 1)] - beat[Math.Max(0, goal - 1)]).Yaw); }

            // Only what has come out of the maze and is alive and near enough.
            int foe = -1, friend = -1;
            float near = Watch, close = 5.5f;
            for (int i = 0; i < news.Count; i++)
            {
                float gap = news.At[i].Distance(dog.At);
                if (news.Who[i] == Presence.Foe) { if (news.Abroad[i] && gap < near) { near = gap; foe = i; } }
                else if (news.Who[i] == Presence.Crew && gap < close) { close = gap; friend = i; }
            }
            BarksAt = foe;
            go += ((dog.Pace > .1f ? 1 : 0) - go) * .25f;
            heed += ((foe >= 0 ? 1 : 0) - heed) * .2f;
            if (foe >= 0)
            {
                sit += -sit * .3f; lie += -lie * .3f; haste += -haste * .2f;
                // Stands and gives tongue: two or three together, and a breath.
                dog.Face((news.At[foe] - dog.At).Yaw, 6);
                float phrase = (float)((news.Seconds * 1.0) % 2.6);
                int before = (int)(barking * 3.4f), now = phrase < .9f ? (int)(phrase * 3.4f) : -1;
                if (now >= 0 && (now != before || barking > phrase)) Barks = true;
                barking = phrase;
                float open = phrase < .9f ? Max(0, Sin((phrase * 3.4f % 1) * PI)) : 0;
                bark += (open - bark) * .7f;
                return;
            }
            bark += -bark * .4f;
            bool stay = friend >= 0 && close < 3.2f;
            if (along != goal && !stay)
            {
                if (sit > .1f || lie > .1f) { sit += -sit * .22f; lie += -lie * .16f; dog.Stay(); return; }
                haste += ((Math.Abs(goal - along) > 6 ? .45f : 0) - haste) * .06f;
                int next = along + Math.Sign(goal - along);
                float left = dog.Go(beat[next], 1.05f + 2.2f * haste, 2.4f, 6, AnimalMotion.Stride(AnimalKind.Dog, haste));
                // It cuts the corners without stopping at any.
                if (left < (next == goal ? .06f : .55f)) along = next;
                return;
            }
            haste += -haste * .2f;
            if (friend >= 0) dog.Face((news.At[friend] - dog.At).Yaw, 3.4f); else dog.Stay();
            bool rests = friend < 0 && (night || Draw(3000, turn, 2) > .45f);
            sit += ((rests || dog.Pace > .1f ? 0 : 1) - sit) * .06f;
            lie += ((rests ? 1 : 0) - lie) * .05f;
        }

        public void Show(AnimalNews news, AnimalSheet sheet)
        {
            float a = news.Alpha, s = (float)(news.Seconds % 3600);
            for (int i = 0; i < hens.Length; i++)
            {
                ref readonly var h = ref hens[i];
                var p = h.Walk.Between(a);
                sheet.Put(new AnimalSight
                {
                    Kind = AnimalKind.Hen, At = new Vector3(p.X, island.Sample(p).Y, p.Z), Yaw = h.Walk.YawBetween(a), Size = .92f + .16f * h.Own, Tint = h.Tint, Own = h.Own,
                    Mood = new Mood { Seconds = s, Own = h.Own, Stride = h.Walk.StrideBetween(a), Go = Rules.Clamp(h.Walk.Pace * 6, 0, 1), Haste = h.Haste, Feed = h.Feed, Heed = h.Heed, Look = .8f * AnimalMotion.Glance(s, h.Own, .9f), Rest = h.Rest }
                });
            }
            for (int i = 0; i < crabs.Length; i++)
            {
                ref readonly var c = ref crabs[i];
                if (c.Down) continue;
                var p = c.Walk.Between(a);
                if (Frog(i))
                {
                    var leap = new Mood { Seconds = s, Own = c.Own };
                    float up = AnimalWild.Hop(ref leap, c.Walk.StrideBetween(a), Rules.Clamp(c.Walk.Pace * 9, 0, 1), s);
                    sheet.Put(new AnimalSight { Kind = AnimalKind.Frog, At = new Vector3(p.X, island.Sample(p).Y + up, p.Z), Yaw = c.Walk.YawBetween(a), Size = .9f + .3f * c.Own, Tint = 0x808080, Own = c.Own, Mood = leap });
                    continue;
                }
                sheet.Put(new AnimalSight
                {
                    Kind = AnimalKind.Crab, At = new Vector3(p.X, island.Sample(p).Y, p.Z), Yaw = c.Walk.YawBetween(a), Size = .8f + .5f * c.Own, Tint = 0x808080, Own = c.Own,
                    Mood = new Mood { Seconds = s, Own = c.Own, Stride = c.Walk.StrideBetween(a), Go = Rules.Clamp(c.Walk.Pace * 9, 0, 1), Heed = c.Heed, Feed = c.Feed }
                });
            }
            if (!Dog || !dog.Set) return;
            {
                var p = dog.Between(a);
                float yaw = dog.YawBetween(a);
                var ahead = Point.Forward(yaw) * .25f;
                float slope = (island.Sample(p + ahead).Y - island.Sample(p - ahead).Y) * 2;
                var sight = new AnimalSight
                {
                    Kind = AnimalKind.Dog, At = new Vector3(p.X, island.Sample(p).Y, p.Z), Yaw = yaw, Size = 1.05f, Tint = 0x808080, Own = .31f,
                    Mood = new Mood { Seconds = s, Own = .31f, Stride = dog.StrideBetween(a), Go = go, Haste = haste, Slope = slope, Rest = lie, Sit = sit * (1 - lie), Heed = heed, Call = bark, Look = heed > .3f ? 0 : .7f * AnimalMotion.Glance(s, .31f, 2.4f) }
                };
                sight.At.Y = AnimalHerd.Settle(ground, p, yaw, sight.Size, Max(lie, sit), sight.At.Y, ref sight.Mood);
                sheet.Put(sight);
            }
        }

        bool Frog(int i) => i >= places.Burrows.Count;

        internal int Hens => hens.Length;
        internal int Crabs => places.Burrows.Count;
        internal int Frogs => places.Banks.Count;
        internal Point HenAt(int i) => hens[i].Walk.At;
        internal float HenRest(int i) => hens[i].Rest;
        internal (Point At, bool Down) CrabAt(int i) => (crabs[i].Walk.At, crabs[i].Down);
        internal (Point At, bool Down) FrogAt(int i) => CrabAt(places.Burrows.Count + i);
        internal Point DogAt => dog.At;
    }
}
