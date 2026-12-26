using System;
using System.Collections.Generic;
using System.Numerics;
using Labyrinth.Art;
using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.Rendering
{
    // The roof range of a working quay in metres. Only the gulls
    // share this airspace with the fish house and tally loft.
    internal sealed class QuayFlight
    {
        readonly IIsland island;
        readonly Harbor harbor;
        readonly PierHouse[] houses;
        public readonly float Top;
        const float Wing = .75f;

        readonly QuayFitting[] timbers;
        readonly MillPart[] structures;

        // A carried wicker rim is about .41 m wide (DailyFittings).
        // Ask for 1.25 degrees across it, more in driving rain.
        // The deck and the bearer's own trunk hide it from below or behind.
        internal bool Sees(AnimalNews news, Vector3 at, in AnimalNews.Basket load)
        {
            Point a = new Point(at.X, at.Z), b = load.Rim;
            float y = at.Y + .285f, high = load.Y;
            float reach = load.Width / .0218f * (1 - .45f * news.Rain) * (1 - news.Night);
            if (y < Harbor.Deck || (b - a).Squared + (high - y) * (high - y) > reach * reach) return false;
            if (!ClearSight(at, b, high)) return false;
            for (int i = 0; i < news.Count; i++)
                if (QuayFitting.Crosses(news.At[i], .22f, news.Y[i], news.Y[i] + 1.62f,
                                        a, y, b, high, 0, 0)) return false;
            return true;
        }

        internal bool ClearSight(Vector3 at, Point b, float high)
        {
            Point a = new Point(at.X, at.Z);
            float y = at.Y + .285f;
            if (Blocked(a, y, b, high, 0, 0)) return false;
            // A low skerry or bank can conceal a carrier near the landing.
            int steps = (int)(a.Distance(b) / 1.2f);
            for (int i = 1; i < steps; ++i)
            {
                float t = i / (float)steps;
                Point q = a + (b - a) * t;
                if (!harbor.OnPier(q) && island.Sample(q).Y > y + (high - y) * t) return false;
            }
            return true;
        }

        public QuayFlight(IIsland island)
        {
            this.island = island; harbor = island.Port.Harbor;
            houses = new PierHouse[harbor.Wharf.Count];
            Top = Harbor.Deck;
            timbers = new QuayFitting[harbor.PierParts];
            for (int i = 0; i < timbers.Length; ++i) timbers[i] = QuayFitting.Timber(island, i);
            var solid = new List<MillPart>();
            foreach (var part in Wharf.Parts(harbor)) solid.Add(new MillPart(part.Box, part.Bottom));
            for (int i = 0; i < houses.Length; ++i)
            {
                houses[i] = harbor.Wharf.House(harbor, i);
                var roof = houses[i];
                Top = Max(Top, StageRoof.Top(roof) + Wing);
                var mid = roof.At(.5f * (StageRoof.Start + StageRoof.End));
                var half = new Point(.5f * (StageRoof.End - StageRoof.Start), StageRoof.Edge);
                solid.Add(new MillPart(new Block(mid, half, StageRoof.Top(roof)), Harbor.Deck + roof.Eaves - .25f));
            }
            foreach (var plot in island.Plots)
                if (plot.Walls.Center.Distance(harbor.Landing) < 25 + plot.Walls.Half.Length)
                    solid.Add(new MillPart(plot.Walls, Harbor.Sea));
            structures = solid.ToArray();
        }

        internal bool Ridge(int side, int bay, out Perch seat)
        {
            foreach (var house in houses)
            {
                int post = bay - house.First;
                if (side != house.Side || post < 0 || post > 3) continue;
                var at = house.At(StageRoof.Start + (StageRoof.End - StageRoof.Start) * ((post + .5f) / 4));
                seat = new Perch(new Vector3(at.X, StageRoof.Top(house), at.Z), 0);
                return true;
            }
            seat = default;
            return false;
        }

        static float Gap(Vector3 p, in PierHouse house)
        {
            float across = (p.X - house.Rail.X) * house.Side;
            float x = Max(0, Max(StageRoof.Start - across, across - StageRoof.End));
            float z = Max(0, Abs(p.Z - house.Rail.Z) - StageRoof.Edge);
            return Sqrt(x * x + z * z);
        }

        public bool Open(Vector3 p)
        {
            foreach (var house in houses) if (Gap(p, house) < Wing + 1.5f) return false;
            return true;
        }

        // A gust can take the bird to either edge of its wheel. Find
        // the earliest the wing can reach an eave on any of those paths.
        // The arch grows faster than the remaining height to climb falls.
        public float Lift(Vector3 p, Vector3 wheel, float radius)
        {
            float far = new Point(p.X - wheel.X, p.Z - wheel.Z).Length + 2.2f * radius;
            float lift = 0;
            foreach (var house in houses)
            {
                float need = StageRoof.Top(house) + Wing - p.Y;
                if (need <= Wing + .001f) continue;
                float step = (Gap(p, house) - Wing) / far;
                if (step >= 1) continue;
                float arc = step < .25f ? Sin(PI * Sqrt(Max(.005f, step))) : 1;
                lift = Max(lift, need / arc);
            }
            return lift;
        }

        // Keep an open escape route at a loaded rail. An arriving bird
        // needs spreading room, even where its feet could just fit.
        public bool Rail(Perch perch) =>
            perch.At.Y > Harbor.Deck + .5f && perch.At.Y < Harbor.Deck + QuayFitting.MastHeight + .01f &&
            Abs(Abs(perch.At.X - harbor.Landing.X) - QuayFitting.Rail) < .01f && harbor.OnPier(perch.Level, .05f);

        bool Blocked(Point a, float y, Point b, float end, float radius, float height)
        {
            foreach (ref readonly var part in structures.AsSpan())
                if (part.Crosses(a, y, b, end, radius, height)) return true;
            foreach (ref readonly var post in timbers.AsSpan())
                if (post.Blocks(a, y, b, end, radius, height)) return true;
            return false;
        }

        public bool Clear(in GullApproach approach)
        {
            var q = approach.From;
            for (int i = 1; i <= 20; ++i)
            {
                var p = approach.Position(i * .05f);
                Point a = new Point(q.X, q.Z), b = new Point(p.X, p.Z);
                if (Blocked(a, q.Y, b, p.Y, Wing, .38f)) return false;
                if (p.Y < Harbor.Deck + 4 && p.Y < island.Sample(b).Y - .01f) return false;
                q = p;
            }
            return true;
        }
    }

    internal readonly struct GullApproach
    {
        public readonly Perch Seat;
        public readonly Vector3 From;
        readonly Vector3 entry;
        public readonly float Seconds;
        public readonly double Start;
        public readonly bool Flying;

        public GullApproach(Vector3 from, Vector3 velocity, Perch seat, double start)
        {
            From = from;
            Seat = seat;
            Start = start;
            Flying = velocity != default;
            Seconds = Max(1.8f, .55f + Vector3.Distance(from, seat.At) / 5.4f);
            entry = velocity * Min(Seconds, 1.6f);
        }

        public Vector3 Position(float t)
        {
            if (t >= 1) return Seat.At;
            // Flare into the perch. Both travel and lift must have zero
            // speed at contact, even when coming from a high wheel.
            float arch = 4 * t * (1 - t);
            return Vector3.Lerp(From, Seat.At, Rules.Ease(t)) + entry * (t * (1 - t) * (1 - t))
                + Vector3.UnitY * ((Flying ? 2.4f : 4.6f) * arch * arch);
        }

        public Vector3 At(double now, out float air)
        {
            float time = (float)(now - Start);
            air = Rules.Clamp(Min(Flying ? 1 : time * 4, (Seconds - time) * 3), 0, 1);
            return time >= Seconds ? Seat.At : Position(Max(0, time / Seconds));
        }
    }

    internal sealed partial class Flock
    {
        // Only one interested bird approaches a working rail. It can
        // remember the last sighting but cannot follow a hidden worker.
        internal int Visitor { get; private set; } = -1;
        internal int Fisher { get; private set; }
        internal GullApproach Approach { get; private set; }
        double nextLook, lastSeen;
        float bearing;

        bool Empty(int self, Vector3 at, AnimalNews news)
        {
            for (int i = 0; i < Count; i++)
                if (i != self && Vector3.DistanceSquared(At(i, news, out _), at) < 1.5f * 1.5f) return false;
            return true;
        }

        void Notice(AnimalNews news)
        {
            double now = news.Seconds;
            if (Visitor >= 0 || news.Loaded == 0 || now < nextLook || news.Night > .28f) return;
            nextLook = now + .36;
            float least = float.PositiveInfinity;
            int chosen = -1;
            for (int i = 0; i < Count; i++)
            {
                ref var b = ref birds[i];
                if (b.Abed || b.Up && (b.Down > 0 || now - b.Since < b.Rise)) continue;
                var from = Place(b, now, news.Wind, out _, out float air);
                if (air > 0 && air < 1 || news.Alarm(from, nerve.People, nerve.Foe, out _, quay) > 1) continue;
                for (int j = 0; j < news.Loaded; ++j)
                {
                    ref readonly var load = ref news.Baskets[j];
                    if (!quay.Sees(news, from, load)) continue;
                    float distance = (new Point(from.X, from.Z) - load.Rim).Length;
                    Vector3 velocity = air == 0 ? default :
                        (Place(b, now + .1, news.Wind, out _, out _) - Place(b, now - .1, news.Wind, out _, out _)) * 5;
                    foreach (var seat in perches)
                    {
                        if (!quay.Rail(seat)) continue;
                        float gap = (seat.Level - load.Rim).Length;
                        float passing = seat.Level.Distance(load.Rim + load.Velocity * 2);
                        float cost = passing + .2f * Vector3.Distance(from, seat.At);
                        if (gap < 2.65f || gap > 7 || passing < 2.9f || cost >= least || gap + .8f >= distance ||
                            news.Alarm(seat.At, nerve.People, nerve.Foe, out _, quay) > .96f ||
                            !quay.Sees(news, seat.At, load)) continue;
                        var leg = new GullApproach(from, velocity, seat, now);
                        if (!quay.Clear(leg) || !Empty(i, seat.At, news)) continue;
                        least = cost;
                        chosen = i;
                        Approach = leg;
                        Fisher = load.Fisher;
                        bearing = (load.Rim - seat.Level).Yaw;
                    }
                }
            }
            if (chosen < 0) return;
            Visitor = chosen;
            lastSeen = now;
            birds[Visitor].Up = false;
            Calls[Called++] = Approach.From;
        }

        void Inspect(ref Bird b, AnimalNews news)
        {
            double now = news.Seconds;
            var at = Approach.At(now, out float air);
            var seat = Approach.Seat;
            for (int j = 0; j < news.Loaded; ++j)
            {
                ref readonly var load = ref news.Baskets[j];
                if (load.Fisher != Fisher || !quay.Sees(news, at, load)) continue;
                bearing = (load.Rim - seat.Level).Yaw;
                lastSeen = now;
                break;
            }
            bool danger = news.Alarm(at, nerve.People, nerve.Foe, out _, quay) > 1.16f;
            bool blocked = news.Alarm(seat.At, nerve.People, nerve.Foe, out _, quay) > 1.05f ||
                           !Empty(Visitor, seat.At, news);
            if (!danger && !blocked && now - lastSeen < 1.8 && news.Night < .4f &&
                now - Approach.Start < Approach.Seconds + 5 + 4 * b.Own) return;
            // A startled departure also alarms nearby birds. A quiet
            // loss of interest returns it to its own wheel without a cry.
            Visitor = -1;
            nextLook = now + 3 + 6 * b.Own;
            b.Up = true; b.Itself = !danger;
            Leave(ref b, at, 0, news, air);
            if (danger) Calls[Called++] = at;
        }
    }
}
