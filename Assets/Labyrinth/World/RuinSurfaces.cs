using System;
using System.Collections.Generic;
using Labyrinth.Contracts;
using static Labyrinth.World.Geometry;

namespace Labyrinth.World
{
    internal sealed partial class AfterTime
    {
        static bool Paved(Feature kind) =>
            kind == Feature.Road || kind == Feature.Stair || kind == Feature.Causeway;

        // Traffic reveals the surviving bed through litter. A fractured or
        // scoured pavement retains less of both its thickness and its trace.
        float Retained(int i)
        {
            RuinCell r = cells[i];
            float litter = plants[i].Litter / 255f * (1 - animals.Map[i].Trail / 255f);
            float wash = Saturate(r.FloodCm / 120f);
            return (0.97f - 0.83f * r.Fracture / 255f) * (1 - 0.58f * litter) * (1 - 0.85f * wash);
        }

        void Paving()
        {
            // Trace the exact metre samples already worn by the builders.
            // Adjacent segments share vertices. Age each such vertex once.
            var visited = new HashSet<Point>();
            for (int j = 0; j < built.Sites.Count; j++)
            {
                var site = built.Sites[j];
                if (!Paved(site.Kind)) continue;
                Point a = frame.ToWorld(site.At - site.Direction * site.Radius);
                Point b = frame.ToWorld(site.At + site.Direction * site.Radius);
                float edge = site.Kind == Feature.Road ? 1.6f : 2.25f;
                int x0 = (int)MathF.Floor(MathF.Min(a.X, b.X) - edge);
                int z0 = (int)MathF.Floor(MathF.Min(a.Z, b.Z) - edge);
                for (int z = z0; z <= MathF.Max(a.Z, b.Z) + edge; z++)
                for (int x = x0; x <= MathF.Max(a.X, b.X) + edge; x++)
                {
                    Point p = new Point(x, z);
                    if (Segment(p, a, b) >= edge || !visited.Add(p)) continue;
                    ref Change change = ref plan.Ground.Edit(x, z);
                    if (change.Wear == 0) continue;
                    int i = Cell(p);
                    change.Wear = (byte)Round(change.Wear * Retained(i));
                    ref RuinCell here = ref cells[i];
                    here.Road = Math.Max(here.Road, change.Wear);
                }

                int source = site.Cell;
                site.Source = source;
                site.From = Epoch.Ancients;
                site.Parent = j + 1;
                site.Year = Years;
                site.Y = Floor(frame.ToWorld(site.At)).Y;
                site.Height *= Retained(source);
                site.Why = cells[source].FloodCm > 0 ? Cause.Seepage :
                    cells[source].Roots > 80 ? Cause.Roots : Cause.Weather;
                sites.Add(site);
            }
        }

        Point RoofBay(SiteRecord roof, out Point through)
        {
            Point centre = Snap(frame.ToWorld(roof.At));
            through = Cardinal(frame.ToWorld(roof.At + roof.Direction) - centre);
            return centre;
        }

        void Roofs()
        {
            for (int j = 0; j < built.Sites.Count; j++)
            {
                var roof = built.Sites[j];
                if (roof.Kind != Feature.Roof) continue;
                Point centre = RoofBay(roof, out Point through);
                float damage = 0;
                int supports = 0;
                foreach (Run r in runs)
                {
                    Point d = r.Original.Center - centre;
                    if (d.Dot(through) != 0 || MathF.Abs(d.Dot(through.Right)) != HalfBay ||
                        r.Half < HalfBay || r.Failure != 0 || r.Base + r.Remaining < roof.Y + roof.Height)
                        continue;
                    damage = MathF.Max(damage, r.Damage);
                    supports++;
                }
                // A failed plate drops a thin layer of passable fragments.
                // No unsupported roof is retained in the aged inventory.
                for (int x = -5; x <= 5; x += 2)
                for (int z = -5; z <= 5; z += 2)
                {
                    ref RuinCell here = ref cells[Cell(centre + new Point(x, z))];
                    if (supports == 2) here.Shade = Math.Max(here.Shade, Fraction(0.92f - 0.27f * damage));
                    else here.Debris = Math.Max(here.Debris, Fraction(roof.Height));
                }
                if (supports != 2) continue;
                roof.Height *= 0.95f - 0.29f * damage;
                roof.Source = roof.Cell;
                roof.From = Epoch.Ancients;
                roof.Parent = j + 1;
                roof.Year = Years;
                roof.Why = Cause.Support;
                sites.Add(roof);
            }
        }
    }
}
