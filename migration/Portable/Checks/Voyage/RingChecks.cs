using System;
using System.Collections.Generic;
using Labyrinth.Contracts;
using Labyrinth.Simulation;
using Labyrinth.Checks.Voyage;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // Independent plan survey for the measured yard. The closed flood favours
        // a bypass, even a diagonal corner. Count full dry square metres only in
        // the open flood, reserving the whole square and loaded body clearance.
        sealed class YardFloor
        {
            readonly MeasuredIsland site;
            readonly int scale;
            readonly bool[,] reached;
            public int Area { get; private set; }

            public bool Includes(Point q)
            {
                Point d = site.Local(q);
                return reached[(int)MathF.Round((d.X + 62) * scale), (int)MathF.Round((d.Z - 54) * scale)];
            }

            public YardFloor(MeasuredIsland site, YardFloor closed = null)
            {
                this.site = site;
                bool open = closed != null;
                scale = open ? 1 : 4;
                int width = 124 * scale + 1, length = 122 * scale + 1;
                reached = new bool[width, length];
                var solid = new bool[width, length];
                var work = site.Works;
                float pad = open ? Mechanics.SailorRadius + 0.5f
                    : Mechanics.SailorRadius / MathF.Sqrt(2) - 0.125f - 0.02f;
                Point At(int x, int z) => site.At(x / (float)scale - 62, z / (float)scale + 54);
                bool Shutter(Portal door, Point q)
                {
                    Point d = q - door.Center;
                    return MathF.Abs(d.Dot(door.Outward)) < 0.19f + pad &&
                        MathF.Abs(d.Dot(door.Outward.Right)) < door.HalfWidth - Mechanics.Jamb + pad;
                }
                for (int z = 0; z < length; z++)
                    for (int x = 0; x < width; x++)
                    {
                        Point q = At(x, z);
                        solid[x, z] = Shutter(work.Shortcut, q) ||
                            (open ? Shutter(work.Sluice, q) : Shutter(work.Lock, q));
                        foreach (var wall in site.Walls)
                            if (wall.Contains(q, pad) && (open || wall.Top > site.Sample(q).Y + Mechanics.SailorRadius))
                                solid[x, z] = true;
                        if (open && (site.Sample(q).Y < Harbor.Sea + 0.5f ||
                            q.Distance(work.Barrel) < pad + 0.38f || q.Distance(work.Pan) < pad + 1.2f))
                            solid[x, z] = true;
                    }
                var queue = new Queue<(int x, int z)>();
                var start = (x: 90 * scale, z: (open ? 30 : 38) * scale);
                reached[start.x, start.z] = true;
                queue.Enqueue(start);
                while (queue.Count > 0)
                {
                    var (x, z) = queue.Dequeue();
                    Require(open || x > 0 && z > 0 && x < width - 1 && z < length - 1, "leak outside the works");
                    Point p = At(x, z);
                    if (open && closed.Includes(p)) Area++;
                    for (int dz = -1; dz <= 1; dz++)
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            int u = x + dx, v = z + dz;
                            if ((uint)u >= width || (uint)v >= length || reached[u, v] || solid[u, v]) continue;
                            if (open && (dx * dz != 0 || MathF.Abs(site.Sample(p).Y - site.Sample(At(u, v)).Y) > 0.61f))
                                continue;
                            reached[u, v] = true;
                            queue.Enqueue((u, v));
                        }
                }
            }
        }

        static void RingChecks()
        {
            using var w = new Walk();
            var site = w.Site;
            Works works = site.Works;
            Point low = works.Lock.Center - works.Lock.Outward * 4;
            Point high = works.Lock.Center + works.Lock.Outward * 4;
            Point intake = works.Sluice.Center - works.Sluice.Outward * 4;
            var closed = new YardFloor(site);
            Require(closed.Includes(high) && closed.Includes(intake) &&
                    closed.Includes(works.Shortcut.Center + works.Shortcut.Outward * 4) &&
                    !closed.Includes(works.Shortcut.Center - works.Shortcut.Outward * 4) &&
                    !closed.Includes(low) && !closed.Includes(works.Pan) && !closed.Includes(works.Ballast) &&
                    !closed.Includes(works.Entrance.Center), "unsolved lock bypass");
            var open = new YardFloor(site, closed);
            Require(open.Includes(low) && open.Includes(high) && open.Includes(intake) &&
                    open.Includes(works.Entrance.Center) && open.Area >= 64 * 8 * 8, "district budget");
            w.Land(); w.Approach();
            foreach (var gate in new[] { works.Shortcut, works.Lock })
            {
                w.Go(gate.Center - gate.Outward * 2);
                for (int i = 0; i < 45; i++) w.Step(w.Input(walk: gate.Outward));
                Require((w.Game[0].Position - gate.Center).Dot(gate.Outward) < -Mechanics.SailorRadius &&
                        !w.Game.Caught && w.Game[DoorId.Shortcut].Lift == 0 && w.Game[DoorId.Lock].Lift == 0,
                        "passed an unsolved shutter");
                w.Go(gate.Center - gate.Outward * 2);
            }
            Console.WriteLine($"No bypass on a 0.25 m flood, {open.Area} m² newly reached through the main lock");
        }
    }
}
