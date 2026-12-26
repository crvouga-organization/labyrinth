using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.Simulation
{
    // A walking capsule bears on the normal to the plank, then rolls
    // round its top edge. The flat sole under its centre is lower.
    internal static class TenderStep
    {
        const float Radius = Mechanics.SailorRadius;

        internal static float Bearing(in BoatPose boat, Point position)
        {
            float z = boat.Local(position).Z;
            if (z >= Tender.Head) return boat.Sole + Tender.Drop;
            if (z <= boat.Heel - Radius || boat.HeadY == 0) return boat.Sole;
            float secant = Sqrt(1 + boat.Slope * boat.Slope);
            float gap = Tender.Head - z;
            if (gap < Radius * boat.Slope / secant)
                return boat.Sole + boat.HeadY - Radius + Sqrt(Max(0, Radius * Radius - gap * gap));
            return boat.Sole + Max(0, (z - boat.Heel) * boat.Slope + Radius * (secant - 1));
        }

        internal static Point Walk(in BoatPose boat, in Body feet, Point velocity)
        {
            if (boat.Slope <= 0 || velocity.Squared == 0) return velocity;
            Point at = boat.Local(feet.Position);
            if (at.Z < boat.Heel - Radius || at.Z > Tender.HalfLength || Abs(at.X) > Tender.Landing + Radius)
                return velocity;
            if (!feet.On(Support.Boat) && Abs(feet.Y - boat.Floor(feet.Position)) > .15f) return velocity;

            // At the rounded transition the normal load vanishes at
            // v² = g r cos(theta). Reserve half the normal load for
            // purchase, project the pace onto the horizontal, and brake
            // at half gravity to reach it one boot before the crest.
            float cosine = 1 / Sqrt(1 + boat.Slope * boat.Slope);
            float speed = cosine * Sqrt(.5f * Mechanics.Gravity * Radius * cosine);
            float run = Max(0, Tender.Head - 2 * Radius - at.Z);
            float limit = Min(3, Sqrt(speed * speed + Mechanics.Gravity * run));
            return velocity.Squared <= limit * limit ? velocity : velocity.Unit * limit;
        }
    }
}
