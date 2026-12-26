using System;
using Labyrinth.Contracts;

namespace Labyrinth.Life
{
    public sealed partial class Village
    {
        const float Shoulder = 0.265f, Hip = 0.33f, Basket = 0.05f;

        static float Face(ref Motion m, Point target, float rate)
        {
            Point d = target - m.Position;
            m.Gaze = target;
            if (d.Squared < 0.00001f) return 0;
            float angle = d.Yaw - m.Yaw;
            float turn = MathF.Atan2(MathF.Sin(angle), MathF.Cos(angle));
            float yaw = m.Yaw + Rules.Clamp(turn, -rate * Dt, rate * Dt);
            m.Yaw = MathF.Atan2(MathF.Sin(yaw), MathF.Cos(yaw));
            return MathF.Abs(turn);
        }

        static float Wrap(float x) => x - MathF.Floor(x);

        void Support(ref Motion m, Home home, int load)
        {
            Surface s = island.Sample(m.Position);
            m.Y = ground.Floor(m.Position, s, home, out m.Surface);
            m.Wetness = Weather.Wetness(s, m.Surface);
            m.Pressure = (1 + load / 67f) * (1 + 0.16f * m.Speed + 0.12f * MathF.Abs(m.Slope));
            m.Effort = Rules.Clamp(0.32f * m.Speed + load * 0.021f + m.Speed *
                                   (MathF.Max(0, m.Slope) + m.Wetness * 0.10f), 0, 1);
        }

        void Rest(ref Motion m, Home home, int kg)
        {
            m.Velocity = default;
            m.RiseSpeed = m.Slope = 0;
            Support(ref m, home, kg);
        }

        ReadOnlySpan<Neighbour> Nearby(Source source, int id, Motion body, float radius, bool reaching = false)
        {
            int n = 0;
            void Observe(Point p, float y, float width, bool moving)
            {
                float d = (body.Position - p).Squared;
                if (d > 16 || MathF.Abs(body.Y - y) > 1.7f) return;
                if (d > 1 && !ground.Visible(body.Position, body.Y + 0.85f, p, y + 0.85f)) return;
                neighbours[n++] = new Neighbour(p, width + radius + 0.06f, moving);
            }
            foreach (var r in before)
                if (source != Source.Resident || r.Id != id)
                    Observe(r.Position, r.Y, Shoulder + (r.LoadKg > 0 ? Basket : 0), r.Moving);
            foreach (var e in priorSheep)
                if (source != Source.Sheep || e.Id != id)
                    Observe(e.Position, e.Y, Hip, e.Motion.Moving);
            if (source == Source.Resident)
            {
                ref readonly var person = ref before[id];
                float room = StreetPassage.Radius(person);
                foreach (var s in visitors)
                {
                    if (!s.Online || s.Life == Condition.Dead || !StreetPassage.Overlaps(person, s.Y, s.Y + 1.76f))
                        continue;
                    float d = (body.Position - s.Position).Squared;
                    if (d <= 16 && (d <= 1 || ground.Visible(body.Position, body.Y + .85f, s.Position, s.Y + .85f)))
                        neighbours[n++] = new Neighbour(s.Position, room + .335f, s.Moving);
                }
                if (!reaching && BesideGlass(person))
                {
                    float d = (body.Position - glass.Position).Squared;
                    if (d <= 16 && (d <= 1 || ground.Visible(body.Position, body.Y + .85f, glass.Position, glass.Y)))
                        neighbours[n++] = new Neighbour(glass.Position, room + Harbor.CargoRadius, glass.Grip != Grip.Free);
                }
            }
            else
            {
                foreach (var s in visitors)
                    if (s.Online && s.Life != Condition.Dead)
                        Observe(s.Position, s.Y, .335f, s.Moving);
            }
            return neighbours.AsSpan(0, n);
        }

        // Intention and gait share the *resolved* step. Losing traction, turning
        // into a doorway or lifting a sack changes both spacing and foot sounds.
        void Move(Source source, int id, ref Motion m, Footpath path, Point next, float stride, int kg, Home home)
        {
            Point delta = next - m.Position;
            m.Velocity = delta * Hz;
            float y = m.Y;
            m.Position = next;
            Support(ref m, home, kg);
            m.RiseSpeed = (m.Y - y) * Hz;
            float distance = MathF.Sqrt(delta.Squared + (m.Y - y) * (m.Y - y));
            float cycle = path.Gait + distance * (1 + 0.026f * kg + 0.06f * m.Wetness) / stride;
            if ((int)(path.Gait * 2) != (int)(cycle * 2))
                Cue(source, id, LifeCue.Step, m, m.Pressure * (0.46f + 0.10f * m.Wetness), kg);
            m.Phase = path.Gait = Wrap(cycle);
        }

        // Metres over which a walker trusts the way when a single step will not go.
        const float Sliver = .12f;

        // Good ground within a stride. Looking for it at every length keeps it
        // in reach from the middle of the sliver as well, so nobody stops there.
        bool Stride(Point at, Point next, Point heading, float most, float radius, int owner, Home home)
        {
            // A longer stride may land on top of a log. The actual step
            // must still leave the body clear of the wood on the way up.
            if (IslandRelief.For(island).TimberBlocks(at, ground.Height(at) + .22f,
                    next, ground.Height(next) + .22f, radius, 1.54f)) return false;
            for (int i = 1; i <= 6 && i * Sliver / 6 <= most; i++)
                if (ground.Clear(at, at + heading * (i * Sliver / 6), radius, owner, home)) return true;
            return false;
        }

        bool Travel(Source source, int id, ref Motion m, Footpath path, Point goal, float reach,
                    float pace, float stride, int kg = 0, Home home = default, bool urgent = false)
        {
            bool privateWay = home.Outward.Squared > 0;
            int owner = privateWay ? home.Plot : -1;
            float radius = source == Source.Sheep ? Hip : Shoulder + (kg > 0 ? Basket : 0);
            float remaining = m.Position.Distance(goal);
            if (remaining <= reach && m.Speed < 0.115f)
            {
                Rest(ref m, home, kg);
                path.Reset();
                return true;
            }
            float burden = 1 / (1 + kg * 0.026f);
            float levelPace = pace * burden * (1 - 0.12f * m.Wetness);
            bool reaching = source == Source.Resident && glass.Grip == Grip.Free && minds[id].Pursuing &&
                            goal.Equals(minds[id].Treasure) && BesideGlass(before[id]) &&
                            goal.Distance(glass.Position) <= .24f;
            var crowd = Nearby(source, id, m, radius, reaching);
            if (!goal.Equals(path.Goal)) { path.Reset(); path.Goal = goal; }
            if (path.Replan > 0) path.Replan--;
            if (path.Retry > 0) path.Retry--;
            if (privateWay)
            {
                // The measured turn also lives in the saved path. Keep the
                // completed leg on reload and while waiting for company.
                if (path.Waiting)
                {
                    path.Index = path.Count = 0;
                    if (home.Fitted) path.Points[path.Count++] = home.Turn;
                    path.Points[path.Count++] = goal;
                }
                // A bedroom turn at an endboard can have only a few
                // millimetres to spare. Finish the leg in both directions.
                if (path.Index + 1 < path.Count && m.Position.Distance(path.Points[path.Index]) < .001f)
                {
                    // A pause beside the opening lasts until both shoulders
                    // will fit on the way back into the lane.
                    if (path.Index > 0 && path.Points[path.Index - 1].Equals(path.Points[path.Index + 1]) &&
                        (!Neighbour.Clear(crowd, m.Position, path.Points[path.Index + 1], .03f) ||
                         !Neighbour.Clear(crowd, path.Points[path.Index + 1], goal, .03f)))
                    {
                        Face(ref m, home.Door, 4.35f);
                        Wait(source, id, ref m, path, home, kg);
                        return false;
                    }
                    path.Index++;
                }
                if (home.Fitted && goal.Equals(home.Approach) && path.Index + 1 == path.Count &&
                    !Neighbour.Clear(crowd, m.Position, goal, .03f))
                    YieldDoor(home, m, path, crowd, radius);
            }
            else
            {
                while (path.Index + 1 < path.Count && m.Position.Distance(path.Points[path.Index]) < 0.065f)
                    path.Index++;
                bool obstructed = path.Waiting;
                if (!obstructed)
                {
                    Point lead = path.Points[path.Index] - m.Position;
                    Point ahead = m.Position + lead.Unit * MathF.Min(2.35f, lead.Length);
                    obstructed = (path.Replan == 0 && !Neighbour.Clear(crowd, m.Position, ahead, 0.035f)) ||
                                 path.Stalled > 9 || !ground.Clear(m.Position, ahead, radius);
                }
                if (obstructed && path.Retry == 0)
                {
                    if (!search.Plan(path, m.Position, goal, reach, radius, crowd, levelPace))
                    {
                        path.Retry = 12 + id % 7;
                        m.Gaze = goal;
                    }
                    path.Replan = 8;
                }
            }

            if (path.Waiting)
            {
                Wait(source, id, ref m, path, home, kg);
                return false;
            }
            // A free rail is the destination for an observed claim. Keep
            // room for the legs on the last step without adding a passing
            // lane around the very thing the resident must touch.
            if (reaching)
            {
                neighbours[crowd.Length] = new Neighbour(glass.Position, Harbor.CargoRadius + .25f, false);
                crowd = neighbours.AsSpan(0, crowd.Length + 1);
            }
            Point toward = path.Points[path.Index] - m.Position;
            float distance = toward.Length;
            Point heading = toward.Unit;
            float turn = Face(ref m, path.Points[path.Index], urgent ? 6 : 4.35f);
            m.Slope = privateWay ? 0 : (ground.Height(m.Position + heading * 0.50f) - m.Y) * 2;
            float grade = MathF.Sqrt(1 + m.Slope * m.Slope) + 0.45f * MathF.Max(0, m.Slope)
                          + (1 - burden) * MathF.Max(0, -m.Slope);
            float speed = levelPace / grade;
            foreach (var other in crowd)
            {
                Point d = other.At - m.Position;
                if (d.Dot(heading) <= 0 || MathF.Abs(d.Dot(heading.Right)) > other.Space + 0.29f) continue;
                float gap = MathF.Max(0, d.Length - other.Space);
                speed *= MathF.Min(1, 0.52f + 0.69f * gap);
                if (gap < 0.85f && !other.Moving) m.Gaze = other.At;
            }
            if (path.Index + 1 == path.Count) speed = MathF.Min(speed, distance * 4.5f);
            float desired = speed * Rules.Clamp((1.45f - turn) * 1.15f, 0, 1);
            float acceleration = source == Source.Sheep ? 5 : Footpath.Acceleration;
            float step = MathF.Min(distance, (m.Speed + Rules.Clamp(desired - m.Speed, -3.5f * Dt, acceleration * Dt)) * Dt);
            // At a bend the previous body heading can still point into a wall.
            // Follow the certified edge if it is ahead. Never cut a corner or
            // use another resident's private opening.
            Point direction = Point.Forward(m.Yaw);
            // Keep the first stride of a turn on the certified leg.
            if (privateWay && direction.Dot(heading) > 0) direction = heading;
            Point next = m.Position + Neighbour.Room(crowd, m.Position, direction * step);
            if (!ground.Clear(m.Position, next, radius, owner, home) || direction.Dot(heading) < 0.5f)
            {
                next = m.Position + Neighbour.Room(crowd, m.Position, heading * step);
                // From rest a step is a few millimetres, and on a sliver of bad
                // ground each of them can fail where a stride does not. Look for
                // another way first. Stride on when there was none for a while, or
                // from the middle of the sliver.
                if (direction.Dot(heading) < 0 || !ground.Clear(m.Position, next, radius, owner, home) &&
                    (path.Stalled <= 2 * Hz && ground.Clear(m.Position, m.Position, radius, owner, home) ||
                     !Stride(m.Position, next, heading, distance, radius, owner, home)))
                    next = m.Position;
            }
            if (next.Distance(m.Position) < 0.0002f && turn < 0.65f && remaining > reach)
            {
                Wait(source, id, ref m, path, home, kg);
                return false;
            }
            Move(source, id, ref m, path, next, stride, kg, home);
            path.Stalled = 0;
            return false;
        }

        void Wait(Source source, int id, ref Motion m, Footpath path, Home home, int kg)
        {
            Rest(ref m, home, kg);
            if (++path.Stalled == Hz) Cue(source, id, LifeCue.Blocked, m, 0.30f, kg);
        }
    }
}
