using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Labyrinth.Contracts;
using Labyrinth.World;
using static Labyrinth.Checks.Program;
using static Labyrinth.Contracts.SurveyGrid;

namespace Labyrinth.Checks
{
    internal static partial class WorldSuite
    {
        static partial void CheckPlants(SurveyedIsland island)
        {
            var a = island.Atlas;
            var natural = new PlantReview(island, a.Plants, null);
            var renewed = new PlantReview(island, a.Regrowth, a.Ruins);
            renewed.Occupied();
            CheckPlantBeds();
            CheckRecruitment(island);

            // A different caller cannot reroll a fixed survey. Retry from
            // the original bank after blocking one actual root with stone.
            var old = a.Plants.Cells.ToArray();
            var sites = a.Plants.Sites.ToArray();
            var stem = sites.First(s => s.Kind == Feature.Tree);
            var far = sites.Last(s => s.Kind == Feature.Tree && s.At.Distance(stem.At) > 120);
            var edit = new RuinCell[Count];
            edit[stem.Cell].WallCm = 400;
            var gap = Succession.Grow(island.Seed, a.Land, a.Plants, new LayerMap<RuinCell>(edit), default);
            Require(gap[stem.Cell].Tree == 0 && gap[far.Cell].Equals(old[far.Cell]) &&
                    gap.Sites.Contains(far) && a.Plants.Cells.SequenceEqual(old) && a.Plants.Sites.SequenceEqual(sites),
                    "Felling a tree changed a distant stand or rewrote the first survey");
            var replay = Succession.Grow(Rules.Successor(island.Seed), a.Land, null, null, CancellationToken.None);
            Require(replay.Cells.SequenceEqual(old) && replay.Sites.SequenceEqual(sites),
                    "Growth depends on seed after the land is fixed");
            var retry = Succession.Grow(~island.Seed, a.Land, a.Plants, a.Ruins, default);
            Require(retry.Cells.SequenceEqual(a.Regrowth.Cells) && retry.Sites.SequenceEqual(a.Regrowth.Sites),
                    "Regrowth depends on a previous attempt");
            Console.WriteLine($"Plants {island.Seed}  {a.Plants.Sites.Count} first, {a.Regrowth.Sites.Count} renewed, " +
                $"{natural.Richness} / {renewed.Richness} species, {natural.Links} dispersals, " +
                $"{island.Trees.Count} retained stems, {renewed.Tidal} submerged, gap at {stem.Cell}");
        }

        sealed class PlantReview
        {
            readonly SurveyedIsland island;
            readonly LayerMap<LandCell> land;
            readonly LayerMap<PlantCell> map;
            readonly LayerMap<RuinCell> ruins;
            readonly int[] trees = new int[Count], vines = new int[Count];
            readonly byte[] skylight = new byte[Count], canopy = new byte[Count], visited = new byte[Count];
            readonly bool[] stone = new bool[Count], fallen = new bool[Count];
            readonly float widest, deepest;
            readonly HashSet<byte> species = new();
            internal int Richness => species.Count;
            internal int Links, Tidal;

            internal PlantReview(SurveyedIsland island, LayerMap<PlantCell> map, LayerMap<RuinCell> ruins)
            {
                this.island = island;
                this.map = map;
                this.ruins = ruins;
                land = island.Atlas.Land;
                Require(map.Sites.Count < 20000, "Plant site budget");
                foreach (var plant in map.Sites) widest = MathF.Max(widest, plant.Radius);
                for (int id = 1; id <= FieldGuide.PlantCount; id++)
                    deepest = MathF.Max(deepest, FieldGuide.Plant(id).Depth.Max);
                foreach (var site in land.Sites)
                {
                    if (site.Kind is not (Feature.Boulder or Feature.Outcrop)) continue;
                    Verify(OwnsRoot(site, land),
                           site.Cell, "Rock crosses into a neighbouring root plate");
                    stone[site.Cell] = true;
                }
                if (ruins != null)
                    foreach (var site in ruins.Sites)
                        if (site.Kind == Feature.FallenTree) fallen[site.Source] = true;
                for (int n = 0; n < map.Sites.Count; n++) Site(n);
                CheckNeighbours();
                for (int i = 0; i < Count; i++) Cell(i);
                for (int i = 0; i < Count; i++)
                {
                    if (First(map[i]) == 0 || visited[i] != 0) continue;
                    int j = i;
                    while (visited[j] == 0 && map[j].Source != j) { visited[j] = 1; j = map[j].Source; }
                    Verify(visited[j] != 1, i, "Cyclic propagule donors");
                    for (j = i; visited[j] == 1; j = map[j].Source) visited[j] = 2;
                }
            }

            // The broad circle may now enter the next cell. Compare
            // the entire footprint to the neighbouring trunk reserve,
            // once on the original island and again after regrowth.
            void CheckNeighbours()
            {
                var north = new Geography(default, new Point(0,1));
                foreach (var site in land.Sites)
                {
                    if (site.Kind != Feature.Outcrop) continue;
                    var face = new RockProfile(site,north,land);
                    for (int x = -1; x <= 1; x++)
                    for (int z = -1; z <= 1; z++)
                    {
                        int i = site.Cell+x+z*Side;
                        if (trees[i] == 0) continue;
                        Point root = Trunk(i).At;
                        for (int k = 0; k < face.Sides; k++)
                            Verify(!face.Contains(root) &&
                                   Geometry.Segment(root,face.Edge(k),face.Edge(k+1)) >= .5499f,
                                   i,"Bole crossed an attached rock");
                    }
                }
            }

            void Verify(bool valid, int i, string what)
            {
                if (!valid) Require(false, $"Seed {island.Seed} {(ruins == null ? "first" : "renewed")} cell {i} {what}");
            }

            static bool Lower(in PlantSpecies s) => s.Light.Max < 1 && (s.Support & Rooting.Litter) != 0;
            static byte First(in PlantCell p) => p.Tree != 0 ? p.Tree : p.Shrub != 0 ? p.Shrub :
                                                 p.Herb != 0 ? p.Herb : p.Climber;
            SiteRecord Trunk(int i) => map.Sites[trees[i] - 1];

            void Site(int n)
            {
                var site = map.Sites[n];
                int i = site.Cell;
                Verify((uint)i < Count && Owner(site.At) >= 0 && site.Source == i &&
                       (n == 0 || map.Sites[n - 1].Cell <= i) && site.Subtype > 0 &&
                       site.Subtype <= FieldGuide.PlantCount && Rules.Finite(site.Y) &&
                       site.Radius > 0 && site.Height > 0 && site.Direction.Finite &&
                       (site.Direction.Squared == 0 || MathF.Abs(site.Direction.Length - 1) < .001f),
                       i, "Missing site dimensions, cause or survey position");
                var p = map[i];
                var s = FieldGuide.Plant(site.Subtype);
                Verify(site.Height <= s.Height && site.Radius <= s.Spread, i, "Overgrown site");
                if (site.Kind == Feature.Vine)
                {
                    Verify(vines[i] == 0 && site.Why == Cause.Support && site.Subtype == p.Climber,
                           i, "Unmatched climber");
                    vines[i] = n + 1;
                    if (p.Tree != 0)
                    {
                        Verify(trees[i] != 0 && site.Parent == 0 && Trunk(i).At.Equals(site.At) &&
                               site.Y == Trunk(i).Y && site.Height <= Trunk(i).Height &&
                               (s.Support & Rooting.Tree) != 0, i, "Detached tree vine");
                        return;
                    }
                    Verify(ruins != null && ruins[i].WallCm >= 40 && site.From == Epoch.Ruins &&
                           site.Parent > 0 && site.Parent <= ruins.Sites.Count && (s.Support & Rooting.Masonry) != 0,
                           i, "Missing wall support");
                    var wall = ruins.Sites[site.Parent - 1];
                    Point d = site.At - wall.At;
                    Verify(wall.Kind is Feature.Wall or Feature.Ruin or Feature.Rubble &&
                           MathF.Abs(d.Dot(wall.Direction.Right)) < .001f && d.Length <= wall.Radius + .001f &&
                           site.Y >= wall.Y && site.Y + site.Height <= wall.Y + wall.Height + .001f,
                           i, "Climber outside its actual stone span");
                    return;
                }

                Verify(site.Kind == Feature.Tree && trees[i] == 0 && !stone[i] && !fallen[i] &&
                       p.Tree == site.Subtype && site.Height >= 1 && site.Height <= 32 && site.Parent == 0 &&
                       (site.From == Epoch.Land && site.Why is Cause.Competition or Cause.Dispersal ||
                        ruins != null && site.From == Epoch.Ruins && site.Why == Cause.Regrowth),
                       i, "Invalid bole or source");
                var bed = island.Land.Sample(site.At, levelsOnly: true);
                Verify(site.At.Distance(At(i)) + .55f <= Step * .5f && site.Y == bed.Y &&
                       s.Elevation.Allows(site.Y - Harbor.Sea) &&
                       (bed.Depth == 0 || s.Form == GrowthForm.Mangrove), i, "Floating or drowned bole");
                trees[i] = n + 1;
                // Independently measure interception of sky by established
                // neighbours before admitting a sheltered, litter-rooted tree.
                float fringe = Step / 2f + .32f * site.Height;
                float reach = fringe + site.Radius;
                int radius = (int)MathF.Ceiling((MathF.Max(reach, site.Radius + widest) + Step) / Step);
                for (int z = -radius; z <= radius; z++)
                for (int x = -radius; x <= radius; x++)
                {
                    int j = i + z * Side + x;
                    if ((uint)j >= Count || (uint)(i % Side + x) >= Side) continue;
                    if (j != i && trees[j] > 0)
                    {
                        var other = Trunk(j);
                        Verify(site.At.Distance(other.At) >= site.Radius + other.Radius, i, "Intersecting crowns");
                    }
                    float edge = reach - site.At.Distance(At(j));
                    if (edge <= 0) continue;
                    float interception = (.48f + .43f * s.Leaves / 255f) *
                        MathF.Min(1, edge / (fringe + .25f * site.Radius));
                    canopy[j] += (byte)((255 - canopy[j]) * interception + .5f);
                    if (!Lower(s)) skylight[j] += (byte)((255 - skylight[j]) * interception + .5f);
                }
            }

            void Cell(int i)
            {
                var p = map[i];
                var l = land[i];
                var r = ruins == null ? default : ruins[i];
                byte first = First(p);
                int sky = (l.Sun * (255 - r.Shade) + 127) / 255;
                int under = (sky * (255 - p.Canopy) + 127) / 255;
                if (l.Depth <= deepest && i >= Side && i < Count - Side && i % Side > 0 && i % Side < Side - 1)
                    Verify(p.Canopy == canopy[i], i, "Canopy disagrees with the surrounding crowns");
                Verify((trees[i] != 0) == (p.Tree != 0) && (vines[i] != 0) == (p.Climber != 0) &&
                       (p.Tree == 0 || p.Canopy > 0 && p.HeightCm >= (int)(100 * Trunk(i).Height + .5f)) &&
                       (p.Shrub == 0 ? p.Light == under : p.Light <= under) && p.Litter >= p.Canopy / 2,
                       i, "Site count, light, height or litter inconsistent");
                if (first == 0)
                {
                    Verify(p.Fruit + p.Seeds + p.Nectar + p.Leaves + p.Cover + p.HeightCm == 0 &&
                           (p.Litter == 0 ? p.Source == -1 : (uint)p.Source < Count && map[p.Source].Tree > 0),
                           i, "Phantom production or litter without donor");
                    return;
                }

                var h = PlantHabitat.Measure(land, ruins, i, stone[i]);
                int fruit = 0, seeds = 0, nectar = 0, leaves = 0, tallest = 0;
                void Winner(byte id, int light)
                {
                    if (id == 0) return;
                    species.Add(id);
                    var s = FieldGuide.Plant(id);
                    bool tree = s.Form is GrowthForm.Broadleaf or GrowthForm.Conifer or GrowthForm.Mangrove or GrowthForm.Palm;
                    Verify((p.Tree == id) == tree && (p.Shrub == id) == (s.Form == GrowthForm.Shrub) &&
                           (p.Climber == id) == (s.Form == GrowthForm.Vine) &&
                           (p.Herb == id) == (!tree && s.Form != GrowthForm.Shrub && s.Form != GrowthForm.Vine),
                           i, "Wrong plant stratum");
                    if (tree && Lower(s)) light = (light * (255 - skylight[i]) + 127) / 255;
                    var support = h.Ground;
                    if (!tree && p.Tree != 0) support |= Rooting.Tree;
                    if (!tree && p.Litter != 0) support |= Rooting.Litter;
                    if (r.WallCm > 0) support &= Rooting.Masonry;
                    float depth = MathF.Max(l.Depth, .01f * r.FloodCm);
                    if ((s.Support & support) == 0 || !s.Elevation.Allows(l.Height - Harbor.Sea) ||
                        !s.Depth.Allows(depth) || !s.Slope.Allows(l.Slope) || !s.Light.Allows(light / 255f) ||
                        !s.Soil.Allows(l.SoilCm * .01f) || !s.Temperature.Allows(l.Temperature10 * .1f) ||
                        !s.Moisture.Allows(Math.Max(l.Moisture, r.Damp) / 255f) || !s.Salt.Allows(l.Salt / 255f) ||
                        !s.Fertility.Allows(l.Fertility / 255f)) Verify(false, i, $"Unsuitable habitat for {s.Name}");
                    if (tree || p.Shrub == id)
                        Verify(r.WallCm == 0 && r.Road < 96 && r.Debris < 128, i, "Woody plant on blocked soil");
                    if (tree && s.Form != GrowthForm.Mangrove && island.Atlas.StandHistory)
                        Verify((l.Salt <= 2 || Trunk(i).Y - Harbor.Sea > .77f) &&
                               (s.Form != GrowthForm.Conifer || l.Temperature10 <= 190 + 20 * l.Wind / 255),
                               i, "Tree rooted below the wrack line or without a cool season");
                    if (s.Form == GrowthForm.Moss)
                        Verify((s.Support & support & (Rooting.Rock | Rooting.Masonry)) != 0 &&
                               Math.Max(l.Moisture, r.Damp) >= 128 && light <= 127, i, "Unsupported moss");
                    if (s.Form == GrowthForm.Lily)
                        Verify(l.Vx == 0 && l.Vz == 0 && (l.Form & (Landform.Sea | Landform.Channel)) == 0 &&
                               l.Salt <= 7 && depth > 0 && (r.FloodCm > 0 ||
                               (l.Form & (Landform.Pond | Landform.Lake | Landform.Marsh)) != 0),
                               i, "Lily outside a shallow, still, fresh pool");
                    if (s.Form == GrowthForm.Mangrove)
                        Verify(l.Vx == 0 && l.Vz == 0 && l.Salt > 0 && l.SoilCm > 0 &&
                               (l.Rock is Lithology.Sediment or Lithology.Alluvium || (l.Form & Landform.Marsh) != 0) &&
                               (depth > 0 ? l.WaterCm == Terrain.Tide && (l.Form & Landform.Sea) != 0 :
                                l.Flood > 0 && l.Height - Harbor.Sea <= 1.2f), i, "Mangrove beyond tidal mud");
                    fruit += s.Fruit;
                    seeds += s.Seeds;
                    nectar += s.Nectar;
                    leaves += s.Leaves;
                    float height = tree ? Trunk(i).Height : id == p.Climber ? map.Sites[vines[i] - 1].Height : s.Height;
                    tallest = Math.Max(tallest, (int)(height * 100 + .5f));
                }
                Winner(p.Tree, sky);
                Winner(p.Shrub, under);
                Winner(p.Herb, p.Light);
                Winner(p.Climber, p.Light);
                static bool Yield(byte actual, int possible) => actual <= possible && (actual == 0) == (possible == 0);
                Verify(Yield(p.Fruit, fruit) && Yield(p.Seeds, seeds) && Yield(p.Nectar, nectar) &&
                       Yield(p.Leaves, leaves) && p.Cover > 0 && p.HeightCm > 0 && p.HeightCm <= tallest,
                       i, "Production or height exceeds its plants");
                if (p.Source == i) return;
                Links++;
                float reach = FieldGuide.Plant(first).Dispersal;
                Verify((uint)p.Source < Count && First(map[p.Source]) == first &&
                       At(i).Distance(At(p.Source)) <= reach &&
                       (p.Tree == 0 || Trunk(i).At.Distance(Trunk(p.Source).At) <= reach),
                       i, "Missing or distant propagule donor");
            }

            internal void Occupied()
            {
                var harbor = island.Port.Harbor;
                var seen = new HashSet<int>();
                Require(island.Trees.Count <= Woodland.MaxTrees &&
                        !island.Rejections.Any(r => r.Contains("Invalid tree inventory")), "Invalid stem inventory");
                foreach (var stem in island.Trees)
                {
                    Point p = stem.At;
                    int i = Index(island.Frame.ToGeographic(p));
                    Verify(seen.Add(i) && trees[i] > 0 && island.Frame.ToWorld(Trunk(i).At).Equals(p) &&
                           stem.Height == Trunk(i).Height && stem.Identity == ((ulong)(uint)i << 8 | map[i].Tree),
                           i, "Stem differs from measured root");
                    var s = island.Sample(p);
                    Verify(s.Wear == 0 && MathF.Abs(s.Y - Trunk(i).Y) < .001f, i, "Trunk on graded or worn ground");
                    foreach (var block in island.Walls) Verify(!block.Contains(p, .55f), i, "Trunk inside a wall");
                    foreach (var plot in island.Plots) Verify(!plot.Walls.Contains(p, .55f), i, "Trunk inside a room");
                    for (int j = 1; j < island.Road.Count; j++)
                        Verify(Geometry.Segment(p, island.Road[j - 1], island.Road[j]) >= 2.4f, i, "Trunk on road");
                    if (s.Depth > 0)
                    {
                        Tidal++;
                        var species = FieldGuide.Plant(map[i].Tree);
                        Verify(species.Form == GrowthForm.Mangrove && species.Depth.Allows(s.Depth) &&
                               MathF.Abs(s.Water - Harbor.Sea) < .01f, i, "Unsupported tidal root");
                    }
                    float radius = Trunk(i).Radius;
                    if (p.Z > harbor.Landing.Z + radius || p.Z < harbor.Ship.Z - Harbor.ShipHalfLength - radius ||
                        MathF.Abs(p.X - harbor.Landing.X) > MathF.Abs(Tender.Offset) +
                        harbor.LaunchHalfLength + harbor.LaunchHalfWidth + radius) continue;
                    Verify(!harbor.OnShip(p) && !harbor.OnPier(p), i, "Blocked mooring");
                    for (int j = 0; j < 2 * harbor.Crossing; j++)
                        Verify(!harbor.OnBoat(p, j, -radius, -radius), i, "Blocked launch");
                }
                foreach (var site in land.Sites)
                {
                    if (site.Kind != Feature.Cavern) continue;
                    var cave = new Cavern(site, island.Frame);
                    foreach (var tree in map.Sites)
                    {
                        if (tree.Kind != Feature.Tree) continue;
                        var p = island.Frame.ToWorld(tree.At);
                        Verify(Geometry.Segment(p, cave.Mouth - cave.Inward * cave.Apron, cave.Rear) >
                               cave.Radius + .55f + .7f, tree.Cell, "Trunk on a cave approach or roof");
                    }
                }
            }
        }

        // Exercise both directions and the rotated extremities between
        // ticks even when a particular island has no mangroves near port.
        static void CheckLaunchCanopy()
        {
            for (int bays = Harbor.WorkingBays; bays <= Harbor.MaxBays; bays++)
            {
                var h = new Harbor(new Point(516.75f, -473.15f), bays, davits: true);
                var old = new Harbor(h.Landing, bays);
                var first = h.Passage(0);
                // A root can sit beyond the oars at the first station
                // while a wider crown would still overhang the stroke.
                float z = first.Center.Z - h.Toe.Z;
                float port = Fairway.Strips.Where(s => z >= s.Along - s.Length && z <= s.Along)
                                           .Min(s => s.Across - s.Half);
                var rim = h.Toe + new Point(port - .3f, z);
                Require(!PlantSupport.BlocksBerth(old, first.Center, 0) &&
                        PlantSupport.BlocksBerth(h, first.Center, 0) &&
                        !PlantSupport.BlocksBerth(h, rim, 0) && PlantSupport.BlocksBerth(h, rim, .35f) &&
                        !Fairway.Swept(h, h.Landing, 0), "Changing the launch did not move the shore clearance");
                for (int j = 0; j <= 4 * h.Crossing; j++)
                {
                    var pose = h.Passage(j * .5f);
                    for (int end = -1; end <= 1; end += 2)
                    for (int side = -1; side <= 1; side += 2)
                    {
                        var tip = pose.World(new Point(side * Tender.HalfBeam, end * Tender.HalfLength));
                        Require(Fairway.Swept(h, tip, 0), "Launch corner outside the sounded fairway");
                        var oar = Tender.Oar(pose, side);
                        var extremity = end < 0 ? oar.Handle : oar.Blade;
                        Require(Fairway.Swept(h, pose.World(extremity), 0), "Oar outside the sounded fairway");
                    }
                }
            }
        }

        // Matched quadrats in otherwise deep water isolate one variable.
        // A retained pocket 12 m from an adult can establish where identical
        // soil 96 m away lacks a parent. All elevations here are above sea.
        static void CheckPlantBeds()
        {
            CheckLaunchCanopy();
            const int adult = Count / 2, edge = adult + 3, isolated = adult + 24, wall = adult + 48;
            const int nurse = adult + 72, cove = adult + 36;
            const int strand = adult + 96, bar = adult - 120;
            const int pond = adult - 24, stone = adult - 48, flat = adult - 72, ridge = adult - 96;
            static LandCell Bed(int elevation = 1300, int depth = 0) => new LandCell
            {
                BedCm = (short)(Terrain.Tide + elevation), WaterCm = (short)(Terrain.Tide + elevation + depth),
                SoilCm = 50, Fertility = 135, Sun = 170, Moisture = 155, Wind = 35,
                Grade = 128, Temperature10 = 175, Rock = Lithology.Alluvium
            };
            static GrowthForm Form(int id) => FieldGuide.Plant(id).Form;
            var samples = new LandCell[Count];
            Array.Fill(samples, Bed(-1200, 1200));
            samples[adult] = samples[adult + 1] = Bed();
            // A fog fir can send seed onto shallower ground. An oak at
            // this site would need 45 cm of soil at the receiving end.
            samples[adult].Temperature10 = samples[adult + 1].Temperature10 = 145;
            samples[edge] = Bed();
            samples[edge].SoilCm = 30;
            samples[edge].Moisture = 173;
            samples[edge].Sun = 185;
            samples[edge].Temperature10 = 150;
            samples[isolated] = samples[edge];
            samples[cove] = Bed();
            samples[cove].Temperature10 = 205;
            samples[strand] = Bed(95);
            samples[strand].Temperature10 = 248;
            samples[strand].Form = Landform.Beach;
            samples[strand].Salt = 100;
            samples[strand].Sun = 211;
            samples[bar] = Bed(950);
            samples[bar].SoilCm = 45;
            samples[bar].Fertility = 105;
            samples[bar].Moisture = 86;
            samples[bar].Sun = 198;
            samples[bar].Form = Landform.Beach;
            samples[nurse] = Bed();
            samples[nurse].Sun = 249;
            samples[nurse].Fertility = 165;
            samples[nurse].SoilCm = 65;
            samples[nurse].Grade = 330;
            samples[nurse].Temperature10 = 160;
            samples[wall] = Bed();
            samples[wall].Temperature10 = 200;
            samples[wall].Fertility = 160;
            samples[wall].Moisture = 162;
            samples[wall].Sun = 180;
            samples[wall].Grade = 90;
            samples[pond] = Bed(depth: 55);
            samples[pond].Form = Landform.Pond;
            samples[pond].Moisture = 255;
            samples[stone] = Bed();
            samples[stone].Rock = Lithology.Granite;
            samples[stone].SoilCm = 0;
            samples[stone].Moisture = 195;
            samples[stone].Grade = 1460;
            samples[stone].Sun = 72;
            samples[flat] = Bed(-24, 24);
            samples[flat].Rock = Lithology.Sediment;
            samples[flat].Salt = samples[flat].Moisture = samples[flat].Flood = 255;
            samples[flat].Form = Landform.Sea;
            samples[flat].Sun = 201;
            samples[flat].Temperature10 = 265;
            samples[ridge] = Bed(29000);
            samples[ridge].SoilCm = 36;
            samples[ridge].Fertility = 92;
            samples[ridge].Temperature10 = 83;
            samples[ridge].Moisture = 114;
            samples[ridge].Grade = 650;
            samples[ridge].Sun = 180;
            var original = new LayerMap<LandCell>(samples);
            var p = Succession.Grow(0, original, null, null, default);
            Require(p[adult].Tree > 0 && p[adult + 1].Tree == 0 && p[adult + 1].Light < samples[adult + 1].Sun &&
                    p[edge].Tree == p[adult].Tree && p[edge].Source == adult && p[isolated].Tree == 0,
                    "No competition, crown shade or limited seed reach");
            Require(Form(p[pond].Herb) == GrowthForm.Lily && Form(p[stone].Herb) == GrowthForm.Moss &&
                    Form(p[flat].Tree) == GrowthForm.Mangrove && Form(p[ridge].Tree) == GrowthForm.Conifer &&
                    !FieldGuide.Plant(p[flat].Tree).Elevation.Allows(samples[flat].Height),
                    "Fresh pond, damp stone, intertidal mud or high ridge lost its specialist");
            // The sheltered cove is warm enough to fruit. Expose it to
            // the prevailing wind without changing its temperature, soil
            // or water. The distant ridge must retain its own population.
            var exposed = original.Cells.ToArray();
            exposed[cove].Wind = 175;
            var windy = Succession.Grow(0, new LayerMap<LandCell>(exposed), null, null, default);
            Require(Form(p[cove].Tree) == GrowthForm.Palm && Form(windy[cove].Tree) != GrowthForm.Palm &&
                    windy[ridge].Equals(p[ridge]) && windy[adult].Equals(p[adult]),
                    "A palm produced seed in a cold wind or a distant stand changed");

            var low = original.Cells.ToArray();
            low[strand].BedCm -= 18;
            low[strand].WaterCm -= 18;
            var wet = Succession.Grow(0, new LayerMap<LandCell>(low), null, null, default);
            Require(Form(p[strand].Tree) == GrowthForm.Palm && wet[strand].Tree == 0 &&
                    wet[flat].Equals(p[flat]) && wet[cove].Equals(p[cove]),
                    "The 77 cm beach grew a tree on the swash crest or flooding changed another bank");

            var warm = original.Cells.ToArray();
            warm[bar].Temperature10 = 235;
            var heated = new LayerMap<LandCell>(warm);
            var pine = Succession.Grow(0, heated, null, null, default);
            var hot = PlantHabitat.Measure(heated, null, bar);
            var conifer = FieldGuide.Plant(p[bar].Tree);
            Require(Form(p[bar].Tree) == GrowthForm.Conifer && Form(pine[bar].Tree) == GrowthForm.Broadleaf &&
                    hot.Fits(conifer, hot.Sun) && !hot.Reproduces(conifer) &&
                    pine[ridge].Equals(p[ridge]) && pine[strand].Equals(p[strand]),
                    "A temperate pine still set seed on a hot sand bar or another stand changed");
            var changed = original.Cells.ToArray();
            changed[pond].Vx = 1;
            changed[stone].Sun = 240;
            changed[flat].Rock = Lithology.Granite;
            changed[ridge].Temperature10 = -100;
            var q = Succession.Grow(0, new LayerMap<LandCell>(changed), null, null, default);
            Require(Form(q[pond].Herb) != GrowthForm.Lily && Form(q[stone].Herb) != GrowthForm.Moss &&
                    Form(q[flat].Tree) != GrowthForm.Mangrove && q[ridge].Tree == 0 &&
                    q[adult].Equals(p[adult]), "A specialist ignored its limit or changed a distant grove");
            var salt = original.Cells.ToArray();
            salt[pond].Salt = 32;
            salt[stone].Moisture = 24;
            var dry = Succession.Grow(0, new LayerMap<LandCell>(salt), null, null, default);
            Require(Form(dry[pond].Herb) != GrowthForm.Lily && Form(dry[stone].Herb) != GrowthForm.Moss &&
                    dry[flat].Equals(p[flat]), "Saline pool or dry stone retained a specialist");
            var fall = new SiteRecord { Kind = Feature.FallenTree, Source = nurse, From = Epoch.Plants,
                Subtype = p[nurse].Tree, Why = Cause.Erosion,
                Parent = 1 + Array.FindIndex(p.Sites.ToArray(), s => s.Kind == Feature.Tree && s.Cell == nurse) };
            var gap = Succession.Grow(0, original, p, new LayerMap<RuinCell>(new RuinCell[Count], new[] { fall }), default);
            Require(p[nurse].Climber > 0 && gap[nurse].Tree == 0 && gap[nurse].Climber == 0 &&
                    gap[nurse].Light > p[nurse].Light && gap[nurse].Litter < p[nurse].Litter &&
                    gap[isolated].Equals(p[isolated]), "Windthrow failed to release the shaded ground");
            var ruins = new RuinCell[Count];
            ruins[wall] = new RuinCell { WallCm = 400, Shade = 100, Damp = 180, Roots = 184 };
            var stonework = new SiteRecord { Kind = Feature.Ruin, At = At(wall), Direction = new Point(0, 1),
                Y = samples[wall].Height, Radius = 2, Height = 4, Source = wall, From = Epoch.Ancients };
            var supported = Succession.Grow(0, original, p, new LayerMap<RuinCell>(ruins, new[] { stonework }), default);
            var broken = Succession.Grow(0, original, p, new LayerMap<RuinCell>(ruins), default);
            Require(supported[wall].Tree == 0 && supported[wall].Climber != 0 && broken[wall].Climber == 0 &&
                    supported.Sites.Any(s => s.Kind == Feature.Vine && s.Cell == wall && s.Parent == 1) &&
                    supported[pond].Equals(broken[pond]), "Climber detached from its wall");
        }
    }
}
