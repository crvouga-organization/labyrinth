using System;
using System.Collections.Generic;
using static System.MathF;

namespace Labyrinth.Contracts
{
    public static partial class Guardians
    {
        static IReadOnlyList<GuardianHome> Fit(IIsland island)
        {
            var atlas = ((ILayeredIsland)island).Atlas;
            var homes = new List<GuardianHome>(2);
            var sites = atlas.Ancients.Sites;
            for (int i = 0; i < sites.Count; i++)
            {
                var s = sites[i];
                if (s.Kind != Feature.Guardian || s.Subtype is not (1 or 2)) continue;
                var kind = (GuardianKind)s.Subtype;
                if (homes.Exists(h => h.Kind == kind))
                    throw new InvalidOperationException("Repeated ancient refuge");
                if (TryFit(island, atlas, s, kind, i + 1, out var home)) homes.Add(home);
            }
            return homes.AsReadOnly();
        }

        // Test the centre first, then two concentric rows of footings, all
        // within the surveyed radius. Prefer the original access bearing.
        static bool TryFit(IIsland island, IslandAtlas atlas, SiteRecord s, GuardianKind kind,
                           int site, out GuardianHome home)
        {
            home = default;
            bool gallery = kind == GuardianKind.Vey;
            float radius = gallery ? .52f : .64f, height = gallery ? 1.65f : 1.9f;
            if (s.Height < height || s.Radius < radius || s.Direction.Squared < .99f ||
                (uint)s.Source >= SurveyGrid.Count || (uint)s.Cell >= SurveyGrid.Count ||
                !(s.Why == Cause.Shelter || !gallery && s.Why == Cause.Hunting)) return false;
            Point root = island.Frame.ToWorld(s.At);
            Point forward = (island.Frame.North.Right * s.Direction.X + island.Frame.North * s.Direction.Z).Unit;
            // A damp shell takes longer to vent. At the exposed retreat
            // foliage catches the air and speeds up the reed bellows.
            int exposure = gallery ? atlas.Ruins[s.Cell].Damp : atlas.Land[s.Cell].Wind;
            int period = gallery ? 104 + exposure / 6 : 142 - exposure / 5;
            // Vey cultivates more food in damp seams. Orro needs more
            // fuel to replace the long fibres on a wind-scoured crown.
            byte ration = (byte)(gallery ? 45 + 10 * (exposure / 64) : 30 + 5 * (exposure / 64));
            // Earlier records can have traffic over the refuge itself. Keep
            // the surveyed site and bearing. If the lane consumes the whole
            // plot, prefer the best clear footing within the original rim.
            float best = -1;
            for (int ring = 0; ring <= 2; ring++)
            for (int step = 0; step < (ring == 0 ? 1 : 8 * ring); step++)
            {
                Point at = root + Turn(forward, step, ring == 2 ? 16 : 8) * ((s.Radius - radius) * ring * .5f);
                Surface ground = island.Sample(at);
                if (!Standing(island, at, ground, radius, height)) continue;
                float room = Clearance(island.Road, at);
                if (room <= best) continue;
                for (int side = 0; side < 5; side++)
                {
                    Point visitor = at + Turn(forward, side, 8) * 1.25f;
                    var under = island.Sample(visitor);
                    if (Abs(under.Y - ground.Y) > .58f ||
                        !Standing(island, visitor, under, LookRadius, 1.85f)) continue;
                    Point middle = (at + visitor) * .5f;
                    if (!Clear(island, middle, (ground.Y + under.Y) * .5f, LookRadius, 1.85f)) continue;
                    home = new GuardianHome(kind, site, at, ground.Y, forward, visitor, height, radius, period, ration);
                    if (room >= radius + Rules.FreightRadius) return true;
                    best = room;
                    break;
                }
            }
            return best >= 0;
        }

        static float Clearance(IReadOnlyList<Point> road, Point p)
        {
            float nearest = float.MaxValue;
            for (int i = 1; i < road.Count; i++)
            {
                Point delta = p - road[i - 1], edge = road[i] - road[i - 1];
                float along = Rules.Clamp(delta.Dot(edge) / Max(.0001f, edge.Squared), 0, 1);
                nearest = Min(nearest, (delta - edge * along).Squared);
            }
            return Sqrt(nearest);
        }

        // Alternate left and right at the same angular deviation.
        static Point Turn(Point axis, int step, int count)
        {
            int n = (step + 1) / 2;
            float a = (step % 2 == 0 ? n : -n) * (2 * PI / count);
            return axis * Cos(a) + axis.Right * Sin(a);
        }

        static bool Standing(IIsland island, Point at, Surface ground, float radius, float height)
        {
            if (ground.Depth > 0 || !Clear(island, at, ground.Y, radius, height)) return false;
            for (int i = 0; i < 8; i++)
            {
                Point edge = at + Point.Forward(i * PI / 4) * radius;
                var s = island.Sample(edge);
                if (s.Depth > 0 || Abs(s.Y - ground.Y) > .48f * radius) return false;
            }
            return true;
        }

        static bool Clear(IIsland island, Point at, float y, float radius, float height)
        {
            var relief = IslandRelief.For(island);
            if (relief.InsideRock(at, y, radius) || relief.Cut(at, out _) ||
                relief.Blocked(at, y, at, y, radius, height) || PlantSupport.AtDoor(island, at, radius) ||
                island.Port.Bridge.Contains(at, radius)) return false;
            var walls = island.FittedWalls();
            for (int i = 0; i < walls.Count; i++)
                if (walls[i].Contains(at, radius)) return false;
            var trees = island.Trees;
            for (int i = 0; i < trees.Count; i++)
            {
                var tree = trees[i];
                Point d = tree.At - at;
                float pad = radius + Rules.Clamp(tree.Height * .028f, .08f, .55f);
                if (Abs(d.X) < pad && Abs(d.Z) < pad) return false;
            }
            return true;
        }
    }
}
