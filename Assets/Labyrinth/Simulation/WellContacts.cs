using System;
using Labyrinth.Contracts;

namespace Labyrinth.Simulation
{
    public static class WellContacts
    {
        const float Skin = .0005f;
        // Both the curb and the load have 24 sides in the physics world.
        // At a facet a resting load can lie inside the enclosing circle.
        static readonly float Facet = MathF.Cos(MathF.PI / 24);

        // First bind and pending installations only. A touch must survive a
        // second bind. Test the actual upper surfaces under a supported load.
        public static bool Occupied(this MotionFrame frame, Wellhead well, bool squarePad = false)
        {
            float y = well.Base;
            if (!frame.Occupied(well.Center, Wellhead.Bounds, y + Wellhead.Foot,
                                y + Wellhead.RoofY + Wellhead.HalfRise, squarePad: squarePad)) return false;
            if (squarePad && frame.Occupied(well.Center, Wellhead.Radius - Skin, y + Wellhead.Foot,
                                            y + Wellhead.Cap - Skin, flatEnds: true)) return true;
            for (int i = 0; i <= (int)BodyId.Tideglass; i++)
            {
                var drive = frame[(BodyId)i];
                var body = drive.Start;
                if (!body.Active) continue;
                // Portable sweeps use a flat foot and square margins on the
                // posts, windlass and sloping panels, just as in Blocks.
                if (squarePad)
                {
                    if (well.Blocks(body.Position, body.Y + Skin, body.Position, body.Y + Skin,
                                    drive.Radius - Skin, drive.Height - 2 * Skin)) return true;
                }
                else if (Rounded(well, drive, i < Rules.Crew)) return true;
            }
            return false;
        }

        static bool Rounded(Wellhead well, BodyDrive drive, bool sailor)
        {
            var d = drive.Start.Position - well.Center;
            float x = MathF.Abs(d.X), z = MathF.Abs(d.Z);
            float bottom = drive.Start.Y - well.Base, top = bottom + drive.Height;
            // The capsule has a line down its centre. The Tideglass has a
            // cylindrical core. Expand either by its actual round edge.
            float round = sailor ? drive.Radius : Harbor.CargoBevel;
            float core = (drive.Radius - round) * Facet;
            float low = bottom + round, high = top - round;
            float limit = (round - Skin) * (round - Skin);
            float Gap(float a, float b) => MathF.Max(0, MathF.Sqrt(a * a + b * b) - core);
            bool Hits(float gap, float a, float b)
            {
                float dy = MathF.Max(0, MathF.Max(low - b, a - high));
                return gap * gap + dy * dy < limit;
            }
            if (Hits(MathF.Max(0, d.Length - Wellhead.Radius * Facet - core), Wellhead.Foot, Wellhead.Cap) ||
                Hits(Gap(MathF.Max(0, x - Wellhead.HalfSpan), MathF.Max(0, z - Wellhead.Drum)),
                     Wellhead.Axle - Wellhead.Drum, Wellhead.Axle + Wellhead.Drum) ||
                Hits(Gap(MathF.Max(0, MathF.Abs(x - Wellhead.PostOffset) - Wellhead.PostHalf),
                         MathF.Max(0, z - Wellhead.PostHalf)), 0, Wellhead.PostTop)) return true;
            if (top <= Wellhead.RoofY - Wellhead.HalfRise || bottom >= Wellhead.RoofY + Wellhead.HalfRise)
                return false;

            // The physics panels are rotated boxes. In their X/Y section
            // test the distance to each edge. Distance squared to the core
            // is convex along an edge, so the derivative brackets its minimum.
            float dz = MathF.Max(0, z - Wellhead.RoofDepth / 2);
            bool Edge(float cx, float cy, float dx, float dy)
            {
                float a = -1, b = 1;
                for (int j = 0; j < 13; j++)
                {
                    float t = (a + b) / 2;
                    float u = cx + dx * t, h = cy + dy * t;
                    float v = h - Rules.Clamp(h, low, high);
                    float lateral = MathF.Sqrt(u * u + dz * dz);
                    float gap = MathF.Max(0, lateral - core);
                    if (gap * gap + v * v < limit) return true;
                    float slope = v * dy + (gap > 0 ? gap * u / lateral * dx : 0);
                    if (slope < 0) a = t;
                    else b = t;
                }
                return false;
            }
            float run = Wellhead.Run / 2, drop = Wellhead.Rise / 2;
            float scale = Wellhead.Thickness * .5f * run / (run * run + drop * drop);
            for (int side = -1; side <= 1; side += 2)
            {
                float center = Wellhead.RoofX - side * d.X;
                for (int face = -1; face <= 1; face += 2)
                {
                    float nx = drop * scale, ny = run * scale;
                    if (Edge(center + face * nx, Wellhead.RoofY + face * ny, run, -drop) ||
                        Edge(center + face * run, Wellhead.RoofY - face * drop, nx, ny)) return true;
                }
            }
            return false;
        }
    }
}
