using System;
using System.Collections.Generic;
using Labyrinth.Contracts;
using static Labyrinth.Contracts.SurveyGrid;
using static Labyrinth.World.Geometry;

namespace Labyrinth.World
{
    internal sealed partial class Succession
    {
        // The same neighbourhood stencils serve every seed, in increasing
        // physical distance. Ties are resolved by geographic cell and guide ID.
        readonly struct Neighbour
        {
            internal readonly int Offset, East;
            internal readonly float Distance;
            internal Neighbour(int x, int z)
            {
                Offset = z * Side + x;
                East = x;
                Distance = Step * MathF.Sqrt(x * x + z * z);
            }
        }

        sealed class Pool
        {
            internal readonly PlantSpecies[] Flora = new PlantSpecies[FieldGuide.PlantCount + 1];
            internal readonly List<byte>[] Layers = { new(), new(), new(), new(), new() };
            internal readonly Neighbour[] Nearby;
            internal readonly float Depth, Reach, Space;

            internal Pool()
            {
                for (int id = 1; id < Flora.Length; id++)
                {
                    var p = Flora[id] = FieldGuide.Plant(id);
                    Layer layer = p.Form switch
                    {
                        GrowthForm.Broadleaf or GrowthForm.Conifer or GrowthForm.Palm or GrowthForm.Mangrove =>
                            Underwood(p) ? Layer.Underwood : Layer.Tree,
                        GrowthForm.Shrub => Layer.Shrub,
                        GrowthForm.Vine => Layer.Climber,
                        _ => Layer.Herb
                    };
                    Layers[(int)layer].Add(p.Id);
                    Depth = MathF.Max(Depth, p.Depth.Max);
                    Reach = MathF.Max(Reach, p.Dispersal);
                    if (layer <= Layer.Underwood) Space = MathF.Max(Space, RootRadius(p.Spread, p.Height, p));
                }
                var offsets = new List<Neighbour>();
                int radius = (int)MathF.Ceiling(Reach / Step);
                for (int z = -radius; z <= radius; z++)
                for (int x = -radius; x <= radius; x++)
                {
                    var n = new Neighbour(x, z);
                    if (n.Distance > 0 && n.Distance <= Reach) offsets.Add(n);
                }
                offsets.Sort((a,b) => a.Distance != b.Distance ? a.Distance.CompareTo(b.Distance) :
                             a.Offset.CompareTo(b.Offset));
                Nearby = offsets.ToArray();
            }
        }

        static readonly Pool pool = new Pool();

        struct Contest
        {
            internal int Patch;
            internal byte First, Second;
            internal float Best, Next;

            internal void Offer(byte id, float score)
            {
                if (score > Best)
                {
                    Second = First; Next = Best;
                    First = id; Best = score;
                }
                else if (score > Next) { Second = id; Next = score; }
            }
        }

        static float Fit(Tolerance band, float value)
        {
            float width = band.Max - band.Min;
            return width == 0 ? 1 : 1 - MathF.Abs(2 * value - band.Min - band.Max) / width;
        }

        // Resource supply is limited by rootable depth, stored water and
        // available nutrients. Upper strata take the first share. Crevices
        // can hold shoots even where a tree cannot put down a root plate.
        static float Supply(in Patch patch, in PlantCell p, Layer layer)
        {
            ref readonly var h = ref patch.Bed;
            ref readonly var r = ref patch.Ruin;
            float supply = .28f * Saturate(h.Soil / .58f) + .30f * h.Fertility +
                           .25f * h.Moisture + .17f * (1 - h.Wind);
            if (layer > Layer.Underwood)
            {
                supply -= .16f * (p.Canopy / 255f) + (p.Tree != 0 ? .09f : 0);
                if (p.Shrub != 0) supply -= .12f;
            }
            return Saturate(supply + (.16f * r.Roots - .32f * r.Road - .15f * r.Debris) / 255f);
        }

        static float Performance(in PlantSpecies s, in PlantHabitat h, Layer layer, float light, float supply)
        {
            float fit = .32f * Fit(s.Moisture, h.Moisture) + .25f * Fit(s.Light, light) +
                        .19f * Fit(s.Temperature, h.Temperature) + .14f * Fit(s.Fertility, h.Fertility) +
                        .10f * Fit(s.Slope, h.Slope);
            if (layer <= Layer.Underwood)
            {
                if (s.Form == GrowthForm.Mangrove)
                    return .44f + .32f * fit + .24f * Saturate(h.Soil / .27f) - .07f * h.Wind;
                // A tall crown has an advantage only with a deep, sheltered
                // root plate. Thin, exposed slopes favour short woody forms.
                float anchor = Saturate((h.Soil - s.Soil.Min) / (.08f + .016f * s.Height));
                return .53f * fit + .37f * supply + .10f * anchor +
                       .006f * s.Height * (anchor - h.Wind);
            }
            if (layer == Layer.Shrub) return .68f * fit + .32f * supply;
            if (layer == Layer.Climber) return .66f * fit + .19f * supply + .15f * h.Moisture;
            float score = .80f * fit + .20f * supply;
            switch (s.Form)
            {
                case GrowthForm.Lily: return score + .24f + .11f * Fit(s.Depth, h.Depth);
                case GrowthForm.Aquatic: return score + .12f * Fit(s.Depth, h.Depth);
                case GrowthForm.Moss: return score + .20f * (1 - light);
                case GrowthForm.Fern: return score + .09f * h.Moisture * (1 - light);
                // Emergent stems shade the bank most effectively in standing
                // water. At the exposed edge meadow species can compete.
                case GrowthForm.Reed: return score + .12f * Saturate(h.Depth / .16f);
                case GrowthForm.Flower when s.Support == Rooting.Tree:
                    // An epiphyte intercepts moisture above competing roots.
                    return score + .20f * MathF.Max(0, h.Moisture - supply);
                case GrowthForm.TallGrass: return score + .14f * (supply - .38f);
                case GrowthForm.Grass: return score + .06f * light;
                default: return score;
            }
        }

        static byte Leading(in PlantCell p) =>
            p.Tree != 0 ? p.Tree : p.Shrub != 0 ? p.Shrub : p.Herb != 0 ? p.Herb : p.Climber;

        // Find a real, already established maternal stand. The leading
        // species keeps the one available donor link. Shorter strata can
        // also recruit from patches where their parent grew under a crown.
        float Propagules(int i, byte id, Layer layer, Point root, out int source)
        {
            source = i;
            ref readonly var s = ref pool.Flora[id];
            int column = i % Side;
            bool leading = layer <= Layer.Underwood || Leading(plants[i]) == 0;
            foreach (var n in pool.Nearby)
            {
                if (n.Distance > s.Dispersal) break;
                int j = i + n.Offset;
                if ((uint)j >= Count || (uint)(column + n.East) >= Side) continue;
                ref readonly var other = ref plants[j];
                byte donor = leading ? Leading(other) : layer == Layer.Shrub ? other.Shrub :
                             layer == Layer.Herb ? other.Herb : other.Climber;
                if (donor != id) continue;
                float distance = layer <= Layer.Underwood ? root.Distance(trees[bole[j]].At) : n.Distance;
                if (distance > s.Dispersal) continue;
                source = j;
                // Seed, fruit and a baseline for spores or vegetative growth.
                return (.068f + .045f * Math.Max(s.Seeds, s.Fruit) / 255f) * (1 - .8f * distance / s.Dispersal);
            }
            return 0;
        }

        void Recruit(Layer layer, List<Contest> queue)
        {
            queue.Clear();
            float minimum = layer switch
            {
                Layer.Tree or Layer.Underwood => .64f, Layer.Shrub => .69f, Layer.Climber => .63f, _ => .39f
            };
            bool tree = layer <= Layer.Underwood;
            var candidates = pool.Layers[(int)layer];
            for (int j = 0; j < patches.Count; j++)
            {
                if ((j & 1023) == 0) token.ThrowIfCancellationRequested();
                var patch = patches[j];
                int i = patch.Cell;
                ref readonly var h = ref patch.Bed;
                ref readonly var r = ref patch.Ruin;
                ref readonly var p = ref plants[i];
                if (tree && (p.Tree != 0 || !Rootable(i, r))) continue;
                if (layer == Layer.Shrub && (r.WallCm > 0 || r.Road >= 96 || r.Debris >= 128)) continue;
                if (layer == Layer.Climber && p.Tree == 0 && !walls.ContainsKey(i)) continue;
                Rooting extra = !tree && p.Tree != 0 ? Rooting.Tree : Rooting.None;
                if (!tree && p.Litter > 0) extra |= Rooting.Litter;
                byte light = layer == Layer.Underwood ? Below(h.Sun, shelter[i]) : tree ? h.Sun : p.Light;
                float supply = Supply(patch, p, layer);
                var contest = new Contest { Patch = j };
                foreach (byte id in candidates)
                {
                    ref readonly var s = ref pool.Flora[id];
                    if (r.WallCm > 0 && (s.Support & Rooting.Masonry) == 0) continue;
                    if (!h.Fits(s, light, extra) || !h.Reproduces(s)) continue;
                    float merit = Performance(s, h, layer, light / 255f, supply);
                    if (previous != null && (previous[i].Tree == id || previous[i].Shrub == id ||
                        previous[i].Herb == id || previous[i].Climber == id)) merit += .045f;
                    contest.Offer(id, merit);
                }
                if (contest.Best + .113f >= minimum) queue.Add(contest);
            }

            // No scan direction can make a poorer site a propagule donor
            // before the better refuges have established themselves.
            queue.Sort((a,b) => a.Best != b.Best ? b.Best.CompareTo(a.Best) :
                        patches[a.Patch].Cell.CompareTo(patches[b.Patch].Cell));
            for (int k = 0; k < queue.Count; k++)
            {
                if ((k & 1023) == 0) token.ThrowIfCancellationRequested();
                var c = queue[k];
                var patch = patches[c.Patch];
                int i = patch.Cell;
                ref var p = ref plants[i];
                Point at = At(i);
                if (layer == Layer.Tree && !Space(at, Step - RootShift)) continue;
                byte id = c.First;
                if (tree) at = Root(i, patch.Bed, pool.Flora[id]);
                float best = c.Best + Propagules(i, id, layer, at, out int source);
                if (c.Second != 0 && c.Next + .113f > best)
                {
                    Point second = tree ? Root(i, patch.Bed, pool.Flora[c.Second]) : at;
                    float rival = c.Next + Propagules(i, c.Second, layer, second, out int other);
                    if (rival > best) { id = c.Second; best = rival; source = other; at = second; }
                }
                if (best < minimum) continue;
                ref readonly var species = ref pool.Flora[id];
                if (tree)
                {
                    Establish(patch, species, at, source, best);
                    continue;
                }
                if (Leading(p) == 0) p.Source = source;
                float growth = Saturate(.25f + .55f * best + .20f * Supply(patch, p, layer));
                float height = species.Height * growth;
                if (layer == Layer.Shrub)
                {
                    p.Shrub = id;
                    float interception = growth * MathF.Min(.52f, species.Spread * .24f);
                    p.Light = (byte)Round(p.Light * (1 - interception));
                }
                else if (layer == Layer.Herb) p.Herb = id;
                else
                {
                    p.Climber = id;
                    height = Vine(i).Height;
                }
                Contribute(ref p, species, height, growth);
            }
        }
    }
}
