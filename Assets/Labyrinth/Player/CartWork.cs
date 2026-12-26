using System;
using System.Numerics;
using Labyrinth.Contracts;
using Labyrinth.Motion;

namespace Labyrinth.Player
{
    internal static class CartWork
    {
        // The real pitch can slope away from the cart. Keep its level
        // sack fixed to the axle while the keeper walks on that slope.
        internal static BodyInput Observe(IIsland island, BodyMotion motion, Peddler cart, byte before, byte now,
            int ticks, float alpha, int clock, double seconds, int surge = 0, Point visitor = default, bool speaking = false, float voice = 0)
        {
            Point from = cart.At(before), d = cart.At(now) - from;
            Point at = from + d * alpha;
            Point front = cart.Facing(now, clock, surge);
            motion.Ground(island, at, front, out var left, out var right);
            var body = new BodyInput(at, cart.Floor(at), front.Yaw, ticks > 0 ? d * (Rules.Hz / (float)ticks) : default, left, right)
            {
                Life = Condition.Awake, Gaze = front, Speaking = voice
            };
            if (d.Squared > 0)
            {
                bool back = Peddler.Returning(now) || Peddler.Watching(now);
                float start = Peddler.Cycle(before, back);
                float phase = start + (Peddler.Cycle(now, back) - start) * alpha;
                body.WalkCycle = phase - MathF.Floor(phase);
                body.Yaw = d.Yaw;
                body.Gaze = d.Unit;
                return body;
            }
            var pitch = cart.Cart;
            if (cart.Flood && surge != 0 && Peddler.Home(now))
            {
                // The warning roar gives him time to reach and grasp the
                // pin rail, even when the surge comes up from behind him.
                Point rail = pitch.At + pitch.Facing.Right * Peddler.RailX + pitch.Facing * Peddler.SackZ;
                Vector3 Brace(float side)
                {
                    Point p = rail + front.Right * (.15f * side);
                    return new Vector3(p.X, pitch.Y + cart.Crib + Peddler.RailY + .018f, p.Z);
                }
                body.Handles = new Handholds(Brace(-1), Brace(1));
                body.Alarm = .63f;
                body.Pitch = -.32f;
                if (visitor.Squared > .0001f) body.Gaze = visitor;
                return body;
            }
            if (visitor.Squared > .0001f)
            {
                CounterWork.Attend(ref body, visitor, speaking);
                return body;
            }
            if (Peddler.Kneeling(now))
            {
                body.Pitch = -.52f;
                body.Kneel = .68f;
                return body;
            }
            if (Peddler.Watching(now)) body.Alarm = .45f;
            if (now != 0 || !cart.Binding(clock)) return body;

            // Close the binding around the neck. One hand holds the
            // standing part as the other draws the free end tight.
            Point knot = pitch.At + pitch.Facing.Right * Peddler.SackX + pitch.Facing * Peddler.SackZ;
            float top = pitch.Y + cart.Crib + Peddler.SackY + 1.40f * Peddler.SackSize;
            float tug = .5f + .5f * MathF.Sin((float)(seconds % 90) * 5.6f);
            Vector3 Tie(float side, float pull)
            {
                Point p = knot - front * (.083f + pull) + front.Right * side;
                return new Vector3(p.X, top + pull * .22f, p.Z);
            }
            body.Gaze = knot - at;
            body.Pitch = -.59f;
            body.Handles = new Handholds(Tie(-.054f, 0), Tie(.059f + tug * .065f, .085f * tug));
            return body;
        }
    }
}
