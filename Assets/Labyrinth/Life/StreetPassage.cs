using System;
using Labyrinth.Contracts;

namespace Labyrinth.Life
{
    // The lane search can tuck an elbow through a doorway. Two people
    // meeting in the street need room for a planted foot and a greeting.
    // Keep that space through a turn or a change of work.
    public static class StreetPassage
    {
        public static float Radius(in Resident person) => .30f * person.Identity.Height;

        public static bool Overlaps(in Resident person, float bottom, float top) =>
            bottom < person.Y + person.Identity.Height && top > person.Y;
    }

    public sealed partial class Village
    {
        // This step's observation from the voyage. An inactive observation
        // replaces it whenever the coffer is shut or the item has been banked.
        CargoObservation glass;
        readonly (int seat, Point pressure, float separation)[] approaches;

        // One observation per person for the approaching solve only.
        // Stronger contact takes precedence, with seat order breaking ties.
        public void Approach(int id, int seat, Point pressure, float separation)
        {
            if ((uint)id >= people.Length || seat < -1 || seat >= Rules.Crew || !pressure.Finite ||
                !Rules.Finite(separation) || separation < 0)
                throw new ArgumentOutOfRangeException();
            if (pressure.Squared > approaches[id].pressure.Squared) approaches[id] = (seat, pressure, separation);
        }

        // A repeated turn records a waiting place between the out and
        // return legs. The normal step solver follows these bends, including
        // after reload. The next leg starts when both shoulders will clear.
        static void WaitBeside(Footpath path, Point turn, Point wait, Point exit, bool atTurn)
        {
            path.Count = 4;
            path.Index = atTurn ? 1 : 0;
            path.Points[0] = path.Points[2] = turn;
            path.Points[1] = wait;
            path.Points[3] = exit;
        }

        // A customer already inside cannot pass a returning householder
        // head-on. Back out to the actual street approach and leave the
        // threshold to them. Only the observed, occupied leg is reserved.
        void YieldEntry(Home home, Motion m, Footpath path, ReadOnlySpan<Neighbour> crowd, float radius)
        {
            Point turn = home.Turn, anchor = home.Approach;
            if (Neighbour.Clear(crowd, m.Position, turn, .03f)) return;
            Point across = home.Outward.Right;
            foreach (var other in crowd)
            {
                float depth = home.Depth(other.At);
                if (depth <= home.Depth(m.Position) || depth > home.Depth(turn) + other.Space ||
                    MathF.Abs((other.At - home.Door).Dot(across)) > other.Space + .03f ||
                    !ground.Visible(m.Position, m.Y + .96f, other.At, ground.Height(other.At) + .96f)) continue;
                if (!ground.Clear(m.Position, anchor, radius, home.Plot, home) ||
                    !Neighbour.Clear(crowd, m.Position, anchor, .03f)) return;

                float sign = (other.At - home.Door).Dot(across) > 0 ? -1 : 1;
                for (int i = 0; i < 2; ++i, sign = -sign)
                {
                    Point aside = anchor + across * (sign * MathF.Max(1, other.Space + .23f));
                    if (!ground.Clear(anchor, aside, radius) || !ground.Clear(aside, anchor, radius) ||
                        !Neighbour.Clear(crowd, anchor, aside, .03f)) continue;
                    WaitBeside(path, anchor, aside, turn, m.Position.Distance(anchor) < .065f);
                    path.Points[path.Count++] = home.Bed;
                    return;
                }
            }
        }

        // Separate beds can feed the same narrow turn. Before two
        // shoulders meet, give the person nearer that turn room to pass.
        // Both walkers see the same previous positions. A crowded save
        // can resume here too, even if both have already stopped.
        void ShareTurn(int id, Home home, Motion m, Footpath path, ReadOnlySpan<Neighbour> crowd, float radius)
        {
            Point turn = home.Turn;
            float distance = m.Position.Distance(turn);
            if (distance > 1.1f || Neighbour.Clear(crowd, m.Position, turn, .035f)) return;
            foreach (ref readonly var mate in before.AsSpan())
            {
                if (mate.Id == id || mate.Errand != Errand.Leave || mate.Home.Plot != home.Plot ||
                    !mate.Home.Turn.Equals(turn) || mate.Position.Distance(m.Position) > 1.5f) continue;
                float ahead = distance - mate.Position.Distance(turn);
                if (ahead < 0 || ahead == 0 && mate.Id > id ||
                    !ground.Visible(m.Position, m.Y + .96f, mate.Position, mate.Y + .96f)) continue;

                // Stop on the approach if there is space. Back down
                // the bed leg if a shoulder would still block the turn.
                float room = radius + Shoulder + (mate.LoadKg > 0 ? Basket : 0) + .06f;
                Point wait = distance < room + .23f ? turn + (home.Bed - turn).Unit * (room + .27f) : m.Position;
                if (!ground.Clear(m.Position, wait, radius, home.Plot, home) ||
                    !ground.Clear(wait, turn, radius, home.Plot, home) ||
                    !Neighbour.Clear(crowd, m.Position, wait, .03f)) continue;
                WaitBeside(path, turn, wait, home.Approach, true);
                return;
            }
        }

        // Only one person fits between the jambs. Someone leaving a
        // furnished house can step back, wait off the line of the door
        // and return to the opening after the incoming person passes.
        // The bends use the usual saved path and the usual foot solver.
        void YieldDoor(Home home, Motion m, Footpath path, ReadOnlySpan<Neighbour> crowd, float radius)
        {
            Point across = home.Outward.Right;
            float depth = home.Depth(m.Position);
            if (depth < home.Depth(home.Approach) + .10f) return;
            // Clear the leaf before stepping aside in a shop. A caller
            // still needs the aisle from the inside turn to the counter.
            float inset = MathF.Max(home.ServiceSide != 0 ? home.Depth(home.Turn) : 1.14f, depth);
            Point turn = home.Door - home.Outward * inset;
            foreach (var other in crowd)
            {
                Point offset = other.At - home.Door;
                float flank = offset.Dot(across), along = -offset.Dot(home.Outward);
                if (along >= depth || along < home.Depth(home.Approach) - other.Space ||
                    MathF.Abs(flank) >= other.Space + .03f ||
                    !ground.Visible(m.Position, m.Y + .96f, other.At, ground.Height(other.At) + .96f)) continue;
                // Someone crossing the lane may leave before we reach the
                // sill. Keep our place until the stride is really blocked.
                if (along < 0 && path.Stalled < Hz / 2) continue;
                if (!ground.Clear(m.Position, turn, radius, home.Plot, home)) return;
                float side = home.ServiceSide != 0 ? -home.ServiceSide : flank < 0 ? 1 : -1;
                for (int i = 0; i < 2; ++i, side = -side)
                {
                    Point wait = turn + across * (side * MathF.Max(1, other.Space + .22f));
                    if (!ground.Clear(turn, wait, radius, home.Plot, home) ||
                        !ground.Clear(wait, turn, radius, home.Plot, home) ||
                        !Neighbour.Clear(crowd, turn, wait, .03f)) continue;
                    WaitBeside(path, turn, wait, home.Approach, m.Position.Distance(turn) < .065f);
                    return;
                }
            }
        }

        // The planted foot leads the hips. Contact can already slow a
        // sailor a full stride from the resident. A millimetre absorbs
        // rounding in the settled pose. A retreat cancels the invitation.
        internal bool StillApproaching(in Resident person, Point at, float eye, Point pressure, float separation) =>
            pressure.Dot(person.Position - at) > 0 && Seen(person, at, eye, separation + .001f);

        bool GiveWay(ref Resident r, Mind m)
        {
            var (seat, pressure, separation) = approaches[r.Id];
            if (pressure.Squared == 0 || m.Pursuing || r.Load == Goods.Tideglass ||
                glass.Present && glass.Grip == Grip.Resident && glass.Holder == r.Id) return false;

            // Check the settled pose and the actual line of sight. A wall,
            // a turn away or a retreat can have removed the conflict.
            Point at;
            float y;
            if (seat < 0)
            {
                if (!BesideGlass(r)) return false;
                at = glass.Position;
                y = glass.Y;
            }
            else
            {
                var s = visitors[seat];
                if (!s.Active || !StreetPassage.Overlaps(r, s.Y, s.Y + 1.76f)) return false;
                at = s.Position;
                y = s.Y + 1.45f;
            }
            if (!StillApproaching(r, at, y, pressure, separation)) return false;

            // Prefer the near side of the incoming path. In a head-on
            // encounter step to one's right. Try the other side at an edge.
            float radius = Shoulder + (r.LoadKg > 0 ? Basket : 0);
            var crowd = Nearby(Source.Resident, r.Id, r.Motion, radius);
            Point normal = (r.Position - at).Unit;
            Point side = -normal.Right;
            if (pressure.Dot(side) > 0) side = -side;
            for (int i = 0; i < 2; i++, side = -side)
            {
                Point dir = (side + normal * .12f).Unit;
                Point space = r.Position + dir * .30f;
                if (!Neighbour.Clear(crowd, r.Position, space, 0) || !ground.Clear(r.Position, space, radius)) continue;
                float slope = (ground.Height(space) - r.Y) / .30f;
                float pace = MathF.Min(.90f, m.Pace * m.Tempo) * (1 - .12f * r.Wetness) /
                             ((1 + .026f * r.LoadKg) * MathF.Sqrt(1 + slope * slope));
                float speed = MathF.Min(pace, MathF.Max(0, r.Velocity.Dot(dir)) + Footpath.Acceleration * Dt);
                Point step = Neighbour.Room(crowd, r.Position, dir * (speed * Dt));
                Point next = r.Position + step;
                if (step.Squared < .0002f * .0002f || !ground.Clear(r.Position, next, radius)) continue;
                Face(ref r.Motion, at, 4.35f);
                r.Motion.Slope = slope;
                Move(Source.Resident, r.Id, ref r.Motion, m.Path, next, m.Stride, r.LoadKg, default);
                r.Job = m.Glance > 0 ? Job.Greet : Job.Walk;
                return true;
            }
            return false;
        }

        bool BesideGlass(in Resident person) => glass.Present && glass.Grip != Grip.Secured &&
            !(glass.Grip == Grip.Resident && glass.Holder == person.Id) &&
            StreetPassage.Overlaps(person, glass.Y - Harbor.CargoHalfHeight, glass.Y + Harbor.CargoHalfHeight);
    }
}
