using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Labyrinth.Contracts;
using Labyrinth.World;
using static Labyrinth.Checks.Program;
using static Labyrinth.World.Terrain;

namespace Labyrinth.Checks
{
    internal static partial class WorldSuite
    {
        static partial void CheckLand(SurveyedIsland island)
        {
            CheckDownhillTurn();
            Require(ReferenceEquals(island.Land.Survey, island.Atlas.Land),
                    "Land was replaced on the way to settlement");
            CheckLandCells(island.Land, island.Atlas.Land);
            CheckCoastalPlants(island.Atlas);
        }

        static void CheckLandCells(Terrain land, LayerMap<LandCell> map)
        {
            var remaining = new int[Length];
            var area = new int[Length];
            var queue = new int[Length];
            int channels = 0, mouths = 0, joins = 0, beaches = 0, minLight = 255, maxLight = 0;
            var streams = new byte[Length];
            for (int i = 0; i < Length; i++)
            {
                LandCell c = map[i];
                Earth e = land.Cells[i];
                if (c.BedCm != e.Bed || c.WaterCm != e.Stage || c.Catchment != e.Catchment ||
                    c.Vx != e.Vx || c.Vz != e.Vz || c.Wind != e.Exposure || c.Moisture != e.Moisture ||
                    c.Resistance != e.Resistance || c.Fertility != e.Fertility || c.Flood != e.Flood)
                    throw new InvalidDataException($"Land diverged from the surface at {land.Seed}/{i}");
                if (c.Catchment == 0)
                {
                    Require(c.Downstream == -1 && c.BedCm <= Tide && c.WaterCm == Tide &&
                            (c.Form & Landform.Sea) != 0 && !e.Running && c.Salt == 255, "Detached ocean");
                    continue;
                }
                Require((c.Form & Landform.Sea) == 0 && c.Temperature10 > -800 &&
                        c.Temperature10 < 800 && c.SoilCm <= 160 && c.Rock <= Lithology.Alluvium,
                        "Invalid exposure or substrate");
                minLight = Math.Min(minLight, c.Sun);
                maxLight = Math.Max(maxLight, c.Sun);
                float grade = 0;
                foreach (int step in Adjacent)
                    grade = MathF.Max(grade, MathF.Abs(c.Height - map[i+step].Height) /
                                             At(i).Distance(At(i+step)));
                Require(MathF.Abs(c.Slope - grade) <= 0.000505f, "Grade disagrees with the exposed bed");
                if ((c.Form & Landform.Beach) != 0)
                {
                    beaches++;
                    float h = c.Height - Harbor.Sea;
                    Require(h > 0 && h < 1.56f && c.Height < 0 && c.Salt > 0 && !e.Wet &&
                            c.Rock == Lithology.Sediment && c.Grade <= 290, "Invalid beach section");
                }
                if ((c.Form & Landform.Cliff) != 0)
                    Require(!e.Wet && grade >= 0.7499f, "Cliff without a dry scarp");
                if ((c.Form & Landform.Marsh) != 0)
                    Require(!e.Wet && c.Moisture >= 160 && c.Flood >= 91 && c.Grade <= 170, "Dry marsh");
                if ((c.Form & Landform.Vent) != 0)
                    Require(c.Rock == Lithology.Basalt && c.Resistance >= 180, "Unfed vent");
                if ((c.Form & Landform.Canyon) != 0)
                    Require((c.Form & Landform.Valley) != 0 && c.Catchment >= 48, "Canyon without drainage");

                int n = c.Downstream;
                Require((uint)n < Length, "Stranded inland receiver");
                Point d = At(n) - At(i);
                Require((d.Squared == Step*Step || d.Squared == 2*Step*Step) && d.X*d.Z >= 0,
                        "Receiver jumps across terrain");
                var outlet = map[n];
                int head = Math.Max(c.BedCm, c.WaterCm), tail = Math.Max(outlet.BedCm, outlet.WaterCm);
                Require(head >= tail, "Uphill drainage");
                remaining[n]++;
                area[i] = 1;
                bool channel = (c.Form & Landform.Channel) != 0, basin = Still(c);
                Require(e.Running == channel && (channel || basin) == e.Wet && !(channel && basin),
                        "Water form disagrees with the measured current");
                if (!channel) continue;
                channels++;
                Require(c.Catchment >= 48 && head > tail && c.Current.Unit.Dot(d.Unit) > 0.999f &&
                        c.Depth > 0 && land.Sample(At(i) + d * 0.5f).Depth > 0 &&
                        ((outlet.Form & Landform.Sea) != 0 || outlet.Depth > 0),
                        "Broken wet reach, stagnant current or wrong heading");
                if ((outlet.Form & Landform.Sea) != 0)
                    Require(c.BedCm > outlet.BedCm && outlet.Depth > 0,
                            $"Tidal bar blocks outflow at {land.Seed}/{i}");
                if ((outlet.Form & Landform.Channel) == 0) mouths++;
                else
                {
                    Require(c.BedCm > outlet.BedCm, "Channel runs up its bed");
                    if (++streams[n] == 2) joins++;
                }
            }

            // Rebuild the entire graph from headwaters, independently of the
            // flood heap. Every edge is visited once, even across a lake.
            int tailIndex = 0, drained = 0, inland = 0;
            for (int i = 0; i < Length; i++)
                if (remaining[i] == 0) queue[tailIndex++] = i;
            for (int j = 0; j < tailIndex; j++)
            {
                int i = queue[j], n = map[i].Downstream;
                if (n < 0) { drained += area[i]; continue; }
                inland++;
                Require(map[i].Catchment == Math.Min(ushort.MaxValue, area[i]), "Lost contributing area");
                area[n] += area[i];
                if (--remaining[n] == 0) queue[tailIndex++] = n;
            }
            Require(tailIndex == Length && drained == inland && channels > 0 && mouths > 0,
                    "Cycle or missing river mouth");
            Require(maxLight > minLight && minLight > 0 && beaches > 0, "Missing sky response or shore");
            int pools = CheckBasins(map, queue);
            CheckLandSites(land, map);
            CheckStorms(land, map);
            Console.WriteLine($"  Land {land.Seed} · {inland * Step * Step} m² catchment, {channels} flowing nodes, " +
                $"{joins} junctions, {mouths} outlets, {pools} pools, {map.Sites.Count} sites");
        }

        // A narrow ridge between two cuts. The opposite diagonal has no
        // edge. Its wetted path must turn through the west corner. Raising
        // that corner leaves an easier descent east, without moving the spill.
        static void CheckDownhillTurn()
        {
            var cells = new Earth[Length];
            var map = new LandCell[Length];
            Array.Fill(cells, new Earth { Bed = (short)(Tide - 100) });
            int start = Length / 2, west = start - 1, low = west + Size;
            for (int z = -2; z <= 2; z++)
            for (int x = -2; x <= 2; x++)
                cells[start + z * Size + x].Bed = (short)(Tide + 400);
            cells[start].Bed = (short)(Tide + 250);
            cells[west].Bed = (short)(Tide + 200);
            cells[low].Bed = (short)(Tide + 150);
            cells[low + Size].Bed = (short)(Tide + 100);
            cells[start + 1].Bed = (short)(Tide + 194);
            cells[start + 2].Bed = (short)(Tide + 100);
            var flow = new Drainage(cells);
            flow.Route(CancellationToken.None);
            flow.Inundate(map, 100);
            Require(map[start].Downstream == west && map[west].Downstream == low, "Missed downhill bend");
            cells[west].Bed = (short)(Tide + 249);
            flow.Route(CancellationToken.None);
            flow.Inundate(map, 100);
            Require(map[start].Downstream == start + 1 && map[low].Downstream == low + Size,
                    "Downstream fall pulled runoff across a raised sill");
        }

        static void CheckCoastalPlants(IslandAtlas atlas)
        {
            // The guide uses metres above the sea even where coordinates
            // are negative. Exercise the conversion on a sand specialist
            // as well as all actual roots around the saltwater margin.
            var strand = new PlantSpecies { Support = Rooting.Sand, Elevation = new Tolerance(0, 1.55f) };
            var bank = new LandCell { BedCm = (short)(Tide + 74) };
            Require(MathF.Abs(bank.Height - Harbor.Deck) < 0.001f && strand.Elevation.Allows(bank.Height - Harbor.Sea)
                    && !strand.Elevation.Allows(bank.Height), "Strand species requires elevation above the sea");
            for (int i = 0; i < Length; i++)
            {
                LandCell c = atlas.Land[i];
                if (c.Salt == 0 || c.Depth >= 1.2f) continue;
                PlantCell plants = atlas.Plants[i];
                float aboveSea = c.Height - Harbor.Sea;
                CheckStrand(plants.Tree, aboveSea);
                CheckStrand(plants.Shrub, aboveSea);
                CheckStrand(plants.Herb, aboveSea);
                CheckStrand(plants.Climber, aboveSea);
            }
        }

        static void CheckStrand(byte id, float aboveSea)
        {
            if (id == 0) return;
            var plant = FieldGuide.Plant(id);
            Require(plant.Elevation.Allows(aboveSea), "Coastal plant evaluated in datum metres");
        }

        static bool Still(LandCell c) => (c.Form & (Landform.Lake | Landform.Pond)) != 0;

        static int CheckBasins(LayerMap<LandCell> map, int[] queue)
        {
            var seen = new bool[Length];
            int[] edges = { -1, 1, Size, -Size, Size+1, -Size-1 };
            int pools = 0;
            for (int i = 0; i < Length; i++)
            {
                if (seen[i] || !Still(map[i])) continue;
                int tail = 1;
                queue[0] = i;
                seen[i] = true;
                pools++;
                bool spill = false;
                int water = map[i].WaterCm;
                for (int j = 0; j < tail; j++)
                {
                    int k = queue[j];
                    Require(map[k].WaterCm == water && map[k].Depth > 0 && map[k].Current.Squared == 0 &&
                            map[k].Salt == 0, "Tilted or running lake");
                    foreach (int step in edges)
                    {
                        int n = k + step;
                        LandCell neighbour = map[n];
                        if (Still(neighbour))
                        {
                            if (seen[n]) continue;
                            seen[n] = true;
                            queue[tail++] = n;
                        }
                        else
                        {
                            int rim = Math.Max(neighbour.BedCm, neighbour.WaterCm);
                            Require(rim >= water, "A lower lip leaks through the basin");
                            if (rim == water) spill = true;
                        }
                    }
                }
                Require(spill, "Lake above or below its overflow");
                Landform type = tail * Step * Step >= 640 ? Landform.Lake : Landform.Pond;
                for (int j = 0; j < tail; j++)
                    Require((map[queue[j]].Form & (Landform.Lake | Landform.Pond)) == type, "Split lake");
            }
            return pools;
        }

        static void CheckStorms(Terrain land, LayerMap<LandCell> map)
        {
            Terrain season = Watershed.Build(land.Seed, land.Scale, 0.5f, _ => { }, CancellationToken.None);
            Terrain past = Watershed.Build(land.Seed, land.Scale, 1, _ => { }, CancellationToken.None, 0.5f);
            CheckHeadwaters(land, map, season);
            int drier = 0, slower = 0, alteredCut = 0, alteredFill = 0;
            for (int i = 0; i < Length; i++)
            {
                Earth e = land.Cells[i], d = season.Cells[i], p = past.Cells[i];
                LandCell a = map[i], b = season.Survey[i];
                Require(e.Rock == p.Rock && e.Rock == d.Rock && e.Resistance == p.Resistance &&
                        a.BedCm == b.BedCm && a.WaterCm == b.WaterCm && a.Catchment == b.Catchment &&
                        a.Downstream == b.Downstream && a.Wind == b.Wind && a.Sun == b.Sun &&
                        a.SoilCm == b.SoilCm && a.Rock == b.Rock && a.Salt == b.Salt,
                        "Season moved rock, changed catchment or changed bank support");
                Require(a.Moisture >= b.Moisture && a.Flood >= b.Flood && a.Current.Squared >= b.Current.Squared,
                        "Reduced supply raised moisture or flow");
                if (a.Moisture > b.Moisture) drier++;
                if (a.Current.Squared > b.Current.Squared) slower++;
                if (e.Bed < e.Rock && e.Bed < p.Bed) alteredCut++;
                if (e.Bed > e.Rock && e.Bed > p.Bed) alteredFill++;
            }
            Require(drier > 100 && slower > 0 && alteredCut > 0 && alteredFill > 0,
                    "Seasonal water or long-term transport did not respond");
            Require(map.Sites.SequenceEqual(season.Survey.Sites), "Season moved historical geological sites");
        }

        static void CheckLandSites(Terrain land, LayerMap<LandCell> map)
        {
            var used = new HashSet<int>();
            int talus = 0, caves = 0, springs = 0;
            foreach (SiteRecord s in map.Sites)
            {
                Require(s.From == Epoch.Land && s.Parent == 0 && (uint)s.Source < Length &&
                        SurveyGrid.Owner(s.At) >= 0 && used.Add(s.Cell) && s.At.Finite &&
                        MathF.Abs(s.Direction.Length - 1) < 0.0001f && s.Radius > 0 && s.Height > 0 &&
                        OwnsRoot(s, map) &&
                        MathF.Abs(s.Y - land.Sample(s.At).Y) < 0.0001f, "Unowned or unsupported root");
                LandCell source = map[s.Source], root = map[s.Cell];
                Require(s.Subtype == (byte)source.Rock, "Detached block lost its parent material");
                switch (s.Kind)
                {
                    case Feature.Outcrop:
                        Require((source.Form & Landform.Cliff) != 0 && s.Source == s.Cell &&
                                (s.Why == Cause.Erosion || s.Why == Cause.Uplift) && source.SoilCm <= 9,
                                "Outcrop has no exposed parent");
                        break;
                    case Feature.Cavern:
                        caves++;
                        Require(s.Why == Cause.Dissolution && (root.Form & Landform.Cave) != 0 &&
                                source.Rock == Lithology.Limestone && source.Downstream == s.Cell &&
                                source.Catchment >= 4 && root.Depth == 0 && s.Height >= 1.85f &&
                                s.Direction.Dot((s.At - At(s.Source)).Unit) > 0.999f, "Unsupported dissolution");
                        Require(used.Add(s.Source), "Root on a cavern cap");
                        for (int side = -2; side <= 2; side++)
                        {
                            Point p = At(s.Source) + s.Direction.Right * (side * 0.5f * s.Radius);
                            Require(land.Sample(p).Y >= s.Y + s.Height + 0.5f, "Cavern cuts through its roof");
                        }
                        Point entry = s.At + s.Direction * MathF.Min(s.At.Distance(At(s.Source)) / 2, 1.3f * s.Radius);
                        foreach (SiteRecord other in map.Sites)
                        {
                            if (other.Cell == s.Cell) continue;
                            float span = other.Radius + s.Radius + 0.69f;
                            Require(Geometry.Segment(other.At, At(s.Source), entry) >= span, "Blocked cavern");
                            if (other.Kind == Feature.Cavern)
                                Require(Geometry.Segment(At(other.Source), At(s.Source), entry) >= span,
                                        "Missing pillar between chambers");
                        }
                        break;
                    case Feature.Spring:
                        springs++;
                        Require(s.Why == Cause.Seepage && (root.Form & Landform.Spring) != 0 &&
                                source.Downstream == s.Cell && source.BedCm > root.WaterCm &&
                                source.Depth == 0 && root.Current.Squared > 0 && source.Catchment >= 64 &&
                                (source.Rock == Lithology.Limestone || source.Rock == Lithology.Sandstone ||
                                 source.Rock == Lithology.Basalt), "Spring without head or permeable feeder");
                        break;
                    case Feature.Boulder:
                        if (s.Why == Cause.Deposition)
                        {
                            Require(source.Downstream == s.Cell && (source.Form & root.Form & Landform.Channel) != 0 &&
                                    source.WaterCm > root.WaterCm && land.Sample(s.At).Depth > 0,
                                    "Transported boulder outside a stream");
                            int downstream = root.Downstream;
                            float before = (source.WaterCm - root.WaterCm) / At(s.Source).Distance(At(s.Cell));
                            float after = (root.WaterCm - map[downstream].WaterCm) / At(s.Cell).Distance(At(downstream));
                            Require(before * MathF.Sqrt(source.Catchment) > after * MathF.Sqrt(root.Catchment),
                                    "Boulder deposited as stream power rose");
                            break;
                        }
                        talus++;
                        Require(s.Why == Cause.Rockfall && (source.Form & Landform.Cliff) != 0 &&
                                (root.Form & Landform.Talus) != 0 && root.Depth == 0 &&
                                land.Cells[s.Source].Rock - source.BedCm >= 18 && source.Height > s.Y,
                                "Rockfall lacks a scar");
                        float volume = (land.Cells[s.Source].Rock - source.BedCm) * 0.16f;
                        Require(4 * MathF.PI / 3 * s.Radius * s.Radius * s.Radius <= volume * 0.25f,
                                "Block exceeds the available volume of the scar");
                        int j = s.Source;
                        for (int step = 0; step < 4 && j != s.Cell; step++)
                        {
                            int n = map[j].Downstream;
                            Require(n >= 0 && map[j].Height > map[n].Height, "Rockfall climbed a ledge");
                            j = n;
                        }
                        int exit = root.Downstream;
                        Require(j == s.Cell && (root.Height - map[exit].Height) <=
                                At(j).Distance(At(exit)) * 0.3601f, "Talus in transit or detached from its fall line");
                        break;
                    default: throw new InvalidDataException("Later feature in unoccupied survey");
                }
            }
            Require(map.Cells.Count(c => (c.Form & Landform.Talus) != 0) == talus &&
                    map.Cells.Count(c => (c.Form & Landform.Cave) != 0) == caves &&
                    map.Cells.Count(c => (c.Form & Landform.Spring) != 0) == springs, "Orphan geological feature");

            // Replace one soluble roof with crystalline rock. A distant
            // outcrop or stream should survive in the identical survey.
            if (caves == 0) return;
            SiteRecord change = map.Sites.First(s => s.Kind == Feature.Cavern);
            LandCell[] fork = map.Cells.ToArray();
            for (int i = 0; i < Length; i++)
                fork[i].Form &= ~(Landform.Cave | Landform.Talus | Landform.Spring);
            fork[change.Source].Rock = Lithology.Granite;
            var remapped = RockSites.Fit(land, fork, CancellationToken.None);
            Require(!remapped.Any(s => s.Kind == Feature.Cavern && s.Source == change.Source) &&
                    map[change.Source].Rock == Lithology.Limestone, "Non-soluble cap still produced a cave");
            foreach (SiteRecord other in map.Sites)
                if (other.At.Distance(change.At) > SurveyGrid.Chunk)
                    Require(remapped.Contains(other), "A changed roof moved an unrelated geological root");
        }
    }
}
