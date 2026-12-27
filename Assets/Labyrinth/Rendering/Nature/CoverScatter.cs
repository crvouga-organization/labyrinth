using System;
using System.Collections.Generic;
using Labyrinth.Art;
using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;
using V4 = System.Numerics.Vector4;

namespace Labyrinth.Rendering
{
    // One scanned thing that lies on the land or a small plant that grows
    // there. Turned about the upright only, scaled evenly.
    internal readonly struct Strewn
    {
        // Scans come first, then the kinds of CoverPlants.
        public static int Kinds => Scans.Count + CoverPlants.Count;
        public static int Of(PlantKind kind) => Scans.Count + (int)kind;
        public bool Planted => Part >= Scans.Count;

        public readonly V At;
        public readonly float Yaw, Size;
        public readonly float Girth, Reach;     // metres round its middle, metres it is drawn from
        public readonly short Part;
        // An insect rests on it, so it stays whole for as long as one shows.
        public readonly bool Visited;
        internal const float Stay = 16;

        internal Strewn(V at, float yaw, float size, int part, bool visited = false)
        {
            At = at; Yaw = yaw; Size = size; Part = (short)part; Visited = visited;
            if (part >= Scans.Count)
            {
                ref readonly var plant = ref CoverPlants.At((PlantKind)(part - Scans.Count));
                Girth = Max(plant.Radius, .5f * plant.Height) * 1.25f * size;
                // The broad tufts retain their silhouette after the fine
                // turf has blended into the ground.
                float spread = part == Of(PlantKind.Tussock) ? 100 : 58;
                Reach = Rules.Clamp(16 + spread * plant.Height * size, 22, 110);
                return;
            }
            ref readonly var scan = ref Scans.At(part);
            float wide = Max(scan.MaxX - scan.MinX, scan.MaxZ - scan.MinZ) * size, tall = scan.MaxY * size;
            Girth = .5f * Sqrt(wide * wide + tall * tall);
            Reach = Rules.Clamp(14 + 62 * Max(tall, .42f * wide), 20, 130);
        }

        // Where a point of the part comes to lie.
        internal V Place(V p) => At + Turned(p, Yaw) * Size;
        internal static V Turned(V p, float yaw) => new V(p.X * Cos(yaw) + p.Z * Sin(yaw), p.Y, p.Z * Cos(yaw) - p.X * Sin(yaw));

        // Nearer parts keep more of the scan. Bigger ones keep it for longer.
        internal int Level(float away)
        {
            if (Planted) return away > Max(6 + 13 * Girth, Visited ? Stay : 0) ? 1 : 0;
            int levels = Scans.At(Part).Levels;
            if (levels < 3) return levels > 1 && away > 7 + 9 * Girth ? 1 : 0;
            return away < 7 + 10 * Girth ? 0 : away < 15 + 21 * Girth ? 1 : 2;
        }
    }

    // Undergrowth, loose stones and what the sea throws up. The survey says
    // which fern or bush grows where. The rest follows from moisture, litter,
    // sand and running water. Nothing here blocks the way: rocks too big to
    // step over come from Stones, which the authority knows too.
    internal sealed partial class CoverScatter
    {
        const int Tile = SurveyGrid.Chunk, Across = 32, Cells = Across * Across;
        const float Cell = Tile / (float)Across, Near = 52;
        const ulong Salt = 0x534341545445UL;

        // A bed grows in survey order. Consecutive things often share
        // a root, bank or stand. A box that encloses all their individual
        // tests can cheaply rule the whole group out, even mid-planting.
        struct Extent
        {
            V low, high;
            float reach;

            public void Include(in Strewn t)
            {
                var r = new V(1.1f * t.Girth);
                low = reach == 0 ? t.At - r : V.Min(low, t.At - r);
                high = reach == 0 ? t.At + r : V.Max(high, t.At + r);
                reach = Max(reach, t.Reach);
            }

            public bool Meets(V eye, ReadOnlySpan<V4> planes)
            {
                // Leave a millimetre for rounding the squared distance.
                float far = reach + .001f;
                return V.DistanceSquared(eye, V.Clamp(eye, low, high)) <= far * far &&
                    ForestPicker.Meets(planes, low, high);
            }
        }

        sealed class Row
        {
            public const int Batch = 16;
            public readonly List<Strewn> Items = new List<Strewn>();
            public readonly List<Extent> Groups = new List<Extent>();
            public Extent Whole;

            public void Add(in Strewn item)
            {
                Whole.Include(item);
                int group = Items.Count / Batch;
                if (group == Groups.Count) Groups.Add(default);
                var bounds = Groups[group];
                bounds.Include(item);
                Groups[group] = bounds;
                Items.Add(item);
            }
        }

        sealed class Bed
        {
            public readonly Row Small = new Row(), Large = new Row();
            public Point Middle;
            public List<PlantObservation> Patch;
            public int Planted, Done;   // survey entries placed, loose cells read
            public bool Grown;          // survey applied, even when no cell budget remained
        }

        readonly IIsland island;
        readonly ILayeredIsland layered;
        readonly CoverSurvey survey;
        readonly PlantCut plants;
        readonly Dictionary<int, Bed> beds = new Dictionary<int, Bed>();
        readonly Dictionary<int, List<Stone>> rocks = new Dictionary<int, List<Stone>>();
        readonly Dictionary<int, List<SiteRecord>> visited = new Dictionary<int, List<SiteRecord>>();
        readonly HashSet<int> feeding = new HashSet<int>();
        readonly List<Point> heads = new List<Point>();
        readonly Stack<List<PlantObservation>> spare = new Stack<List<PlantObservation>>();
        readonly List<int> old = new List<int>();
        readonly Maze maze;
        int lastX = int.MinValue, lastZ = int.MinValue;
        internal int Retained => beds.Count;
        internal int Pending
        {
            get
            {
                int count = 0;
                foreach (var bed in beds.Values)
                    if (bed.Patch != null) count += bed.Patch.Count - bed.Planted;
                return count;
            }
        }

        public CoverScatter(IIsland island, CoverSurvey survey, Stones stones)
        {
            this.island = island;
            this.survey = survey;
            layered = island as ILayeredIsland;
            maze = Maze.For(island);
            if (layered?.Atlas?.Regrowth != null) plants = new PlantCut(layered);
            foreach (var rock in stones.All)
            {
                int tile = SurveyGrid.Owner(island.Frame.ToGeographic(rock.At));
                if (!rocks.TryGetValue(tile, out var list)) rocks.Add(tile, list = new List<Stone>());
                list.Add(rock);
            }
            foreach (var body in stones.Bodies) survey.Mark(body.At, body.Radius * .95f);
            if (layered?.Atlas?.Wildlife == null) return;
            if (plants != null && survey.Regional && layered.Atlas.StandHistory) meals = GatherMeals();
            foreach (var home in layered.Atlas.Wildlife.Homes)
            {
                if (FieldGuide.Animal(home.Species).Activity != Behaviour.Pollinate || feeding.Contains(home.Food) ||
                    !PlantSupport.VisibleFlower(island, layered.Atlas, home.Food, out var flower)) continue;
                Visit(flower);
            }
            var yard = survey.Hives;
            if (yard != null)
                foreach (var trip in yard.Flights) Visit(trip.Head);

            void Visit(in SiteRecord flower)
            {
                if (!feeding.Add(flower.Source)) return;
                int tile = SurveyGrid.Owner(flower.At);
                if (!visited.TryGetValue(tile, out var list)) visited.Add(tile, list = new List<SiteRecord>());
                list.Add(flower);
                PlantSupport.Bloom(flower, out var tip, out _);
                heads.Add(island.Frame.ToWorld(tip));
            }
        }

        // Follow can return early on every step of a long crossing. Free
        // distant beds as soon as the eye changes tile, including partial
        // ones. Keep a one-tile margin around the active five by five.
        void Trim(int cx, int cz)
        {
            if (cx == lastX && cz == lastZ) return;
            lastX = cx; lastZ = cz;
            old.Clear();
            foreach (int tile in beds.Keys)
                if (Math.Abs(tile % SurveyGrid.Chunks - cx) > 3 ||
                    Math.Abs(tile / SurveyGrid.Chunks - cz) > 3) old.Add(tile);
            foreach (int tile in old)
            {
                Release(beds[tile]);
                beds.Remove(tile);
            }
        }

        void Release(Bed bed)
        {
            if (bed.Patch == null) return;
            bed.Patch.Clear();
            spare.Push(bed.Patch);
            bed.Patch = null;
        }

        // Changing tile can interrupt several beds independently. True once
        // the survey and loose ground cover are complete around the eye.
        public bool Follow(Point eye, int cells)
        {
            if (plants == null) return true;
            Point geo = island.Frame.ToGeographic(eye);
            int cx = (int)Floor((geo.X + SurveyGrid.Span) / Tile), cz = (int)Floor((geo.Z + SurveyGrid.Span) / Tile);
            Trim(cx, cz);
            // The tile underfoot first, then the rings round it.
            for (int ring = 0; ring <= 2; ring++)
            for (int j = -ring; j <= ring; j++)
            for (int i = -ring; i <= ring; i++)
            {
                if (Math.Max(Math.Abs(i), Math.Abs(j)) != ring) continue;
                int x = cx + i, z = cz + j;
                if ((uint)x >= SurveyGrid.Chunks || (uint)z >= SurveyGrid.Chunks) continue;
                int tile = z * SurveyGrid.Chunks + x;
                if (!beds.TryGetValue(tile, out var bed))
                {
                    Point corner = SurveyGrid.Corner(tile);
                    beds.Add(tile, bed = new Bed { Middle = island.Frame.ToWorld(corner + new Point(Tile * .5f, Tile * .5f)) });
                }
                if (bed.Done == Cells) continue;
                if (cells <= 0) return false;
                if (!bed.Grown && !Grow(tile, bed, ref cells)) return false;
                while (bed.Done < Cells && cells-- > 0) Washed(tile, bed.Done++, bed);
                if (bed.Done < Cells) return false;
            }
            return true;
        }

        static void Put(Bed bed, V at, float yaw, float size, int part, bool visited = false)
        {
            var thing = new Strewn(at, yaw, size, part, visited);
            (thing.Reach > Near ? bed.Large : bed.Small).Add(thing);
        }

        // Seats it on the lowest ground under its rim, so nothing floats.
        bool Seat(Point p, float reach, float steep, out V at) =>
            Seat(p, reach, steep, out at, out _);

        bool Seat(Point p, float reach, float steep, out V at, out float here)
        {
            here = survey.Level(p);
            float low = here, top = here;
            for (int k = 0; k < 4; k++)
            {
                float y = survey.Level(p + Point.Forward(k * PI / 2) * reach);
                low = Min(low, y); top = Max(top, y);
            }
            at = new V(p.X, .55f * low + .45f * here, p.Z);
            return top - low <= steep * 2 * reach;
        }

        // Which slice of the material library gives a part its grain close to,
        // and whether moss takes to it. Slices are numbered as the shaders do.
        internal static (int Slice, float Moss) Grain(ScanKind kind) => kind switch
        {
            ScanKind.Boulder => (15, 1), ScanKind.CoastRock => (16, .5f), ScanKind.Stone => (16, .6f),
            ScanKind.Log or ScanKind.Stump or ScanKind.Root or ScanKind.Bark => (6, 1), ScanKind.Driftwood => (6, 0),
            _ => (-1, 0)
        };

        static bool Any(ScanKind kind) => Scans.Of(kind).Count > 0;
        // Variants share a stem and end in a letter.
        static int[] Named(string stem)
        {
            var found = new List<int>();
            for (int i = 0; i < Scans.Count; i++)
                if (Scans.At(i).Name.StartsWith(stem + "-", StringComparison.Ordinal)) found.Add(i);
            return found.ToArray();
        }
        static readonly int[] Shingle = Named("shingle"), Loose = Named("stone");
        static int From(int[] parts, ulong key) => parts.Length == 0 ? -1 : parts[(int)((key >> 32) % (ulong)parts.Length)];

        // One bed can have hundreds of sites. Charge 48 cells for the
        // lookup and one cell per pair of entries. Preserve survey order,
        // including stones and feeding sites placed just once at the start.
        bool Grow(int tile, Bed bed, ref int cells)
        {
            if (bed.Patch == null)
            {
                Read(tile, bed);
                cells -= 48;
            }
            while (bed.Planted < bed.Patch.Count)
            {
                if (cells <= 0) return false;
                int end = Math.Min(bed.Planted + 2, bed.Patch.Count);
                while (bed.Planted < end) Place(bed, bed.Patch[bed.Planted++]);
                cells--;
            }
            Release(bed);
            bed.Grown = true;
            return true;
        }

        void Read(int tile, Bed bed)
        {
            if (rocks.TryGetValue(tile, out var stones))
                foreach (var rock in stones)
                {
                    Put(bed, new V(rock.At.X, rock.Y, rock.At.Z), rock.Yaw, rock.Size, rock.Part);
                    // Splinters lie about its foot.
                    ulong own = Rules.Stream(island.Seed ^ Salt, (ulong)(uint)(rock.At.X * 64) << 32 | (uint)(int)(rock.At.Z * 64));
                    int count = 2 + (int)(4 * Rules.Unit(own, 1));
                    for (int k = 0; k < count; k++)
                    {
                        ulong id = Rules.Stream(own, (ulong)k + 5);
                        Point p = rock.At + Point.Forward(2 * PI * Rules.Unit(id, 1)) * (rock.Radius * (1.05f + .55f * Rules.Unit(id, 2)));
                        if (survey.Lane(p) > 1.4f) Pebble(bed, p, id, .7f, 1.2f);
                    }
                }
            if (visited.TryGetValue(tile, out var flowers)) foreach (var flower in flowers) Feed(bed, flower);
            bed.Patch = spare.Count > 0 ? spare.Pop() : new List<PlantObservation>();
            plants.Read(tile, bed.Patch);
        }

        void Place(Bed bed, in PlantObservation plant)
        {
            if (plant.Tier == PlantTier.Tree || plant.Support is Rooting.Masonry or Rooting.Tree or Rooting.StillWater) return;
            var species = FieldGuide.Plant(plant.Site.Subtype);
            ulong key = Rules.Stream(island.Seed ^ Salt, (ulong)(8 * plant.Sample + (int)plant.Tier));
            Point root = island.Frame.ToWorld(plant.Site.At);
            if (plant.Tier == PlantTier.Litter) { Fallen(bed, root, key, plant); return; }
            switch (species.Form)
            {
                case GrowthForm.Grass: case GrowthForm.TallGrass:
                    if (meals != null)
                    {
                        bool tall = species.Form == GrowthForm.TallGrass;
                        SeedHeads(bed, root, key, plant, tall);
                        Leaves(bed, root, key, plant, tall);
                    }
                    break;
                case GrowthForm.Fern: Ferns(bed, root, key, plant); break;
                case GrowthForm.Succulent:
                    if (survey.Regional) Runners(bed, root, key, plant);
                    break;
                case GrowthForm.Shrub: Bush(bed, root, key, plant); break;
                case GrowthForm.Flower: case GrowthForm.Herb: Blossom(bed, root, key, plant); break;
                case GrowthForm.Reed: case GrowthForm.Sedge: Rushes(bed, root, key, plant, species.Form == GrowthForm.Reed); break;
            }
        }

        bool Open(Point p, float radius, out CoverSpot spot)
        {
            spot = survey.At(p);
            return spot.Room > .25f && spot.Wear < .30f && spot.Lane > radius + 1.5f;
        }

        // Sets a plant down so high, in metres. False where there is no room.
        bool Plant(Bed bed, Point p, ulong key, PlantKind kind, float high, float steep = 1, byte succulent = 0)
        {
            ref readonly var card = ref CoverPlants.At(kind);
            float size = Rules.Clamp(high / card.Height, .45f, 2.2f);
            // Nothing tall grows in the courts. It would hide what hunts there.
            if (maze != null && maze.Contains(p)) size = Min(size, .55f / card.Height);
            float reach = card.Radius * size * .6f;
            if (!Open(p, reach, out var spot) || Brackish(p, spot, kind) || Hides(p, kind, size)) return false;
            if (succulent != 0)
            {
                int cell = SurveyGrid.Index(island.Frame.ToGeographic(p));
                if (!RegionalCover.TakesRoot(layered.Atlas, cell, spot, succulent)) return false;
            }
            if (!Seat(p, succulent == 0 ? .25f : Min(.12f, reach), steep, out var at)) return false;
            Put(bed, at - new V(0, succulent == 0 ? .02f : .006f, 0), 2 * PI * Rules.Unit(key, 61), size, Strewn.Of(kind));
            return true;
        }

        // Only the salt marsh specialist tolerates shallow tidal flooding.
        // On open sand, bushes need an extra margin above the swash.
        internal static bool Brackish(Point p, in CoverSpot spot, PlantKind kind)
        {
            if (kind == PlantKind.Wrack) return false;
            if (kind == PlantKind.Saltwort)
                return spot.Height < LandMottle.Tide(p) - FieldGuide.Plant(73).Depth.Max;
            // A fern clump on the bank can put its last frond clear
            // across the stream. Test every displaced root separately.
            if (spot.Depth > 0 && kind is not (PlantKind.Reed or PlantKind.Rush)) return true;
            return spot.Reed <= 0 && spot.Height < LandMottle.Tide(p) +
                   (kind <= PlantKind.Berry && spot.Sand > .5f ? .8f : .1f);
        }

        // Offsets stay with the established parent, a close rosette at
        // the rock seam or spreading pairs of beach fig leaves in sand.
        void Runners(Bed bed, Point root, ulong key, in PlantObservation plant)
        {
            byte species = plant.Site.Subtype;
            var kind = RegionalCover.Succulent(species);
            if (kind == PlantKind.Count) return;
            int count = 1 + (int)(plant.Cover / 255f * (2 + 7 * Rules.Unit(key, 4)));
            for (int k = 0; k < count; k++)
            {
                ulong id = Rules.Stream(key, (ulong)k + 11);
                float run = k == 0 ? 0 : plant.Site.Radius * (1 + .57f * Sqrt(k)) * (.62f + .64f * Rules.Unit(id, 1));
                Point p = root + Point.Forward(k * 2.40f + 1.2f * Rules.Unit(id, 2)) * run;
                float height = plant.Site.Height * (k == 0 ? 1 : .48f + .46f * Rules.Unit(id, 3));
                Plant(bed, p, id, kind, height, succulent:species);
            }
        }

        // Whatever visits a flower has to get to it, and be seen there.
        internal bool Hides(Point p, PlantKind kind, float size)
        {
            if (kind is >= PlantKind.Dandelion and <= PlantKind.Sorrel or PlantKind.Marguerite) return false;
            float reach = .30f + CoverPlants.At(kind).Radius * size;
            foreach (var head in heads) if ((head - p).Squared < reach * reach) return true;
            return false;
        }

        // A stand of one kind: the frond differs from place to place.
        void Ferns(Bed bed, Point root, ulong key, in PlantObservation plant)
        {
            var kind = plant.Site.Height > .85f || plant.Light > 150 ? PlantKind.Bracken : Rules.Unit(key, 9) < .55f ? PlantKind.Fern : PlantKind.Buckler;
            Stand(bed, root, key, kind, 1 + (int)(plant.Cover / 255f * 3.4f * (.5f + Rules.Unit(key, 1))), Min(plant.Site.Height, kind == PlantKind.Bracken ? 1.15f : .75f));
        }

        void Stand(Bed bed, Point root, ulong key, PlantKind kind, int count, float high, int from = 0)
        {
            float girth = CoverPlants.At(kind).Radius * high / CoverPlants.At(kind).Height;
            for (int k = from; k < count; k++)
            {
                ulong id = Rules.Stream(key, (ulong)k + 11);
                Point p = root + Point.Forward(k * 2.4f + 1.6f * Rules.Unit(id, 1)) * (k == 0 ? 0 : girth * (1.1f + .9f * Rules.Unit(id, 2)) * Sqrt(k));
                Plant(bed, p, id, kind, high * (.68f + .55f * Rules.Unit(id, 4)));
            }
        }

        void Bush(Bed bed, Point root, ulong key, in PlantObservation plant)
        {
            float high = plant.Site.Height * (.8f + .4f * Rules.Unit(key, 2));
            var kind = plant.Site.Subtype switch
            {
                23 => PlantKind.Willow, 24 or 25 => PlantKind.Broadleaf, 18 or 19 or 20 or 21 or 22 => PlantKind.Berry,
                _ => Rules.Unit(key, 1) < .5f ? PlantKind.Laurel : PlantKind.Broadleaf
            };
            if (!Plant(bed, root, key, kind, Min(high, 2.1f))) return;
            // A grown bush has young ones about its skirt.
            if (Rules.Unit(key, 3) < .45f)
                Plant(bed, root + Point.Forward(2 * PI * Rules.Unit(key, 4)) * (high * .8f), Rules.Stream(key, 5), kind, high * (.4f + .25f * Rules.Unit(key, 6)));
        }

        // The same species wears the same flower all over the island.
        internal static PlantKind Wears(byte species) => species switch
        {
            27 => PlantKind.Periwinkle, 28 or 68 => PlantKind.Thrift, 69 => PlantKind.Celandine,
            70 => PlantKind.Sorrel, _ => PlantKind.Daisy
        };

        void Blossom(Bed bed, Point root, ulong key, in PlantObservation plant) =>
            Stand(bed, root, key, Wears(plant.Site.Subtype), 2 + (int)(plant.Cover / 255f * 5 * Rules.Unit(key, 1)),
                  Rules.Clamp(plant.Site.Height, .16f, .6f), feeding.Contains(plant.Sample) ? 1 : 0);

        const float Tallest = 1.3f;      // times the size a flower was painted

        // Bees and butterflies rest where the survey says a flower is open.
        // Stands one there by its head, whatever else there is no room for:
        // the size follows from how high that is above the root.
        void Feed(Bed bed, in SiteRecord site)
        {
            var kind = Wears(site.Subtype);
            PlantSupport.Bloom(site, out var open, out float high);
            Point top = island.Frame.ToWorld(open), root = island.Frame.ToWorld(site.At), foot = root, ahead = (top - root).Unit;
            // What the painted size falls short of, a long stem reaches. A
            // flower twice as tall has no larger head.
            if (high - survey.Level(root) > Tallest * CoverPlants.Head(kind).Y) kind = PlantKind.Marguerite;
            V head = CoverPlants.Head(kind);
            float reach = new Point(head.X, head.Z).Length, size = 0;
            for (int k = 0; k < 3; k++)
            {
                // On a raised bank it is set deeper instead.
                size = Max(.35f, (high - survey.Level(foot) + .02f) / head.Y);
                foot = top - ahead * (reach * size);
            }
            float yaw = Atan2(ahead.X, ahead.Z) - Atan2(head.X, head.Z);
            Put(bed, new V(top.X, high, top.Z) - Strewn.Turned(head, yaw) * size, yaw, size, Strewn.Of(kind), true);
        }

        // Taller stems among the blades that Cover draws at a bank.
        void Rushes(Bed bed, Point root, ulong key, in PlantObservation plant, bool reed)
        {
            var kind = reed && plant.Site.Height > 1.1f ? PlantKind.Reed : PlantKind.Rush;
            int count = 1 + (int)(plant.Cover / 255f * 3 * Rules.Unit(key, 1));
            float high = Rules.Clamp(plant.Site.Height, .6f, 2.1f);
            for (int k = 0; k < count; k++)
            {
                ulong id = Rules.Stream(key, (ulong)k + 11);
                Point p = root + Point.Forward(2 * PI * Rules.Unit(id, 1)) * (k * .45f);
                var spot = survey.At(p);
                float size = Rules.Clamp(high * (.7f + .45f * Rules.Unit(id, 3)) / CoverPlants.At(kind).Height, .4f, 1.4f);
                if (survey.Regional && spot.Room <= .25f) continue;
                if (spot.Wear > .3f || spot.Lane < 2 || Brackish(p, spot, kind) || Hides(p, kind, size) || !Seat(p, .2f, 1, out var at)) continue;
                Put(bed, at, 2 * PI * Rules.Unit(id, 2), size, Strewn.Of(kind));
            }
        }

        void Fallen(Bed bed, Point root, ulong key, in PlantObservation plant)
        {
            float mass = plant.Cover / 255f, draw = Rules.Unit(key, 1);
            var at = default(V);
            if (draw < .055f * mass + .01f && Any(ScanKind.Log)) Timber(bed, root, key, ScanKind.Log, .44f);
            else if (draw < .11f * mass && Any(ScanKind.Stump))
            {
                int part = Scans.Pick(ScanKind.Stump, (uint)(key >> 32));
                float size = Min(1, .42f / Scans.At(part).Height);
                if (Open(root, .6f, out _) && Seat(root, .35f, .7f, out at)) Put(bed, at, 2 * PI * Rules.Unit(key, 3), size, part);
            }
            else if (draw < .42f * mass && Any(ScanKind.Bark))
            {
                if (Open(root, .3f, out _) && Seat(root, .15f, .8f, out at))
                    Put(bed, at, 2 * PI * Rules.Unit(key, 3), .8f + .8f * Rules.Unit(key, 4), Scans.Pick(ScanKind.Bark, (uint)(key >> 32)));
            }
            else if (draw < .60f * mass && plant.Moisture > 105 && Any(ScanKind.Mushroom))
            {
                if (Open(root, .3f, out _) && Seat(root, .12f, .8f, out at))
                    Put(bed, at, 2 * PI * Rules.Unit(key, 3), .8f + .7f * Rules.Unit(key, 4), Scans.Pick(ScanKind.Mushroom, (uint)(key >> 32)));
            }
        }

        // Rolls to rest across the slope. Kept below the knee, so that nobody
        // needs to walk round it.
        void Timber(Bed bed, Point p, ulong key, ScanKind kind, float knee)
        {
            int part = Scans.Pick(kind, (uint)(Rules.Stream(key, 7) >> 32));
            ref readonly var scan = ref Scans.At(part);
            // A lane is measured up to three metres off, so nothing longer than that can be kept clear of it.
            bool lengthwise = scan.MaxZ - scan.MinZ > scan.MaxX - scan.MinX;
            float span = lengthwise ? scan.MaxZ - scan.MinZ : scan.MaxX - scan.MinX;
            float size = Min(Min(1.5f, 2.9f / span), knee * (.65f + .35f * Rules.Unit(key, 8)) / scan.Height), half = .5f * span * size;
            if (!Open(p, half, out _)) return;
            float east = survey.Level(p + new Point(1, 0)) - survey.Level(p - new Point(1, 0)), north = survey.Level(p + new Point(0, 1)) - survey.Level(p - new Point(0, 1));
            Point down = new Point(east, north), along = down.Squared > .003f ? down.Unit.Right : Point.Forward(2 * PI * Rules.Unit(key, 9));
            float a = survey.Level(p + along * (half * .8f)), b = survey.Level(p - along * (half * .8f)), mid = survey.Level(p);
            if (Abs(a - b) > .22f || mid > Max(a, b) + .15f || mid < Min(a, b) - .25f) return;
            // Its long side lies along the slope.
            float yaw = (lengthwise ? PI / 2 : 0) - Atan2(along.Z, along.X);
            Put(bed, new V(p.X, Min(mid, .5f * (a + b)) - .02f, p.Z), yaw, size, part);
        }

        bool Pebble(Bed bed, Point p, ulong key, float scale, float steep = 1)
        {
            int part = From(Loose, key);
            if (part < 0) return false;
            float draw = Rules.Unit(key, 21), high = (.07f + .10f * draw + .20f * draw * draw * draw) * scale;
            ref readonly var scan = ref Scans.At(part);
            float size = Rules.Clamp(high / scan.Height, .25f, 2.2f);
            if (scan.Height * size >= Stones.Knee * .9f ||
                !Seat(p, Min(.12f, scan.Radius * size), steep, out var at, out float here)) return false;
            // Bury the round underside, down to the widest belt on flat
            // ground. Leave at least a third above the centre on a bank.
            float bottom = size * scan.MinY, top = size * scan.MaxY;
            at.Y = Max(at.Y - .5f * (top + bottom), here - top + (top - bottom) / 3);
            Put(bed, at, 2 * PI * Rules.Unit(key, 22), size, part);
            return true;
        }

        // What water, weather and wheels have left on two metres of ground.
        void Washed(int tile, int cell, Bed bed)
        {
            ulong key = Rules.Stream(island.Seed ^ Salt, (ulong)tile << 16 | (uint)cell);
            Point geo = SurveyGrid.Corner(tile) + new Point(cell % Across + Rules.Unit(key, 1), cell / Across + Rules.Unit(key, 2)) * Cell;
            Point p = island.Frame.ToWorld(geo);
            var spot = survey.At(p);
            float above = spot.Height - Harbor.Sea, draw = Rules.Unit(key, 3), yaw = 2 * PI * Rules.Unit(key, 4);
            if (above < -1.1f || spot.Room < .2f && above > .1f) return;
            var ground = island.Sample(p);
            bool fresh = ground.Water > Harbor.Sea + .06f;
            float depth = ground.Water - ground.Y;
            var at = default(V);
            uint pick = (uint)(key >> 32);
            if (survey.Regional && (maze == null || !maze.Contains(p)))
            {
                // Geographic coordinates keep a colony on its bank when
                // another stretch of coast is chosen for the harbour.
                float patch = LandMottle.Patch(geo.X * .16f, geo.Z * .16f);
                var kind = RegionalCover.Colony(spot, ground, patch, Rules.Unit(key, 41), out float high, out int shoots);
                if (kind != PlantKind.Count && Plant(bed, p, key, kind, high))
                {
                    if (shoots > 1) Stand(bed, p, key, kind, shoots, high, 1);
                    return;
                }
            }
            if (fresh && depth > -.35f && depth < .8f)
            {
                // Bed and banks of a brook.
                if (draw < .10f && Shingle.Length > 0 && Seat(p, .5f, .5f, out at))
                    Put(bed, at, yaw, .55f + .4f * Rules.Unit(key, 5), From(Shingle, key));
                else if (draw < .62f)
                    for (int k = 0; k < 2; k++)
                    {
                        ulong id = Rules.Stream(key, (ulong)k + 31);
                        Point q = p + Point.Forward(2 * PI * Rules.Unit(id, 1)) * (.7f * k);
                        Pebble(bed, q, id, 1.5f, 1.5f);
                    }
                return;
            }
            if (spot.Sand > .25f && above < 2.2f)
            {
                if (above < -.05f)
                {
                    if (draw < .05f) Pebble(bed, p, key, 1.2f);
                    return;
                }
                if (spot.Wear > .35f) return;
                if (HighWater(p, out var mark, out var along)) Drift(bed, mark, along, key);
                else if (draw < .015f && Any(ScanKind.Driftwood)) Timber(bed, p, key, ScanKind.Driftwood, .30f);
                else if (draw > .90f) Pebble(bed, p, key, 1);
                return;
            }
            if (above < .2f) return;
            if (spot.Sand > .02f && above < 1.2f && spot.Wear < .35f && HighWater(p, out var line, out var shore)) { Drift(bed, line, shore, key); return; }
            if (!survey.Regional && Undergrown(bed, p, key, spot)) return;
            // Kicked aside on the road or weathered out of thin soil.
            float dx = survey.Level(p + new Point(1, 0)) - survey.Level(p - new Point(1, 0));
            float dz = survey.Level(p + new Point(0, 1)) - survey.Level(p - new Point(0, 1));
            float slope = .5f * (Abs(dx) + Abs(dz));
            float chance = survey.Regional ? RegionalCover.Gravel(spot, slope) :
                spot.Lane > 1.25f && spot.Lane < 2.4f ? .16f : spot.Lane < 1.25f ? .015f : .012f + .38f * Rules.Ease((slope - .28f) * 3) + .05f * spot.Litter;
            if (draw >= chance || !Pebble(bed, p, key, spot.Lane < 2.4f ? .7f : 1, 1.6f)) return;
            if (!survey.Regional || slope < .08f || slope > .95f || !RegionalCover.Ravel(spot)) return;
            var down = new Point(-dx, -dz).Unit;
            // A shorter run on gentler ground. Stop at the first bench
            // or change of bank. Keep the taper below a walking boot.
            float previous = spot.Height, fall = .37f + .48f * slope;
            for (int k = 1; k <= 2; ++k)
            {
                ulong flake = Rules.Stream(key, (ulong)(73 + k));
                Point q = p + down * (fall * (k + .3f * Rules.Unit(flake, 1))) +
                          down.Right * (.76f * (Rules.Unit(flake, 2) - .5f));
                var bank = survey.At(q);
                if (bank.Height >= previous - .025f || !RegionalCover.Ravel(bank) ||
                    !Pebble(bed, q, flake, k == 1 ? .68f : .4f, 1.1f)) break;
                previous = bank.Height;
            }
        }

        // The nearest place where the last high water turned back, just above
        // the sand that the waves keep damp. False further than a step away.
        bool HighWater(Point p, out Point mark, out Point along)
        {
            mark = p; along = default;
            for (int k = 0; k < 2; k++)
            {
                Point up = new Point(survey.Level(mark + new Point(.7f, 0)) - survey.Level(mark - new Point(.7f, 0)),
                                     survey.Level(mark + new Point(0, .7f)) - survey.Level(mark - new Point(0, .7f))) * (1 / 1.4f);
                if (up.Squared < 4e-4f) return false;
                float reach = LandMottle.Tide(mark) - survey.Level(mark);
                mark += up * (reach / up.Squared);
                along = up.Unit.Right;
                if (mark.Distance(p) > 1.3f) return false;
            }
            return true;
        }

        // What it left there: weed in heaps with gaps between them, sticks
        // and shells caught in it, all sunk a little into the sand.
        void Drift(Bed bed, Point mark, Point along, ulong key)
        {
            float heap = LandMottle.Heap(mark);
            float yaw = -Atan2(along.Z, along.X);
            var at = default(V);
            int count = 1 + (int)(4.6f * heap + Rules.Unit(key, 11));
            for (int k = 0; k < count; k++)
            {
                ulong id = Rules.Stream(key, (ulong)k + 51);
                Point q = mark + along * (.50f * (k - .5f * (count - 1)) + .4f * (Rules.Unit(id, 1) - .5f)) + along.Right * (.36f * (Rules.Unit(id, 4) - .5f));
                float size = (.45f + .95f * Rules.Unit(id, 3)) * Rules.Ease(3.2f * LandMottle.Heap(q) - .75f);
                if (size < .30f) continue;
                if (Seat(q, .3f, .5f, out at)) Put(bed, at - new V(0, .006f * size, 0), yaw + .8f * (Rules.Unit(id, 2) - .5f), size, Strewn.Of(PlantKind.Wrack));
            }
            for (int k = 0; k < 3; k++)
            {
                ulong id = Rules.Stream(key, (ulong)k + 71);
                float draw = Rules.Unit(id, 1);
                Point q = mark + along * (2 * Rules.Unit(id, 2) - 1) + along.Right * (.7f * (Rules.Unit(id, 3) - .5f));
                uint pick = (uint)(id >> 32);
                if (draw < .30f && Any(ScanKind.Driftwood) && Seat(q, .2f, .5f, out at))
                {
                    int part = Scans.Pick(ScanKind.Driftwood, pick);
                    float high = .03f + .06f * Rules.Unit(id, 5);
                    Put(bed, at - new V(0, .3f * high, 0), yaw + 1.6f * (Rules.Unit(id, 4) - .5f), Rules.Clamp(high / Scans.At(part).Height, .12f, 1), part);
                }
                else if (draw is > .30f and < .50f && Any(ScanKind.Shell) && Seat(q, .08f, .6f, out at))
                    Put(bed, at, 2 * PI * Rules.Unit(id, 4), .7f + .5f * Rules.Unit(id, 5), Scans.Pick(ScanKind.Shell, pick));
                else if (draw is > .50f and < .62f) Pebble(bed, q, id, .7f);
            }
            if (Rules.Unit(key, 12) < .05f && Any(ScanKind.Driftwood)) Timber(bed, mark, key, ScanKind.Driftwood, .30f);
        }

        // What comes up by itself: ferns where the crowns keep the ground damp,
        // bracken at the edge of a wood, nettles and docks where people go.
        bool Undergrown(Bed bed, Point p, ulong key, in CoverSpot spot)
        {
            if (spot.Room < .5f || spot.Wear > .28f || maze != null && maze.Contains(p)) return false;
            float draw = Rules.Unit(key, 41), patchy = Rules.Unit(Rules.Stream(island.Seed ^ Salt, 77), 1) * 40;
            float drift = .5f + .25f * (Sin(p.X * .19f + patchy + 1.3f * Sin(p.Z * .11f)) + Sin(p.Z * .23f - patchy + 1.1f * Sin(p.X * .13f)));
            float damp = Rules.Ease((spot.Moisture - .22f) * 2.6f);
            if (spot.Litter > .42f)
            {
                // Drifts of fern with litter between them, then low creepers
                // and the seedlings that wait for a crown to fall.
                float ferns = .62f * Rules.Ease((drift - .30f) * 3) * (.45f + .55f * damp), creep = ferns + .24f + .12f * Rules.Ease((.45f - drift) * 4);
                if (draw < ferns) Stand(bed, p, key, damp < .3f ? PlantKind.Bracken : Rules.Unit(key, 42) < .6f ? PlantKind.Fern : PlantKind.Buckler,
                                            1 + (int)(2.6f * drift * Rules.Unit(key, 44)), (damp < .3f ? .60f : .40f) + .34f * Rules.Unit(key, 43));
                else if (draw < ferns + .08f) Plant(bed, p, key, Rules.Unit(key, 42) < .5f ? PlantKind.Laurel : PlantKind.Broadleaf, .5f + .9f * Rules.Unit(key, 43));
                else if (draw < creep) Stand(bed, p, key, Rules.Unit(key, 42) < .5f ? PlantKind.Sorrel : PlantKind.Periwinkle, 2 + (int)(3 * Rules.Unit(key, 44)), .16f + .08f * Rules.Unit(key, 43));
                else return false;
                return true;
            }
            if (spot.Litter > .10f && draw < .40f * Rules.Ease((drift - .42f) * 4))
            {
                Stand(bed, p, key, PlantKind.Bracken, 1 + (int)(2 * Rules.Unit(key, 44)), .7f + .5f * Rules.Unit(key, 43));
                return true;
            }
            if (spot.Lane > 2.1f && spot.Lane < 4 && draw < .10f) return Plant(bed, p, key, Rules.Unit(key, 42) < .6f ? PlantKind.Dock : PlantKind.Nettle, .35f + .3f * Rules.Unit(key, 43));
            if (spot.Lane > 1.7f && spot.Lane < 4 && draw < .24f)
            {
                Stand(bed, p, key, PlantKind.Dandelion, 1 + (int)(2.6f * Rules.Unit(key, 44)), .14f + .12f * Rules.Unit(key, 43));
                return true;
            }
            if (spot.Tall > .3f && spot.Sand < .2f && draw < .012f + .05f * Rules.Ease((drift - .62f) * 5)) return Plant(bed, p, key, PlantKind.Berry, .55f + .75f * Rules.Unit(key, 43));
            return false;
        }

        // The player supplies the whole frustum. The studio and checks
        // may instead test each ball with their own visibility function.
        public void Choose(V eye, ReadOnlySpan<V4> planes, List<Strewn>[] sorted) => Choose(eye, planes, null, sorted);
        public void Choose(V eye, Func<V, float, bool> seen, List<Strewn>[] sorted) => Choose(eye, default, seen, sorted);

        void Choose(V eye, ReadOnlySpan<V4> planes, Func<V, float, bool> seen, List<Strewn>[] sorted)
        {
            foreach (var list in sorted) list.Clear();
            var from = new Point(eye.X, eye.Z);
            foreach (var bed in beds.Values)
            {
                if (!bed.Grown) continue;
                float gap = bed.Middle.Distance(from) - Tile * .7072f;
                if (gap > 130) continue;
                Take(bed.Large, planes);
                if (gap < Near) Take(bed.Small, planes);
            }

            void Take(Row row, ReadOnlySpan<V4> sides)
            {
                if (row.Items.Count == 0 || seen == null && !row.Whole.Meets(eye, sides)) return;
                for (int group = 0; group < row.Groups.Count; group++)
                {
                    if (seen == null && !row.Groups[group].Meets(eye, sides)) continue;
                    int first = group * Row.Batch, end = Math.Min(first + Row.Batch, row.Items.Count);
                    for (int i = first; i < end; i++)
                    {
                        var t = row.Items[i];
                        float away = (t.At - eye).Length();
                        if (away > t.Reach) continue;
                        float r = t.Girth * 1.1f;
                        bool visible = seen != null ? seen(t.At, r) :
                            ForestPicker.Meets(sides, t.At - new V(r), t.At + new V(r));
                        if (!visible) continue;
                        float share = Rules.Ease((t.Reach - away) / (.16f * t.Reach));
                        sorted[3 * t.Part + t.Level(away)].Add(share >= 1 ? t : new Strewn(t.At, t.Yaw, t.Size * share, t.Part, t.Visited));
                    }
                }
            }
        }

        // What the survey alone puts on one tile, for checks.
        internal List<Strewn> Survey(int tile)
        {
            var bed = new Bed();
            int cells = int.MaxValue;
            Grow(tile, bed, ref cells);
            bed.Small.Items.AddRange(bed.Large.Items);
            return bed.Small.Items;
        }

        // For the studio and for checks.
        internal IEnumerable<Strewn> All
        {
            get
            {
                foreach (var bed in beds.Values)
                {
                    foreach (var t in bed.Small.Items) yield return t;
                    foreach (var t in bed.Large.Items) yield return t;
                }
            }
        }
    }
}
