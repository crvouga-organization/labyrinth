using System;
using Labyrinth.Contracts;
using Labyrinth.Motion;

namespace Labyrinth.Player
{
    // A seller has an assigned place. Only a visible visitor or an
    // actual conversation takes their attention away from their work.
    internal static class CounterWork
    {
        internal static int Customer(in Spot spot, int index, float height, PlaySnapshot view, SpearSpace walls)
        {
            Point at = spot.PersonAt;
            float nearest = 5 * 5;
            int found = -1;
            for (int seat = 0; seat < view.Crew.Count; ++seat)
            {
                var p = view.Crew[seat];
                if (!p.Active) continue;
                bool talking = view.Hunt != null && view.Hunt.Crew[seat].Speaker == index;
                Point delta = p.Position - at;
                if ((!talking && (delta.Squared >= nearest || delta.Dot(spot.Facing) < 0)) ||
                    !walls.InSight(at, spot.Y + height * .936f, p.Position, p.Y + 1.5f) ||
                    view.HuntPlan?.Hut != null && spot.Arg == (byte)Person.Sedge &&
                    view.HuntPlan.Built.Crosses(at, spot.Y + height * .936f, p.Position, p.Y + 1.5f, view.Hunt, view.Hunt.Ticks)) continue;
                if (talking) return seat;
                found = seat;
                nearest = delta.Squared;
            }
            return found;
        }

        internal static BodyInput Observe(in Spot spot, ulong face, double seconds,
                                          in FootSupport left, in FootSupport right,
                                          Point visitor = default, bool speaking = false, float voice = 0)
        {
            Point at = spot.PersonAt;
            var body = new BodyInput(at, spot.Y, spot.Facing.Yaw, default, left, right)
            {
                Life = Condition.Awake, Gaze = spot.Facing * 4, Speaking = voice
            };
            if (spot.InShop) body.Work = new HandWork((Person)spot.Arg, face, 0, false);
            if (visitor.Squared > .0001f)
            {
                float turn = visitor.Yaw - body.Yaw;
                body.Gaze = visitor;
                body.Yaw += Rules.Clamp(MathF.Atan2(MathF.Sin(turn), MathF.Cos(turn)), -.58f, .58f);
                body.Cheer = speaking ? .7f : .35f;
                return body;
            }
            if (!spot.InShop) return body;

            // Work in short batches. The address determines the job and
            // the person determines its pace. Distant figures rejoin the
            // same stroke when they come back into view.
            double time = seconds + 13 * Rules.Unit(face, 0x4652);
            float period = 8 + 4 * Rules.Unit(face, 0x4653);
            long batch = (long)Math.Floor(time / period);
            float within = (float)(time - batch * period);
            float until = period * (.5f + .32f * Rules.Unit(face, unchecked((ulong)batch)));
            if (within >= until)
            {
                // Look up from the work and glance along the service aisle.
                body.Gaze = spot.Facing * 3 + spot.Facing.Right * ((batch & 1) == 0 ? 1.12f : -1.12f);
                return body;
            }
            var (rate, side) = (Person)spot.Arg switch
            {
                Person.Smith => (.53f, .09f),
                Person.Healer => (1.04f, -.04f),
                Person.Builder => (.87f, .08f),
                _ => (.72f, -.08f)
            };
            body.Gaze = spot.Facing * .48f + spot.Facing.Right * (side * body.Work.Leading);
            body.Work = new HandWork((Person)spot.Arg, face, within * rate, true);
            return body;
        }
    }
}
