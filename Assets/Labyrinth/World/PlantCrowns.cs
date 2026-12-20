using System;
using Labyrinth.Contracts;
using static Labyrinth.Contracts.SurveyGrid;
using static Labyrinth.World.Geometry;

namespace Labyrinth.World
{
    internal sealed partial class Succession
    {
        // The measured resource gradient shifts a root within its own node.
        // Wet and intertidal roots stay on the sounding that supports them.
        // The widest trunk collider is 55 cm in radius. Like the rocks
        // in RockSites, a trunk stays wholly within its own half-cell.
        const float RootShift = Step / 2f - .55f;

        void Protect(in SiteRecord site)
        {
            var cave = new Cavern(site, new Geography(default, North));
            Point approach = cave.Mouth - cave.Inward * cave.Apron;
            // Keep the same 70 cm of sound material that separates a cave
            // from a rockfall, over the vault and in front of the throat.
            float gap = cave.Radius + .7f + Step / 2f;
            int range = (int)MathF.Ceiling((gap + cave.Depth) / Step);
            int mouth = site.Cell;
            for (int z = -range; z <= range; z++)
            for (int x = -range; x <= range; x++)
            {
                int j = mouth + z * Side + x;
                if ((uint)j >= Count || (uint)(mouth % Side + x) >= Side) continue;
                if (Segment(At(j), approach, cave.Rear) < gap) marks[j] |= Mark.Cavern;
            }
        }

        static float Anchorage(in LandCell l) =>
            .009f * l.SoilCm + .003f * l.Fertility + .002f * l.Moisture - .44f * l.Slope;

        Point Root(int i, in PlantHabitat h, in PlantSpecies s)
        {
            Point at = At(i);
            if (h.Depth > 0 || s.Form == GrowthForm.Mangrove) return at;
            Point pull = new Point(Anchorage(land[i+1]) - Anchorage(land[i-1]),
                                   Anchorage(land[i+Side]) - Anchorage(land[i-Side]));
            Point root = at + pull * (RootShift / (.18f + pull.Length));
            float y = Ground(root, out float water);
            return water > y || !s.Elevation.Allows(y - Harbor.Sea) ? at : root;
        }

        // Match Terrain.Sample's southwest to northeast split, including the
        // triangles west and south of zero. A discrete site stores datum Y.
        float Ground(Point p, out float stage)
        {
            float x = p.X / Step, z = p.Z / Step;
            int left = (int)MathF.Floor(x), bottom = (int)MathF.Floor(z);
            Triangle(x - left, z - bottom, Side, out int side, out float u, out float v, out float w);
            int i = (bottom + SurveyGrid.Half) * Side + left + SurveyGrid.Half;
            var a = land[i];
            var b = land[i + side];
            var c = land[i + Side + 1];
            stage = (a.WaterCm * u + b.WaterCm * v + c.WaterCm * w) * .01f;
            return (a.BedCm * u + b.BedCm * v + c.BedCm * w) * .01f;
        }

        // Lateral root demand is at least one interval and extends beyond
        // the crown to anchor taller trees. Test the actual geographic roots.
        static float RootRadius(float spread, float height) => MathF.Max(Step, spread) + .055f * height;

        bool Space(Point at, float radius)
        {
            int i = Index(at), x = i % Side;
            float limit = radius + pool.Space + 2 * RootShift;
            foreach (var n in pool.Nearby)
            {
                if (n.Distance > limit) break;
                int j = i + n.Offset;
                if ((uint)j >= Count || (uint)(x + n.East) >= Side || bole[j] == 0) continue;
                var other = trees[bole[j]];
                float gap = radius + RootRadius(other.Radius, other.Height);
                if ((other.At - at).Squared < gap * gap) return false;
            }
            return true;
        }

        static float Sky(in LandCell l) => l.Sun / 255f - .09f * l.Height;

        void Establish(in Patch patch, in PlantSpecies species, Point at, int source, float score)
        {
            int i = patch.Cell;
            ref readonly var h = ref patch.Bed;
            float vigour = Saturate(.44f + .65f * score - .17f * h.Wind);
            float height = Quantize(species.Height * vigour, 100);
            float spread = species.Spread * (.65f + .35f * vigour);
            if (!Space(at, RootRadius(spread, height))) return;
            Point direction = new Point(Sky(land[i+1]) - Sky(land[i-1]),
                                        Sky(land[i+Side]) - Sky(land[i-Side]));
            var site = new SiteRecord
            {
                Kind = Feature.Tree, Subtype = species.Id, At = at, Y = Ground(at, out _),
                Radius = spread, Height = height, Direction = direction.Squared > .000001f ? direction.Unit : default,
                From = previous == null ? Epoch.Land : Epoch.Ruins, Source = i,
                Why = previous != null ? Cause.Regrowth : source == i ? Cause.Competition : Cause.Dispersal
            };
            bole[i] = trees.Count;
            trees.Add(site);
            plants[i].Tree = species.Id;
            plants[i].Source = source;
            if (previous != null) Crown(site, open: true);
        }

        // Scattered light around a crown falls across part of the next 4 m
        // quadrat. A gap opened by windthrow has the same footprint as its shade.
        void Crown(in SiteRecord tree, bool open)
        {
            int i = tree.Cell;
            float fringe = Step / 2f + .14f * tree.Height;
            float reach = tree.Radius + fringe;
            float interception = .48f + .43f * pool.Flora[tree.Subtype].Leaves / 255f;
            int range = (int)MathF.Ceiling((reach + RootShift) / Step);
            for (int z = -range; z <= range; z++)
            for (int x = -range; x <= range; x++)
            {
                int j = i + z * Side + x;
                if ((uint)j >= Count || (uint)(i % Side + x) >= Side) continue;
                float d = (At(j) - tree.At).Squared;
                if (d >= reach * reach) continue;
                if (open) { Open(j); continue; }
                if ((marks[j] & Mark.Active) == 0) continue;
                float shade = interception * Saturate((reach - MathF.Sqrt(d)) / (fringe + .25f * tree.Radius));
                ref var p = ref plants[j];
                // Bare litter patches retain the overhanging parent. A
                // rooted winner replaces this with its own propagule donor.
                if (p.Tree == 0 && shade * 255 > p.Canopy) p.Source = i;
                p.Canopy += (byte)Round((255 - p.Canopy) * shade);
            }
        }

        SiteRecord Vine(int i)
        {
            ref readonly var s = ref pool.Flora[plants[i].Climber];
            bool trunk = bole[i] != 0;
            int parent = 0;
            SiteRecord support = default;
            if (trunk) support = trees[bole[i]];
            else if (walls.TryGetValue(i, out parent)) support = ruins.Sites[parent - 1];
            float rise = trunk ? support.Height : ruins[i].WallCm * .01f;
            if (!trunk && parent == 0)
            {
                support.At = At(i);
                support.Y = land[i].Height;
            }
            return new SiteRecord
            {
                At = support.At, Y = support.Y, Direction = support.Direction,
                Height = MathF.Min(s.Height, .88f * rise), Radius = s.Spread,
                Kind = Feature.Vine, Subtype = s.Id, Why = Cause.Support, Source = i,
                Parent = parent, From = trunk ? support.From : Epoch.Ruins
            };
        }
    }
}
