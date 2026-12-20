using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Labyrinth.Contracts;
using static System.FormattableString;

namespace Labyrinth.Player
{
    // A cell is zero-based. Optional site and colony IDs preserve their
    // one-based contract even when the source cell differs from the root.
    public readonly struct AtlasAddress
    {
        public readonly AtlasPage Page;
        public readonly int Cell, Site, Home;
        public AtlasAddress(AtlasPage page, int cell, int site = 0, int home = 0)
        {
            Page = page; Cell = cell; Site = site; Home = home;
        }
    }

    public readonly struct AtlasLink
    {
        public readonly string Label;
        public readonly AtlasAddress To;
        // Only recorded links are evidence. Nearby records and comparison
        // views are useful for exploration but never establish ancestry.
        public readonly bool Recorded;
        // A witnessed support has exactly the same root as the visible
        // object. A free map click can never produce one of these links.
        public readonly bool Witnessed;
        internal AtlasLink(string label, AtlasAddress to, bool recorded, bool witnessed = false)
        {
            Label = label; To = to; Recorded = recorded; Witnessed = witnessed;
        }
    }

    public sealed class AtlasNote
    {
        public readonly AtlasAddress At;
        public readonly string Heading, Text;
        public readonly IReadOnlyList<AtlasLink> Links;
        internal AtlasNote(AtlasAddress at, string heading, string text, IReadOnlyList<AtlasLink> links = null)
        {
            At = at; Heading = heading; Text = text;
            Links = links ?? Array.Empty<AtlasLink>();
        }
    }

    public static partial class AtlasInspector
    {
        public const string Legacy = "This chart predates the survey atlas. Its original island is unchanged.";
        static string Percent(byte x) => (100f * x / 255).ToString("0.#", CultureInfo.InvariantCulture) + "%";
        static string Range(Tolerance t) => Invariant($"{t.Min:0.##} to {t.Max:0.##}");

        public static string Plant(int id) => id == 0 ? "none" :
            id > 0 && id <= FieldGuide.PlantCount ? FieldGuide.Plant(id).Name : $"plant #{id} (unlisted)";
        public static string Animal(int id) => id == 0 ? "none" :
            id > 0 && id <= FieldGuide.AnimalCount ? FieldGuide.Animal(id).Name : $"animal #{id} (unlisted)";

        public static AtlasNote Read(IslandAtlas atlas, AtlasAddress at, AtlasMap map = null)
        {
            if (atlas == null) return new AtlasNote(at, "Archived chart", Legacy);
            if ((uint)at.Cell >= SurveyGrid.Count) return new AtlasNote(at, "Outside the survey", "Choose a point inside the chart.");
            if (map?.Regional == true)
            {
                if (map.Page != at.Page) throw new ArgumentException("Map and address disagree.");
                return new AtlasNote(new AtlasAddress(at.Page, at.Cell), AtlasMap.Title(at.Page),
                    map.RegionSummary(at.Cell) + "\n\nIn a shared voyage, click a visible object for its own measurements.",
                    new[] { new AtlasLink("Original ground here", new AtlasAddress(AtlasPage.Land, at.Cell), false) });
            }
            return Measure(atlas, at, false);
        }

        public static AtlasNote Follow(IslandAtlas atlas, AtlasLink link, AtlasMap map)
        {
            if (link.Witnessed && map?.Regional == true && map.Page == link.To.Page)
                return Measure(atlas, link.To, true);
            return Read(atlas, link.To, map);
        }

        static AtlasNote Measure(IslandAtlas atlas, AtlasAddress at, bool visibleOnly)
        {
            int cell = at.Cell;
            var page = at.Page;
            var sites = AtlasMap.Sites(atlas, page);
            var notes = new StringBuilder();
            var links = new List<AtlasLink>();
            string title = AtlasMap.Title(page);
            void Line(string text) => notes.AppendLine(text);
            void Link(string label, AtlasAddress to, bool recorded = true)
            {
                if ((uint)to.Cell >= SurveyGrid.Count) { Line(label + " unavailable"); return; }
                if (visibleOnly && AtlasMap.Protected(to.Page))
                {
                    // Never point from a seen object to a hidden feature.
                    if (to.Cell == cell)
                        links.Add(new AtlasLink(AtlasMap.Title(to.Page) + " · sector", new AtlasAddress(to.Page, cell), false));
                    return;
                }
                links.Add(new AtlasLink(label, to, recorded));
            }
            void Same(AtlasPage other) => Link("Compare · " + AtlasMap.Title(other), new AtlasAddress(other, cell), false);
            void Home(AnimalMap bank, int id, string role)
            {
                if (id == 0) return;
                if (id < 1 || id > bank.Homes.Count) { Line($"{role} #{id} unavailable"); return; }
                var h = bank.Homes[id - 1];
                Link($"{role} #{id} · {Animal(h.Species)}", new AtlasAddress(page, h.Cell, home: id));
            }

            if (at.Site != 0)
            {
                if (at.Site < 1 || at.Site > sites.Count || sites[at.Site - 1].Cell != cell)
                    return new AtlasNote(at, title, $"Site #{at.Site} unavailable at this cell.");
                var s = sites[at.Site - 1];
                title = $"{s.Kind} #{at.Site}  /  {title}";
                if (s.Kind == Feature.Well)
                {
                    Line($"{s.Why}  ·  year {s.Year}");
                    Line(Wellhead.Depth(s.Subtype) is float depth
                        ? Invariant($"Depth to water {depth:F1} m below ground") : "Depth to water unmeasured");
                }
                else Line($"{s.Why}  ·  type {s.Subtype}" + (s.Year > 0 ? $"  ·  year {s.Year}" : ""));
                if (s.Kind == Feature.Bridge)
                {
                    Line(Invariant($"Centre {s.At} m E,N  ·  deck top {s.Y:F2} m"));
                    Line(Invariant($"Span {2 * s.Radius:F2} m  ·  width {s.Subtype * 0.1f:F1} m  ·  depth {s.Height:F2} m"));
                    if (page == AtlasPage.Town)
                    {
                        float clear = BridgeRails.ClearWidth(s.Subtype * .1f);
                        Line(Invariant($"Between caps {clear:F3} m  ·  posts {BridgeRails.Post * 1000:F0} mm square"));
                    }
                }
                else
                {
                    Line(Invariant($"Root {s.At} m E,N  ·  base {s.Y:F2} m"));
                    string measure = s.Kind is Feature.Wall or Feature.Ruin or Feature.Rubble or Feature.FallenTree or
                        Feature.Road or Feature.Stair or Feature.Causeway
                        ? "Half length" : "Radius";
                    Line(Invariant($"{measure} {s.Radius:F2} m  ·  height {s.Height:F2} m"));
                }
                if (s.Direction.Squared > 0) Line($"Axis {s.Direction} E,N");
                if (page == AtlasPage.Ancients)
                {
                    if (s.Kind is Feature.Road or Feature.Stair or Feature.Causeway)
                        Line(Invariant($"Grade {s.Subtype * 0.5f:0.#}% uphill"));
                    if (s.Kind is Feature.Shrine or Feature.Guardian && s.Subtype is 1 or 2)
                        Line(s.Subtype == 1 ? "Interior" : "Exterior");
                    if (s.Kind == Feature.Wall) Line("Bearing rock · " + (Lithology)s.Subtype);
                }
                if (s.Kind is Feature.Tree or Feature.Thicket or Feature.Flower or Feature.Grass or Feature.Vine or
                    Feature.Moss or Feature.Reed or Feature.Lily or Feature.FallenTree)
                    Line(Plant(s.Subtype));
                if (s.Kind == Feature.Colony) Line(Animal(s.Subtype));
                if (s.Kind == Feature.Vine && s.Parent == 0)
                    for (int j = 0; j < sites.Count; ++j)
                        if (sites[j].Kind == Feature.Tree && sites[j].At.Equals(s.At))
                        {
                            var stem = new AtlasAddress(page, sites[j].Cell, j + 1);
                            // Exact co-location alone is a comparison. A
                            // wall-supported vine has its own explicit parent.
                            Link($"At this root · tree #{j + 1}", stem, false);
                            break;
                        }
                if (s.Kind == Feature.Tree && page == AtlasPage.Regrowth)
                {
                    var prior = atlas.Plants.Sites;
                    for (int j = 0; j < prior.Count; ++j)
                        if (prior[j].Kind == Feature.Tree && prior[j].At.Equals(s.At) && prior[j].Subtype == s.Subtype)
                        {
                            Link($"Compare · original tree #{j + 1}", new AtlasAddress(AtlasPage.Plants, cell, j + 1), false);
                            break;
                        }
                }
                if (s.From > Epoch.Town) Line("Unknown source epoch");
                else
                {
                    // Regrowth looks back to the first plants. Wildlife and
                    // settlement use the renewed food and habitat banks.
                    var from = AtlasMap.Source(s.From, page is AtlasPage.Wildlife or AtlasPage.Town);
                    bool masked = visibleOnly && AtlasMap.Protected(from);
                    if (!masked)
                    {
                        Line($"Source  ·  {AtlasMap.Title(from)}  /  cell {s.Source}");
                        Link($"{s.Why} · source cell {s.Source}", new AtlasAddress(from, s.Source));
                    }
                    else Line($"Source  ·  {AtlasMap.Title(from)}  /  location withheld");
                    // The route points back to a colony site in the SAME
                    // bank. Its source is still the earlier resource cell.
                    var parentPage = s.Kind == Feature.Trail && (page is AtlasPage.Animals or AtlasPage.Wildlife)
                        ? page : from;
                    if (s.Parent != 0)
                    {
                        var earlier = AtlasMap.Sites(atlas, parentPage);
                        if (s.Parent < 1 || s.Parent > earlier.Count) Line($"Support #{s.Parent} unavailable");
                        else
                        {
                            var parent = earlier[s.Parent - 1];
                            var target = new AtlasAddress(parentPage, parent.Cell, s.Parent);
                            string label = $"Support · {parent.Kind} #{s.Parent}";
                            if (!visibleOnly || !AtlasMap.Protected(parentPage)) Link(label, target);
                            else if (parent.At.Equals(s.At) && (parent.Kind == Feature.Wall ||
                                     parent.Kind == Feature.Tree || parent.Kind == s.Kind))
                                links.Add(new AtlasLink(label, target, true, true));
                            else Line("Support · location withheld");
                        }
                    }
                }
                Line("");
            }

            Line($"Cell {cell}  ·  {SurveyGrid.At(cell)} m E,N");
            switch (page)
            {
                case AtlasPage.Land:
                    var g = atlas.Land[cell];
                    Line($"{g.Rock}  ·  {g.Form}");
                    Line(Invariant($"Bed {g.Height:F2} m  ·  water {g.WaterCm * 0.01f:F2} m  ·  depth {g.Depth:F2} m"));
                    Line(Invariant($"Sea datum {Harbor.Sea:F2} m  ·  bed relative to sea {g.Height - Harbor.Sea:+0.00;-0.00;0.00} m"));
                    Line(Invariant($"Grade {g.Slope:F3} rise/run  ·  soil {g.SoilCm} cm  ·  {g.Temperature10 * 0.1f:F1} °C"));
                    Line(Invariant($"Flow E {g.Current.X:F3}, N {g.Current.Z:F3} m/s  ·  catchment {g.Catchment}"));
                    Line($"Fertility {Percent(g.Fertility)}  ·  moisture {Percent(g.Moisture)}  ·  salt {Percent(g.Salt)}");
                    Line($"Sun {Percent(g.Sun)}  ·  wind {Percent(g.Wind)}  ·  resistance {Percent(g.Resistance)}  ·  flood {Percent(g.Flood)}");
                    if (g.Downstream >= 0) Link($"Downstream · cell {g.Downstream}", new AtlasAddress(page, g.Downstream));
                    else Line("Drainage terminus");
                    break;
                case AtlasPage.Plants:
                case AtlasPage.Regrowth:
                    var p = page == AtlasPage.Plants ? atlas.Plants[cell] : atlas.Regrowth[cell];
                    Line($"Tree  {Plant(p.Tree)}  ·  shrub  {Plant(p.Shrub)}");
                    Line($"Herb  {Plant(p.Herb)}  ·  climber  {Plant(p.Climber)}");
                    Line(Invariant($"Height {p.HeightCm * 0.01f:F2} m  ·  canopy {Percent(p.Canopy)}  ·  cover {Percent(p.Cover)}"));
                    Line($"Light {Percent(p.Light)}  ·  litter {Percent(p.Litter)}");
                    Line($"Yield /255  ·  fruit {p.Fruit}  ·  seeds {p.Seeds}  ·  nectar {p.Nectar}  ·  leaves {p.Leaves}");
                    if ((p.Tree | p.Herb | p.Climber | p.Shrub | p.Litter) != 0)
                    {
                        if (p.Source == cell) Line("Founding refuge");
                        else Link($"Donor · cell {p.Source}", new AtlasAddress(page, p.Source));
                    }
                    if (page == AtlasPage.Regrowth) { Same(AtlasPage.Plants); Same(AtlasPage.Ruins); }
                    Same(AtlasPage.Land);
                    foreach (int id in new[] { p.Tree, p.Shrub, p.Herb, p.Climber })
                    {
                        if (id == 0 || id > FieldGuide.PlantCount) continue;
                        var f = FieldGuide.Plant(id);
                        Line($"\n{f.Name}  /  {f.Form}  ·  {f.Support}");
                        Line(Invariant($"Adult {f.Height:0.##} m  ·  radius {f.Spread:0.##} m  ·  dispersal {f.Dispersal:0.##} m"));
                        Line($"Mature yield /255  ·  fruit {f.Fruit}  ·  seeds {f.Seeds}  ·  nectar {f.Nectar}  ·  leaves {f.Leaves}");
                        Line($"Soil {Range(f.Soil)} m  ·  above sea {Range(f.Elevation)} m  ·  depth {Range(f.Depth)} m");
                        Line($"Heat {Range(f.Temperature)} °C  ·  grade {Range(f.Slope)}");
                        Line($"Fractions  ·  light {Range(f.Light)}  ·  moisture {Range(f.Moisture)}  ·  fertility {Range(f.Fertility)}  ·  salt {Range(f.Salt)}");
                    }
                    break;
                case AtlasPage.Animals:
                case AtlasPage.Wildlife:
                    var bank = page == AtlasPage.Animals ? atlas.Animals : atlas.Wildlife;
                    var plants = page == AtlasPage.Animals ? AtlasPage.Plants : AtlasPage.Regrowth;
                    var b = bank.Map[cell];
                    Line($"Insects {Percent(b.Insects)}  ·  grazers {Percent(b.Grazers)}  ·  predators {Percent(b.Predators)}");
                    Line($"Trail {Percent(b.Trail)}  ·  strongest colony " + (b.Home == 0 ? "none" : $"#{b.Home}"));
                    if (at.Site != 0 && sites[at.Site - 1].Kind == Feature.Colony && at.Home == 0)
                    {
                        var root = sites[at.Site - 1];
                        for (int j = 0; j < bank.Homes.Count; ++j)
                            if (bank.Homes[j].Species == root.Subtype && bank.Homes[j].Root.Equals(root.At))
                            {
                                Home(bank, j + 1, "Colony"); break;
                            }
                    }
                    else if (b.Home != at.Home) Home(bank, b.Home, "Local colony");
                    if (at.Home != 0)
                    {
                        if (at.Home < 1 || at.Home > bank.Homes.Count || bank.Homes[at.Home - 1].Cell != cell)
                            return new AtlasNote(at, title, $"Colony #{at.Home} unavailable at this cell.");
                        var h = bank.Homes[at.Home - 1];
                        if (at.Site == 0)
                            for (int j = 0; j < sites.Count; ++j)
                                if (sites[j].Kind == Feature.Colony && sites[j].Subtype == h.Species &&
                                    sites[j].At.Equals(h.Root))
                                {
                                    Link($"Refuge · site #{j + 1}", new AtlasAddress(page, sites[j].Cell, j + 1));
                                    break;
                                }
                        title = $"{Animal(h.Species)}  /  colony #{at.Home}";
                        Line($"{h.Home} {h.Root} m E,N  ·  {h.Population} animals  ·  range {h.RangeMetres} m");
                        if (h.Species > 0 && h.Species <= FieldGuide.AnimalCount)
                        {
                            var f = FieldGuide.Animal(h.Species);
                            Line($"{f.Form}  ·  {f.Activity}  ·  {f.Habitat}  ·  {f.Eats}");
                            Line(Invariant($"Active {f.Awake:00} to {f.Sleep:00} h  ·  body {f.Length:0.##} m  ·  demand {f.Demand:0.##} units/animal"));
                            Line(Invariant($"Forage {f.Radius:0.##} m  ·  water {f.WaterRange:0.##} m  ·  heat {Range(f.Temperature)} °C"));
                            Line($"Fractions  ·  moisture {Range(f.Moisture)}  ·  canopy {Range(f.Canopy)}");
                        }
                        Link($"Food · cell {h.Food}", new AtlasAddress(plants, h.Food));
                        Link($"Water · cell {h.Water}", new AtlasAddress(AtlasPage.Land, h.Water));
                        Home(bank, h.Prey, "Prey");
                    }
                    Same(plants); Same(AtlasPage.Land);
                    if (page == AtlasPage.Wildlife) { Same(AtlasPage.Animals); Same(AtlasPage.Ruins); }
                    break;
                case AtlasPage.Ancients:
                    var c = atlas.Ancients[cell];
                    if (c.Floor == 0)
                        Line($"{c.Zone}  ·  no ancient floor");
                    else
                        Line(Invariant($"{c.Zone}  ·  level {c.LevelCm * 0.01f:F2} m  ·  wall {c.WallCm * 0.01f:F2} m"));
                    if (c.Floor > 0)
                        Line($"Height band {c.Floor}  ·  {AncientCell.BandHeightCm / 100} m per band from lowest works");
                    Line($"Bond {Percent(c.Bond)}  ·  traffic {Percent(c.Traffic)}");
                    Same(AtlasPage.Land); Same(AtlasPage.Plants); Same(AtlasPage.Animals);
                    break;
                case AtlasPage.Ruins:
                    var r = atlas.Ruins[cell];
                    Line(Invariant($"Remaining wall {r.WallCm * 0.01f:F2} m  ·  flooding {r.FloodCm * 0.01f:F2} m"));
                    Line($"Fracture {Percent(r.Fracture)}  ·  roots {Percent(r.Roots)}  ·  damp {Percent(r.Damp)}");
                    Line($"Shade {Percent(r.Shade)}  ·  road {Percent(r.Road)}  ·  debris {Percent(r.Debris)}");
                    Same(AtlasPage.Ancients); Same(AtlasPage.Plants); Same(AtlasPage.Land);
                    break;
                case AtlasPage.Town:
                    var t = atlas.Town[cell];
                    string founded = t.Year == 0 ? "Undated" : $"First use in year {t.Year}";
                    Line($"{founded}  ·  clearing {Percent(t.Clearing)}  ·  traffic {Percent(t.Traffic)}");
                    Line($"Cultivation {Percent(t.Cultivation)}  ·  safety {Percent(t.Safety)}");
                    Line($"Timber {Percent(t.Timber)}  ·  fish {Percent(t.Fish)}  ·  game {Percent(t.Game)}");
                    Same(AtlasPage.Regrowth); Same(AtlasPage.Wildlife); Same(AtlasPage.Ruins); Same(AtlasPage.Land);
                    break;
            }
            if (!visibleOnly && at.Site == 0)
                for (int i = 0; i < sites.Count; ++i)
                    if (sites[i].Cell == cell)
                        Link($"Here · {sites[i].Kind} #{i + 1}", new AtlasAddress(page, cell, i + 1), false);
            return new AtlasNote(at, title, notes.ToString().TrimEnd(), links);
        }
    }
}
