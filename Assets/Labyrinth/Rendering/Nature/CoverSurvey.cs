using System;
using System.Collections.Generic;
using Labyrinth.Art;
using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.Rendering
{
    // What a spot of land carries. Fractions, except the height in metres.
    // Wear, sand, litter and moisture are the ground's own facts, so blades
    // and soil share one edge.
    internal struct CoverSpot
    {
        public GroundFacts Bed;
        public float Height, Wear, Sand, Litter, Moisture;
        public float Depth;     // metres of standing water above the root
        public float Room;      // 0 on floors, in fields and under walls
        public float Pressed;   // flattened area among the standing blades
        public float Regrowth;  // low plants released from shade, excluding tended ground
        public float Cropped;   // fraction kept short by clearing, browsing or livestock
        public float Tall;      // from cropped turf to standing hay
        public float Dune;      // marram at the top of a beach
        public float Reed;      // rushes along fresh water
        public float Grain;     // what the farmer has sown
        public float Footpath;  // pressure outside the wheel bands
        public float Lane;      // metres to the middle of a road

        public static CoverSpot Soil(Point p, in Surface ground, ILayeredIsland chart, Woods woods, float lane, float wear)
        {
            var bed = new GroundFacts(chart, p, ground.Y, 1, woods);
            return new CoverSpot
            {
                Height = ground.Y, Bed = bed, Lane = lane, Wear = wear,
                Moisture = bed.Moisture / 255f, Litter = bed.Litter / 255f, Sand = bed.Sand / 255f
            };
        }
    }

    // Resolve the shoe on the same fitted patch as the blades. A walkable
    // grade is below the steep cut where sod peels away. No cover texture,
    // scatter list or camera is required to hear an out-of-view footfall.
    public static class RoadCover
    {
        // Fraction of unbroken turf needed to keep the sound of grass
        // under a boot. A new track cuts through existing sod, so the
        // same lower edge applies even to the first step onto a path.
        public const float KeepGrass = .40f;

        public static float? Underfoot(IIsland island, RunPlan plan, Point p, in Surface s, float rock)
        {
            if (island is not ILayeredIsland { Atlas: { Land: { } } } chart) return null;
            var road = RoadBed.For(island);
            float lane = road.Lane(p, out float corner);
            float foot = plan != null && lane > RoadBed.WheelEdge
                ? CoverSurvey.GroundSpace.For(island, plan).Underfoot(p, s, lane) : 0;
            bool freight = lane < RoadBed.Span && s.Wear > 0 || road.Passage(p) > 0;
            if (!freight && CoverMap.Touch(foot) == 0) return null;
            var spot = CoverSpot.Soil(p, s, chart, plan?.Woods, lane, road.Pressure(p, s, lane, corner));
            var mottle = new LandMottle(p);
            if (freight)
            {
                spot.Wear = Max(spot.Wear, foot);
                return mottle.Turf(spot, 0, rock);
            }
            float turf = mottle.Turf(spot, 0, rock);
            // A faint trace in otherwise unbroken sod cannot turn an
            // earthy footfall into grass. Keep the local contact unless
            // the pressure itself breaks this turf.
            if (foot <= spot.Wear || turf <= KeepGrass) return null;
            spot.Wear = foot;
            turf = mottle.Turf(spot, 0, rock);
            return turf <= KeepGrass ? turf : null;
        }
    }

    // Reads the chart for the plants underfoot. No clock, no camera.
    internal sealed partial class CoverSurvey
    {
        const int Tile = 8;
        readonly IIsland island;
        readonly ILayeredIsland layered;
        readonly Woods woods;
        public bool Regional => woods != null;
        public ulong Seed => island.Seed;
        readonly float shoulder;
        readonly FieldMargin field;
        readonly GrazingArea grazing;
        readonly Maze maze;
        readonly RunPlan plan;
        internal Apiary Hives => Apiary.For(island, plan);
        readonly RoadBed road;
        readonly GroundSpace space;
        readonly Dictionary<long, List<(Point A, Point B, float Half)>> paved = new Dictionary<long, List<(Point, Point, float)>>();
        readonly Dictionary<long, List<(Point At, float Radius)>> discs = new Dictionary<long, List<(Point, float)>>();

        public CoverSurvey(IIsland island, RunPlan plan = null)
        {
            this.island = island;
            this.plan = plan;
            layered = island as ILayeredIsland;
            maze = Maze.For(island);
            field = new Farmstead(island).Field;
            grazing = new GrazingArea(island);
            space = GroundSpace.For(island, plan);
            if (layered?.Atlas?.RegionalFlora == true)
            {
                woods = Woods.For(island, plan);
                tracks = new FootTracks(WildlifeRoutes.For(island).Ranges);
            }
            shoulder = Regional ? RegionalCover.Shoulder : 3;
            Pave(island);
            road = RoadBed.For(island);
        }

        // The dressed ways and courts of the old works, as the mason lays them.
        void Pave(IIsland island)
        {
            if (!(island is ILayeredIsland { Atlas: { Ruins: { } ruins } } land)) return;
            foreach (var s in ruins.Sites)
            {
                bool court = s.Kind is Feature.Terrace or Feature.Canal or Feature.Cistern;
                if (!court && s.Kind is not (Feature.Stair or Feature.Road)) continue;
                Point at = land.Frame.ToWorld(s.At), way = (land.Frame.North.Right * s.Direction.X + land.Frame.North * s.Direction.Z).Unit;
                float half = court ? 2.1f : s.Kind == Feature.Road ? 1.45f : 2, run = court ? 0 : s.Radius;
                Point a = at - way * run, b = at + way * run, reach = new Point(half + 1, half + 1);
                Cover(new Point(Min(a.X, b.X), Min(a.Z, b.Z)) - reach, new Point(Max(a.X, b.X), Max(a.Z, b.Z)) + reach,
                    key => Listed(paved, key).Add((a, b, half)));
            }
        }

        // How much of the old works is soil: none on a floor or a slab, a
        // seam of weeds in the alleys, all of it between the ways.
        float Soil(Point p)
        {
            float soil = 1 - .80f * Paved(p);
            int bay = plan?.Maze.Find(p) ?? -1;
            if (bay < 0) return soil;
            float bare = plan.AreaOf(bay) switch
            {
                AreaKind.None or AreaKind.Hedges or AreaKind.Garden or AreaKind.Ruins => 1,
                AreaKind.Alleys => .25f, _ => 0
            };
            if (bare > 0 && plan.AreaOf(bay) != AreaKind.None && Fittings.Laid(plan, bay, p)) bare *= .06f;
            return soil * bare;
        }

        // 1 on the dressed stone, 0 half a metre beside it.
        float Paved(Point p)
        {
            float on = 0;
            if (paved.TryGetValue(Key(p), out var near))
                foreach (var (a, b, half) in near)
                {
                    Point ab = b - a, d = p - a;
                    on = Max(on, (half + .5f - (d - ab * Rules.Clamp(d.Dot(ab) / Max(1e-5f, ab.Squared), 0, 1)).Length) * 2);
                }
            return Min(1, on);
        }

        static long Key(int x, int z) => ((long)x << 32) | unchecked((uint)z * 397u);
        static long Key(Point p) => Key((int)Floor(p.X / Tile), (int)Floor(p.Z / Tile));
        static List<T> Listed<T>(Dictionary<long, List<T>> map, long key)
        {
            if (!map.TryGetValue(key, out var list)) map.Add(key, list = new List<T>());
            return list;
        }

        static void Cover(Point low, Point high, Action<long> tile)
        {
            for (int x = (int)Floor(low.X / Tile); x <= (int)Floor(high.X / Tile); x++)
            for (int z = (int)Floor(low.Z / Tile); z <= (int)Floor(high.Z / Tile); z++) tile(Key(x, z));
        }

        // Keeps a disc clear. Other parts add what they have set down.
        public void Mark(Point at, float radius) => Reserve(discs, at, radius);

        static void Reserve(Dictionary<long, List<(Point At, float Radius)>> discs, Point at, float radius)
        {
            var reach = new Point(radius + .5f, radius + .5f);
            Cover(at - reach, at + reach, key => Listed(discs, key).Add((at, radius)));
        }

        public float Level(Point p) => island is IIslandLevels levels ? levels.Elevation(p, out _) : island.Sample(p).Y;

        public float Lane(Point p) => Min(shoulder, road.Lane(p, out _));

        float Room(Point p)
        {
            long key = Key(p);
            float room = space.Room(p, key);
            if (discs.Count > 0 && discs.TryGetValue(key, out var round))
                foreach (var (at, radius) in round) room = Min(room, (at.Distance(p) - radius) * 3);
            return Max(0, room);
        }

        // The town keeps its grass short, more so the closer it is to a door.
        float Mown(Point p)
        {
            float best = 1e9f;
            foreach (var plot in island.Plots) best = Min(best, (plot.Walls.Center - p).Squared);
            return 1 - Rules.Ease((Sqrt(best) - 9) * .06f);
        }

        internal Surface Sample(Point p) => island.Sample(p);

        public CoverSpot At(Point p) => At(p, Sample(p));

        internal CoverSpot At(Point p, in Surface s)
        {
            float above = s.Y - Harbor.Sea, depth = s.Water - s.Y;
            if (above < -.6f || depth > 1.2f) return new CoverSpot { Height = s.Y, Lane = 9 };
            float lane = Min(shoulder, road.Lane(p, out float corner));
            var spot = CoverSpot.Soil(p, s, layered, woods, lane, road.Pressure(p, s, lane, corner));
            spot.Footpath = road.Passage(p);
            float room = Room(p);
            // The raised drills carry the actual grain. Keep their distant
            // colour in the map, without a second stand of beach grass.
            float inside = field != null ? Farmstead.Sown(island.Farm, p) : 0;
            if (inside > 0 && GroundFacts.GrainGrowth(island, field, p, s, out float growth))
                spot.Grain = Rules.Ease(inside * 3) * growth;
            if (room > 0 && space.Built(p)) room = 0;
            bool browsed = grazing.Browsed(p);
            if (browsed) room *= .5f;
            bool ruin = maze != null && maze.Contains(p);
            // In the old works weeds push up between the flags and low grass
            // takes the soil beside them. It hides nothing that bites.
            if (ruin) room *= Soil(p);
            float fresh = s.Water > Harbor.Sea + .06f ? 1 : 0;
            if (depth > .02f && fresh == 0) room = 0;
            spot.Room = Min(1, room);
            if (space.Paths != null && !ruin && room > 0 && spot.Grain <= 0 && lane > RoadBed.WheelEdge)
            {
                float foot = space.Paths.At(island, p, s, lane);
                // At a fork the worn shoulder stays in place until the
                // tread actually exceeds what the cart left behind.
                if (lane >= RoadBed.Span || foot > spot.Wear) spot.Footpath = Max(spot.Footpath, foot);
                spot.Wear = Max(spot.Wear, foot);
            }
            if (Regional)
            {
                float track = room > 0 && depth <= 0 && spot.Grain <= 0 && spot.Wear < .3f ?
                              tracks.At(p) : 0;
                RegionalCover.Grow(ref spot, p, s, ruin, browsed, track);
                return spot;
            }
            // Beasts crop a lawn between tussocks that they leave alone.
            float mown = ruin ? .72f : Mown(p) * (1 - .82f * Rules.Ease((.6f * LandMottle.Patch(p.X * .43f + 5, p.Z * .43f + 5) + .4f * LandMottle.Patch(p.X * 1.31f, p.Z * 1.31f) - .50f) * 6));
            float open = 1 - spot.Litter;
            spot.Tall = Rules.Clamp((.22f + .55f * s.Fertility + .45f * open) * (1 - .86f * mown) *
                                    (1 - Rules.Ease(spot.Wear * 2.6f)) * Rules.Ease((lane - 1.2f) * .55f), 0, 1);
            // Marram holds the back of the beach, above the storm waves.
            spot.Dune = ruin ? 0 : Rules.Ease((above - 1.05f) * 1.5f) * Rules.Ease((5.2f - above) * .8f) *
                        Rules.Ease(spot.Sand * 2.6f) * (1 - Rules.Ease(spot.Wear * 2));
            // Rushes stand with their feet in slow fresh water and just above it.
            float bank = fresh * Rules.Ease((depth + .34f) * 5) * Rules.Ease((.42f - depth) * 5);
            spot.Reed = ruin ? 0 : bank * Rules.Ease(1.1f - s.Flow.Length * 1.8f) * (1 - .8f * mown);
            if (depth > .02f) spot.Room *= spot.Reed;
            return spot;
        }
    }

    // LabyrinthLand.hlsl in C#: the patches the ground paints with, so that a
    // meadow ends where its soil begins to show. Keep the two alike.
    internal readonly struct LandMottle
    {
        public readonly float Wide, Mid, Fine, All;     // each 0 to 1

        public LandMottle(Point p)
        {
            Wide = Patch(p.X * .043f, p.Z * .043f);
            Mid = Patch(p.X * .21f + 7.3f, p.Z * .21f + 7.3f);
            Fine = Patch(p.X * .9f + 3.1f, p.Z * .9f + 3.1f);
            All = Wide * .5f + Mid * .33f + Fine * .17f;
        }

        static float Part(float x) => x - Floor(x);
        static float Hash(float x, float z)
        {
            float a = Part(x * .1031f), b = Part(z * .1031f), c = a;
            float d = a * (b + 33.33f) + b * (c + 33.33f) + c * (a + 33.33f);
            return Part((a + d + b + d) * (c + d));
        }

        public static float Patch(float x, float z)
        {
            float i = Floor(x), j = Floor(z), u = x - i, v = z - j;
            u = u * u * (3 - 2 * u); v = v * v * (3 - 2 * v);
            float low = Hash(i, j) * (1 - u) + Hash(i + 1, j) * u, high = Hash(i, j + 1) * (1 - u) + Hash(i + 1, j + 1) * u;
            return low * (1 - v) + high * v;
        }

        static float Step(float from, float to, float x) => Rules.Ease((x - from) / (to - from));

        // Where the last high water turned back, and how much weed it left.
        public static float Tide(Point p) => Harbor.Sea + PlantHabitat.HighWater +
            PlantHabitat.Swash * Sin(p.X * .53f + 1.7f * Sin(p.Z * .37f));
        public static float Heap(Point p) => .5f + .25f * (Sin(p.X * 1.9f + 2.1f * Sin(p.Z * 1.3f)) + Sin(p.Z * 2.3f + 1.3f * Sin(p.X * 1.1f)));

        public float Edge(in CoverSpot s)
        {
            float above = s.Height - Harbor.Sea, run = above + .5f * (Mid - .5f);
            float salt = Max(Step(.95f, .50f, run), Rules.Clamp(s.Sand * 10, 0, 1) * Step(1.15f, .70f, run + .4f * (Fine - .5f)));
            return Max(salt, s.Sand * Step(3.2f, 1.5f, above + 1.5f * (All - .5f) + .8f * (Fine - .5f)));
        }

        public float Turf(in CoverSpot s, float slope, float rock)
        {
            float edge = Edge(s);
            float loss = RegionalCover.TurfLoss(rock, s.Moisture);
            float turf = Rules.Clamp(1.30f - loss - 1.05f * s.Litter - 2.1f * s.Wear - 1.35f * edge + .7f * (All - .5f), 0, 1);
            return turf * Step(.62f, .40f, slope + .2f * (Mid - .5f));
        }

        public float Lush(float moist) => Rules.Clamp(moist * 1.33f - .113f + .62f * (Wide - .5f) + .29f * (Mid - .5f), 0, 1);
    }

    // The same facts on a square of half metres that travels with the eye.
    // It wraps, so a step only reads the rows that come into view.
    internal sealed class CoverMap
    {
        public const int Side = 192;
        public const float Texel = .5f, Metres = Side * Texel;
        // Height in two parts, so that a half float keeps the millimetres:
        // whole quarters, then the rest. Then the slope along x and z.
        public readonly ushort[] Lay = new ushort[4 * Side * Side];
        // Share of closed turf, dry to lush, light patches, moisture.
        public readonly byte[] Facts = new byte[4 * Side * Side];
        // Room, stature, strand and lane. Strand above half gives marram
        // or the distant crop tint, below half gives rushes. Keep all
        // centimetres of road distance through the verge. Inside the
        // verge a boot flattens the already short blades, so store the
        // worn tread below zero height. Continue it by one filter width
        // into the old pressure range so neither sample cuts the other
        // short across a bend. See LabyrinthLand.
        internal const float Verge = 100 * RoadBed.Span;
        const int Flat = 48;
        internal static int Touch(float pressure) => (int)(Flat * pressure + .5f);
        internal static byte Route(float lane, float wear) =>
            (byte)(lane < RoadBed.Span ? .5f + 100 * lane : Verge + Touch(wear));
        internal static byte Stature(float tall, float lane, float wear)
        {
            // A faint impression cannot displace a taller stand. High
            // pressure has already cropped its blades in RegionalCover.
            int tread = lane < RoadBed.Span + 1.415f * Texel && wear > tall ? Touch(wear) : 0;
            return (byte)(tread > 0 ? Flat - tread : Flat + Rules.Clamp(tall, 0, 1) * (255 - Flat) + .5f);
        }
        public readonly byte[] Sward = new byte[4 * Side * Side];
        readonly CoverSurvey survey;
        readonly int[] owner = new int[2 * Side * Side];
        // A half-metre step replaces a strip at the opposite edge. Keep
        // that strip's exact bits for the walk back. The survey and stone
        // footprints are fixed for the lifetime of this map. A different
        // island always has a new map. One previous occupant costs 864 KiB.
        struct Channel
        {
            public ushort Lay;
            public byte Facts, Sward;
        }
        readonly Channel[] prior = new Channel[4 * Side * Side];
        readonly int[] previous = new int[2 * Side * Side];
        internal int Restored { get; private set; }
        int x0 = int.MinValue, z0, next;

        // Blade tiles and their four height samples wrap with the textures.
        // Cache the measurements, never the result of a camera or hill test.
        const int Across = (int)(Metres / CoverBlades.Tile);
        const int GrassStep = 2;
        struct Patch
        {
            public bool Read, Grows;
            public float Least, Most;
        }
        readonly Patch[] patches = new Patch[Across * Across];

        // Adjacent slopes use one another's centres. A step exposes a
        // strip and the samples just outside it. Keep the survey at its
        // original precision until both gradients have been taken.
        struct Probe
        {
            public int X, Z;
            public Surface Ground;
        }
        readonly Probe[] strip = new Probe[4096];

        ref readonly Surface ReadGround(int i, int j, Point p)
        {
            // Both the stride and its inverse modulo 4096 space three
            // adjacent rows (or columns) more than Side addresses apart.
            // Check both coordinates even at a wrap or turn.
            ref var slot = ref strip[unchecked(i * 1345 + j) & (strip.Length - 1)];
            if (slot.X != i || slot.Z != j)
            {
                slot.Ground = survey.Sample(p);
                slot.X = i; slot.Z = j;
            }
            return ref slot.Ground;
        }

        public CoverMap(CoverSurvey survey)
        {
            this.survey = survey;
            Array.Fill(owner, int.MinValue);
            Array.Fill(previous, int.MinValue);
            for (int k = 0; k < strip.Length; ++k) strip[k].X = int.MinValue;
        }

        static int Wrap(int i) => ((i % Side) + Side) % Side;

        // Reads at most so many new spots. True once the square is whole.
        public bool Follow(Point eye, int spots, out bool changed)
        {
            int x = (int)Floor(eye.X / Texel) - Side / 2, z = (int)Floor(eye.Z / Texel) - Side / 2;
            changed = false;
            Restored = 0;
            bool moved = x != x0 || z != z0;
            bool complete = next == Side * Side;
            if (!moved && complete) return true;
            // An ordinary half-metre step exposes one strip. The overlap
            // is known only after the last request finished. If the player
            // turns back halfway through, consult the owners again.
            int left = Math.Max(x, x0), right = Math.Min(x + Side, x0 + Side), bottom = z0;
            if (moved) { x0 = x; z0 = z; next = 0; }
            int first = x + next % Side;
            for (int j = z + next / Side; j < z + Side; ++j, first = x)
            {
                bool overlap = complete && (uint)(j - bottom) < Side && left < right;
                int row = Wrap(j) * Side;
                for (int i = first; i < x + Side; ++i)
                {
                    if (overlap && i == left) { i = right - 1; continue; }
                    int at = row + Wrap(i);
                    if (owner[2 * at] == i && owner[2 * at + 1] == j) continue;
                    if (spots-- <= 0)
                    {
                        next = (j - z) * Side + (i - x);
                        return false;
                    }
                    Replace(i, j, at);
                    if (i % GrassStep == 0 && j % GrassStep == 0) Forget(at);
                    changed = true;
                }
            }
            next = Side * Side;
            return true;
        }

        // The whole square at once, for offline pictures.
        public void Fill(Point eye) => Follow(eye, int.MaxValue, out _);

        void Replace(int i, int j, int at)
        {
            int p = 2 * at;
            bool restore = previous[p] == i && previous[p + 1] == j;
            if (owner[p] != int.MinValue)
            {
                previous[p] = owner[p]; previous[p + 1] = owner[p + 1];
                for (int k = at * 4; k < at * 4 + 4; k++)
                {
                    var current = new Channel { Lay = Lay[k], Facts = Facts[k], Sward = Sward[k] };
                    if (restore)
                    {
                        var saved = prior[k];
                        Lay[k] = saved.Lay; Facts[k] = saved.Facts; Sward[k] = saved.Sward;
                    }
                    prior[k] = current;
                }
            }
            if (restore) Restored++;
            else Read(i, j, at);
            owner[p] = i; owner[p + 1] = j;
        }

        void Read(int i, int j, int at)
        {
            var p = new Point((i + .5f) * Texel, (j + .5f) * Texel);
            var s = survey.At(p, ReadGround(i, j, p));
            float east = ReadGround(i + 1, j, p + new Point(Texel, 0)).Y - ReadGround(i - 1, j, p - new Point(Texel, 0)).Y;
            float north = ReadGround(i, j + 1, p + new Point(0, Texel)).Y - ReadGround(i, j - 1, p - new Point(0, Texel)).Y;
            east /= 2 * Texel; north /= 2 * Texel;
            float whole = Round(s.Height * 4) * .25f;
            int k = 4 * at;
            var m = new LandMottle(p);
            float clump = LandMottle.Patch(p.X * .61f + 19, p.Z * .61f + 19), slope = 1 - 1 / Sqrt(1 + east * east + north * north);
            // Taller here, lower there, thin and short under crowns.
            float tall = s.Tall * (.30f + .95f * clump) * (1 - .5f * Rules.Ease((s.Litter - .4f) * 2.2f));
            // Keep the taller unmanaged patches among the fine sod.
            if (survey.Regional && s.Grain == 0 && s.Dune == 0 && s.Reed == 0)
                tall *= 1 + (1.64f * RegionalCover.Rough(m) - .37f) *
                        Rules.Ease((s.Tall - .14f) * 4) * (1 - s.Cropped);
            float strand = s.Dune * Rules.Ease((clump - .28f) * 2.2f) - s.Reed * Rules.Ease((clump - .25f) * 2.2f);
            if (s.Grain > 0) strand = s.Grain;
            Lay[k] = Half(whole); Lay[k + 1] = Half(s.Height - whole);
            Lay[k + 2] = Half(east); Lay[k + 3] = Half(north);
            float rock = s.Bed.Rock(survey.Seed, p, slope);
            Facts[k] = Byte(m.Turf(s, slope, rock)); Facts[k + 1] = Byte(m.Lush(s.Moisture - .35f * m.Edge(s))); Facts[k + 2] = Byte(m.Mid); Facts[k + 3] = Byte(s.Moisture);
            Sward[k] = Byte(s.Room * (1 - s.Pressed)); Sward[k + 1] = Stature(tall, s.Lane, s.Footpath); Sward[k + 2] = Byte(.5f + .5f * strand);
            Sward[k + 3] = Route(s.Lane, s.Footpath);
        }

        static byte Byte(float x) => (byte)(Rules.Clamp(x, 0, 1) * 255 + .5f);

        // Rounds to the nearest half float. No rounding mode, no hardware path.
        internal static ushort Half(float value)
        {
            int bits = BitConverter.SingleToInt32Bits(value), sign = (bits >> 16) & 0x8000;
            int exponent = ((bits >> 23) & 255) - 112, fraction = bits & 0x7fffff;
            if (exponent >= 31) return (ushort)(sign | 0x7bff);
            if (exponent <= 0)
            {
                if (exponent < -10) return (ushort)sign;
                fraction |= 0x800000;
                int shift = 14 - exponent;
                return (ushort)(sign | (fraction + (1 << shift - 1)) >> shift);
            }
            return (ushort)(sign | ((exponent << 10) + ((fraction + 0x1000) >> 13)));
        }

        // Coverage includes both ends of the tile. A new sample on a
        // corner also replaces the height shared by all four neighbours.
        void Forget(int at)
        {
            const int edge = (int)(CoverBlades.Tile / Texel);
            int x = at % Side, z = at / Side;
            int i = x / edge, j = z / edge;
            int left = i == 0 ? Across - 1 : i - 1;
            patches[j * Across + i] = default;
            if (x % edge == 0) patches[j * Across + left] = default;
            if (z % edge != 0) return;
            int bottom = j == 0 ? Across - 1 : j - 1;
            patches[bottom * Across + i] = default;
            if (x % edge == 0) patches[bottom * Across + left] = default;
        }

        public bool Grass(int x, int z, out float least, out float most)
        {
            int i = x % Across, j = z % Across;
            if (i < 0) i += Across;
            if (j < 0) j += Across;
            ref var patch = ref patches[j * Across + i];
            if (!patch.Read)
            {
                const float tile = CoverBlades.Tile;
                var low = new Point(x * tile, z * tile);
                patch.Read = true;
                patch.Grows = Grows(low, tile);
                if (patch.Grows)
                {
                    float a = HeightAt(low), b = HeightAt(low + new Point(tile, 0));
                    float c = HeightAt(low + new Point(0, tile)), d = HeightAt(low + new Point(tile, tile));
                    patch.Least = Min(Min(a, b), Min(c, d));
                    patch.Most = Max(Max(a, b), Max(c, d));
                }
            }
            least = patch.Least;
            most = patch.Most;
            return patch.Grows;
        }

        // Anything to draw on this tile? Reads the finished square.
        public bool Grows(Point low, float metres)
        {
            int i0 = (int)Floor(low.X / Texel), j0 = (int)Floor(low.Z / Texel), n = (int)(metres / Texel);
            for (int j = 0; j <= n; j += GrassStep)
            for (int i = 0; i <= n; i += GrassStep)
                if (Sward[4 * (Wrap(j0 + j) * Side + Wrap(i0 + i))] > 8) return true;
            return false;
        }

        public float HeightAt(Point p)
        {
            int k = 4 * (Wrap((int)Floor(p.Z / Texel)) * Side + Wrap((int)Floor(p.X / Texel)));
            return Open(Lay[k]) + Open(Lay[k + 1]);
        }

        internal static float Open(ushort half)
        {
            int e = (half >> 10) & 31, f = half & 1023;
            float v = e == 0 ? f * 5.9604645e-8f : BitConverter.Int32BitsToSingle((e + 112) << 23 | f << 13);
            return (half & 0x8000) != 0 ? -v : v;
        }
    }
}
