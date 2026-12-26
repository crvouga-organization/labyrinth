using System;
using System.Collections.Generic;
using Labyrinth.Contracts;
using Labyrinth.Life;
using static System.MathF;

namespace Labyrinth.Simulation
{
    // A herd can close round somebody until none of it has room to go on or
    // back. An animal that they keep walking into leaves its lane after a
    // second: to the side, away from them, and only onto ground where there
    // is room for it. One that is held up by its neighbour nudges that one
    // on in turn. It goes back to its lane once they are out of the way.
    public sealed partial class Expedition
    {
        // Metres a second.
        const float AsidePace = 1.3f, BackPace = .8f;
        // Sidesteps from the way they are walking, towards the side it is on already.
        static readonly float[] Sidesteps = { 1.25f, 1, .7f, 1.6f, -1.25f, -.8f, .35f, -1.6f, 0 };
        static readonly float[] WaysBack = { 0, .7f, -.7f, 1.4f, -1.4f };

        struct Nudge
        {
            internal bool On, Passed;
            internal Point From, Way;
        }

        // Beside visits, and which of those are nudged, in the order it happened.
        readonly List<Nudge> nudges = new List<Nudge>(WildRecords.Limit);
        readonly List<int> nudged = new List<int>(WildRecords.Limit);

        void FindNudges(int oldClock)
        {
            nudges.Clear();
            nudged.Clear();
            for (int j = 0; j < visits.Count; ++j) nudges.Add(default);
            for (var id = BodyId.Seat0; id < BodyId.Tideglass; ++id)
            {
                int seat = (int)id;
                var b = this[id];
                if (seat >= Rules.Crew || !Present(id, b)) continue;
                Point way = crew.Intent(seat).Walk;
                float will = way.Length;
                if (will < .3f) continue;
                way = way * (1 / will);
                if ((b.Position - frame[id].Start.Position).Dot(way) * Rules.Hz > Min(1, will)) continue;
                bool carrying = HeldBy(seat);
                for (int j = 0; j < visits.Count; ++j)
                {
                    var v = visits[j];
                    if (!v.Outside || nudges[j].On || (b.Position - v.Pose.At).Squared > 16) continue;
                    if (Against(v.Space, id, b, way) ||
                        carrying && Against(v.Space, BodyId.Tideglass, this[BodyId.Tideglass], way))
                        Prod(j, b.Position, way, false);
                }
            }
            // A resting grazer cannot change its commuting pace. Give
            // it time to rise on a visible approach, before contact.
            // A passing shopper and a resident use the same sight test.
            for (int j = 0; j < visits.Count; ++j)
            {
                var v = visits[j];
                if (!v.Outside || nudges[j].On || v.Pose.Action != WildAction.Rest ||
                    !Skittish(v.Route)) continue;
                for (var id = BodyId.Seat0; id < BodyId.Tideglass; ++id)
                {
                    var b = this[id];
                    if (Present(id,b) && Startles(v, b.Position, b.Y, b.Velocity, Radius(id)))
                    {
                        Prod(j, b.Position, ApproachBearing(v, b.Position, b.Velocity), false);
                        break;
                    }
                }
                if (nudges[j].On || !(life is IVoyagePedestrians town)) continue;
                foreach (ref readonly var person in town.Residents)
                {
                    if (person.InBed || !Startles(v, person.Position, person.Y, person.Velocity, StreetPassage.Radius(person))) continue;
                    Prod(j, person.Position, ApproachBearing(v, person.Position, person.Velocity), false);
                    break;
                }
            }
            for (int n = 0; n < nudged.Count; ++n)
            {
                int j = nudged[n];
                var v = visits[j];
                if (v.Old.Push < WildEncounter.Patience ||
                    !v.Route.ObserveSlot(WildEncounter.Clock(oldClock, v.Old.Delay), v.Old.Slot, out _, out var lane) ||
                    Goes(v, lane, nudges[j], out _, out int other) || other < 0 || nudges[other].On) continue;
                Prod(other, v.Pose.At, (visits[other].Pose.At - v.Pose.At).Unit, true);
            }
        }

        // The near shoulder of the approaching walker is a safer way
        // out. A radial bearing makes both sides look equally far away,
        // sometimes leading the animal across the person's next step.
        static Point ApproachBearing(in Visit v, Point from, Point velocity)
        {
            Point away = v.Pose.At - from;
            if (velocity.Squared > .09f && away.Dot(velocity) > 0) return velocity.Unit;
            return away.Unit;
        }

        bool Startles(in Visit v, Point at, float y, Point velocity, float radius)
        {
            Point d = at - v.Pose.At;
            float length = v.Route.Species.Length;
            float sight = Notice(v.Route);
            if (d.Squared > sight*sight || d.Squared < .0001f ||
                d.Dot(v.Pose.Forward) < -.94f*d.Length || !v.Space.Overlaps(y, Mechanics.SailorHeight)) return false;
            float margin = radius + v.Space.Radius + length;
            if (d.Squared > margin*margin && !Approaching(d, velocity, margin)) return false;
            float eye = v.Pose.Y + Max(.09f, (v.Space.Top-v.Pose.Y)*.73f);
            return contacts.Clear(v.Pose.At, eye, at, y+.88f);
        }

        void Prod(int j, Point from, Point way, bool passed)
        {
            nudges[j] = new Nudge { On = true, Passed = passed, From = from, Way = way };
            nudged.Add(j);
        }

        // Somebody who slides past one animal can be held by the next, which
        // is then as far off as their turning room and a little more.
        bool Against(in WildSpace space, BodyId id, in Body b, Point way) =>
            space.Overlaps(b.Y, Height(id)) && space.Hit(b.Position, way * .25f, Radius(id) + .15f, out _, out _) && Open(space, b, id);

        static bool OffLane(in WildEncounter e) => e.Aside || e.Push >= WildEncounter.Patience;

        // Adds to the next record where the animal stands beside its lane.
        WildEncounter Beside(in Visit v, in WildEncounter next, in Nudge nudge)
        {
            var old = v.Old;
            if (!nudge.On && old.Push == 0 && !old.Aside ||
                !v.Route.ObserveSlot(WildEncounter.Clock(Clock, next.Delay), old.Slot, out _, out var lane)) return next;
            // It forgets more slowly than it loses patience.
            int push = nudge.On ? Towards(old.Push, WildEncounter.Most, nudge.Passed ? 3 : 1) :
                       Tick % 3 != 0 ? old.Push : Towards(old.Push, old.Aside ? WildEncounter.Patience : 0, 1);
            Point shift = old.Shift;
            float pace = 0;
            if (nudge.On && push >= WildEncounter.Patience)
            {
                if (Goes(v, lane, nudge, out shift, out _)) pace = AsidePace;
            }
            else if (!nudge.On && old.Aside && old.Push <= WildEncounter.Patience && Returns(v, lane, out shift)) pace = BackPace;
            int x = (int)Round(shift.X * WildEncounter.Metre), z = (int)Round(shift.Z * WildEncounter.Metre);
            bool aside = x != 0 || z != 0;
            return new WildEncounter(next.Range, next.Slot, next.Delay, next.Rate, next.Turn, next.Lift, next.Hold, x, z,
                aside ? (int)Round(Rise(lane, new Point(x, z) * (1f / WildEncounter.Metre)) * WildEncounter.Metre) : 0,
                push, aside ? (int)Round(pace * WildEncounter.Pace) : 0);
        }

        float Rise(in WildPose lane, Point shift) => Island.Sample(lane.At + shift).Y - Island.Sample(lane.At).Y;

        // What keeps an animal from a step, where that is not another animal.
        const int Nothing = -1, TooFar = -2, Steep = -3, Solid = -4, Somebody = -5;

        // The next step out of somebody's way, and who stands in it if there is none.
        bool Goes(in Visit v, in WildPose lane, in Nudge nudge, out Point shift, out int other)
        {
            other = Nothing;
            float right = (v.Pose.At - nudge.From).Dot(nudge.Way.Right);
            float side = Abs(right) > .05f ? Sign(right) : (v.Old.Slot & 1) == 0 ? 1 : -1;
            foreach (float turn in Sidesteps)
            {
                shift = v.Old.Shift + Point.Forward(nudge.Way.Yaw + side * turn) * (AsidePace * Rules.Seconds);
                if (Stands(v, lane, shift, 0, true, out int by)) return true;
                if (other < 0) other = by;
            }
            shift = v.Old.Shift;
            return false;
        }

        bool BedTaken(in Visit v, in WildPose lane, Point at, float y, float radius)
        {
            float margin = radius + v.Space.Radius + v.Route.Species.Length + .15f;
            return (at-lane.At).Squared < margin*margin && v.Space.Overlaps(y, Mechanics.SailorHeight) &&
                   contacts.Clear(v.Pose.At, v.Pose.Y+.15f, at, y+.88f);
        }

        bool Returns(in Visit v, in WildPose lane, out Point shift)
        {
            Point old = v.Old.Shift;
            float far = old.Length, step = BackPace * Rules.Seconds;
            bool last = far <= step;
            shift = last ? default : old * (1 - step / far);
            // With nobody by to see it, nothing may keep it from its lane.
            if (!NearCrew(v.Pose.At, 16) &&
                (!Skittish(v.Route) || !Passing(lane.At, lane.At, Notice(v.Route)))) return true;
            // Wait beside the bed while a visible person still occupies
            // it. Otherwise an animal repeatedly crosses its flight distance.
            if (lane.Action == WildAction.Rest && Skittish(v.Route))
            {
                for (var id = BodyId.Seat0; id < BodyId.Tideglass; ++id)
                {
                    var b = this[id];
                    if (Present(id,b) && BedTaken(v, lane, b.Position, b.Y, Radius(id))) { shift = old; return false; }
                }
                if (life is IVoyagePedestrians town)
                    foreach (ref readonly var person in town.Residents)
                        if (!person.InBed && BedTaken(v, lane, person.Position, person.Y, StreetPassage.Radius(person)))
                        { shift = old; return false; }
            }
            bool peers = NearCrew(v.Pose.At, 6);
            foreach (float turn in WaysBack)
            {
                if (!last) shift = old + Point.Forward((-old).Yaw + turn) * step;
                if (Stands(v, lane, shift, .35f, peers, out _)) return true;
                if (last) break;
            }
            shift = old;
            return false;
        }

        // Whether it can take this one step: dry and level enough, nothing
        // solid in between and nobody there, or at least no nearer than now.
        // Says what is in the way: another animal, or one of the above.
        bool Stands(in Visit v, in WildPose lane, Point shift, float room, bool peers, out int other)
        {
            other = TooFar;
            if (shift.Squared > WildRecords.Aside * WildRecords.Aside ||
                lane.Support != WildSupport.Ground || lane.Buoyancy > .1f) return false;
            Surface home = Island.Sample(lane.At), here = Island.Sample(v.Pose.At), there = Island.Sample(lane.At + shift);
            // On a bridge or a stone it has nowhere to go to the side.
            other = Steep;
            if (Abs(home.Y - lane.Y) > .15f || there.Depth > Max(.1f, here.Depth)) return false;
            float rise = there.Y - home.Y;
            if (Abs(rise) > WildRecords.Climb ||
                Abs(there.Y - here.Y) > .7f * (lane.At + shift - v.Pose.At).Length + .01f) return false;
            var next = new WildEncounter(v.Old.Range, v.Old.Slot, x: (int)Round(shift.X * WildEncounter.Metre),
                z: (int)Round(shift.Z * WildEncounter.Metre), rise: (int)Round(rise * WildEncounter.Metre),
                push: WildEncounter.Patience).Place(lane);
            float knee = .3f, chest = .15f;
            other = Solid;
            // A bed can lie so close to a rock that nothing as broad as that gets
            // away from it. Then only its back has to come past.
            if (!contacts.Clear(v.Pose.At, v.Pose.Y + knee, v.Pose.At + new Point(.01f, 0), v.Pose.Y + knee, chest)) { knee = .6f; chest = .03f; }
            float length = v.Route.Species.Length;
            if (!contacts.Clear(v.Pose.At, v.Pose.Y + knee, next.At, next.Y + knee, chest)) return false;
            for (int end = 0; end < 2; ++end)
            {
                float reach = (end == 0 ? .6f : -.5f) * length;
                if (!contacts.Clear(next.At, next.Y + knee, next.At + next.Forward * reach, next.Y + knee) &&
                    contacts.Clear(v.Pose.At, v.Pose.Y + knee, v.Pose.At + v.Pose.Forward * reach, v.Pose.Y + knee)) return false;
            }
            other = Somebody;
            var space = new WildSpace(v.Route.Species, next);
            for (var id = BodyId.Seat0; id <= BodyId.Tideglass; ++id)
            {
                var b = this[id];
                if (!Present(id, b) || !space.Overlaps(b.Y, Height(id))) continue;
                float gap = space.Offset(b.Position).Length - space.Radius - Radius(id);
                if (gap < room && gap < v.Space.Offset(b.Position).Length - v.Space.Radius - Radius(id) &&
                    Open(space, b, id)) return false;
            }
            // A resident walking the same ground has a body too.
            // If already in contact the animal must be able to withdraw.
            if (life is IVoyagePedestrians town)
                foreach (ref readonly var person in town.Residents)
                {
                    if (person.InBed || (person.Position - next.At).Squared > 16 ||
                        !space.Overlaps(person.Y, Mechanics.SailorHeight)) continue;
                    float radius = StreetPassage.Radius(person);
                    float gap = space.Offset(person.Position).Length - space.Radius - radius;
                    if (gap < room && gap < v.Space.Offset(person.Position).Length - v.Space.Radius - radius &&
                        contacts.Clear(next.At, next.Y + knee, person.Position, person.Y + .88f)) return false;
                }
            other = Nothing;
            if (!peers) return true;
            for (int i = 0; i < visits.Count; ++i)
            {
                var o = visits[i];
                if (!o.Outside || o.Route == v.Route && o.Old.Slot == v.Old.Slot) continue;
                float size = Max(length, o.Route.Species.Length);
                if ((o.Pose.At - next.At).Squared > 2 * size * size) continue;
                float gap = Room(next, o.Pose, size);
                if (gap >= -.15f * size || gap >= Room(v.Pose, o.Pose, size) || !InView(next, o.Pose, size)) continue;
                other = i;
                return false;
            }
            return true;
        }
    }
}
