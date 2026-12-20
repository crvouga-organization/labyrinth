using System;
using System.Collections.Generic;
using static System.MathF;

namespace Labyrinth.Contracts
{
    // A read-only observation. The same clock and chart produce the same
    // journey whether or not a client has ever seen this animal.
    public enum WildAction : byte { Rest, Outward, Feed, Drink, Search, Return }
    public enum WildSupport : byte { Ground, Air, Perch, Water }
    public enum TrailEnd : byte { Resource, Obstacle, Grade, Dry, Flooded, Cleared, Missing }

    public readonly struct WildPose
    {
        public readonly Point At, Forward;
        public readonly float Y, Slope, Speed, Travel, Effort;
        public readonly WildAction Action;
        public readonly WildSupport Support;

        // Metres above datum, rise/run, m/s and metres travelled. Effort
        // ramps into a stationary action as the feet come to rest.
        public WildPose(Point at, float y, Point forward, float slope, float speed, float travel,
                        WildAction action, WildSupport support, float effort)
        {
            At = at; Y = y; Forward = forward; Slope = slope; Speed = speed; Travel = travel;
            Action = action; Support = support; Effort = effort;
        }
    }

    public readonly struct TrailPoint
    {
        public readonly Point At;
        public readonly float Y, Along;
        public readonly WildSupport Support;

        internal TrailPoint(Point at, float y, WildSupport support, float along = 0)
        {
            At = at; Y = y; Support = support; Along = along;
        }
    }

    public sealed class WildTrail
    {
        readonly TrailPoint[] way;
        public int Count => way.Length;
        public TrailPoint this[int i] => way[i];
        public float Length => way[Count - 1].Along;
        public TrailEnd End { get; }

        internal WildTrail(List<TrailPoint> points, TrailEnd end)
        {
            way = points.ToArray();
            End = end;
        }

        // Find a segment by accumulated 3D distance, retaining the true
        // corner even where the approach and departure differ in grade.
        internal void At(float along, out TrailPoint point, out Point heading, out float grade)
        {
            int a = 0, b = Count - 1;
            while (b - a > 1)
            {
                int m = (a + b) / 2;
                if (way[m].Along > along) b = m;
                else a = m;
            }
            TrailPoint from = way[a], to = way[b];
            float t = Rules.Clamp((along - from.Along) / (to.Along - from.Along), 0, 1);
            Point leg = to.At - from.At;
            float dy = to.Y - from.Y;
            float run = Max(.0001f, leg.Length);
            grade = dy / run;
            heading = leg * (1 / run);
            if (heading.Squared < .99f) heading = new Point(0, 1);
            var contact = t == 0 ? from.Support : t == 1 ? to.Support :
                from.Support == WildSupport.Air || to.Support == WildSupport.Air ? WildSupport.Air :
                t < .5f ? from.Support : to.Support;
            point = new TrailPoint(from.At + leg * t, from.Y + t * dy, contact, along);
        }
    }

    // A trip ends at the last reachable support. The survey's historical
    // route remains intact when a later wall blocks the occupied route.
    public sealed class WildRange
    {
        public readonly int Index;
        public readonly Colony Colony;
        public readonly SiteRecord Site;
        public readonly AnimalSpecies Species;
        public readonly WildTrail Food, Water;
        public readonly TrailEnd HomeStatus;
        public readonly Point Facing, Minimum, Maximum;
        public readonly float Pace;
        public readonly bool Flying;
        readonly float wake, span;
        const float Day = (float)Rules.Day / Rules.Hz;

        internal WildRange(int index, Colony colony, SiteRecord site, AnimalSpecies species, Point facing,
                           WildTrail food, WildTrail water, TrailEnd homeStatus)
        {
            Index = index; Colony = colony; Site = site; Species = species;
            Food = food; Water = water; Facing = facing; HomeStatus = homeStatus;
            Flying = Flies(species.Form);
            // The swept envelope includes the whole walk, not only the
            // home chunk. A long-range hunter remains visible at its prey.
            Point low = food[0].At, high = low;
            void Include(WildTrail trail)
            {
                for (int j = 1; j < trail.Count; j++)
                {
                    var p = trail[j].At;
                    low = new Point(Min(low.X, p.X), Min(low.Z, p.Z));
                    high = new Point(Max(high.X, p.X), Max(high.Z, p.Z));
                }
            }
            Include(food); Include(water);
            Minimum = low; Maximum = high;
            float length = species.Length;
            // Estimated commuting pace, not a sprint. Foot travel and
            // joint frequency both use this same metric speed.
            Pace = species.Form switch
            {
                Creature.Snail => .004f, Creature.Ant => .047f,
                Creature.Beetle or Creature.Spider => .093f,
                Creature.Cricket or Creature.Crab => .23f,
                Creature.Turtle => .13f, Creature.Fish => 1.58f * length,
                Creature.Snake or Creature.Lizard => .44f,
                _ => Flying ? Min(10, .61f + 8 * Sqrt(length)) : .56f + .96f * Sqrt(length)
            };
            wake = Hour(species.Awake);
            span = Hour(species.Sleep) - wake;
            if (span <= 0) span += Day;
        }

        public static bool Flies(Creature f) =>
            f == Creature.Bee || f == Creature.Moth || f == Creature.Butterfly || f == Creature.Fly ||
            f == Creature.Songbird || f == Creature.Waterbird || f == Creature.Raptor || f == Creature.Owl ||
            f == Creature.Bat || f == Creature.Gull || f == Creature.Dragonfly;

        // Six at dawn, eighteen at the same warning midpoint as the sun.
        static float Hour(int h)
        {
            const float sunset = (Rules.Dusk + Rules.Night) * .5f / Rules.Hz;
            int rel = (h + 18) % 24;
            return rel <= 12 ? rel * sunset / 12 : sunset + (rel - 12) * (Day - sunset) / 12;
        }

        // A short acceleration and brake leave most of a long leg at
        // cruising speed. Integrate the same curve for distance and speed.
        static float Leg(float t, float duration, float distance, out float speed)
        {
            float ramp = Min(.42f, duration * .25f);
            float v = distance / (duration - ramp);
            if (t < ramp) { speed = v * t / ramp; return .5f * t * speed; }
            float left = duration - t;
            if (left < ramp) { speed = v * left / ramp; return distance - .5f * left * speed; }
            speed = v;
            return (t - .5f * ramp) * v;
        }

        float Duration(WildTrail trail) => trail.Length > 0 ? trail.Length / Pace + .42f : 0;

        // The local clock is in simulation ticks including its interpolation
        // fraction. Re-entering a chunk never restarts a trip. Occupants
        // inside a burrow or hollow have a position but no exterior body.
        public bool Observe(float clock, int member, out WildPose body)
        {
            if ((uint)member >= Colony.Population) throw new ArgumentOutOfRangeException(nameof(member));
            var home = Food[0];
            body = new WildPose(home.At, home.Y, Facing, 0, 0, 0, WildAction.Rest, home.Support, 0);
            if (HomeStatus != TrailEnd.Resource) return false;
            bool outside = member == 0 && Colony.Home != Refuge.Burrow && Colony.Home != Refuge.Hive &&
                           Colony.Home != Refuge.Hollow && Colony.Home != Refuge.Den && Colony.Home != Refuge.Lair;
            float local = clock / Rules.Hz - wake;
            if (local < 0) local += Day;
            if (local >= span) return outside;
            float meal = Species.Activity == Behaviour.Pollinate ? 2.3f : 5 + 2 * Species.Length;
            float rest = 2.4f + .33f * meal;
            float forage = Duration(Food);
            float drink = Duration(Water);
            float first = forage > 0 || Food.End == TrailEnd.Resource ? 2 * forage + meal + rest : 0;
            float cycle = first + (drink > 0 || Water.End == TrailEnd.Resource ? 2 * drink + 2.2f + rest : 0);
            if (cycle == 0) return outside;
            // Depart at intervals from the same entrance. Colony size
            // changes departures, never the site's position or resources.
            float lag = member * Min(.5f * cycle, meal + Species.Length / Pace);
            float t = local - lag;
            if (t < 0) return outside;
            t %= cycle;
            bool drinking = t >= first;
            if (drinking) t -= first;
            WildTrail trail = drinking ? Water : Food;
            float duration = drinking ? drink : forage;
            float visit = drinking ? 2.2f : meal;
            if (trail.Length == 0)
            {
                if (t >= visit || member != 0) return outside;
                var atHome = drinking ? WildAction.Drink : Colony.Prey > 0 ? WildAction.Search : WildAction.Feed;
                float contact = Rules.Ease(Min(t, Min(span - local, visit - t)) / .54f);
                body = new WildPose(home.At, home.Y, Facing, 0, 0, 0, atHome, home.Support, contact);
                return true;
            }
            float available = span - local + t;
            float time = Min(duration, (available - visit) * .5f);
            if (time < .05f || t >= 2 * time + visit) return outside;
            float distance = time >= duration ? trail.Length : Pace * (time - Min(.42f, time * .25f));
            float back = 2 * time + visit - t;
            bool returning = t >= time + visit;
            bool stopped = t >= time && !returning;
            float speed = 0, effort = 0;
            float along = stopped ? distance : Leg(returning ? back : t, time, distance, out speed);
            trail.At(along, out var point, out var forward, out float slope);
            WildAction action = WildAction.Outward;
            if (stopped)
            {
                action = time < duration || trail.End != TrailEnd.Resource ? WildAction.Search :
                         drinking ? WildAction.Drink :
                         Colony.Prey > 0 ? WildAction.Search : WildAction.Feed;
                effort = Rules.Ease(Min(t - time, back - time) / .54f);
                float turn = Rules.Ease(1 - (back - time) / .54f);
                forward = Point.Forward(forward.Yaw + PI * turn);
                slope *= Cos(PI * turn);
            }
            else if (returning)
            {
                action = WildAction.Return;
                forward = -forward;
                slope = -slope;
            }
            float settle = Rules.Ease(Min(t, back) / Min(.4f, time));
            if (settle < 1)
            {
                float angle = Atan2(Facing.Right.Dot(forward), Facing.Dot(forward));
                forward = Point.Forward(Facing.Yaw + angle * settle);
            }
            body = new WildPose(point.At, point.Y, forward, slope, speed,
                returning ? 2 * distance - along : along, action, point.Support, effort);
            return true;
        }
    }
}
