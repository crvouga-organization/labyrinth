using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Labyrinth.Contracts;

namespace Labyrinth.World
{
    // The bare and settlement banks remain independently readable. Additional
    // fields use the same cell index. The two successions get separate site
    // lists, and equal cells are inherited across the second forest pass.
    internal static partial class ChartCodec
    {
        const uint Epochs = 0x3154414C; // LAT1
        const int AtlasBytes = 24 * 1024 * 1024;
        const int SiteLimit = 65535, ColonyLimit = 8192;

        static void WriteAtlas(BinaryWriter w, Terrain terrain, IslandAtlas map)
        {
            w.Write(SurveyGrid.Count);
            w.Write(SurveyGrid.Step);
            w.Write(SurveyGrid.Chunk);
            for (int i = 0; i < SurveyGrid.Count; i++)
            {
                LandCell cell = map.Land[i];
                ref readonly Earth earth = ref terrain.Cells[i];
                Check(cell.BedCm == earth.Bed && cell.WaterCm == earth.Stage &&
                      cell.Catchment == earth.Catchment, "Survey diverged from the catchment");
                w.Write(cell.Temperature10); w.Write(cell.Grade); w.Write(cell.SoilCm);
                w.Write((byte)cell.Rock); w.Write((uint)cell.Form);
                w.Write(cell.Fertility); w.Write(cell.Moisture); w.Write(cell.Sun); w.Write(cell.Wind);
                w.Write(cell.Salt); w.Write(cell.Resistance); w.Write(cell.Flood);
                w.Write(cell.Vx); w.Write(cell.Vz); w.Write(cell.Downstream);
            }
            WriteSites(w, map.Land.Sites);
            WriteGrid(w, map.Plants, SamePlant, WritePlant);
            WriteAnimals(w, map.Animals);
            WriteGrid(w, map.Ancients, SameWorks, WriteWorks);
            WriteGrid(w, map.Ruins, SameRuin, WriteRuin);
            WriteGrid(w, map.Regrowth, SamePlant, WritePlant, map.Plants);
            WriteAnimals(w, map.Wildlife, map.Animals);
            WriteGrid(w, map.Town, SameTown, WriteTown);
        }

        static LandCell[] ReadLand(BankReader r, Terrain terrain)
        {
            Check(r.ReadInt32() == SurveyGrid.Count && r.ReadInt32() == SurveyGrid.Step &&
                  r.ReadInt32() == SurveyGrid.Chunk, "Invalid geographic survey");
            var soil = new LandCell[SurveyGrid.Count];
            for (int i = 0; i < soil.Length; i++)
            {
                ref readonly Earth earth = ref terrain.Cells[i];
                ref LandCell c = ref soil[i];
                c.BedCm = earth.Bed; c.WaterCm = earth.Stage; c.Catchment = earth.Catchment;
                c.Temperature10 = r.ReadInt16(); c.Grade = r.ReadUInt16(); c.SoilCm = r.ReadUInt16();
                c.Rock = (Lithology)r.ReadByte(); c.Form = (Landform)r.ReadUInt32();
                c.Fertility = r.ReadByte(); c.Moisture = r.ReadByte(); c.Sun = r.ReadByte(); c.Wind = r.ReadByte();
                c.Salt = r.ReadByte(); c.Resistance = r.ReadByte(); c.Flood = r.ReadByte();
                c.Vx = r.ReadSByte(); c.Vz = r.ReadSByte(); c.Downstream = r.ReadInt32();
                Check(c.Temperature10 >= -800 && c.Temperature10 <= 800 && c.Rock <= Lithology.Alluvium &&
                      (uint)c.Form < (uint)Landform.Pond * 2 && c.Downstream >= -1 &&
                      c.Downstream < soil.Length, "Invalid watershed cell");
            }
            return soil;
        }

        static async Task<IslandAtlas> ReadAtlas(BankReader r, Terrain terrain, bool jointedRock, bool channels,
                                                 bool bedded, bool regionalFlora, bool standHistory, Func<Task> share)
        {
            var soil = ReadLand(r, terrain);
            await share();
            if (channels) terrain.FitBanks(soil);
            var land = new LayerMap<LandCell>(soil, ReadSites(r, Epoch.Land));
            terrain.Survey = land;
            await share();
            var plants = ReadGrid(r, Epoch.Plants, ReadPlant);
            await share();
            var animals = ReadAnimals(r);
            await share();
            var ancients = ReadGrid(r, Epoch.Ancients, ReadWorks);
            await share();
            var ruins = ReadGrid(r, Epoch.Ruins, ReadRuin);
            await share();
            var regrowth = ReadGrid(r, Epoch.Ruins, ReadPlant, plants);
            await share();
            var wildlife = ReadAnimals(r, animals);
            await share();
            var town = ReadGrid(r, Epoch.Town, ReadTown);
            return new IslandAtlas(land, plants, animals, ancients, ruins, regrowth, wildlife, town,
                                   jointedRock, bedded, regionalFlora, standHistory);
        }

        // One byte per eight consecutive samples. No inferred struct layout,
        // floating point equality, native endianness or unbounded run lengths.
        static void WriteGrid<T>(BinaryWriter w, LayerMap<T> grid, Func<T, T, bool> same,
                                 Action<BinaryWriter, T> write, LayerMap<T> basis = null) where T : struct
        {
            for (int first = 0; first < SurveyGrid.Count; first += 8)
            {
                int count = Math.Min(8, SurveyGrid.Count - first), mask = 0;
                for (int j = 0; j < count; j++)
                    if (!same(grid[first + j], basis == null ? default : basis[first + j]))
                        mask |= 1 << j;
                w.Write((byte)mask);
                for (int j = 0; j < count; j++)
                    if ((mask & (1 << j)) != 0) write(w, grid[first + j]);
            }
            WriteSites(w, grid.Sites);
        }

        static LayerMap<T> ReadGrid<T>(BankReader r, Epoch epoch, Func<BankReader, T> read,
                                       LayerMap<T> basis = null) where T : struct
        {
            var cells = new T[SurveyGrid.Count];
            for (int first = 0; first < cells.Length; first += 8)
            {
                int count = Math.Min(8, cells.Length - first), mask = r.ReadByte();
                Check(mask < 1 << count, "Cells beyond survey");
                for (int j = 0; j < count; j++)
                    cells[first + j] = (mask & (1 << j)) != 0 ? read(r) :
                        basis == null ? default : basis[first + j];
            }
            return new LayerMap<T>(cells, ReadSites(r, epoch));
        }

        static void WriteSites(BinaryWriter w, IReadOnlyList<SiteRecord> sites)
        {
            Check(sites.Count <= SiteLimit, "Too many sites");
            w.Write(sites.Count);
            foreach (var s in sites)
            {
                Write(w, s.At); Write(w, s.Direction); w.Write(s.Y); w.Write(s.Radius); w.Write(s.Height);
                w.Write((byte)s.Kind); w.Write(s.Subtype); w.Write((byte)s.Why); w.Write((byte)s.From);
                w.Write(s.Source); w.Write(s.Parent); w.Write(s.Year);
            }
        }

        static SiteRecord[] ReadSites(BankReader r, Epoch epoch)
        {
            var sites = new SiteRecord[Count(r, 0, SiteLimit)];
            for (int i = 0; i < sites.Length; i++)
            {
                ref SiteRecord s = ref sites[i];
                s.At = PointAt(r, SurveyGrid.Span); s.Direction = PointAt(r, 1.001f);
                s.Y = Number(r, -90, 225); s.Radius = Number(r, 0, SurveyGrid.Span);
                s.Height = Number(r, 0, 250);
                s.Kind = (Feature)r.ReadByte(); s.Subtype = r.ReadByte();
                s.Why = (Cause)r.ReadByte(); s.From = (Epoch)r.ReadByte();
                s.Source = Count(r, 0, SurveyGrid.Count - 1); s.Parent = Count(r, 0, SiteLimit);
                s.Year = r.ReadUInt16();
                Check(s.Kind > Feature.None && s.Kind <= Feature.Quarry && s.From <= epoch &&
                      s.Why > Cause.None && s.Why <= Cause.Occupation, "Missing feature or source");
                if (s.Kind == Feature.Quarry)
                    Check(epoch == Epoch.Ancients || epoch == Epoch.Town, "Unrecorded excavation");
                if (s.Kind == Feature.Tree || s.Kind == Feature.Vine)
                    Check(s.Subtype > 0 && s.Subtype <= FieldGuide.PlantCount, "Unknown plant site");
                if (s.Kind == Feature.Colony)
                    Check(s.Subtype > 0 && s.Subtype <= FieldGuide.AnimalCount, "Unknown animal site");
            }
            return sites;
        }

        static bool SamePlant(PlantCell a, PlantCell b) =>
            a.Tree == b.Tree && a.Shrub == b.Shrub && a.Herb == b.Herb && a.Climber == b.Climber &&
            a.Cover == b.Cover && a.Canopy == b.Canopy && a.Litter == b.Litter && a.Fruit == b.Fruit &&
            a.Seeds == b.Seeds && a.Nectar == b.Nectar && a.Leaves == b.Leaves && a.Light == b.Light &&
            a.HeightCm == b.HeightCm && a.Source == b.Source;

        static void WritePlant(BinaryWriter w, PlantCell c)
        {
            w.Write(c.Tree); w.Write(c.Shrub); w.Write(c.Herb); w.Write(c.Climber); w.Write(c.Cover);
            w.Write(c.Canopy); w.Write(c.Litter); w.Write(c.Fruit); w.Write(c.Seeds); w.Write(c.Nectar);
            w.Write(c.Leaves); w.Write(c.Light); w.Write(c.HeightCm); w.Write(c.Source);
        }

        static PlantCell ReadPlant(BankReader r)
        {
            var c = new PlantCell
            {
                Tree = r.ReadByte(), Shrub = r.ReadByte(), Herb = r.ReadByte(), Climber = r.ReadByte(),
                Cover = r.ReadByte(), Canopy = r.ReadByte(), Litter = r.ReadByte(), Fruit = r.ReadByte(),
                Seeds = r.ReadByte(), Nectar = r.ReadByte(), Leaves = r.ReadByte(), Light = r.ReadByte(),
                HeightCm = r.ReadUInt16(), Source = r.ReadInt32()
            };
            int max = FieldGuide.PlantCount;
            Check(c.Tree <= max && c.Shrub <= max && c.Herb <= max && c.Climber <= max &&
                  c.Source >= -1 && c.Source < SurveyGrid.Count, "Invalid plant record");
            return c;
        }

        static bool SameRange(AnimalCell a, AnimalCell b) =>
            a.Insects == b.Insects && a.Grazers == b.Grazers && a.Predators == b.Predators && a.Trail == b.Trail &&
            a.Home == b.Home;

        static void WriteRange(BinaryWriter w, AnimalCell c)
        {
            w.Write(c.Insects); w.Write(c.Grazers); w.Write(c.Predators); w.Write(c.Trail); w.Write(c.Home);
        }

        static AnimalCell ReadRange(BankReader r)
        {
            return new AnimalCell
            {
                Insects = r.ReadByte(), Grazers = r.ReadByte(), Predators = r.ReadByte(), Trail = r.ReadByte(),
                Home = r.ReadUInt16()
            };
        }

        static bool SameWorks(AncientCell a, AncientCell b) =>
            a.Zone == b.Zone && a.Floor == b.Floor && a.Bond == b.Bond && a.Traffic == b.Traffic &&
            a.LevelCm == b.LevelCm && a.WallCm == b.WallCm;

        static void WriteWorks(BinaryWriter w, AncientCell c)
        {
            w.Write((byte)c.Zone); w.Write(c.Floor); w.Write(c.Bond); w.Write(c.Traffic); w.Write(c.LevelCm);
            w.Write(c.WallCm);
        }

        static AncientCell ReadWorks(BankReader r)
        {
            var c = new AncientCell
            {
                Zone = (Precinct)r.ReadByte(), Floor = r.ReadByte(), Bond = r.ReadByte(), Traffic = r.ReadByte(),
                LevelCm = r.ReadInt16(), WallCm = r.ReadUInt16()
            };
            Check(c.Zone <= Precinct.Aqueduct, "Unknown precinct");
            return c;
        }

        static bool SameRuin(RuinCell a, RuinCell b) =>
            a.Fracture == b.Fracture && a.Roots == b.Roots && a.Damp == b.Damp && a.Shade == b.Shade &&
            a.Road == b.Road && a.Debris == b.Debris && a.FloodCm == b.FloodCm && a.WallCm == b.WallCm;

        static void WriteRuin(BinaryWriter w, RuinCell c)
        {
            w.Write(c.Fracture); w.Write(c.Roots); w.Write(c.Damp); w.Write(c.Shade); w.Write(c.Road);
            w.Write(c.Debris); w.Write(c.FloodCm); w.Write(c.WallCm);
        }

        static RuinCell ReadRuin(BankReader r)
        {
            return new RuinCell
            {
                Fracture = r.ReadByte(), Roots = r.ReadByte(), Damp = r.ReadByte(), Shade = r.ReadByte(),
                Road = r.ReadByte(), Debris = r.ReadByte(), FloodCm = r.ReadUInt16(), WallCm = r.ReadUInt16()
            };
        }

        static bool SameTown(TownCell a, TownCell b) =>
            a.Clearing == b.Clearing && a.Traffic == b.Traffic && a.Cultivation == b.Cultivation &&
            a.Safety == b.Safety && a.Timber == b.Timber && a.Fish == b.Fish && a.Game == b.Game &&
            a.Year == b.Year;

        static void WriteTown(BinaryWriter w, TownCell c)
        {
            w.Write(c.Clearing); w.Write(c.Traffic); w.Write(c.Cultivation); w.Write(c.Safety); w.Write(c.Timber);
            w.Write(c.Fish); w.Write(c.Game); w.Write(c.Year);
        }

        static TownCell ReadTown(BankReader r)
        {
            return new TownCell
            {
                Clearing = r.ReadByte(), Traffic = r.ReadByte(), Cultivation = r.ReadByte(), Safety = r.ReadByte(),
                Timber = r.ReadByte(), Fish = r.ReadByte(), Game = r.ReadByte(), Year = r.ReadUInt16()
            };
        }

        static void WriteAnimals(BinaryWriter w, AnimalMap animals, AnimalMap basis = null)
        {
            Check(animals.Homes.Count <= ColonyLimit, "Too many colonies");
            w.Write(animals.Homes.Count);
            foreach (var c in animals.Homes)
            {
                w.Write(c.Species); w.Write((byte)c.Home); w.Write(c.Population);
                w.Write(c.Cell); w.Write(c.Food); w.Write(c.Water); w.Write(c.Prey);
                w.Write(c.RangeMetres); Write(w, c.Root);
            }
            WriteGrid(w, animals.Map, SameRange, WriteRange, basis?.Map);
        }

        static AnimalMap ReadAnimals(BankReader r, AnimalMap basis = null)
        {
            var homes = new Colony[Count(r, 0, ColonyLimit)];
            for (int i = 0; i < homes.Length; i++)
            {
                ref Colony c = ref homes[i];
                c.Species = r.ReadByte(); c.Home = (Refuge)r.ReadByte(); c.Population = r.ReadUInt16();
                c.Cell = Count(r, 0, SurveyGrid.Count - 1); c.Food = Count(r, 0, SurveyGrid.Count - 1);
                c.Water = Count(r, 0, SurveyGrid.Count - 1); c.Prey = Count(r, 0, homes.Length);
                c.RangeMetres = r.ReadUInt16(); c.Root = PointAt(r, SurveyGrid.Span);
                Check(c.Species > 0 && c.Species <= FieldGuide.AnimalCount && c.Population > 0 &&
                      c.Home > Refuge.None && c.Home <= Refuge.Hollow && c.Prey != i + 1, "Invalid animal home");
            }
            var cells = ReadGrid(r, basis == null ? Epoch.Animals : Epoch.Ruins, ReadRange, basis?.Map);
            for (int i = 0; i < SurveyGrid.Count; i++)
                Check(cells[i].Home <= homes.Length, "Colony outside the site list");
            foreach (var s in cells.Sites)
                if (s.Kind == Feature.Trail)
                    Check(s.Parent > 0 && s.Parent <= cells.Sites.Count &&
                          cells.Sites[s.Parent - 1].Kind == Feature.Colony, "Trail without a home");
            return new AnimalMap(cells, homes);
        }
    }
}
