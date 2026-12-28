using System;
using Labyrinth.Checks.Journey;
using Labyrinth.Contracts;
using Labyrinth.Simulation;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        static void CheckMoorings(Harbor harbor)
        {
            // Five centimetres in one tick does not round-trip through m/s.
            var start = new BoatPose(default, Harbor.Deck);
            var end = new BoatPose(new Point(0, .05f), Harbor.Deck);
            Point drift = end.Center - start.Center;
            Point riding = drift * Rules.Hz, walking = riding + new Point(1, 0);
            Require(SurveyContacts.RiderTravel(start, end, start.Center, riding).Equals(drift) &&
                    SurveyContacts.RiderTravel(start, end, start.Center, walking).Equals(walking * Rules.Seconds),
                    "The survey changed an idle rider's drift or suppressed a step across the boat");

            int moving = 0;
            for (int tick = 0; tick < 2 * harbor.Crossing; tick++)
            {
                var here = harbor.Passage(tick);
                var next = harbor.Passage((tick + 1) % (2 * harbor.Crossing));
                Require(TenderStep.SameMooring(here, here) == (tick == 0 || tick == harbor.Crossing) &&
                        !TenderStep.SameMooring(here, next), $"Mistook a moving fitting for a mooring at {tick}");
                if (here.Center.Equals(next.Center) && here.RingY != next.RingY) moving++;
            }
            var p = harbor.Passage(harbor.Crossing);
            var lifted = new BoatPose(p.Center, p.Sole + .01f, p.Yaw, p.Paid, p.Released, p.Gathered,
                p.Davits, p.HeadY, p.Tick, p.Offing);
            var old = new Harbor(harbor.Landing).Passage(0);
            Require(moving > 0 && !TenderStep.SameMooring(p, lifted) && !TenderStep.SameMooring(old, old) &&
                    !TenderStep.SameMooring(default, harbor.Passage(0)), "Unfitted or lifted tender kept its commands");
        }

        // Test the proposed boot height against the real box, independently
        // of the walking rule. Use both tangencies at the rounded crest.
        static void CheckBrow(Harbor harbor)
        {
            if (!harbor.Davits) return;
            CheckMoorings(harbor);
            const float radius = Mechanics.SailorRadius;
            int limits = 0, clashes = 0;
            float slip = 0;
            for (int tick = Tender.Clear; tick <= 2 * Tender.Passage - Tender.Clear; ++tick)
            {
                var pose = harbor.Passage(tick);
                if (pose.HeadY == 0) continue;
                var plank = pose.Fit(harbor, Tender.Gear.Brow);
                float c = MathF.Cos(plank.Pitch), s = MathF.Sin(plank.Pitch);
                float middle = pose.Local(plank.At).Z + s * plank.Height / 2;
                float top = plank.Y + c * plank.Height / 2;
                float limit = pose.HeadY == Tender.Drop ? Tender.Head : Tender.Head - radius;
                if (pose.HeadY < Tender.Drop)
                {
                    // Independently measure the capsule-to-box distance at
                    // the breast hook. A flat-foot calculation lets the
                    // corner take the reaction away from the plank.
                    float Gap(float z)
                    {
                        Point p = pose.World(new Point(0, z));
                        float dz = Tender.Head - pose.Local(p).Z;
                        float dy = MathF.Max(0, TenderStep.Bearing(pose, p) + radius - (pose.Sole + Tender.Drop));
                        return MathF.Sqrt(dz * dz + dy * dy) - radius;
                    }
                    float clear = Gap(TenderStep.Limit(pose));
                    Require(MathF.Abs(clear - .003f) < .0004f, $"Brow toe at {tick} clears {clear:F5} m");
                    ++limits;
                    float flat = MathF.Max(0, radius - (Tender.Drop - pose.HeadY));
                    if (Gap(Tender.Head - MathF.Sqrt(radius * radius - flat * flat) - .003f) < 0) ++clashes;

                    if (tick > Tender.Passage)
                    {
                        var next = harbor.Passage(tick + 1);
                        Point p = pose.World(new Point(.01f, 1.08f));
                        Point drift = pose.DriftTo(next, p) * Rules.Hz;
                        var feet = new Body(p, TenderStep.Bearing(pose, p), support: Support.Boat);
                        BodyDrive Drive(Point v) => new BodyDrive(feet, Mechanics.SailorKg, radius, Mechanics.SailorHeight, v, 0);
                        var planted = TenderStep.Brace(pose, next, Drive(drift));
                        float push = planted.push.Dot(pose.Forward);
                        const float dt = Rules.Seconds / Mechanics.SolverSubsteps;
                        float free = 0, held = push * c - planted.lift * s, travel = 0;
                        for (int substep = 0; substep < Mechanics.SolverSubsteps; ++substep)
                        {
                            free += Mechanics.Gravity * dt * s;
                            held += Mechanics.Gravity * dt * s;
                            slip -= free * c * dt;
                            travel += held * dt;
                        }
                        Require(MathF.Abs(travel) < .00001f && MathF.Abs(push * s + planted.lift * c) < .0001f,
                                $"A planted foot slipped or unloaded the moving plank at {tick}");
                        void Free(Point velocity)
                        {
                            var walking = TenderStep.Brace(pose, next, Drive(velocity));
                            Require(walking.push.Squared == 0 && walking.lift == 0,
                                $"Brow resisted a deliberate step at {tick}, velocity {velocity}");
                        }
                        Free(drift + pose.Forward);
                        Free(drift - pose.Forward);
                        Free(drift + pose.Forward.Right);
                        Free(default);
                    }
                }
                for (float z = .53f; z <= limit; z += .01f)
                {
                    Point p = pose.World(new Point(.01f, z));
                    float foot = TenderStep.Bearing(pose, p);
                    float x = pose.Local(p).Z - middle, y = foot + radius - top;
                    float along = Rules.Clamp(c * x - s * y, -plank.Half.Z, plank.Half.Z);
                    float dx = x - c * along, dy = y + s * along;
                    float distance = MathF.Sqrt(dx * dx + dy * dy);
                    float gap = distance - radius;
                    if (z <= Tender.Toe) gap = MathF.Min(gap, foot - pose.Sole);
                    Require(MathF.Abs(gap) < .0004f, $"Boot misses brow at {tick}, {z:F3} m by {gap:F5} m");
                }
            }
            Require(limits > clashes && clashes > 0 && slip > .12f,
                    $"Brow did not challenge toe and heel in motion, {clashes}/{limits}, {slip:F3} m");

            var dock = harbor.Passage(harbor.Crossing);
            Point crest = dock.World(new Point(0, 2.54f));
            var rider = new Body(crest, TenderStep.Bearing(dock, crest), support: Support.Boat);
            float cosine = MathF.Cos(dock.BrowAngle);
            float normal = Mechanics.Gravity * cosine;
            foreach (float direction in new[] { -1f, 1f })
            {
                var speed = TenderStep.Walk(dock, rider, dock.Forward * (4 * direction));
                float along = speed.Dot(dock.Forward) / cosine;
                Require(direction * along > 1 && 2 * along * along / radius <= normal + .001f &&
                        9 / (radius * cosine * cosine) > normal, "Crest step can unload a boot");
            }
            var deck = new Body(dock.Center, dock.Sole, support: Support.Boat);
            var stride = dock.Forward * 4;
            Require(TenderStep.Walk(dock, deck, stride).Equals(stride), "Brow limited open deck stride");
        }
    }
}
