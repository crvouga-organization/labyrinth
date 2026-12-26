using System;
using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.Simulation
{
    public sealed partial class Expedition
    {
        // Keep steering and attention separate. One sailor can draw the
        // eyes while a second body still occupies the way forward.
        struct Pressure
        {
            internal float Strength;
            internal int Turn, Hold;
            internal bool Wait, Back, Hurry;
        }

        // How close will the sailor come to the current stance during
        // one alert memory? A fast pass across the trail need not menace
        // the animal. The separate contact prediction includes its gait.
        internal static bool Approaching(Point offset, Point velocity, float margin)
        {
            float closing = -offset.Dot(velocity);
            if (closing <= 0) return false;
            float time = Min(WildRecords.Memory * Rules.Seconds, closing / velocity.Squared);
            return (offset + velocity * time).Squared < margin * margin;
        }

        void Attend(in Visit v, BodyId id, ref Pressure pressure)
        {
            var b = this[id];
            if (!Present(id, b)) return;
            bool item = id == BodyId.Tideglass;
            if (item && Grip == Grip.Free && !b.Moving) return;
            Point d = b.Position - v.Pose.At;
            if (d.Squared > 100) return;
            float length = v.Route.Species.Length;
            var forward = v.Pose.Forward;
            float z = d.Dot(forward);
            float distance = d.Length;
            float sight = Notice(v.Route);
            bool grazer = v.Route.Species.Form is Creature.Goat or Creature.Deer or Creature.Hare;
            bool sees = distance < sight && z >= (grazer ? -.94f : -.49f) * distance;
            float eye = v.Pose.Y + Max(.09f, (v.Space.Top - v.Pose.Y) * .73f);
            float y = b.Y + (item ? Harbor.CargoHalfHeight : .88f);
            float level = sees && Abs(y - eye) < sight ? 1 - distance / sight : 0;
            if (level > 0 && !contacts.Clear(v.Pose.At, eye, b.Position, y)) level = 0;

            bool visible = level > 0;
            Point focus = d;

            // Only emitted steps and confirmed utterances carry round
            // the blind sector. Use their actual origin and level.
            bool call = false;
            if (!item)
            {
                for (int i = 0; i < eventCount; ++i)
                {
                    ref readonly var e = ref events[i];
                    if (e.Seat != (int)id) continue;
                    bool voice = e.Kind == VoyageEventKind.Call || e.Kind == VoyageEventKind.Voice && e.Target < 0;
                    if (!voice && e.Kind != VoyageEventKind.Foot) continue;
                    float range = voice ? .09f * e.Value : Min(4, e.Value);
                    float source = voice ? e.Y : e.Y + .12f;
                    float dy = source - eye;
                    if ((e.At - v.Pose.At).Squared + dy * dy >= range * range ||
                        !contacts.Clear(v.Pose.At, eye, e.At, source)) continue;
                    if (voice) call = true;
                    float loudness = voice ? 1.25f : .55f;
                    if (loudness > level)
                    {
                        level = loudness;
                        focus = e.At - v.Pose.At;
                    }
                }
            }
            if (level <= 0) return;

            if (call) pressure.Hold = WildRecords.Memory;
            if (level > pressure.Strength)
            {
                pressure.Strength = level;
                float side = focus.Dot(forward.Right), ahead = focus.Dot(forward);
                float yaw = Atan2(side, ahead);
                if (ahead < 0 && Abs(side) < .06f && v.Old.Turn != 0) yaw = Sign(v.Old.Turn) * PI;
                pressure.Turn = (int)Round(Rules.Clamp(yaw / WildPose.LookLimit, -1, 1) * 31);
            }
            if (!v.Space.Overlaps(b.Y, Height(id))) return;
            // Closest relative approach in the next three quarters of
            // a second. A sailor walking away does not block the road.
            Point velocity = (b.Position - frame[id].Start.Position) * Rules.Hz;
            Point approach = forward * v.Pose.Speed - velocity;
            float closing = d.Dot(approach);
            float when = Rules.Clamp(closing / Max(.0001f, approach.Squared), 0, .76f);
            Point projected = b.Position - approach * when;
            float margin = Radius(id) + v.Space.Radius + .13f;
            // A hunted grazer can leave sooner along a clear lane. When
            // facing the approach it checks its stride instead of running
            // into it. Never infer intent from a sound behind an obstacle.
            if (visible && !item && grazer && v.Route.Species.HuntedBy != 0 &&
                Approaching(d, velocity, margin + length))
            {
                if (z < 0) pressure.Hurry = true;
                else pressure.Wait = true;
            }
            float gap = v.Space.Offset(b.Position).Length - Radius(id) - v.Space.Radius;
            bool crossing = closing > 0 && v.Space.Offset(projected).Squared < margin * margin;
            // A late arrival at the shoulder lets the walker finish
            // crossing. Backing into its pursuer would pin both bodies.
            bool flank = z < .11f * length && gap < .19f;
            if (flank || z < -.08f * length ||
                (projected - v.Pose.At).Dot(forward) < -.14f * length)
            {
                if (flank || crossing || call && gap < 1) pressure.Hurry = true;
                return;
            }
            // Use distinct distances for entering and leaving a stand.
            // After a call the animal can settle in the space it won.
            bool checkedPace = v.Old.Rate < NormalPace / 2;
            bool near = gap < (checkedPace ? .81f : .31f);
            if (crossing || near || pressure.Hold > 0 && gap < 1.3f)
            {
                pressure.Wait = true;
                float room = pressure.Hold > 0 ? .78f : v.Old.Rate < 0 ? .38f : .24f;
                if (gap < room && z > 0) pressure.Back = true;
            }
        }

        // A call can last just one tick. When waking from rest, remember
        // its bearing throughout the head lift. A second call or a moving
        // source still turns the neck at the ordinary tracking rate.
        internal static int AttendTurn(in WildEncounter old, Creature kind, bool resting,
                                       int heard, bool sensed, int hold)
        {
            if (resting && sensed && hold == WildRecords.Memory && old.Lift == 0 && old.Turn == 0 &&
                kind is Creature.Boar or Creature.Deer or Creature.Hare or Creature.Fox or
                    Creature.Cat or Creature.Wolf or Creature.Otter or Creature.Weasel)
                return heard;
            return Towards(old.Turn, sensed ? heard : hold > 0 ? old.Turn : 0, 3);
        }

        static int Towards(int old, int target, int step) => old < target ? Math.Min(old + step, target) :
                                                           Math.Max(old - step, target);

        void AdvanceWalkers(int oldClock)
        {
            int step = (Clock - oldClock + Rules.Day) % Rules.Day;
            int keep = changed;
            changed = 0;
            FindNudges(oldClock);
            for (int j = 0; j < visits.Count; ++j)
            {
                var v = visits[j];
                var old = v.Old;
                if (!old.Quiet) --keep;
                else if (changed + keep >= WildRecords.Limit) continue;
                var pressure = new Pressure { Hold = Math.Max(0, old.Hold - 1) };
                if (v.Outside)
                    for (var id = BodyId.Seat0; id <= BodyId.Tideglass; ++id)
                        Attend(v, id, ref pressure);

                bool alert = pressure.Strength > 0 || pressure.Hold > 0;
                int lift = Towards(old.Lift, alert ? 31 : 0, alert ? 4 : 2);
                int turn = AttendTurn(old, v.Route.Species.Form, v.Pose.Action == WildAction.Rest,
                                      pressure.Turn, pressure.Strength > 0, pressure.Hold);
                // A disturbed visitor takes up the lost time gradually.
                // Keep the jaw planted and complete the measured turn
                // before changing direction on the return.
                // Nearly a whole day behind is only a little ahead of the
                // common time. Take the short way round, at a gentler pace.
                int lag = old.Delay > WildEncounter.Day / 2 ? old.Delay - WildEncounter.Day : old.Delay;
                int target = NormalPace + Math.Min(12, Math.Max(-12, lag / 16));
                if (Abs(lag) < 16) target = NormalPace + Sign(lag);
                float start = WildEncounter.Clock(oldClock, old.Delay);
                if (OffLane(old))
                {
                    pressure.Wait = true;
                    if (EnRoute(v.Pose.Action)) target = 0;
                }
                else if (v.Outside && EnRoute(v.Pose.Action))
                {
                    YieldLane(v, start, ref pressure);
                    if (GiveWay(v, start)) pressure.Wait = pressure.Back = true;
                    if (pressure.Wait)
                        target = pressure.Back && !pressure.Hurry && v.Pose.Speed > .31f ? WildRecords.Back : 0;
                    else if (pressure.Hurry) target = WildRecords.Fast;
                }
                int rate = Towards(old.Rate, target, pressure.Wait ? 8 : 5);
                int elapsed = Math.Min(4, step);
                int advance = rate * elapsed;
                // Never run more than two seconds ahead. Slow the last
                // few subdivisions to land exactly on the common time.
                int normal = elapsed * NormalPace;
                if (lag >= -WildRecords.Advance) advance = Math.Min(advance, normal + lag + WildRecords.Advance);
                if (!pressure.Wait && !pressure.Hurry &&
                    (lag > 0 && advance > normal + lag ||
                     lag < 0 && advance < normal + lag)) advance = normal + lag;
                if (advance != 0 && !StepFree(v, start, advance))
                {
                    int lo = 0, hi = Math.Abs(advance);
                    while (hi - lo > 1)
                    {
                        int mid = (lo + hi) >> 1;
                        if (StepFree(v, start, Sign(advance) * mid)) lo = mid;
                        else hi = mid;
                    }
                    advance = lo * Sign(advance);
                }
                if (elapsed > 0) rate = advance / elapsed;
                int delay = old.Delay + step * NormalPace - advance;
                if (delay >= WildEncounter.Day) delay %= WildEncounter.Day;
                if (!v.Outside || v.Pose.Action == WildAction.Rest && v.Pose.Effort == 1)
                {
                    int home = Entrance(v, delay);
                    if (home != delay) { delay = home; rate = NormalPace; }
                }
                var next = Beside(v, new WildEncounter(old.Range, old.Slot, delay, rate, turn, lift, pressure.Hold), nudges[j]);
                if (advance != 0 || next.Push != old.Push || next.Aside || old.Aside)
                {
                    bool outside = v.Route.ObserveSlot(WildEncounter.Clock(Clock, delay), old.Slot, out _, out var pose);
                    visits[j] = new Visit(v.Route, next, next.Place(pose), outside);
                }
                if (next.Quiet) continue;
                // Reserve the second half for real changes of pace.
                if (old.Quiet && delay == 0 && next.Push == 0 && changed + keep >= WildRecords.Limit / 2) continue;
                changes[changed++] = next;
            }
        }

        bool Settled(in Visit v, int delay, int desired)
        {
            bool outside = v.Route.ObserveSlot(WildEncounter.Clock(Clock, delay), v.Old.Slot, out _, out var pose);
            if (outside && (pose.Action != WildAction.Rest || pose.Effort < 1)) return false;
            bool due = v.Route.ObserveSlot(WildEncounter.Clock(Clock, desired), v.Old.Slot, out _, out var home);
            return !outside ? !due : due && home.Action == WildAction.Rest && home.Effort == 1 &&
                   home.At.Equals(pose.At) && home.Forward.Equals(pose.Forward);
        }

        bool StepFree(in Visit v, float start, int advance)
        {
            float at = WildEncounter.Clock(start, -advance);
            // Backing out of the mouth takes a walker home to its bed.
            if (!v.Route.ObserveSlot(at, v.Old.Slot, out _, out var pose))
                return advance > 0 || v.Outside && v.Pose.Action == WildAction.Outward;
            pose = v.Old.Place(pose);
            if (advance < 0 && (pose.Action != v.Pose.Action || pose.Travel > v.Pose.Travel)) return false;
            if (v.Outside && pose.At.Equals(v.Pose.At) && pose.Forward.Equals(v.Pose.Forward)) return true;
            if (!ClearLane(v, pose, advance)) return false;
            var next = new WildSpace(v.Route.Species, pose);
            for (var id = BodyId.Seat0; id <= BodyId.Tideglass; ++id)
            {
                var b = this[id];
                if (!Present(id, b) || !next.Overlaps(b.Y, Height(id))) continue;
                float span = next.Radius + Radius(id);
                float square = next.Offset(b.Position).Squared;
                if (square >= span * span) continue;
                if (v.Outside && v.Space.Overlaps(b.Y, Height(id)) &&
                    Sqrt(square) - next.Radius >= v.Space.Offset(b.Position).Length - v.Space.Radius) continue;
                if (Open(next, b, id)) return false;
            }
            return true;
        }
    }
}
