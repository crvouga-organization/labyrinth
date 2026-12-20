using System;
using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.Simulation
{
    // Install only the timbers clear of a saved body. A post buried in
    // the load must not open a distant bay or the opposite rail.
    internal static class BridgeContacts
    {
        public static void Bind(IIsland island, MotionFrame start, DeferredSolids deferred,
                                Action<BridgeTimber> install, bool portable = false)
        {
            var rails = new BridgeRails(island.Port.Bridge);
            if (rails.Width <= 0) return;
            for (int side = -1; side <= 1; side += 2)
            for (int i = 0; i < BridgeRails.Pieces; i++)
            {
                var part = rails.Piece(island, side, i);
                deferred.InstallWhenClear(start, f => Occupied(f, part, portable), () => install(part));
            }
        }

        static bool Occupied(MotionFrame frame, BridgeTimber part, bool portable)
        {
            for (int i = 0; i <= (int)BodyId.Tideglass; i++)
            {
                BodyDrive drive = frame[(BodyId)i];
                Body b = drive.Start;
                // Leaving a room preserves the crew position for rejoin.
                // Unused seats have no pose. Keep the old gap for an
                // absent sailor until that place has actually cleared.
                if (!b.Active && (i == (int)BodyId.Tideglass || b.Position.Equals(default) && b.Y == 0)) continue;
                if (part.Blocks(b.Position, b.Y, b.Position, b.Y, drive.Radius, drive.Height) &&
                    (portable || Overlaps(drive, i < Rules.Crew, part))) return true;
            }
            return false;
        }

        // A capsule toe or bevelled rim resting against a beam must keep
        // that contact on rebind. As at the well, allow for the inscribed
        // radius of the 24-sided load and half a millimetre of solver skin.
        static bool Overlaps(BodyDrive drive, bool sailor, BridgeTimber part)
        {
            float round = sailor ? drive.Radius : Harbor.CargoBevel;
            float core = (drive.Radius - round) * Cos(PI / 24);
            float limit = (round - .0005f) * (round - .0005f);
            float low = drive.Start.Y + round, high = drive.Start.Y + drive.Height - round;
            Point d = drive.Start.Position - part.Center;
            bool east = part.Size.X > part.Size.Z;
            float u = east ? d.X : d.Z;
            float span = (east ? part.Size.X : part.Size.Z) / 2;
            float side = Max(0, Abs(east ? d.Z : d.X) - (east ? part.Size.Z : part.Size.X) / 2);
            float Gap(float x) => Max(0, Sqrt(x * x + side * side) - core);
            if (part.Pitch == 0)
            {
                float h = Max(0, Max(low - part.Top, part.Bottom - high));
                float gap = Gap(Max(0, Abs(u) - span));
                return gap * gap + h * h < limit;
            }

            // The distance to the upright core is convex on each edge
            // in the pitched section. Bisect its slope to find a contact.
            bool Edge(float x, float y, float dx, float dy)
            {
                float a = -1, b = 1;
                for (int i = 0; i < 14; ++i)
                {
                    float t = (a + b) / 2;
                    float p = x + t * dx, q = y + t * dy;
                    float gap = Gap(p), h = q - Rules.Clamp(q, low, high);
                    if (gap * gap + h * h < limit) return true;
                    float slope = h * dy + (gap > 0 ? gap * p * dx / (core + gap) : 0);
                    if (slope < 0) a = t;
                    else b = t;
                }
                return false;
            }
            float c = Cos(part.Pitch), s = Sin(part.Pitch), mid = (part.Bottom + part.Top) / 2;
            float nx = -s * part.Depth / 2, ny = c * part.Depth / 2;
            for (int sign = -1; sign <= 1; sign += 2)
                if (Edge(sign * nx - u, mid + sign * ny, c * span, s * span) ||
                    Edge(sign * c * span - u, mid + sign * s * span, nx, ny)) return true;
            return false;
        }
    }
}
