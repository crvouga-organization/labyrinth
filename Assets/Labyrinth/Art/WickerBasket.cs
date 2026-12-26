using System;
using Labyrinth.Contracts;

namespace Labyrinth.Art
{
    // Metres on the bearer used for the daily fittings. The rim is
    // oval. Both hands close over the long ends just inside the withy.
    public static class WickerBasket
    {
        public const float Bearer = 1.72f, Radius = .185f, Bow = 1.12f;
        public const float HalfWidth = Radius * Bow, Palm = HalfWidth - .008f;

        // Fractions of the bearer's height. Observers who cannot see
        // the skeleton use this mean hand position over a walking stride.
        public const float Forward = .235f, High = .62f;

        // The wicker's foot sits on bare planks. Leave that landing
        // clear between the split boards and the salted catch.
        public const float Depth = .17f, Inset = .43f;
        public const byte Tending = 3;

        public static bool Splitting(Harbor harbor, in ActorPose actor, out Point bench)
        {
            bench = default;
            if (actor.Pose != Tending || actor.LoadKg <= 0 || actor.Velocity.Squared > 0 ||
                MathF.Abs(actor.Body.Bottom - Harbor.Deck) > .04f || harbor.Wharf.Count == 0) return false;
            var room = harbor.Wharf.House(harbor, 0);
            bench = room.Bench;
            return room.Fish && room.Floor.Contains(actor.Body.At) && actor.Attention.Distance(bench) <= .02f;
        }

        public static Point Rest(Point at, Point bench) => new Point(bench.X - MathF.Sign(bench.X - at.X) * Inset, at.Z);
        public static float RimY(float height) => Harbor.Deck + PierHouse.Counter + Depth * (height / Bearer);

        // Clear the edge on the way out and back, peaking 13.5 cm
        // above the direct line between hand height and the plank.
        public static float Lift(float amount) => .54f * amount * (1 - amount);
        public static float SetDown(float progress) =>
            Rules.Ease((progress - .18f) / .26f) * Rules.Ease((.98f - progress) / .26f);
    }
}
