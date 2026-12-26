using System;
using System.Collections.Generic;
using System.Numerics;
using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.Rendering
{
    // Birds that live between a few perches of their own and the wind over
    // them. Where each would be if nobody troubled it follows from the clock
    // alone, so a late guest finds it in the same place. Somebody too close
    // puts it up early. Once that is over it comes down to where it would be.
    // By night all but the herons sleep on one perch, so a bird in the air then
    // has been put up by something.
    internal sealed partial class Flock
    {
        // What it takes to alarm them, metres.
        public readonly struct Nerve
        {
            public readonly float People, Foe;
            public Nerve(float people, float foe) { People = people; Foe = foe; }
        }

        struct Bird
        {
            public int First, Count;        // its perches
            public float Block, Own;        // seconds from one outing to the next
            public Vector3 Wheel;           // middle and height of its circles
            public float Radius, Pace, Phase;
            public bool Up, Itself;         // up out of its time, and that of its own accord
            public bool Abed;               // asleep on the first of its perches
            public double Since;            // when that was
            public Vector3 From;            // where
            public float Rise, Lift, StartAir;        // and how long and how steep it is from there up to its circles
            public double Down;             // when it began to come down again, or 0
            public float Heed;
        }

        readonly AnimalKind kind;
        readonly QuayFlight quay;
        public AnimalKind Kind => kind;
        readonly Perch[] perches;
        readonly Bird[] birds;
        readonly Nerve nerve;
        readonly ulong seed;
        ulong tick = ulong.MaxValue;
        double last = double.NaN;

        // Who has just been startled, for the ear.
        public readonly Vector3[] Calls;
        public int Called { get; private set; }
        public int Count => birds.Length;
        public int Raised { get; private set; }     // put up by somebody and not down again

        public Flock(AnimalKind kind, List<Perch> perches, int most, int each, float radius, float height, Nerve nerve, ulong seed, Func<Point, float> ground, QuayFlight quay = null)
        {
            this.kind = kind; this.nerve = nerve; this.seed = seed; this.quay = quay;
            birds = new Bird[Math.Min(most, perches.Count / each)];
            Calls = new Vector3[birds.Length];
            this.perches = new Perch[birds.Length * each];
            for (int i = 0; i < birds.Length; i++)
            {
                ulong own = Rules.Stream(seed, (ulong)i);
                Vector3 middle = default;
                float top = Harbor.Sea;
                for (int k = 0; k < each; k++) { var at = perches[i + k * birds.Length].At; middle += at / each; top = Max(top, at.Y); }
                float wide = radius * (.7f + .7f * Rules.Unit(own, 2)), high = top + height * (.6f + .9f * Rules.Unit(own, 3));
                // Clear of whatever hill they wheel over, at the lowest of their round.
                for (int k = 0; k < 16; k++) high = Max(high, ground(new Point(middle.X, middle.Z) + Point.Forward(k * PI / 8) * wide * ((k & 1) == 0 ? 1.9f : 1)) + height * .35f + .21f * wide);
                float farthest = 0;
                if (quay != null) high = Max(high, quay.Top + .21f * wide);
                for (int k = 0; k < each; k++)
                {
                    var seat = perches[i + k * birds.Length];
                    float over = Over(seat.At, new Vector3(middle.X, high - .15f * wide, middle.Z), wide * 1.3f, ground);
                    if (quay != null) over = Max(over, quay.Lift(seat.At, middle, wide));
                    this.perches[i + k * birds.Length] = new Perch(seat.At, seat.Yaw, seat.Ground, over);
                    farthest = Max(farthest, Vector3.Distance(seat.At, middle) + over);
                }
                birds[i] = new Bird
                {
                    // Long enough to get there and back from the farthest of its perches.
                    First = i, Count = each, Block = Max(38 + 34 * Rules.Unit(own, 4), Flight(farthest + 1.6f * wide + high - top) / .34f), Own = Rules.Unit(own, 5), Phase = Rules.Unit(own, 6) * 2 * PI,
                    Wheel = new Vector3(middle.X, high, middle.Z), Radius = wide, Pace = (kind == AnimalKind.Gull ? 8.2f : 7.4f) * (Rules.Unit(own, 7) > .5f ? 1 : -1) / wide
                };
            }
        }

        // Up steeply first and then across, so that a bird gets over the bank it sat under.
        static float Arch(float e) => Sin(PI * Sqrt(Rules.Clamp(e, 0, 1)));

        // How much of that it takes to be clear of the land on every way there.
        static float Over(Vector3 perch, Vector3 middle, float round, Func<Point, float> ground)
        {
            float most = 0;
            for (int k = 0; k < 6; k++)
            {
                var to = middle + new Vector3(Sin(k * PI / 3), 0, Cos(k * PI / 3)) * round;
                for (int n = 1; n <= 7; n++)
                {
                    float e = n * n / 56f;
                    var p = Vector3.Lerp(perch, to, e);
                    float low = ground(new Point(p.X, p.Z)) + Math.Min(.8f, .25f * Vector3.Distance(p, perch)) - p.Y;
                    if (low > 0) most = Max(most, low / Arch(e));
                }
            }
            return most;
        }

        // Round on the wind, drifting down it and beating up again.
        static Vector3 Wheel(in Bird b, double t, Point wind)
        {
            float a = b.Phase + (float)(t * b.Pace % (2 * Math.PI)), slow = (float)(t * .043 % (2 * Math.PI)) + b.Phase, swell = (float)(t * .21 % (2 * Math.PI)) + 3 * b.Phase;
            float r = b.Radius * (1 + .22f * Sin(swell)), lean = Min(1, wind.Length / 9);
            var down = wind.Unit;
            float along = Cos(a) * r * (1 + .3f * lean) + b.Radius * .5f * Sin(slow), over = Sin(a) * r + b.Radius * .35f * Cos(slow);
            // It climbs into the wind and gives the height away again down it.
            float y = b.Wheel.Y + b.Radius * .11f * Sin(a + .5f * PI * Sign(b.Pace)) * lean + b.Radius * .10f * Sin(swell);
            return new Vector3(b.Wheel.X + down.X * along - down.Z * over, y, b.Wheel.Z + down.Z * along + down.X * over);
        }

        // Each has every nth perch to itself, so that no two want the same one.
        float Draw(in Bird b, int turn, ulong tag) => Rules.Unit(Rules.Stream(seed, (ulong)b.First * 8 + tag + 1000), (ulong)(uint)turn);
        bool Flies(in Bird b, int turn) => Draw(b, turn, 1) > (kind == AnimalKind.Gull ? .25f : kind == AnimalKind.Crow ? .45f : .8f);
        Perch Seat(in Bird b, int turn)
        {
            // Wherever its last outing ended.
            for (int k = 0; k < 9 && !Flies(b, turn); k++) turn--;
            return perches[b.First + (int)(Draw(b, turn, 2) * b.Count) * birds.Length];
        }

        // Unhurried over a short way, and at a fair pace over a long one.
        static float Flight(float metres) => Max(Rules.Clamp(metres / 5.2f, 2.8f, 9.5f), metres / 8.5f);
        static float Need(in Perch a, Vector3 b) => Flight(Vector3.Distance(a.At, b) + a.Lift);

        enum Leg : byte { Seated, Rising, Aloft, Coming }

        // The proper timetable: up from one perch, about on the wind for a
        // while, down to the next, and there until the block is over.
        Vector3 Proper(in Bird b, double t, Point wind, out Leg leg, out Perch seat, out float air)
        {
            if (b.Abed) { seat = perches[b.First]; leg = Leg.Seated; air = 0; return seat.At; }
            int turn = (int)Math.Floor(t / b.Block + b.Own);
            float into = (float)((t / b.Block + b.Own - turn) * b.Block);
            seat = Seat(b, turn); leg = Leg.Seated; air = 0;
            if (!Flies(b, turn)) return seat.At;
            double start = t - into;
            var from = Seat(b, turn - 1);
            float high = b.Block * (.34f + .26f * Draw(b, turn, 3));
            float rise = Need(from, Wheel(b, start, wind)), fall = Need(seat, Wheel(b, start + high, wind));
            if (into >= high + fall) return seat.At;
            float e = Rules.Ease(Rules.Clamp(into / rise, 0, 1)), f = Rules.Ease(Rules.Clamp((into - high) / fall, 0, 1));
            leg = into < rise ? Leg.Rising : into < high ? Leg.Aloft : Leg.Coming;
            if (leg == Leg.Rising) seat = from;
            air = Min(Rules.Clamp(into * 3.4f, 0, 1), Rules.Clamp((high + fall - into) * 3, 0, 1));
            var way = Vector3.Lerp(Vector3.Lerp(from.At, Wheel(b, t, wind), e), seat.At, f);
            way.Y += .8f * Sin(PI * e) + .5f * Sin(PI * f) + from.Lift * Arch(e) * (1 - f) + seat.Lift * Arch(1 - f);
            return way;
        }

        Vector3 Place(in Bird b, double t, Point wind, out Perch seat, out float air)
        {
            if (b.First == Visitor)
            {
                seat = Approach.Seat;
                return Approach.At(t, out air);
            }
            var at = Proper(b, t, wind, out _, out seat, out float usual);
            if (!b.Up) { air = usual; return at; }
            if (b.Down > 0)
            {
                float fall = Need(seat, Wheel(b, b.Down, wind)), f = Rules.Ease(Rules.Clamp((float)(t - b.Down) / fall, 0, 1));
                air = Rules.Clamp((float)(b.Down + fall - t) * 3, 0, 1);
                at = Vector3.Lerp(Wheel(b, t, wind), seat.At, f);
                at.Y += .5f * Sin(PI * f) + seat.Lift * Arch(1 - f);
                return at;
            }
            float e = Rules.Ease(Rules.Clamp((float)(t - b.Since) / b.Rise, 0, 1));
            air = Rules.Clamp((float)(t - b.Since) * 4 + b.StartAir, 0, 1);
            at = Vector3.Lerp(b.From, Wheel(b, t, wind), e);
            at.Y += 1.2f * Sin(PI * e) + b.Lift * Arch(e);
            return at;
        }

        // Once for each observation from the authority, whatever the frame rate.
        public void Step(AnimalNews news)
        {
            if (news.Tick == tick) return;
            tick = news.Tick;
            Called = Raised = 0;
            double now = news.Seconds;
            // Just come, or the clock was put on: they are where they would be.
            bool fresh = !(now >= last && now - last < 3);
            last = now;
            if (fresh) { Visitor = -1; nextLook = now; }
            for (int i = 0; i < birds.Length; i++)
            {
                ref var b = ref birds[i];
                if (i == Visitor) { Inspect(ref b, news); continue; }
                bool sleeps = kind != AnimalKind.Heron && news.Night > .35f + .3f * b.Own;
                if (fresh) { b.Abed = sleeps; b.Up = false; b.Down = 0; }
                else if (b.Abed != sleeps) Turn(ref b, news);
                var at = Proper(b, now, news.Wind, out var leg, out var seat, out _);
                if (b.Up)
                {
                    if (!Settled(ref b, i, seat, leg, news) && !b.Itself) Raised++;
                    continue;
                }
                float alarm = leg == Leg.Aloft ? 0 : news.Alarm(seat.At, nerve.People, nerve.Foe, out _, quay);
                b.Heed += ((alarm > 0 && leg == Leg.Seated ? 1 : 0) - b.Heed) * .3f;
                if (alarm <= 1) continue;
                // Not down there. It goes round again.
                if (leg == Leg.Coming && Vector3.DistanceSquared(at, seat.At) > 9) { b.Up = true; b.Itself = false; Leave(ref b, at, seat.Lift, news); }
                // One takes fright a little before the next.
                else if (leg != Leg.Rising && alarm > 1.1f + .5f * b.Own && b.Heed > .5f) Rouse(ref b, at, seat.Lift, news);
            }
            // Fright goes through a flock from each bird to those beside it.
            for (int i = 0; i < birds.Length; i++)
            {
                ref var b = ref birds[i];
                if (b.Up || i == Visitor) continue;
                bool found = false;
                for (int k = 0; k < birds.Length && !found; k++)
                    found = birds[k].Up && !birds[k].Itself && now - birds[k].Since > .25 + .9 * b.Own && now - birds[k].Since < 1.6 && Vector3.DistanceSquared(birds[k].From, b.Wheel) < 80 * 80;
                if (!found) continue;
                var at = Proper(b, now, news.Wind, out var leg, out var seat, out _);
                if (leg != Leg.Seated) continue;
                for (int k = 0; k < birds.Length; k++)
                    if (birds[k].Up && !birds[k].Itself && now - birds[k].Since > .25 + .9 * b.Own && now - birds[k].Since < 1.6 && Vector3.DistanceSquared(birds[k].From, at) < 20) { Rouse(ref b, at, seat.Lift, news); break; }
            }
            if (quay != null) Notice(news);
        }

        // Whether a bird that was put up is back to its proper ways.
        bool Settled(ref Bird b, int i, in Perch seat, Leg leg, AnimalNews news)
        {
            double now = news.Seconds;
            // It joins its proper flight where the two are the same.
            if (now < b.Since || b.Down == 0 && now - b.Since > b.Rise + .1 && leg == Leg.Aloft) { b.Up = false; b.Down = 0; return true; }
            float alarm = news.Alarm(seat.At, nerve.People, nerve.Foe, out _, quay);
            if (b.Down == 0)
            {
                // After a few rounds it comes down, if nobody is there and it can stay.
                if (now - b.Since > b.Rise + 9 + 16 * b.Own && leg == Leg.Seated && alarm < .8f && Sits(i, news, Need(seat, Wheel(b, now, news.Wind)) + 3)) b.Down = now;
                return false;
            }
            if (now - b.Down >= Need(seat, Wheel(b, b.Down, news.Wind))) { b.Up = false; b.Down = 0; return true; }
            if (alarm > 1)
            {
                // Not down there after all.
                var at = Place(b, now, news.Wind, out _, out _);
                if (Vector3.DistanceSquared(at, seat.At) > 9) Leave(ref b, at, seat.Lift, news);
            }
            return false;
        }

        // To bed at dusk and out at dawn, each as soon as it can without
        // breaking off whatever it is at.
        void Turn(ref Bird b, AnimalNews news)
        {
            if (b.Up) { if (b.Down == 0) b.Abed = !b.Abed; return; }
            var day = b; day.Abed = false;
            var at = Proper(day, news.Seconds, news.Wind, out var leg, out var seat, out _);
            var bed = perches[b.First].At;
            if (leg == Leg.Seated && seat.At == bed) { b.Abed = !b.Abed; return; }
            if (b.Abed ? leg != Leg.Aloft : leg is Leg.Rising or Leg.Coming) return;
            b.Up = b.Itself = true;
            Leave(ref b, b.Abed ? bed : at, b.Abed ? perches[b.First].Lift : leg == Leg.Seated ? seat.Lift : 0, news);
            if (!b.Abed && leg == Leg.Aloft) b.Since -= b.Rise;     // it is up there already
            b.Abed = !b.Abed;
        }

        // From here up to its circles, wherever they have it by then.
        void Leave(ref Bird b, Vector3 at, float lift, AnimalNews news, float air = .2f)
        {
            if (quay != null) lift = Max(lift, quay.Lift(at, b.Wheel, b.Radius));
            b.StartAir = air; b.From = at; b.Lift = lift; b.Since = news.Seconds; b.Down = 0;
            b.Rise = Max(4.6f, (Vector3.Distance(at, Wheel(b, news.Seconds + 4.6, news.Wind)) + lift) / 8.5f);
        }

        void Rouse(ref Bird b, Vector3 at, float lift, AnimalNews news)
        {
            b.Itself = false; b.Up = true; b.Heed = 0;
            Leave(ref b, at, lift, news);
            Raised++;
            Calls[Called++] = at;
        }

        public void Show(AnimalNews news, AnimalSheet sheet)
        {
            double t = news.Seconds;
            float s = (float)(t % 3600);
            for (int i = 0; i < birds.Length; i++)
            {
                ref readonly var b = ref birds[i];
                var at = Place(b, t, news.Wind, out var seat, out float air);
                float size = .94f + .12f * b.Own;
                if (!sheet.Sees(kind, at, size, out _)) continue;
                float glance = AnimalMotion.Glance(s, b.Own, 1.7f);
                // On the ground they face the wind, more or less.
                float still = news.Wind.Length > 1.5f && seat.Ground ? (-news.Wind).Yaw + 1.1f * (b.Own - .5f) : seat.Yaw + .7f * (b.Own - .5f);
                var mood = new Mood { Seconds = s, Own = b.Own, Heed = b.Heed * (1 - air), Look = .9f * glance };
                if (i == Visitor)
                {
                    float turn = Atan2(Sin(bearing - still), Cos(bearing - still));
                    still += .83f * turn;
                    mood.Look = .17f * turn;
                    mood.Heed = 1 - air;
                    mood.Call = Max(0, 1 - 4 * (float)(t - Approach.Start));
                }
                float yaw = still;
                if (air > 0)
                {
                    const double d = .12;
                    Vector3 before = Place(b, t - d, news.Wind, out _, out _), after = Place(b, t + d, news.Wind, out _, out _), ahead = Place(b, t + 3 * d, news.Wind, out _, out _);
                    Vector3 go = (after - before) / (float)(2 * d), next = (ahead - after) / (float)(2 * d);
                    float pace = Sqrt(go.X * go.X + go.Z * go.Z), head = Atan2(go.X, go.Z), turn = Atan2(next.X, next.Z) - head;
                    turn = Atan2(Sin(turn), Cos(turn)) / (float)(2 * d);
                    float steady = Rules.Clamp((pace - .8f) / 2.5f, 0, 1), toward = Atan2(Sin(still - head), Cos(still - head));
                    yaw = head + toward * (1 - steady);
                    mood.Fly = Rules.Ease(air);
                    mood.Climb = Rules.Clamp(Atan2(go.Y, Max(pace, 3)), -.7f, .8f) + .5f * (1 - steady);
                    mood.Bank = Rules.Clamp(Atan(pace * turn / 9.8f), -1, 1) * steady;
                    // A gull glides whenever the wind lets it. A crow rows.
                    float burst = Rules.Clamp(3 * Sin(s * .9f + b.Phase * 5) - 1.6f, 0, 1);
                    mood.Power = Rules.Clamp((kind == AnimalKind.Gull ? .12f + .75f * burst : .62f + .3f * burst) + .33f * go.Y + .9f * (1 - steady), 0, 1);
                    mood.Beat = s * (kind == AnimalKind.Gull ? 2.7f : kind == AnimalKind.Crow ? 3.6f : 2.1f) + b.Own;
                }
                else if (seat.Ground || kind == AnimalKind.Crow)
                {
                    float busy = AnimalMotion.Glance(s + 50, b.Own, 2.6f);
                    mood.Feed = Rules.Clamp(4 * busy - 2.2f, 0, 1) * (1 - b.Heed) * (seat.Ground ? 1 : .4f) * (1 - news.Night);
                }
                mood.Rest = news.Night * (1 - air) * (1 - b.Heed);
                sheet.Put(new AnimalSight { Kind = kind, At = at, Yaw = yaw, Size = size, Tint = 0x808080, Own = b.Own, Mood = mood });
            }
        }

        internal Vector3 At(int i, AnimalNews news, out float air) => Place(birds[i], news.Seconds, news.Wind, out _, out air);
        // Whether its timetable keeps it on a perch for so long.
        internal bool Sits(int i, AnimalNews news, float seconds)
        {
            for (float t = 0; t <= seconds; t += .5f) { Proper(birds[i], news.Seconds + t, news.Wind, out var leg, out _, out _); if (leg != Leg.Seated) return false; }
            return true;
        }
    }
}
