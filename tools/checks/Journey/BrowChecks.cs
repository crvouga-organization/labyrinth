using System;
using Labyrinth.Contracts;
using Labyrinth.Simulation;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // Test the proposed boot height against the real box, independently
        // of the walking rule. Use both tangencies at the rounded crest.
        static void CheckBrow(Harbor harbor)
        {
            if (!harbor.Davits) return;
            const float radius = Mechanics.SailorRadius;
            bool changing = false;
            for (int tick = Tender.Clear; tick <= 2 * Tender.Passage - Tender.Clear; ++tick)
            {
                var pose = harbor.Passage(tick);
                if (pose.HeadY == 0) continue;
                var plank = pose.Fit(harbor, Tender.Gear.Brow);
                float c = MathF.Cos(plank.Pitch), s = MathF.Sin(plank.Pitch);
                float middle = pose.Local(plank.At).Z + s * plank.Height / 2;
                float top = plank.Y + c * plank.Height / 2;
                float limit = pose.HeadY == Tender.Drop ? Tender.Head : Tender.Head - radius;
                changing |= pose.HeadY > 0 && pose.HeadY < Tender.Drop;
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
            Require(changing, "Brow did not travel on its guides");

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
