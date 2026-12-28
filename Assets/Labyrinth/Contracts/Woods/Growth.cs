using System;
using System.Collections.Generic;

namespace Labyrinth.Contracts
{
    public sealed partial class Woods
    {
        // What a page of the field guide looks like as a standing tree:
        // full height in cm, crown radius in percent of it and bole radius
        // in thousandths of it. Then the climate that a wood of it belongs to,
        // in degrees. The guide is wider, since a lone seed will take in a warm
        // corner that no wood of its kind has ever reached.
        readonly struct Habit
        {
            public readonly Timber Kind;
            public readonly int Least, Most, Crown, Bole, Cool, Warm;
            public readonly bool Needles;                 // green under snow
            public Habit(Timber kind, int least, int most, int crown, int bole, int cool, int warm, bool needles = false)
            {
                Kind = kind; Least = least; Most = most; Crown = crown; Bole = bole; Cool = cool; Warm = warm; Needles = needles;
            }
        }

        static readonly Habit[] Habits =
        {
            default,
            new Habit(Timber.Alder, 1250, 1750, 25, 14, 5, 23),     // Silverbank alder
            new Habit(Timber.Oak, 1450, 1950, 34, 22, 7, 22),       // Cask oak
            new Habit(Timber.Oak, 800, 1100, 40, 20, 10, 25),       // Red pear
            new Habit(Timber.Holm, 860, 1280, 41, 24, 13, 34),      // Flint olive
            new Habit(Timber.Beech, 1350, 1850, 29, 18, 12, 28),    // Black laurel
            new Habit(Timber.Oak, 1350, 1850, 38, 24, 20, 35),      // Button fig
            new Habit(Timber.Beech, 1900, 2500, 26, 20, 21, 35),    // Copper buttress
            new Habit(Timber.Alder, 1000, 1350, 29, 15, 20, 34),    // Rain plum
            new Habit(Timber.Pine, 1300, 1900, 26, 17, 6, 27, true),   // Pitch pine
            new Habit(Timber.Fir, 1450, 2200, 18, 16, 0, 19, true),    // Fog fir
            new Habit(Timber.Holm, 340, 520, 46, 26, 0, 22, true),     // Knee pine
            new Habit(Timber.Fir, 560, 880, 25, 18, 0, 23, true),      // Blue juniper
            new Habit(Timber.Palm, 850, 1250, 26, 15, 21, 36),      // Raft nut palm
            new Habit(Timber.Palm, 700, 1000, 27, 17, 21, 36),      // Wine fan palm
            new Habit(Timber.Palm, 380, 560, 42, 22, 21, 36),       // Pleated rain palm
            new Habit(Timber.Alder, 650, 900, 34, 17, 0, 40),       // Stilt mangrove
            new Habit(Timber.Alder, 450, 620, 40, 18, 0, 40),       // Honey mangrove
        };
        // Mangroves root in the tide. Only the survey places those.
        const int Inland = 15;
        // How far from its climate a tree still stands, in tenths of a degree,
        // and what a run under frost feels like, whatever the survey measured.
        const int Hardy = 15, Frost = 60;

        // Where each species is at home, in the units of the chart.
        readonly struct Niche
        {
            readonly int soil0, fert0, fert1, wet0, wet1, grade1, high0, high1, warm0, warm1;
            public readonly int HeightCm, SpreadCm, Sun;
            public readonly float Shade;
            public int WetSum => wet0 + wet1;
            public Niche(in PlantSpecies s)
            {
                soil0 = Whole(s.Soil.Min, 100);
                fert0 = Whole(s.Fertility.Min, 255); fert1 = Whole(s.Fertility.Max, 255);
                wet0 = Whole(s.Moisture.Min, 255); wet1 = Whole(s.Moisture.Max, 255);
                grade1 = Whole(s.Slope.Max, 1000);
                high0 = Whole(s.Elevation.Min, 100); high1 = Whole(s.Elevation.Max, 100);
                warm0 = Whole(s.Temperature.Min, 10); warm1 = Whole(s.Temperature.Max, 10);
                HeightCm = Whole(s.Height, 100); SpreadCm = Whole(s.Spread, 100);
                Sun = Whole(s.Light.Min, 255);
                Shade = PlantHabitat.Interception(s);
            }
            static int Whole(float v, int unit) => (int)Math.Round((double)v * unit);
            static int Outside(int v, int low, int high) => v < low ? low - v : v > high ? v - high : 0;
            // How badly this ground suits it. Zero is home.
            public int Hardship(in LandCell c, int above) =>
                Math.Max(0, soil0 - c.SoilCm) * 2 + Outside(c.Fertility, fert0, fert1) / 2 +
                Outside(c.Moisture, wet0, wet1) + Math.Max(0, c.Grade - grade1) / 4 +
                Outside(above, high0, high1) / 24 + Outside(c.Temperature10, warm0, warm1) * 2;
        }

        static readonly Niche[] Niches = Homes();
        static Niche[] Homes()
        {
            var all = new Niche[Habits.Length];
            for (int i = 1; i < all.Length; i++) all[i] = new Niche(FieldGuide.Plant(i));
            return all;
        }

        // Smooth noise over the survey, 0 to 255, from corners cell cm apart.
        static int Lie(ulong key, int x, int z, int cell)
        {
            int cx = x / cell, cz = z / cell;
            int fx = (int)((long)(x - cx * cell) * 256 / cell), fz = (int)((long)(z - cz * cell) * 256 / cell);
            fx = fx * fx * (768 - 2 * fx) >> 16; fz = fz * fz * (768 - 2 * fz) >> 16;
            int At(int i, int j) => (int)(Rules.Stream(key, (ulong)(uint)i << 32 | (uint)j) >> 56);
            int a = At(cx, cz) * (256 - fx) + At(cx + 1, cz) * fx, b = At(cx, cz + 1) * (256 - fx) + At(cx + 1, cz + 1) * fx;
            return (int)(((long)a * (256 - fz) + (long)b * fz) >> 16);
        }

        // Ground that has to stay open, by the square metre.
        sealed class Open
        {
            const int Metres = 2 * Span;
            readonly System.Collections.BitArray shut = new System.Collections.BitArray(Metres * Metres);
            readonly double ox, oz, nx, nz;
            public Open(Geography frame)
            {
                ox = frame.Origin.X; oz = frame.Origin.Z; nx = frame.North.X; nz = frame.North.Z;
            }
            // Centimetres from the south-west corner of the survey.
            public (int X, int Z) Cm(Point world) =>
                ((int)Math.Round((ox + world.X * nz - world.Z * nx + Span) * 100),
                 (int)Math.Round((oz + world.X * nx + world.Z * nz + Span) * 100));
            public Point World(int x, int z)
            {
                double dx = x * .01 - Span - ox, dz = z * .01 - Span - oz;
                return new Point((float)(nz * dx + nx * dz), (float)(-nx * dx + nz * dz));
            }
            public bool Shut(int x, int z) => shut[z / 100 * Metres + x / 100];
            public void Keep(Point at, float radius) => Keep(at, at, radius);
            public void Keep(Point from, Point to, float radius)
            {
                var (ax, az) = Cm(from);
                var (bx, bz) = Cm(to);
                int r = (int)Math.Round((double)radius * 100) + 50;
                int x0 = Math.Max(0, (Math.Min(ax, bx) - r) / 100), x1 = Math.Min(Metres - 1, (Math.Max(ax, bx) + r) / 100);
                int z0 = Math.Max(0, (Math.Min(az, bz) - r) / 100), z1 = Math.Min(Metres - 1, (Math.Max(az, bz) + r) / 100);
                long dx = bx - ax, dz = bz - az, run = dx * dx + dz * dz;
                for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                {
                    long px = x * 100 + 50 - ax, pz = z * 100 + 50 - az, dot = px * dx + pz * dz, gap;
                    if (dot <= 0 || run == 0) gap = px * px + pz * pz;
                    else if (dot >= run) gap = (px - dx) * (px - dx) + (pz - dz) * (pz - dz);
                    else
                    {
                        // Squared distance to the line, without a root or a fraction.
                        long cross = (px * dz - pz * dx) / 16;
                        gap = cross * cross / Math.Max(1, run / 256);
                    }
                    if (gap < (long)r * r) shut[z * Metres + x] = true;
                }
            }
            public void Keep(Block b, float pad)
            {
                // Long walls run along an axis of the game, so a thick line covers one.
                bool along = b.Half.X > b.Half.Z;
                float half = Math.Max(b.Half.X, b.Half.Z), thin = Math.Min(b.Half.X, b.Half.Z);
                Point reach = along ? new Point(half - thin, 0) : new Point(0, half - thin);
                Keep(b.Center - reach, b.Center + reach, thin * 1.42f + pad);
            }
        }

        // Wall top in metres and original bed in centimetres. Stone
        // travels half as far again as the standing height in metres.
        public static float RubbleReach(float top, int bedCm)
        {
            int high = Math.Max(0, (int)Math.Round((double)top * 100) - bedCm);
            return Math.Min(1600, high) * .015f;
        }

        public const byte ClearingThreshold = 24;

        static IEnumerable<object> Clearings(IIsland island, IslandAtlas atlas, Open open)
        {
            var road = island.Road;
            for (int i = 1; i < road.Count; i++) open.Keep(road[i - 1], road[i], 2.7f);
            foreach (var plot in island.Plots)
            {
                open.Keep(plot.Walls, 5.5f);
                // Whoever opens the door sees out.
                open.Keep(plot.Door, plot.Door + (plot.Door - plot.Walls.Center).Unit * 9, 4);
            }
            // The fallen apron predates the growth survey. The chart's
            // continuous bank owns it. An individual surviving upper
            // course cannot scatter fresh rubble at mount time.
            int walls = 0;
            foreach (var wall in island.Walls)
            {
                if (++walls % 64 == 0) yield return null;
                bool house = false;
                foreach (var plot in island.Plots) house |= plot.Walls.Center.Equals(wall.Center);
                // Stone that came down lies half as far again as the wall stood high,
                // and little takes root in it.
                var (x, z) = open.Cm(wall.Center);
                float rubble = house || (uint)x >= Span * 200 || (uint)z >= Span * 200 ? 0
                    : RubbleReach(wall.Top, atlas.Land[Cell(x, z)].BedCm);
                open.Keep(wall, 3.4f + rubble);
            }
            yield return null;
            var port = island.Port;
            var harbor = port.Harbor;
            open.Keep(port.Landing, port.Center, 13);
            open.Keep(port.Landing, 24); open.Keep(port.Beacon, 9); open.Keep(port.Wheel, 10); open.Keep(port.Well, 7);
            open.Keep(port.Market, 9); open.Keep(port.Exit, 7); open.Keep(port.Counter, 7); open.Keep(port.Seller, 5);
            open.Keep(port.Bridge, 5);
            // The light has to reach the ship and the berth.
            open.Keep(port.Beacon, harbor.Ship, 6); open.Keep(port.Beacon, harbor.Berth, 6);
            var farm = island.Farm;
            open.Keep(farm.Near, farm.Far, 12); open.Keep(farm.Gate, farm.Crop, 7); open.Keep(farm.Pasture, 16);
            open.Keep(farm.Pasture, farm.Shelter, 7); open.Keep(farm.Pasture, farm.Drink, 5); open.Keep(farm.Water, 5);
            var works = island.Works;
            open.Keep(works.Entrance.Center, works.Entrance.Along(22), 6); open.Keep(works.Shortcut.Center, works.Shortcut.Along(16), 5);
            open.Keep(works.Pen, 5); open.Keep(works.Den, 5);
            if (island is ISettlement town)
            {
                foreach (var home in town.Homes)
                {
                    open.Keep(home.Door, home.Approach, 2.6f);
                    open.Keep(home.Approach, home.Workplace, 1.8f);
                }
                for (int i = 1; i < town.ToCounter.Count; i++) open.Keep(town.ToCounter[i - 1], town.ToCounter[i], 2.5f);
                for (int i = 0; i < town.Grazing.Count; i++) open.Keep(town.Grazing[i], farm.Pasture, 6);
                open.Keep(town.FarmTrailhead, farm.Gate, 2.5f);
            }
            var relief = IslandRelief.For(island);
            foreach (var rock in relief.Rocks) open.Keep(rock.Center, rock.Radius * 1.25f + .3f);
            foreach (var slab in relief.Masonry) open.Keep(slab.Center, slab.Bounds.Length + 1.5f);
            foreach (var cave in relief.Caves) open.Keep(cave.Mouth - cave.Inward * 6, cave.Rear, cave.Radius + 2);
            foreach (var log in relief.Timber) open.Keep(log.Root, log.Tip, 1.9f);
            foreach (var home in Guardians.For(island)) open.Keep(home.At, 5);
            // Animals keep their own runs open.
            var trails = atlas.Wildlife?.Map.Sites;
            if (trails != null)
                for (int i = 1; i < trails.Count; i++)
                {
                    if (i % 1024 == 0) yield return null;
                    var a = trails[i - 1];
                    var b = trails[i];
                    if (b.Kind != Feature.Trail || a.Kind != Feature.Trail || a.Parent != b.Parent) continue;
                    open.Keep(island.Frame.ToWorld(a.At), island.Frame.ToWorld(b.At), .5f + b.Radius);
                }
        }

        // A neighbour contributes its squared crown radius, weighted
        // down to zero over thirteen metres. Distances on the survey are
        // centimetres. Keep the earlier charts' compressed separations.
        const int CrownReachCm = 1300;
        const long ReachSquared = CrownReachCm * CrownReachCm;
        static long Weight(int dxCm, int dzCm, bool standHistory)
        {
            if (!standHistory) { dxCm /= 10; dzCm /= 10; }
            return ReachSquared - (long)dxCm * dxCm - (long)dzCm * dzCm;
        }

        static int Cover(int crownCm, long weight) =>
            (int)((long)crownCm * crownCm / 1000 * weight / ReachSquared);

        internal static int NeighbourCover(int dxCm, int dzCm, int crownCm, bool standHistory) =>
            Cover(crownCm, Math.Max(0, Weight(dxCm, dzCm, standHistory)));

        // The order in which roots can claim a gap is part of the
        // survey. Each cell has six trials. Keep their six yes/no answers,
        // count by the high bits of the priority and fill one exact array.
        sealed class RootOrder
        {
            const int Bits = 14;
            readonly ulong key;
            readonly int[] end = new int[1 << Bits];
            readonly byte[] kept = new byte[SurveyGrid.Count];

            public RootOrder(ulong key) { this.key = key; }
            public (ulong Key, int X, int Z)[] Roots { get; private set; }

            (ulong Key, int X, int Z) Trial(int i, int k)
            {
                ulong dart = Rules.Stream(key, (ulong)i * 8 + (uint)k);
                int x = i % Side * SurveyGrid.Step * 100 - 200 + (int)(dart % 400);
                int z = i / Side * SurveyGrid.Step * 100 - 200 + (int)((dart >> 16) % 400);
                return (dart & ~0x3ffffUL | (uint)i, x, z);
            }

            public void Sow(int i, Open open, bool regional)
            {
                for (int k = 0; k < 6; k++)
                {
                    var (mark, x, z) = Trial(i, k);
                    if ((uint)x >= Span * 200 || (uint)z >= Span * 200 || open.Shut(x, z)) continue;
                    if (regional && (x == i % Side * SurveyGrid.Step * 100 - 200 ||
                                     z == i / Side * SurveyGrid.Step * 100 - 200)) continue;
                    kept[i] |= (byte)(1 << k);
                    end[mark >> (64 - Bits)]++;
                }
            }

            public IEnumerable<object> Sort()
            {
                int count = 0;
                for (int b = 0; b < end.Length; b++)
                {
                    int n = end[b];
                    end[b] = count;
                    count += n;
                }
                var roots = new (ulong Key, int X, int Z)[count];
                Roots = roots;
                for (int i = 0; i < kept.Length; i++)
                {
                    if (i % 8192 == 0) yield return null;
                    if (kept[i] == 0) continue;
                    for (int k = 0; k < 6; k++)
                    {
                        if ((kept[i] & 1 << k) == 0) continue;
                        var trial = Trial(i, k);
                        roots[end[trial.Key >> (64 - Bits)]++] = trial;
                    }
                }

                // The short runs now only need insertion sort. A tie
                // within one cell must see the original full sort, with
                // the exact input and tie breaking of the issued chart.
                for (int b = 0, first = 0; b < end.Length; b++)
                {
                    if (b % 1024 == 0) yield return null;
                    for (int j = first + 1; j < end[b]; j++)
                    {
                        var trial = roots[j];
                        int n = j;
                        while (n > first && roots[n - 1].Key > trial.Key)
                        {
                            roots[n] = roots[n - 1];
                            n--;
                        }
                        if (n > first && roots[n - 1].Key == trial.Key)
                        {
                            Original();
                            yield break;
                        }
                        roots[n] = trial;
                    }
                    first = end[b];
                }
            }

            void Original()
            {
                var original = new List<(ulong Key, int X, int Z)>(Roots.Length);
                for (int i = 0; i < kept.Length; i++)
                for (int k = 0; k < 6; k++)
                    if ((kept[i] & 1 << k) != 0) original.Add(Trial(i, k));
                original.Sort((a, b) => a.Key.CompareTo(b.Key));
                original.CopyTo(Roots);
            }
        }

        static IEnumerable<Woods> Grow(IIsland island)
        {
            var atlas = (island as ILayeredIsland)?.Atlas;
            if (atlas?.Regrowth == null || atlas.Land == null)
            {
                // The original inventory supplies every trunk.
                var stems = island.Trees;
                var trees = new Trunk[stems.Count];
                for (int i = 0; i < trees.Length; i++) trees[i] = Standing(stems[i], default, 0);
                yield return new Woods(trees, atlas?.RegionalFlora == true, atlas?.StandHistory == true);
                yield break;
            }
            var grown = new List<Trunk>(8192);
            var land = atlas.Land;
            var open = new Open(island.Frame);
            foreach (var _ in Clearings(island, atlas, open)) yield return null;
            yield return null;
            ulong key = Rules.Stream(island.Seed, 0x574f4f4453UL);

            // Roots and crowns by eight metre square, as chains.
            const int bins = 2 * Span / Bin;
            var head = new int[bins * bins];
            var next = new List<int>(8192);
            var at = new List<(int X, int Z, int Crown)>(8192);
            int widest = 0;
            void Stand(Trunk t, int x, int z)
            {
                grown.Add(t);
                int crown = (int)Math.Round((double)t.Crown * 100);
                widest = Math.Max(widest, crown);
                at.Add((x, z, crown));
                int bin = z / (Bin * 100) * bins + x / (Bin * 100);
                next.Add(head[bin]);
                head[bin] = grown.Count;
            }
            // Room between this crown and those that already stand, as a
            // percentage of touching, and never closer than the least gap.
            bool Room(int x, int z, int crown, int share, int least)
            {
                // A sapling often only needs to check its own square and
                // the edges nearest it. Keep the original two-bin horizon.
                const int width = Bin * 100;
                int bx = x / width, bz = z / width;
                // Touching is allowed. Only whole centimetres strictly inside can block.
                int reach = Math.Max(least, (widest + crown) * share / 100) - 1;
                int x0 = Math.Max(bx - 2, Math.Max(0, x - reach) / width);
                int z0 = Math.Max(bz - 2, Math.Max(0, z - reach) / width);
                int x1 = Math.Min(Math.Min(bins - 1, bx + 2), (x + reach) / width);
                int z1 = Math.Min(Math.Min(bins - 1, bz + 2), (z + reach) / width);
                for (int j = z0; j <= z1; j++)
                for (int i = x0; i <= x1; i++)
                    for (int k = head[j * bins + i]; k > 0; k = next[k - 1])
                    {
                        var o = at[k - 1];
                        long dx = o.X - x, dz = o.Z - z, gap = Math.Max(least, (o.Crown + crown) * share / 100);
                        if (dx * dx + dz * dz < gap * gap) return false;
                    }
                return true;
            }

            int sea = (int)Math.Round((double)Harbor.Sea * 100);
            // Only the issued pasture estimate needs the way inland beyond
            // the last house. New surveys record the actual traffic.
            var way = atlas.RegionalFlora ? null : new List<int>();
            var verge = atlas.RegionalFlora ? null : new Open(island.Frame);
            bool inland = false;
            for (int k = 1; way != null && k < island.Road.Count; k++)
            {
                Point a = island.Road[k - 1], d = island.Road[k] - a;
                inland |= a.Equals(island.Port.Exit);
                if (!inland) continue;
                verge.Keep(a, a + d, 11);
                int steps = Math.Max(1, (int)Math.Round((double)d.Length / 2));
                for (int n = 0; n < steps; n++)
                {
                    var (x, z) = open.Cm(a + d * ((float)n / steps));
                    if ((uint)x >= Span * 200 || (uint)z >= Span * 200) continue;
                    int cell = Cell(x, z);
                    if (way.Count == 0 || way[way.Count - 1] != cell) way.Add(cell);
                }
            }
            var pasture = Pasture(atlas, way, sea);
            yield return null;
            var nursery = atlas.RegionalFlora ? new Nursery(atlas) : null;
            foreach (var stem in island.Trees)
            {
                var (x, z) = open.Cm(stem.At);
                if ((uint)x >= Span * 200 || (uint)z >= Span * 200) continue;
                Stand(nursery != null ? nursery.Retained(stem) :
                    Standing(stem, land[Cell(x, z)], pasture[Cell(x, z)]), x, z);
                nursery?.Scatter(x, z, stem);
                if (grown.Count % 512 == 0) yield return null;
            }

            // What would grow in each square, and how gladly.
            var species = new byte[SurveyGrid.Count];
            var hard = new byte[SurveyGrid.Count];
            var rain = nursery == null ? null : new byte[SurveyGrid.Count];
            var roots = new RootOrder(key);
            var unsuitable = Landform.Sea | Landform.Channel | Landform.Lake | Landform.Pond | Landform.Cliff;
            if (!atlas.StandHistory) unsuitable |= Landform.Beach;
            int lowest = atlas.StandHistory ? PlantHabitat.CrestCm + 1 : 130;
            for (int i = 0; i < SurveyGrid.Count; i++)
            {
                if (i % 4096 == 0) yield return null;
                var c = land[i];
                int above = c.BedCm - sea;
                hard[i] = 255;
                if (above < lowest || c.WaterCm > c.BedCm || atlas.Ruins[i].FloodCm > 0 ||
                    c.SoilCm < 8 || (c.Form & unsuitable) != 0 || c.Grade > 900) continue;
                var town = atlas.Town[i];
                if (town.Cultivation > 0) continue;
                if (atlas.Ancients[i].Zone is Precinct.Court or Precinct.Gallery or Precinct.Gate or Precinct.Cistern or
                    Precinct.Sanctuary or Precinct.Terrace) continue;
                int px = i % Side * SurveyGrid.Step * 100, pz = i / Side * SurveyGrid.Step * 100;
                // A tread can stay open under trees. The clearing beside
                // a woodland ride is recorded separately from foot traffic.
                if (town.Clearing > ClearingThreshold && (town.Traffic * 14 / 10 < town.Clearing ||
                    px >= Span * 200 || pz >= Span * 200 || verge != null && !verge.Shut(px, pz))) continue;
                if (nursery != null)
                {
                    (species[i], hard[i], rain[i]) = nursery.Recruit(i);
                }
                else
                {
                    // Original chart recipes retain every recorded clearance.
                    var plant = atlas.Regrowth[i];
                    int donor = plant.Source >= 0 && plant.Source < SurveyGrid.Count ? atlas.Regrowth[plant.Source].Tree : 0;
                    int best = int.MaxValue;
                    for (int s = 1; s <= Inland; s++)
                    {
                        int cost = Niches[s].Hardship(c, above);
                        if (cost > 90) continue;
                        // Kinds gather in stands, around the seed trees of the survey.
                        int lean = cost + Lie(key + (ulong)s, px, pz, 6100) / 3 - (donor == s ? 34 : 0);
                        if (lean >= best) continue;
                        best = lean; species[i] = (byte)s; hard[i] = (byte)cost;
                    }
                }
                if (species[i] != 0) roots.Sow(i, open, nursery != null);
            }
            foreach (var _ in roots.Sort()) yield return null;
            var order = roots.Roots;

            // A 4 m sounding can be dry even when its far corner meets
            // a brook or a trodden terrace. Seat the actual root before
            // it can occupy space or shade a neighbour.
            var harbor = island.Port.Harbor;
            bool Rooted(Point root, int i, int crownCm)
            {
                if (nursery == null) return true;
                float radius = crownCm * .01f;
                if (harbor.Davits && (harbor.OnPier(root, radius) || PlantSupport.BlocksBerth(harbor, root, radius)))
                    return false;
                Surface surface = island.Sample(root);
                return surface.Y > surface.Water + .01f && surface.Wear == 0 &&
                       FieldGuide.Plant(species[i]).Elevation.Allows(surface.Y - Harbor.Sea) &&
                       (!atlas.StandHistory || PlantHabitat.AboveTide(surface.Y - Harbor.Sea, land[i].Salt / 255f));
            }

            for (int pass = 0; pass < 2; pass++)
            for (int n = 0; n < order.Length; n++)
            {
                if (n % 4096 == 0) yield return null;
                var (dart, x, z) = order[n];
                int i = (int)(dart & 0x3ffff);
                var c = land[i];
                var habit = Habits[species[i]];
                int glade = nursery == null ? (2 * Lie(key ^ 0x61, x, z, 5300) + Lie(key ^ 0x62, x, z, 2100)) / 3 :
                    230 - rain[i] / 3 - Math.Min(70, (int)c.SoilCm) / 2 - c.Fertility / 6;
                // Woods close where the survey already found crowns, and
                // open out on thin soil and in the wind.
                int edge = 200 + atlas.Regrowth[i].Canopy / 5 - hard[i] / 2 - Math.Max(0, c.Wind - 190) / 3 - glade - pasture[i];
                ulong draw = Rules.Stream(dart, 11);
                int a = (int)(draw & 255), b = (int)(draw >> 8 & 255), d = (int)(draw >> 16 & 255);
                // Where the wind is strong nothing grows tall.
                // Hollows are out of the wind and hold the deep soil.
                int lee = nursery != null ? Nursery.Vigour(c.Wind, hard[i], pasture[i]) :
                    Lee(c) - hard[i] * 2 - (pasture[i] > 0 ? pasture[i] : Math.Max(-40, (int)pasture[i]) * 3);
                var size = Niches[species[i]];
                bool young = pass != 0;
                int height, crown, share, least;
                if (atlas.StandHistory)
                {
                    // Light left below the last generation and its shrubs
                    // limits how many seeds can establish in this gap.
                    var cover = atlas.Regrowth[i];
                    int dark = Math.Max(0, size.Sun - cover.Light);
                    int take = 32 + edge * 3 / 2 + rain[i] / 6 - dark / 2 - (cover.Shrub == 0 ? 0 : 8);
                    if (!young)
                    {
                        if ((int)(draw >> 40 & 255) >= take) continue;
                        // Frequent seed fall gives older cohorts more time
                        // to fill a gap. A wind-pruned leader loses less of
                        // its spread than of its height.
                        int age = Math.Min(1000, 460 + 2 * a + rain[i] / 5 + cover.Light / 6);
                        height = size.HeightCm * age / 1000 * lee / 1000;
                        crown = size.SpreadCm * (1700 + 2 * age + lee) / 4700;
                        share = 65 + size.Sun / 20 - Math.Max(0, -pasture[i]) / 4;
                        least = 182 + height * habit.Bole / 1000;
                    }
                    else
                    {
                        // Shade-tolerant saplings wait below the older
                        // crowns. Browsers reach the short shoots first.
                        int chance = 10 + Math.Min(0, take) + rain[i] / 24 + (255 - size.Sun) / 16 -
                                     Math.Max(0, (int)pasture[i]) / 3 - dark / 3;
                        if (d >= chance) continue;
                        height = Math.Min(510, size.HeightCm * 55 / 100) * (360 + a + b) / 870 * lee / 1000;
                        if (height < 125) continue;
                        crown = size.SpreadCm * height * 13 / (10 * size.HeightCm);
                        share = 49;
                        least = 198;
                    }
                }
                else if (!young)
                {
                    if (edge < 0) continue;
                    height = nursery != null ? size.HeightCm * (745 + (a + b) / 2) / 1000 * lee / 1000 :
                        (habit.Least + (habit.Most - habit.Least) * (a + b) / 510) * lee / 1000;
                    if (edge < 14) height = height * 3 / 4;
                    crown = nursery != null ? size.SpreadCm * (size.HeightCm + height) / (2 * size.HeightCm) :
                        height * habit.Crown / 100;
                    share = (habit.Kind == Timber.Fir ? 84 : 66) - Math.Max(0, -pasture[i]) * 3 / 10;
                    least = 330 + height / 20;
                }
                else
                {
                    int chance = edge < -34 ? 3 : edge < 22 ? 58 - Math.Max(0, (int)pasture[i]) / 6 : 26;
                    if (d >= chance || habit.Kind == Timber.Palm) continue;
                    height = nursery != null ? Math.Min(510, size.HeightCm * 55 / 100) * (360 + a + b) / 870 * lee / 1000 :
                        (230 + (a + b) * 3 / 4) * lee / 1000;
                    if (height < (nursery != null ? 125 : 150)) continue;
                    crown = nursery != null ? size.SpreadCm * height * 13 / (10 * size.HeightCm) :
                        height * (habit.Crown + 4) / 100;
                    share = 34;
                    least = 290;
                }
                if (!Room(x, z, crown, share, least)) continue;
                var root = open.World(x, z);
                if (!Rooted(root, i, crown)) continue;
                float radius = young ? Math.Max(3, height * 13 / 1000) * .01f : height * habit.Bole * 1e-5f;
                bool dead = !young && d < (nursery == null ? 7 : hard[i] / 4);
                Stand(new Trunk(root, height * .01f, radius, crown * .01f, dead ? Timber.Snag : habit.Kind,
                    species[i], (byte)(draw >> 24), (byte)(draw >> 32), 0, young, false), x, z);
            }

            // How closely the neighbours stand, for shade inside the crown.
            const int rings = (CrownReachCm - 1) / (Bin * 100) + 1;
            // Visit each pair once. Earlier rows, earlier columns on
            // this row and earlier links in our chain exhaust one half
            // of the pairs. Each crown casts its own share at that distance.
            var all = grown.ToArray();
            var shade = new int[all.Length];
            for (int n = 0; n < all.Length; n++)
            {
                if (n % 1024 == 0) yield return null;
                var (x, z, crown) = at[n];
                int bx = x / (Bin * 100), bz = z / (Bin * 100);
                for (int j = Math.Max(0, bz - rings); j <= bz; j++)
                for (int i = Math.Max(0, bx - rings); i <= (j == bz ? bx : Math.Min(bins - 1, bx + rings)); i++)
                    for (int k = head[j * bins + i]; k > 0 && k - 1 != n; k = next[k - 1])
                    {
                        var o = at[k - 1];
                        long weight = Weight(o.X - x, o.Z - z, atlas.StandHistory);
                        if (weight <= 0) continue;
                        shade[n] += Cover(o.Crown, weight);
                        shade[k - 1] += Cover(crown, weight);
                    }
            }
            for (int n = 0; n < all.Length; n++)
                all[n] = all[n].Among((byte)Math.Min(255, shade[n] * 255 / 700));
            yield return null;
            yield return new Woods(nursery == null ? AtHome(island, all, false) : all, atlas.RegionalFlora, atlas.StandHistory);
        }

        // The share of its height that the wind lets a tree reach, in thousandths.
        static int Lee(in LandCell c) => 1000 - Math.Max(0, c.Wind - 140) * 2 - Math.Min(550, Math.Max(0, c.Wind - 220) * 40);
        static int Cell(int x, int z) => (z + 200) / 400 * Side + (x + 200) / 400;

        // A surveyed stem keeps its root and its species and becomes a full tree.
        static Trunk Standing(Stem stem, LandCell c, int pasture)
        {
            byte id = (byte)(stem.Identity & 255);
            if (id == 0 || id >= Habits.Length) id = 2;
            var habit = Habits[id];
            // In the open it stays a low broad tree, pruned by wind and teeth.
            int lee = Lee(c);
            int height = Math.Max((int)Math.Round((double)stem.Height * 128), (habit.Least + (habit.Most - habit.Least) * (int)(stem.Identity >> 8 & 63) / 64) * lee / 1000);
            height = Math.Max(Math.Min(height, 320), height * (1000 - Math.Max(0, pasture) * 33 / 10) / 1000);
            ulong draw = Rules.Stream(stem.Identity, 0x5354414eUL);
            return new Trunk(stem.At, height * .01f, height * habit.Bole * 1e-5f, height * habit.Crown * 1e-4f, habit.Kind, id,
                (byte)(draw >> 24), (byte)(draw >> 32), 0, false, true);
        }
    }
}
