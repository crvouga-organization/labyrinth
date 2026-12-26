using Labyrinth.Contracts;

namespace Labyrinth.Tests.Journey
{
    internal sealed partial class Passages
    {
        // The slope along a diagonal street can be modest even as the
        // sailor slips sideways. Check both feet on the contact mesh.
        internal static Passages Street(IIsland site, RunPlan plan)
        {
            var port = site.Port;
            Point low = Min(port.Exit, port.Landing), high = Max(port.Exit, port.Landing);
            void Reach(Point p) { low = Min(low, p); high = Max(high, p); }

            // A cart lane may skirt a ravine beyond the last house.
            foreach (var at in site.Road)
            {
                Reach(at);
                if (at.Equals(port.Exit)) break;
            }
            foreach (var plot in site.Plots) Reach(plot.Door);
            foreach (var spot in plan.Spots)
                if (spot.Kind == SpotKind.Person && spot.Arg <= (byte)Person.Keeper) Reach(spot.At);

            var margin = new Point(16, 16);
            var map = new Passages(site, low - margin, high + margin, Foundations.Cell / 2, .6f, true);
            map.RunContacts(plan);
            map.CheckBearing();
            return map;
        }

        // Two quarter-metre steps span one half-metre terrain cell.
        // Retain one step of stopping room around each steep triangle.
        void CheckBearing()
        {
            int rows = floor.Length / width;
            var harbor = site.Port.Harbor;
            var bridge = site.Port.Bridge;
            float[] a = new float[(width + 1) / 2], b = new float[a.Length];
            for (int z = 0; z < rows; z += 2)
            {
                for (int x = 0; x < width; x += 2)
                    b[x / 2] = site.Sample(At(z * width + x)).Y;
                if (z > 0)
                for (int x = 0; x + 2 < width; x += 2)
                {
                    int i = x / 2;
                    bool lower = !Foundations.Bears(a[i + 1] - a[i], b[i] - a[i]);
                    bool upper = !Foundations.Bears(b[i] - b[i + 1], a[i + 1] - b[i + 1]);
                    if (!lower && !upper) continue;

                    // The common diagonal is dx + dz = 2. Keep the
                    // opposite corner of a supporting triangle open.
                    for (int dz = -1; dz <= 3; ++dz)
                    for (int dx = -1; dx <= 3; ++dx)
                    {
                        if ((dx < 0 || dx > 2) && (dz < 0 || dz > 2)) continue;
                        if (!lower && dx + dz < 1 || !upper && dx + dz > 3) continue;
                        int ix = x + dx, iz = z - 2 + dz;
                        if ((uint)ix >= width || (uint)iz >= rows) continue;
                        int k = iz * width + ix;
                        if (barriers[k] != 0) continue;
                        Point at = At(k);
                        if (!harbor.OnPier(at) && !bridge.Contains(at)) barriers[k] |= Stone;
                    }
                }
                (a, b) = (b, a);
            }
        }
    }
}
