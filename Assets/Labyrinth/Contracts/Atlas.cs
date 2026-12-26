using System;
using System.Collections.Generic;

namespace Labyrinth.Contracts
{
    // Geographic metres, +Z north. A 64 m square owns roots on its south and
    // west sides. The last sample is a shared corner, never a second owner.
    public static class SurveyGrid
    {
        public const int Step = 4, Half = 176, Side = 2 * Half + 1, Count = Side * Side;
        public const int Span = Step * Half, Chunk = 64, Chunks = 2 * Span / Chunk;
        public static Point At(int cell) => new Point(cell % Side - Half, cell / Side - Half) * Step;
        public static int Index(Point northUp)
        {
            int x = (int)Math.Floor(northUp.X / Step + .5) + Half;
            int z = (int)Math.Floor(northUp.Z / Step + .5) + Half;
            return (uint)x < Side && (uint)z < Side ? z * Side + x : -1;
        }
        public static int Owner(Point northUp)
        {
            // Translating by 704f first rounds away a point just west of zero.
            if (!(northUp.X >= -Span && northUp.X < Span &&
                  northUp.Z >= -Span && northUp.Z < Span)) return -1;
            int x = ((int)MathF.Floor(northUp.X) + Span) / Chunk;
            int z = ((int)MathF.Floor(northUp.Z) + Span) / Chunk;
            return z * Chunks + x;
        }
        public static Point Corner(int chunk) =>
            new Point(chunk % Chunks * Chunk - Span, chunk / Chunks * Chunk - Span);

        // Coordinates are fractions across the cell from its south-west
        // sample. Terrain, roots and water read the same three vertices.
        public static void Facet(int sw, float x, float z, bool crossBank,
                                 out int a, out int b, out int c, out float u, out float v, out float w)
        {
            if (crossBank)
            {
                x = 1 - x;
                a = sw + 1;
                b = x > z ? sw : sw + Side + 1;
                c = sw + Side;
            }
            else
            {
                a = sw;
                b = sw + (x > z ? 1 : Side);
                c = sw + Side + 1;
            }
            u = 1 - MathF.Max(x, z);
            v = MathF.Abs(x - z);
            w = MathF.Min(x, z);
        }
    }

    public enum Epoch : byte { Land, Plants, Animals, Ancients, Ruins, Town }
    public enum Lithology : byte { Sediment, Sandstone, Limestone, Shale, Granite, Basalt, Tuff, Alluvium }
    [Flags]
    public enum Landform : uint
    {
        None = 0, Sea = 1, Channel = 2, Lake = 4, Marsh = 8, Beach = 16,
        Cliff = 32, Talus = 64, Ravine = 128, Valley = 256, Plateau = 512,
        Ridge = 1024, Mountain = 2048, Vent = 4096, Cave = 8192, Headland = 16384,
        Bay = 32768, Spring = 65536, Hill = 131072, Canyon = 262144, Pond = 524288
    }

    // cm above datum, gradient as climb/run in permille, temperature in
    // tenths of a degree C. All unnamed byte fractions run from 0 to 255.
    public struct LandCell
    {
        public short BedCm, WaterCm, Temperature10;
        public ushort Grade, SoilCm, Catchment;
        public Lithology Rock;
        public Landform Form;
        public byte Fertility, Moisture, Sun, Wind, Salt, Resistance, Flood;
        public sbyte Vx, Vz; // 0.025 m/s per unit, north-up
        public bool CrossBank; // tile north-east of here has a NW–SE channel or bank edge
        public int Downstream; // flat index or -1 for terminal
        public float Height => BedCm * 0.01f;
        public float Depth => Math.Max(0, WaterCm - BedCm) * 0.01f;
        public float Slope => Grade * 0.001f;
        public Point Current => new Point(Vx, Vz) * 0.025f;
    }

    // Winners by stratum. Species 0 means absent. Source points to a
    // propagule donor in the same survey or itself at a founding refuge.
    public struct PlantCell
    {
        public byte Tree, Shrub, Herb, Climber, Cover, Canopy, Litter;
        public byte Fruit, Seeds, Nectar, Leaves, Light;
        public ushort HeightCm;
        public int Source;
    }

    public struct AnimalCell
    {
        public byte Insects, Grazers, Predators, Trail;
        public ushort Home; // strongest local colony, one based, 0 = no home
    }

    public enum Refuge : byte { None, Nest, Burrow, Den, Hive, Roost, Pool, Lair, ReedBed, Hollow }
    public struct Colony
    {
        public byte Species;
        public Refuge Home;
        public ushort Population;
        public int Cell, Food, Water, Prey; // cells except Prey, one-based colony or zero
        public ushort RangeMetres;
        public Point Root; // geographic
    }

    public enum Precinct : byte { Wild, Road, Terrace, Gate, Court, Cistern, Gallery, Bridge, Shrine, Tower, Sanctuary, Aqueduct }
    public struct AncientCell
    {
        // Floor is a one-based elevation band from the lowest occupied
        // surface. Zero means no floor. LevelCm is the surveyed level.
        public const int BandHeightCm = 300;
        public Precinct Zone;
        public byte Floor, Bond, Traffic;
        public short LevelCm;
        public ushort WallCm;
    }
    public struct RuinCell
    {
        public byte Fracture, Roots, Damp, Shade, Road, Debris;
        public ushort FloodCm, WallCm;
    }
    public struct TownCell
    {
        public byte Clearing, Traffic, Cultivation, Safety, Timber, Fish, Game;
        public ushort Year;
    }

    public enum Feature : byte
    {
        None, Outcrop, Boulder, Cavern, Spring, Tree, Thicket, Flower, Grass, Vine, Moss,
        Reed, Lily, Litter, Colony, Trail, Wall, Door, Stair, Causeway, Road, Bridge, Canal,
        Court, Shrine, Watchtower, Guardian, Mechanism, Treasure, Rubble, FallenTree, Flood,
        Landing, Ship, Beacon, Mill, House, Fishery, Well, Garden, Field, Pasture, Shop, Inn,
        Camp, Workshop, Resident, Quest, Stock, Terrace, Gate, Cistern, Gallery, Roof, Ruin, Quarry
    }
    public enum Cause : byte
    {
        None, Uplift, Erosion, Rockfall, Dissolution, Drainage, Deposition, Shade,
        Dispersal, Competition, Support, Nectar, Forage, Hunting, Nesting, Water, Crossing,
        Foundation, Access, Defense, Worship, Storage, Control, Seepage, Roots, Collapse,
        Weather, Regrowth, Shelter, Timber, Soil, Fishing, Power, Navigation, Traffic, Trade,
        Demand, Safety, Household, Shortage, Salvage, Grazing, Occupation
    }

    // Precise roots are geographic. A reason points to a measured upstream
    // cell, optionally to a specific feature in that epoch (one based).
    // Subtype indexes the appropriate species, structure or livelihood table.
    public struct SiteRecord
    {
        public Point At, Direction;
        public float Y, Radius, Height;
        public Feature Kind;
        public byte Subtype;
        public Cause Why;
        public Epoch From;
        public int Source, Parent;
        public ushort Year;
        public int Cell => SurveyGrid.Index(At);
    }

    // The producer transfers the buffers once. Consumers only see copies of
    // value records and read-only lists. Each later epoch has its own delta.
    public sealed class LayerMap<T> where T : struct
    {
        public IReadOnlyList<T> Cells { get; }
        public IReadOnlyList<SiteRecord> Sites { get; }
        readonly T[] samples;
        public T this[int index] => samples[index];

        public LayerMap<T> AppendSites(IReadOnlyList<SiteRecord> additions)
        {
            if (additions.Count == 0) return this;
            var all = new SiteRecord[Sites.Count + additions.Count];
            for (int i = 0; i < Sites.Count; i++) all[i] = Sites[i];
            for (int i = 0; i < additions.Count; i++) all[Sites.Count + i] = additions[i];
            return new LayerMap<T>(samples, all);
        }

        public LayerMap(T[] cells, SiteRecord[] sites = null)
        {
            if (cells == null || cells.Length != SurveyGrid.Count) throw new ArgumentException("Invalid survey size");
            samples = cells;
            Cells = Array.AsReadOnly(cells);
            Sites = Array.AsReadOnly(sites ?? Array.Empty<SiteRecord>());
        }
    }

    public sealed class AnimalMap
    {
        public LayerMap<AnimalCell> Map { get; }
        public IReadOnlyList<Colony> Homes { get; }
        public AnimalMap(LayerMap<AnimalCell> map, Colony[] homes)
        {
            Map = map ?? throw new ArgumentNullException(nameof(map));
            Homes = Array.AsReadOnly(homes);
        }
    }

    public sealed class IslandAtlas
    {
        public LayerMap<LandCell> Land { get; }
        public LayerMap<PlantCell> Plants { get; }
        public AnimalMap Animals { get; }
        public LayerMap<AncientCell> Ancients { get; }
        public LayerMap<RuinCell> Ruins { get; }
        public LayerMap<PlantCell> Regrowth { get; }
        public AnimalMap Wildlife { get; }
        public LayerMap<TownCell> Town { get; }
        // The measured rock surface is part of the original chart. A returning
        // sailor must meet the same faces as on the first trip.
        public bool JointedRock { get; }
        public bool BeddedRock { get; }
        // The recruitment rule also determines collidable trunks between
        // the survey stems. Retain the rule of the issued chart on reload.
        public bool RegionalFlora { get; }
        public bool StandHistory { get; }
        readonly bool[] quarried;
        public bool Exposed(int landSite) => !quarried[landSite];
        public IslandAtlas(LayerMap<LandCell> land, LayerMap<PlantCell> plants, AnimalMap animals,
                           LayerMap<AncientCell> ancients, LayerMap<RuinCell> ruins,
                           LayerMap<PlantCell> regrowth, AnimalMap wildlife, LayerMap<TownCell> town,
                           bool jointedRock = true, bool beddedRock = false, bool regionalFlora = false,
                           bool standHistory = false)
        {
            RegionalFlora = regionalFlora;
            StandHistory = standHistory;
            JointedRock = jointedRock;
            BeddedRock = jointedRock && beddedRock;
            Land = land; Plants = plants; Animals = animals; Ancients = ancients;
            Ruins = ruins; Regrowth = regrowth; Wildlife = wildlife; Town = town;
            quarried = new bool[land.Sites.Count];
            Index(ancients.Sites);
            Index(town.Sites);
        }

        void Index(IReadOnlyList<SiteRecord> bank)
        {
            for (int i = 0; i < bank.Count; i++)
            {
                var s = bank[i];
                if (s.Kind != Feature.Quarry) continue;
                int j = s.Parent - 1;
                if (s.From != Epoch.Land || (uint)j >= quarried.Length || quarried[j] ||
                    Land.Sites[j].Kind is not (Feature.Outcrop or Feature.Boulder) ||
                    !s.At.Equals(Land.Sites[j].At) || s.Source != Land.Sites[j].Cell)
                    throw new System.IO.InvalidDataException("Excavation without measured rock");
                quarried[j] = true;
            }
        }
    }

    // Archived islands may predate this observation. No survey is run on mount.
    public interface ILayeredIsland
    {
        IslandAtlas Atlas { get; }
        Geography Frame { get; }
    }
}
