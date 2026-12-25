using System;
using System.Collections.Generic;
using Labyrinth.Contracts;
using static Labyrinth.World.Geometry;

namespace Labyrinth.World
{
    // Blasting a loose block out of the freight cut or splitting it for
    // rubble footings is a dated change. Never erase the original fall
    // or remove an obstacle because the test walker encountered it.
    internal static class Quarry
    {
        internal static LayerMap<TownCell> Open(Plan plan, LayerMap<LandCell> land,
            LayerMap<AncientCell> ancients, LayerMap<TownCell> town)
        {
            var prior = new HashSet<int>();
            foreach (var site in ancients.Sites)
                if (site.Kind == Feature.Quarry) prior.Add(site.Parent - 1);
            var work = new List<SiteRecord>();
            for (int i = 0; i < land.Sites.Count; i++)
            {
                var s = land.Sites[i];
                if (s.Kind is not (Feature.Boulder or Feature.Outcrop) || prior.Contains(i)) continue;
                var rock = new RockProfile(s, plan.Site.Frame, land);
                Cause reason = Need(plan, rock);
                if (reason == Cause.None) continue;
                s.Parent = i + 1;
                s.Source = s.Cell;
                s.From = Epoch.Land;
                s.Kind = Feature.Quarry;
                s.Why = reason;
                ushort started = town[s.Cell].Year;
                if (reason == Cause.Crossing)
                    foreach (var crossing in town.Sites)
                        if (crossing.Kind == Feature.Bridge) { started = crossing.Year; break; }
                s.Year = started == 0 ? (ushort)TownSurvey.Present : started;
                work.Add(s);
            }
            return town.AppendSites(work);
        }

        // The road can turn before a local span. Even a stone clear of
        // the actual boards can impede the metre of dry transfer at a
        // rail. Sweep the perimeter of the usable lane against the same
        // expanded joint planes as a walk, including the two end turns.
        static bool BlocksTransfer(RockProfile rock, Block span)
        {
            if (!span.Contains(rock.Center, rock.Radius + 2)) return false;
            const float pad = .315f;
            Point run = East * (span.Half.X + 1), side = North * (span.Half.Z - pad);
            bool Cuts(Point at, Point half) =>
                rock.Joints.Blocks(at - half, at + half, pad, float.NegativeInfinity);
            return Cuts(span.Center + side, run) || Cuts(span.Center - side, run) ||
                   Cuts(span.Center + run, side) || Cuts(span.Center - run, side);
        }

        static Cause Need(Plan plan, RockProfile rock)
        {
            bool Bed(Point center, Point half) =>
                BeforeTime.Intersects(rock, center, East, half.X, half.Z);
            bool Lane(List<Point> way, float width)
            {
                for (int i = 1; i < way.Count; i++)
                {
                    Point a = way[i - 1], b = way[i], d = b - a;
                    if (d.Squared < .000001f) continue;
                    if (BeforeTime.Intersects(rock, (a + b) * .5f, d.Unit, d.Length * .5f + width, width))
                        return true;
                }
                return false;
            }
            var p = plan.Port;
            for (int i = 0; i < p.Harbor.Wharf.Count; i++)
            {
                var floor = p.Harbor.Wharf.House(p.Harbor, i).Floor;
                if (Bed(floor.Center, floor.Half)) return Cause.Foundation;
            }
            if (Bed(p.Landing - North * (p.Harbor.PierLength * .5f),
                    new Point(Harbor.PierHalfWidth, p.Harbor.PierLength * .5f)) ||
                Bed(p.Beacon, QuayFitting.LightHalf) || Bed(p.Well, new Point(Wellhead.Apron, Wellhead.Apron)) ||
                Bed(p.Market, new Point(1.5f, 1.5f))) return Cause.Foundation;
            foreach (var lot in plan.Plots)
                if (Bed(lot.Walls.Center, lot.Walls.Half) || Bed(lot.Door, new Point(1, 1)))
                    return Cause.Foundation;
            if (Bed(p.Bridge.Center, p.Bridge.Half + East) || BlocksTransfer(rock, p.Bridge))
                return Cause.Crossing;
            if (Lane(plan.Road, Travel.Load) || Lane(plan.ToCounter, .55f)) return Cause.Access;
            // The surface here carries travel at metre resolution, separate
            // from the four-metre historical maps. Probe each exposed edge too,
            // in case only the trailing shoulder crosses a walking lane.
            for (int j = -1; j < rock.Sides; j++)
            {
                Point at = j < 0 ? rock.Center : rock.Edge(j);
                float wear = plan.Sample(at).Wear;
                if (wear > .18f && wear > plan.Natural(at).Wear) return Cause.Traffic;
            }
            return Cause.None;
        }
    }
}
