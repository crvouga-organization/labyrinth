using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Labyrinth.Contracts;

namespace Labyrinth.Player
{
    // Eight observations, six chapters. Renewed populations are distinct banks.
    public enum AtlasPage { Land, Plants, Animals, Ancients, Ruins, Regrowth, Wildlife, Town }

    // Top-left raster, samples at pixel centres. The same address is used by
    // texture upload, SVG export, mouse input, linked cells and site roots.
    public static class AtlasProjection
    {
        const int Side = SurveyGrid.Side;
        public static int Pixel(int cell)
        {
            if ((uint)cell >= SurveyGrid.Count) throw new ArgumentOutOfRangeException(nameof(cell));
            return (Side - 1 - cell / Side) * Side + cell % Side;
        }

        public static int Cell(float u, float v)
        {
            if (!(u >= 0 && u < 1 && v >= 0 && v < 1)) return -1;
            return Pixel((int)(v * Side) * Side + (int)(u * Side));
        }

        public static Point Centre(int cell)
        {
            int pixel = Pixel(cell);
            return new Point((pixel % Side + 0.5f) / Side, (pixel / Side + 0.5f) / Side);
        }

        public static int FromScene(Geography frame, Point world) =>
            world.Finite ? SurveyGrid.Index(frame.ToGeographic(world)) : -1;
    }

    // Constructed only for an open debug view or a requested workshop plate.
    // No sampling of the occupied ground or live actors goes into any map.
    public sealed class AtlasMap
    {
        public readonly struct Key
        {
            public readonly int Rgb;
            public readonly string Label;
            public Key(int rgb, string label) { Rgb = rgb; Label = label; }
        }

        public readonly AtlasPage Page;
        public readonly bool Regional;
        public readonly IReadOnlyList<Key> Legend;
        public readonly int[] Counts;
        public readonly int[] Pixels;
        public readonly string Summary;
        readonly int[] regions;

        public static string Title(AtlasPage page) => page switch
        {
            AtlasPage.Land => "Land and water",
            AtlasPage.Plants => "First growth",
            AtlasPage.Animals => "First populations",
            AtlasPage.Ancients => "Ancient works",
            AtlasPage.Ruins => "Weathered works",
            AtlasPage.Regrowth => "Regrowth",
            AtlasPage.Wildlife => "Returning wildlife",
            AtlasPage.Town => "Settlement",
            _ => throw new ArgumentOutOfRangeException(nameof(page))
        };

        public static AtlasPage Source(Epoch epoch, bool renewed) => epoch switch
        {
            Epoch.Land => AtlasPage.Land,
            Epoch.Plants => renewed ? AtlasPage.Regrowth : AtlasPage.Plants,
            Epoch.Animals => renewed ? AtlasPage.Wildlife : AtlasPage.Animals,
            Epoch.Ancients => AtlasPage.Ancients,
            Epoch.Ruins => AtlasPage.Ruins,
            Epoch.Town => AtlasPage.Town,
            _ => throw new ArgumentOutOfRangeException(nameof(epoch))
        };

        public static IReadOnlyList<SiteRecord> Sites(IslandAtlas atlas, AtlasPage page) => page switch
        {
            AtlasPage.Land => atlas.Land.Sites,
            AtlasPage.Plants => atlas.Plants.Sites,
            AtlasPage.Animals => atlas.Animals.Map.Sites,
            AtlasPage.Ancients => atlas.Ancients.Sites,
            AtlasPage.Ruins => atlas.Ruins.Sites,
            AtlasPage.Regrowth => atlas.Regrowth.Sites,
            AtlasPage.Wildlife => atlas.Wildlife.Map.Sites,
            AtlasPage.Town => atlas.Town.Sites,
            _ => throw new ArgumentOutOfRangeException(nameof(page))
        };

        public static bool Protected(AtlasPage page) => page >= AtlasPage.Ancients;

        public AtlasMap(IslandAtlas atlas, AtlasPage page, bool protect = false)
            : this(atlas, page, protect, null) { }

        // An open panel owns one sheet. Its history stores notes, never
        // rasters. Workshop callers get independent sheets by default.
        internal AtlasMap(IslandAtlas atlas, AtlasPage page, bool protect, int[] sheet)
        {
            if (atlas == null) throw new ArgumentNullException(nameof(atlas));
            if (sheet != null && sheet.Length != SurveyGrid.Count) throw new ArgumentException(nameof(sheet));
            Pixels = sheet ?? new int[SurveyGrid.Count];
            Page = page;
            var palette = Palette(page);
            Legend = palette;
            Counts = new int[palette.Length];
            Regional = protect && Protected(page);
            if (Regional) regions = new int[SurveyGrid.Chunks * SurveyGrid.Chunks * Legend.Count];
            HashSet<int> houses = null;
            if (page == AtlasPage.Town)
            {
                houses = new HashSet<int>();
                foreach (var site in atlas.Town.Sites)
                    if (site.Kind == Feature.House) houses.Add(site.Cell);
            }
            int occupied = 0, extent = 0;
            for (int i = 0; i < SurveyGrid.Count; ++i)
            {
                int band = Band(atlas, page, i, ref extent);
                if (houses != null && houses.Contains(i)) band = 6;
                Counts[band]++;
                if (band >= 2) occupied++;
                if (Regional) regions[Region(i) + band]++;
                else Pixels[AtlasProjection.Pixel(i)] = palette[band].Rgb;
            }
            // During a hosted expedition show the dominant non-background
            // process in a whole 64 m square. Individual passages, sites and
            // changes in vegetation along their edges must stay unreadable.
            if (Regional)
            {
                // Resolve each square once. Include the shared terminal
                // sample in the last row and column on every page change.
                const int step = SurveyGrid.Chunk / SurveyGrid.Step, side = SurveyGrid.Side;
                const int n = SurveyGrid.Chunks;
                for (int z = 0; z < n; ++z)
                for (int x = 0; x < n; ++x)
                {
                    int offset = (z * n + x) * palette.Length, best = -1;
                    for (int k = 2; k < palette.Length; ++k)
                        if (regions[offset + k] > 0 && (best < 0 || regions[offset + k] > regions[offset + best])) best = k;
                    if (best < 0) best = regions[offset] > regions[offset + 1] ? 0 : 1;
                    int width = x == n - 1 ? step + 1 : step;
                    int end = z == n - 1 ? side : (z + 1) * step;
                    for (int row = z * step; row < end; ++row)
                        Array.Fill(Pixels, palette[best].Rgb, AtlasProjection.Pixel(row * side + x * step), width);
                }
            }
            Summary = page switch
            {
                AtlasPage.Land => FormattableString.Invariant($"{Counts[0] + Counts[1] + Counts[2]:N0} wet nodes  /  peak {extent * 0.01f - Harbor.Sea:F1} m above sea"),
                AtlasPage.Plants or AtlasPage.Regrowth =>
                    FormattableString.Invariant($"{occupied:N0} green nodes  /  tallest {extent * 0.01f:F1} m"),
                AtlasPage.Animals or AtlasPage.Wildlife => Population(page == AtlasPage.Animals ? atlas.Animals : atlas.Wildlife),
                AtlasPage.Ancients or AtlasPage.Ruins =>
                    FormattableString.Invariant($"{occupied:N0} affected nodes  /  tallest wall {extent * 0.01f:F1} m"),
                _ => FormattableString.Invariant($"{occupied:N0} used nodes  /  latest first use in year {extent}")
            };
        }

        static string Population(AnimalMap map)
        {
            long total = 0;
            foreach (var colony in map.Homes) total += colony.Population;
            return FormattableString.Invariant($"{map.Homes.Count:N0} colonies  /  {total:N0} animals");
        }

        int Region(int cell)
        {
            // Include the terminal shared row/column in the final summary
            // without assigning a second geographic owner to a site.
            const int steps = SurveyGrid.Chunk / SurveyGrid.Step;
            int x = Math.Min(SurveyGrid.Chunks - 1, cell % SurveyGrid.Side / steps);
            int z = Math.Min(SurveyGrid.Chunks - 1, cell / SurveyGrid.Side / steps);
            return (z * SurveyGrid.Chunks + x) * Counts.Length;
        }

        public string RegionSummary(int cell)
        {
            if (!Regional || (uint)cell >= SurveyGrid.Count) throw new ArgumentOutOfRangeException(nameof(cell));
            int offset = Region(cell);
            var s = new StringBuilder("64 m sector  /  sample counts");
            for (int k = 0; k < Legend.Count; ++k)
                if (regions[offset + k] != 0)
                    s.Append('\n').Append(Legend[k].Label).Append("  ").Append(regions[offset + k].ToString(CultureInfo.InvariantCulture));
            return s.ToString();
        }

        static Key[] Palette(AtlasPage page)
        {
            var water = new Key(0x183f53, "Other water");
            var open = new Key(0x3b5a59, "Other land");
            return page switch
            {
                AtlasPage.Land => new[] {
                    new Key(0x103143, "Depth > 8 m"), new Key(0x235c71, "Depth 2 to 8 m"),
                    new Key(0x409398, "Up to 2 m deep"), new Key(0xb5ba7c, "Land < 4 m"),
                    new Key(0x648f72, "4 to 12 m"), new Key(0x91ab7d, "12 to 24 m"),
                    new Key(0xd2ba8d, "24 to 48 m"), new Key(0xffe3a2, "Land 48 m+") },
                AtlasPage.Plants or AtlasPage.Regrowth => new[] { water, open,
                    new Key(0xc3b579, "Low cover"), new Key(0x99c47d, "Cover 33%+"),
                    new Key(0x459c78, "Open canopy"), new Key(0x146554, "Canopy 50%+") },
                AtlasPage.Animals or AtlasPage.Wildlife => new[] { water, open,
                    new Key(0x77bdaf, "Insects lead"), new Key(0xb5cd79, "Grazers lead"),
                    new Key(0xe67c5a, "Predators lead"), new Key(0xffd891, "Worn trail") },
                AtlasPage.Ancients => new[] { water, open, new Key(0x8aa388, "Precinct"),
                    new Key(0xe2aa59, "Road or bridge"), new Key(0x5cb1b1, "Waterworks"),
                    new Key(0xfbe4b5, "Standing wall") },
                AtlasPage.Ruins => new[] { water, open, new Key(0x75a386, "Wear or roots"),
                    new Key(0xd3ac78, "Old road"), new Key(0xd67757, "Debris"),
                    new Key(0x54b2c5, "Flooding"), new Key(0xffe3a2, "Wall remains") },
                AtlasPage.Town => new[] { water, open, new Key(0x73a994, "Clearing"),
                    new Key(0xc88b64, "Traffic < 50%"), new Key(0xf4ac50, "Traffic 50%+"),
                    new Key(0xb5ce79, "Cultivated"), new Key(0xffe3a2, "House root") },
                _ => throw new ArgumentOutOfRangeException(nameof(page))
            };
        }

        // Later legend entries take precedence where several conditions
        // overlap. Cell inspection retains the full set of measurements.
        static int Band(IslandAtlas a, AtlasPage page, int i, ref int peak)
        {
            var land = a.Land[i];
            int ground = land.Depth > 0 ? 0 : 1;
            switch (page)
            {
                case AtlasPage.Land:
                    peak = i == 0 ? land.BedCm : Math.Max(peak, land.BedCm);
                    if (land.Depth > 0) return land.Depth > 8 ? 0 : land.Depth > 2 ? 1 : 2;
                    float h = land.Height - Harbor.Sea;
                    return h < 4 ? 3 : h < 12 ? 4 : h < 24 ? 5 : h < 48 ? 6 : 7;
                case AtlasPage.Plants:
                case AtlasPage.Regrowth:
                    var p = page == AtlasPage.Plants ? a.Plants[i] : a.Regrowth[i];
                    peak = Math.Max(peak, p.HeightCm);
                    return p.Canopy >= 128 ? 5 : p.Canopy > 0 || p.Tree != 0 ? 4 : p.Cover >= 85 ? 3 :
                        (p.Cover | p.Herb | p.Shrub | p.Climber) != 0 ? 2 : ground;
                case AtlasPage.Animals:
                case AtlasPage.Wildlife:
                    var b = page == AtlasPage.Animals ? a.Animals.Map[i] : a.Wildlife.Map[i];
                    if (b.Trail != 0) return 5;
                    if ((b.Insects | b.Grazers | b.Predators) == 0) return ground;
                    return b.Predators > Math.Max(b.Grazers, b.Insects) ? 4 : b.Grazers > b.Insects ? 3 : 2;
                case AtlasPage.Ancients:
                    var c = a.Ancients[i];
                    peak = Math.Max(peak, c.WallCm);
                    if (c.WallCm > 0) return 5;
                    if (c.Zone is Precinct.Cistern or Precinct.Aqueduct) return 4;
                    if (c.Zone is Precinct.Road or Precinct.Bridge) return 3;
                    return c.Zone != Precinct.Wild || c.Floor > 0 || c.Traffic > 0 ? 2 : ground;
                case AtlasPage.Ruins:
                    var r = a.Ruins[i];
                    peak = Math.Max(peak, r.WallCm);
                    return r.WallCm > 0 ? 6 : r.FloodCm > 0 ? 5 : r.Debris > 0 ? 4 : r.Road > 0 ? 3 :
                        (r.Fracture | r.Roots | r.Damp | r.Shade) > 0 ? 2 : ground;
                default:
                    var t = a.Town[i];
                    peak = Math.Max(peak, t.Year);
                    // All stamped uses are dated. Year cannot distinguish a
                    // house from a field or a journey between them.
                    return t.Cultivation > 0 ? 5 : t.Traffic >= 128 ? 4 : t.Traffic > 0 ? 3 :
                        t.Clearing > 0 || t.Year > 0 ? 2 : ground;
            }
        }
    }
}
