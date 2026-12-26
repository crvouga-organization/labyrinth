using System;
using Labyrinth.Contracts;
using static Labyrinth.Contracts.SurveyGrid;
using static Labyrinth.World.Geometry;

namespace Labyrinth.World
{
    internal sealed partial class Succession
    {
        // Roots anchor in the deeper, less exposed soil within their node.
        // Seasonal moisture and fertility affect establishment and growth,
        // but a change in them must not slide a surviving tree along a slope.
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
            .009f * l.SoilCm - .002f * l.Wind - .001f * l.Resistance - .44f * l.Slope;

        Point Root(int i, in PlantHabitat h, in PlantSpecies s)
        {
            Point at = At(i);
            if (h.Depth > 0 || s.Form == GrowthForm.Mangrove) return at;
            Point pull = new Point(Anchorage(land[i+1]) - Anchorage(land[i-1]),
                                   Anchorage(land[i+Side]) - Anchorage(land[i-Side]));
            Point root = at + pull * (RootShift / (.18f + pull.Length));
            float y = Ground(root, out float water);
            return water > y || !s.Elevation.Allows(y - Harbor.Sea) ||
                   !PlantHabitat.AboveTide(y - Harbor.Sea, h.Salt) ? at : root;
        }

        // Read the same bank facet that holds the root, in game datum.
        float Ground(Point p, out float stage)
        {
            float x = p.X / Step, z = p.Z / Step;
            int left = (int)MathF.Floor(x), bottom = (int)MathF.Floor(z);
            int i = (bottom + SurveyGrid.Half) * Side + left + SurveyGrid.Half;
            Facet(i, x - left, z - bottom, land[i].CrossBank, out int ia, out int ib, out int ic,
                  out float u, out float v, out float w);
            var a = land[ia];
            var b = land[ib];
            var c = land[ic];
            stage = (a.WaterCm * u + b.WaterCm * v + c.WaterCm * w) * .01f;
            return (a.BedCm * u + b.BedCm * v + c.BedCm * w) * .01f;
        }

        // A litter-rooted understory tree can occupy a smaller gap beneath
        // taller neighbours. All trees need anchorage beyond the crown.
        static float RootRadius(float spread, float height, in PlantSpecies species) =>
            MathF.Max(Underwood(species) ? Step / 2f : Step, spread) + .055f * height;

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
                float gap = radius + RootRadius(other.Radius, other.Height, pool.Flora[other.Subtype]);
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
            if (!Space(at, RootRadius(spread, height, species))) return;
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
            if (previous != null) Crown(site, CrownEffect.Open);
        }

        // Scattered light around a crown falls across part of the next 4 m
        // quadrat. A gap opened by windthrow has the same footprint as its shade.
        void Crown(in SiteRecord tree, CrownEffect effect)
        {
            int i = tree.Cell;
            // Oblique light lets a taller crown shade beyond its drip line.
            float fringe = Step / 2f + .32f * tree.Height;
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
                if (effect == CrownEffect.Open) { Open(j); continue; }
                if (effect == CrownEffect.Shade && (marks[j] & Mark.Active) == 0) continue;
                float shade = interception * Saturate((reach - MathF.Sqrt(d)) / (fringe + .25f * tree.Radius));
                if (effect == CrownEffect.Shelter)
                {
                    shelter[j] += (byte)Round((255 - shelter[j]) * shade);
                    continue;
                }
                ref var p = ref plants[j];
                // Bare litter patches retain the overhanging parent. A
                // rooted winner replaces this with its own propagule donor.
                if (p.Tree == 0 && shade * 255 > p.Canopy) p.Source = i;
                p.Canopy += (byte)Round((255 - p.Canopy) * shade);
            }
        }

        // A surviving run can cross several survey cells. Record a point on
        // the span itself, keeping the nearest supported point at a corner.
        void Trellis(int parent, in SiteRecord site)
        {
            if (site.Height < .4f) return;
            int half = Math.Max(1, (int)MathF.Ceiling(site.Radius));
            for (int j = -half; j <= half; j++)
            {
                Point at = site.At + site.Direction * (site.Radius * j / half);
                int i = Index(at);
                if (i < 0 || ruins[i].WallCm < 40) continue;
                Point center = At(i);
                if (!walls.TryGetValue(i, out var old) || (at - center).Squared < (old.At - center).Squared)
                    walls[i] = (parent, at);
            }
        }

        SiteRecord Vine(int i)
        {
            ref readonly var s = ref pool.Flora[plants[i].Climber];
            bool trunk = bole[i] != 0;
            int parent = 0;
            SiteRecord support;
            if (trunk) support = trees[bole[i]];
            else
            {
                var wall = walls[i];
                parent = wall.Parent;
                support = ruins.Sites[parent - 1];
                support.At = wall.At;
                float rise = MathF.Min(support.Height, ruins[i].WallCm * .01f);
                support.Y += support.Height - rise;
                support.Height = rise;
            }
            return new SiteRecord
            {
                At = support.At, Y = support.Y, Direction = support.Direction,
                Height = MathF.Min(s.Height, .88f * support.Height), Radius = s.Spread,
                Kind = Feature.Vine, Subtype = s.Id, Why = Cause.Support, Source = i,
                Parent = parent, From = trunk ? support.From : Epoch.Ruins
            };
        }
    }
}
