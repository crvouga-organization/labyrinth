using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.Simulation
{
    // A walking capsule bears on the normal to the plank, then rolls
    // round its top edge. The flat sole under its centre is lower.
    internal static class TenderStep
    {
        const float Radius = Mechanics.SailorRadius;

        // The falls, oars and gate can move with a stationary hull. Only
        // the two stops of the davit passage have settled rigging. Legacy
        // craft have no phase here and may still be fitting a bench.
        internal static bool SameMooring(in BoatPose a, in BoatPose b) =>
            a.Davits && b.Davits && (a.Tick == 0 || a.Tick == Tender.Passage) && a.Tick == b.Tick &&
            a.Center.Equals(b.Center) && a.Sole == b.Sole && a.Yaw == b.Yaw && a.HeadY == b.HeadY &&
            a.Paid == b.Paid && a.Released == b.Released && a.Gathered == b.Gathered && a.Offing == b.Offing;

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

        // The raised breast hook and the moving plank can both touch
        // the same round boot. Project the fixed corner onto the normal
        // and tangent of the plank. Below the corner the toe meets the
        // vertical face instead. Leave 3 mm clear in the contact normal.
        internal static float Limit(in BoatPose boat)
        {
            const float toe = Radius + .003f;
            float cosine = 1 / Sqrt(1 + boat.Slope * boat.Slope);
            float sine = boat.Slope * cosine;
            float normal = Radius - (Tender.Drop - boat.HeadY) * cosine;
            if (normal <= toe * sine) return Tender.Head - toe;
            float tangent = Sqrt(toe * toe - normal * normal);
            return Tender.Head - (sine * normal + cosine * tangent);
        }

        // A rider at rest in the hull frame still has a world velocity.
        // Balance the component of gravity along a moving plank, leaving
        // its whole normal load to the solver. The heel rolls on the sole,
        // so sticking the capsule to that moving piece would tow it aft.
        internal static (Point push, float lift) Brace(in BoatPose boat, in BoatPose next, in BodyDrive drive)
        {
            Point at = drive.Start.Position;
            if (boat.Slope <= 0 || !drive.Start.On(Support.Boat) || drive.Velocity.Squared == 0 ||
                !drive.Velocity.Equals(boat.DriftTo(next, at) * Rules.Hz)) return default;
            float gap = Tender.Head - boat.Local(at).Z;
            if (gap <= 0 || Bearing(boat, at) <= boat.Sole) return default;
            float sine = Min(gap / Radius, boat.Slope / Sqrt(1 + boat.Slope * boat.Slope));
            // Gravity is applied before each of n equal substeps.
            // Their mean velocity includes (1 + ... + n) / n² of the
            // tick's acceleration. Balance that displacement once.
            const float weight = (Mechanics.SolverSubsteps + 1) / (2f * Mechanics.SolverSubsteps);
            float impulse = weight * Mechanics.Gravity * Rules.Seconds * sine;
            return (boat.Forward * (impulse * Sqrt(1 - sine * sine)), impulse * sine);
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
