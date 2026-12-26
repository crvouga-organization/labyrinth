using System;
using System.Collections.Generic;
using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.Simulation
{
    public sealed partial class Expedition
    {
        const int NormalPace = WildEncounter.Unit;
        readonly WildEncounter[] changes = new WildEncounter[WildRecords.Limit];
        readonly List<WildRange> walkers = new List<WildRange>();
        // Sized once at bind. A step never grows them for an ordinary crowd.
        readonly List<Visit> visits = new List<Visit>(WildRecords.Limit);
        int changed;

        // Borrowed until the next authority step, just like Events.
        public ReadOnlySpan<WildEncounter> Encounters => changes.AsSpan(0, changed);

        readonly struct Visit
        {
            internal readonly WildRange Route;
            internal readonly WildEncounter Old;
            internal readonly WildPose Pose;
            internal readonly WildSpace Space;
            internal readonly bool Outside;

            internal Visit(WildRange range, WildEncounter state, in WildPose pose, bool visible)
            {
                Route = range; Old = state; Pose = pose;
                Space = new WildSpace(range.Species, pose);
                Outside = visible;
            }
        }

        void BindWalkers(WildEncounter[] waiting)
        {
            walkers.Clear();
            visits.Clear();
            var ranges = WildlifeRoutes.For(Island).Ranges;
            for (int i = 0; i < ranges.Count; ++i)
                if (ranges[i].Walking) walkers.Add(ranges[i]);
            changed = waiting?.Length ?? 0;
            waiting?.CopyTo(changes, 0);
        }

        bool Present(BodyId id, in Body b) => b.Active && !b.On(Support.Ship | Support.Boat) &&
            (id < BodyId.Tideglass || id == BodyId.Tideglass && Lid > 0 && !Won);

        static bool Skittish(WildRange range) => range.Species.HuntedBy != 0 &&
            range.Species.Form is Creature.Hare or Creature.Goat or Creature.Deer;
        static float Notice(WildRange range) => 2.4f + 2.5f * range.Species.Length;

        // Only an occupied trail near a grazer can matter. Check the
        // envelope before asking who is sleeping at this hour.
        bool Passing(Point low, Point high, float radius)
        {
            if (life is IVoyagePedestrians town)
                foreach (ref readonly var person in town.Residents)
                {
                    Point p = person.Position;
                    if (person.InBed || p.X + radius < low.X || p.X - radius > high.X ||
                        p.Z + radius < low.Z || p.Z - radius > high.Z) continue;
                    return true;
                }
            return false;
        }

        // One broad phase before the contact solve. Sorted range/slot
        // order also fixes the order of simultaneous meetings on replay.
        void FindWalkers(int oldClock)
        {
            visits.Clear();
            int k = 0;
            foreach (var range in walkers)
            {
                bool near = false;
                float radius = 10 + 1.5f * range.Species.Length;
                for (var id = BodyId.Seat0; id <= BodyId.Tideglass; ++id)
                {
                    Body b = this[id];
                    if (!Present(id, b)) continue;
                    var p = b.Position;
                    if (p.X + radius < range.Minimum.X || p.X - radius > range.Maximum.X ||
                        p.Z + radius < range.Minimum.Z || p.Z - radius > range.Maximum.Z) continue;
                    near = true;
                    break;
                }
                bool passing = Skittish(range) && Passing(range.Minimum, range.Maximum, Notice(range));
                bool pending = k < changed && changes[k].Range == range.Index;
                if (!near && !pending && !passing) continue;
                bool late = false;
                for (int i = k; i < changed && changes[i].Range == range.Index; ++i)
                    if (changes[i].Delay != 0) { late = true; break; }
                for (int j = 0; j < range.Slots; ++j)
                {
                    bool active = k < changed && changes[k].Range == range.Index && changes[k].Slot == j;
                    if (!near && !active && !late && !passing) continue;
                    var state = active ? changes[k++] : new WildEncounter(range.Index, j);
                    float time = WildEncounter.Clock(oldClock, state.Delay);
                    bool seen = range.ObserveSlot(time, j, out _, out var pose);
                    if (!seen && !active && !range.ObserveSlot(Clock, j, out _, out _)) continue;
                    if (!active && !late && !(near && NearCrew(pose.At, radius)) &&
                        !(passing && seen && pose.Action == WildAction.Rest &&
                          Passing(pose.At, pose.At, Notice(range)))) continue;
                    visits.Add(new Visit(range, state, state.Place(pose), seen));
                }
            }
        }

        bool NearCrew(Point at, float radius)
        {
            for (var id = BodyId.Seat0; id <= BodyId.Tideglass; ++id)
            {
                var b = this[id];
                if (Present(id, b) && (b.Position - at).Squared < radius * radius) return true;
            }
            return false;
        }

        static float Radius(BodyId id) => id == BodyId.Tideglass ? Harbor.CargoRadius : Mechanics.SailorRadius;
        static float Height(BodyId id) => id == BodyId.Tideglass ? 2 * Harbor.CargoHalfHeight : Mechanics.SailorHeight;

        bool Open(in WildSpace space, in Body body, BodyId id)
        {
            float y = Min(space.Top, Max(body.Y, space.Bottom) + .5f * Height(id));
            return contacts.Clear(space.At, .5f * (space.Bottom + space.Top), body.Position, y);
        }

        Point AroundWalkers(BodyId id, in Body b, Point velocity)
        {
            if (!Present(id, b) || velocity.Squared < .00001f) return velocity;
            bool carrying = id < BodyId.Tideglass && HeldBy((int)id);
            foreach (var v in visits)
            {
                if (!v.Outside || (b.Position - v.Pose.At).Squared > 16) continue;
                if (carrying) velocity = SlidePast(v.Space, BodyId.Tideglass, this[BodyId.Tideglass], velocity);
                velocity = SlidePast(v.Space, id, b, velocity);
            }
            return velocity;
        }

        Point SlidePast(in WildSpace space, BodyId id, in Body b, Point velocity)
        {
            var step = velocity * (Rules.Seconds * (id == BodyId.Tideglass ? 1 : 2));
            // Leave the crossing body one short step of turning room.
            // The final constraint still uses the hard contact surface.
            float pad = Min(.085f, space.Radius * .22f);
            if (!space.Overlaps(b.Y, Height(id)) ||
                !space.Hit(b.Position, step, Radius(id) + pad, out float t, out var normal) ||
                !Open(space, b, id)) return velocity;
            float into = (1 - t) * velocity.Dot(normal);
            // Exactly along a body somebody already touches, the last digit
            // decides whether the final constraint stops them, and then it
            // stops them every time. So they come away from it a little.
            if (t <= 0) into -= .05f;
            return velocity - normal * into;
        }

        Body CheckWalkers(BodyId id, in BodyDrive drive, Body result)
        {
            var b = drive.Start;
            if (id > BodyId.Tideglass || drive.Fixed || !result.Active || !Present(id, b)) return result;
            Point step = result.Position - b.Position;
            if (step.Squared < .00000001f) return result;
            float limit = 1;
            foreach (var v in visits)
            {
                if (!v.Outside || (b.Position - v.Pose.At).Squared > 16 ||
                    !v.Space.Overlaps(Min(b.Y, result.Y), drive.Height + Abs(b.Y - result.Y))) continue;
                if (v.Space.Hit(b.Position, step, drive.Radius - .00025f, out float t, out _) &&
                    t < limit && Open(v.Space, b, id)) limit = t;
            }
            if (limit >= 1) return result;
            return new Body(b.Position + step * limit, result.Y, result.Yaw, step * (limit * Rules.Hz),
                            result.Vertical, result.Support);
        }
    }
}
