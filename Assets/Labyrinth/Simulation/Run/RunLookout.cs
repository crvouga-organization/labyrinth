using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.Simulation
{
    public sealed partial class Expedition
    {
        // Search the table from the deck. The rungs are reached only
        // through the opening above or the clear lane at the foot.
        RunHint AtLookout(TimberLookout tower, int seat, Point face, out float range)
        {
            Sailor p = crew[seat];
            Point local = tower.Local(p.Position);
            bool above = tower.Above(p.Y);
            range = float.MaxValue;
            var feet = this[(BodyId)seat];
            if (!feet.On(above ? Support.Other : Support.Ground)) return RunHint.None;
            if (above)
            {
                if (!tower.Over(p.Position) || Abs(p.Y - tower.Deck) > .1f) return RunHint.None;
                Point d = tower.Desk - p.Position;
                if (d.Squared < Harbor.Reach * Harbor.Reach && d.Dot(face) > .45f * d.Length &&
                    contacts.Clear(p.Position, p.Y + 1.56f, tower.Desk, tower.Deck + TimberLookout.Work + .08f, .03f))
                {
                    range = d.Squared;
                    return At(plan.Spots[tower.Index], tower.Index, Of(seat), false);
                }
                if (Abs(local.Z - TimberLookout.Landing) > .37f || face.Dot(tower.Forward) < .65f)
                    return RunHint.None;
            }
            else if (Abs(p.Y - tower.Floor) > .35f || Abs(local.Z - TimberLookout.Foot) > .39f ||
                     face.Dot(tower.Forward) > -.65f) return RunHint.None;
            if (Abs(local.X) > .36f) return RunHint.None;
            // Looking down at gear by the opening gives a nearby pickup
            // priority over the climb. Looking out takes the ladder.
            range = above && p.Pitch < -.7f ? Harbor.Reach * Harbor.Reach :
                (p.Position - (above ? tower.Head : tower.Toe)).Squared;
            Point exit = above ? tower.Toe : tower.Head;
            for (int k = 0; k < Rules.Crew; ++k)
            {
                if (k == seat || !crew[k].Occupied) continue;
                var other = this[(BodyId)k];
                if (tower.OccupiedBy(Of(k)) ||
                    other.Active && tower.Above(other.Y) != above && other.Position.Distance(exit) < 2 * Mechanics.SailorRadius + .08f)
                    return RunHint.Crowded;
            }
            return RunHint.Climb;
        }

        // Both directions use the tower's original spot index. Once
        // aligned, the inclined ladder gives the feet continuous motion
        // inwards going up and outwards going down, also after a reload.
        Body ClimbLookout(TimberLookout tower, int seat, Body start)
        {
            int duration = run.Haul[seat], elapsed = duration - Of(seat).Climb;
            const int align = TimberLookout.Alignment;
            bool down = elapsed <= align + 1 ? tower.Above(start.Y) :
                elapsed >= duration - align ? !tower.Above(start.Y) : start.Velocity.Dot(tower.Forward) > 0;
            tower.Climb(TimberLookout.Progress(elapsed, duration, down), out Point at, out float y);
            if (elapsed < align)
            {
                float k = 1f / (align - elapsed);
                at = start.Position + (at - start.Position) * k;
                y = start.Y + (y - start.Y) * k;
            }
            // The uphill and downhill weight transfers strike the same
            // wood, even when the horizontal distance travelled is tiny.
            var flight = tower.Ladder;
            bool grip = down ? elapsed > align &&
                TimberLookout.Across(flight, start.Position, start.Y) > TimberLookout.Brace &&
                TimberLookout.Across(flight, at, y) <= TimberLookout.Brace :
                elapsed + 1 == TimberLookout.Plant;
            if (grip)
            {
                tower.FirstGrip(down, new CrewReach((ulong)seat).Height, out var hand, out float high);
                Tell(VoyageEventKind.Foot, hand, high, seat, value: .84f);
            }
            int Crossed(float height) => (int)System.MathF.Floor((height - flight.Bottom - flight.Radius) / flight.Step);
            int before = Crossed(start.Y), after = Crossed(y), rung = System.Math.Max(before, after);
            if (before != after && rung > 0 && rung <= flight.Count && (rung & 1) != 0)
            {
                float level = flight.Bottom + flight.Level(rung - 1);
                Tell(VoyageEventKind.Foot, flight.Axis(level), level + flight.Radius, seat, value: 2.2f);
            }
            return new Body(at, y, start.Yaw, (at - start.Position) * Rules.Hz, (y - start.Y) * Rules.Hz, Support.Other);
        }

        // Side and rear rails stop movement. The front rail has a gap
        // wide enough to step out through, even without taking the ladder.
        Point AlongRail(TimberLookout tower, Body b, Point velocity, float radius)
        {
            if ((tower.Center - b.Position).Squared > 16) return velocity;
            // A late arrival waits clear of the exit until the climber steps off.
            for (int k = 0; k < Rules.Crew; ++k)
                if (tower.OccupiedBy(Of(k)))
                    velocity = GuardianContacts.Slide(b.Position - (tower.Above(b.Y) ? tower.Head : tower.Toe),
                        velocity, radius + Mechanics.SailorRadius + .08f, true);
            if (Abs(b.Y - tower.Deck) > .18f || !tower.Over(b.Position)) return velocity;
            var at = tower.Local(b.Position);
            float across = velocity.Dot(tower.Forward.Right), ahead = velocity.Dot(tower.Forward);
            float rail = TimberLookout.Rail - TimberLookout.RailRadius - radius;
            float side = at.Z > rail ? TimberLookout.Gap - radius : rail;
            float front = Abs(at.X + across * Rules.Seconds) > TimberLookout.Gap - radius ? rail : float.MaxValue;
            if (Abs(at.X + across * Rules.Seconds) > side && across * at.X >= 0) across = 0;
            float next = at.Z + ahead * Rules.Seconds;
            if (next > front && ahead > 0 || next < TimberLookout.TableLip + radius && ahead < 0) ahead = 0;
            return tower.Forward * ahead + tower.Forward.Right * across;
        }

        Body WatchFloor(TimberLookout tower, int seat, Body start, Body result)
        {
            bool lands = start.Y + .025f >= tower.Deck && result.Y <= tower.Deck + .002f &&
                result.Vertical <= 0 && tower.Over(result.Position);
            if (seat >= 0 && start.Vertical < -5 && (lands || result.Support != Support.None && result.Vertical > start.Vertical * .5f))
                Fell(seat, start.Vertical);
            return lands ? new Body(result.Position, tower.Deck, result.Yaw, result.Velocity, 0, Support.Other) : result;
        }
    }
}
