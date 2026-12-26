using System;
using System.Numerics;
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
            bool home = spot.Arg == (byte)Person.Sedge && view.HuntPlan?.Hut != null && view.Hunt != null;
            if (home && view.Hunt.Host.Rest > 0) return -1;
            var cart = view.Hunt == null ? null : view.HuntPlan?.Keeper(spot);
            Point at = home ? view.Hunt.Location(spot) : spot.PersonAt;
            Point front = home ? Point.Forward(view.Hunt.Host.Facing(view.HuntPlan.Hut)) : spot.Facing;
            float eye = spot.Y + height * .936f;
            if (cart != null)
            {
                byte state = view.Hunt.Spots[index];
                at = cart.At(state);
                front = cart.Facing(state, view.Clock, view.Hunt.Surge);
                eye = cart.Floor(at) + Peddler.Eye(state);
            }
            float nearest = 5 * 5;
            int found = -1;
            for (int seat = 0; seat < view.Crew.Count; ++seat)
            {
                var p = view.Crew[seat];
                if (!p.Active) continue;
                bool talking = view.Hunt != null && view.Hunt.Crew[seat].Speaker == index;
                Point delta = p.Position - at;
                if ((!talking && (delta.Squared >= nearest || delta.Dot(front) < 0)) ||
                    !walls.InSight(at, eye, p.Position, p.Y + 1.5f) ||
                    (home || cart != null) && view.HuntPlan.Built.Crosses(at, eye, p.Position, p.Y + 1.5f, view.Hunt, view.Hunt.Ticks)) continue;
                if (talking) return seat;
                found = seat;
                nearest = delta.Squared;
            }
            return found;
        }

        // The same observer serves a moving visitor, a returning guest
        // and an undisturbed day viewed from outside the hut. The feet
        // stay in the aisle during the roll onto the mattress.
        internal static BodyInput AtHome(WoodlandHut home, HutLife before, HutLife now, int ticks, float alpha,
            double seconds, Point visitor = default, bool speaking = false, float voice = 0)
        {
            Point start = before.Feet(home), change = now.Feet(home) - start;
            Point at = start + change * alpha;
            var board = new FootSupport(at, home.Deck);
            float yaw = now.Facing(home);
            Point pace = ticks > 0 ? change * (Rules.Hz / (float)ticks) : default;
            var body = new BodyInput(at, home.Deck, yaw, pace, board, board)
            {
                Life = Condition.Awake, Gaze = Point.Forward(yaw), Speaking = voice
            };
            if (now.Rest > 0 || before.Rest > 0)
            {
                body.Bed = BedSupport.AtHut(home);
                body.BedPhase = before.Rest + (now.Rest - before.Rest) * alpha;
                return body;
            }
            if (pace.Squared > 0)
            {
                float a = before.Phase;
                if (before.Returning != now.Returning) a = 3 - a;
                float cycle = a + (now.Phase - a) * alpha;
                body.WalkCycle = cycle - MathF.Floor(cycle);
                body.Gaze = pace.Unit;
                return body;
            }
            if (visitor.Squared > .0001f)
            {
                Attend(ref body, visitor, speaking);
                return body;
            }

            static Vector3 On(Point p, float y) => new Vector3(p.X, y, p.Z);
            float t = (float)(seconds % 90);
            Point front = home.Front;
            if (now.Step == HutLife.Shelf && !now.Returning)
            {
                // Count the hanging spoons on either side of the empty
                // hook. Look across the gap before reaching out to feel
                // the next bowl, without ever plucking one off the rail.
                float scan = .5f + .5f * MathF.Sin(t * 2.65f);
                Point cup = home.Spoon(1);
                body.Pitch = -.23f;
                body.Gaze = cup + (home.Spoon(3) - cup) * scan - at;
                body.Handles = new Handholds(
                    On(home.Spoon(3) + front * (.030f + .15f * (1 - scan)), home.Deck + WoodlandHut.SpoonY(3)),
                    On(cup + front * (.030f + .15f * scan), home.Deck + WoodlandHut.SpoonY(1)));
            }
            else if (now.Step == 0)
            {
                // Two hands at the actual mortar, then a pause to check
                // the open doorway. Nothing appears in her hands at rest.
                float beat = (float)(seconds % 9.25);
                if (beat > 6.8f)
                {
                    body.Gaze = home.At(0, WoodlandHut.Depth) - at;
                    return body;
                }
                float rub = MathF.Sin(beat * 5.8f);
                var rim = home.Bowl - front.Right * .121f - front * .069f;
                float top = home.Deck + WoodlandHut.Bench;
                body.Pitch = -.58f;
                body.Gaze = home.Bowl - at;
                body.Handles = new Handholds(
                    On(rim - front * (.014f * rub), top + .126f),
                    On(home.Pestle + (home.Bowl - home.Pestle) * (.12f + .10f * rub),
                       top + WoodlandHut.PestleY - .012f * rub));
            }
            return body;
        }

        internal static void Attend(ref BodyInput body, Point visitor, bool speaking)
        {
            float turn = visitor.Yaw - body.Yaw;
            body.Gaze = visitor;
            body.Yaw += Rules.Clamp(MathF.Atan2(MathF.Sin(turn), MathF.Cos(turn)), -.58f, .58f);
            body.Cheer = speaking ? .7f : .35f;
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
                Attend(ref body, visitor, speaking);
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
