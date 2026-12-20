using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using Labyrinth.Contracts;
using Labyrinth.Player;
using Labyrinth.World;
using static Labyrinth.Checks.Program;
using static System.FormattableString;

namespace Labyrinth.Checks
{
    internal static partial class WorldSuite
    {
        // Separate from the normal world checks. No seed substitution, chart
        // mounting, recipe promotion, simulation or rendering dependency.
        internal static void MapExport(string[] args)
        {
            string Option(string key, string fallback = null)
            {
                int i = Array.IndexOf(args, key);
                if (i < 0) return fallback;
                Require(i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal),
                    $"Supply a value for {key}");
                return args[i + 1];
            }
            string folder = Path.GetFullPath(Option("--maps"));
            int count = int.Parse(Option("--count", "5"), CultureInfo.InvariantCulture);
            ulong seed = Rules.ParseSeed(Option("--seed", "0"));
            Require(count > 0 && count <= 10000, "Invalid map count");
            MapFixtures();
            Directory.CreateDirectory(folder);
            var index = new StringBuilder("<!doctype html><html lang=en><meta charset=utf-8>" +
                "<meta name=viewport content='width=device-width,initial-scale=1'><title>Island surveys</title>" +
                "<style>body{margin:4vw;color:#ffe3a2;background:#0b2530;font:17px/1.5 system-ui}" +
                "h1{font:40px Georgia,serif;margin-bottom:0}h2{margin-top:2em}a{color:#b5d8cc}" +
                "section{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(620px,100%),1fr));gap:20px}" +
                "img{width:100%;height:auto;display:block}a:focus img,a:hover img{outline:2px solid #f4ac50}</style>" +
                "<h1>Island surveys</h1>Offline workshop · North up · 4 m samples · Open a plate for its full size.");
            int failed = 0;
            for (int n = 0; n < count; n++, seed = Rules.Successor(seed))
            {
                string digits = seed.ToString(CultureInfo.InvariantCulture);
                string path = Path.Combine(folder, digits);
                Directory.CreateDirectory(path);
                index.Append($"<h2>Seed {digits}</h2>");
                try
                {
                    var island = Chronology.Survey(seed, args.Contains("--verbose") ? Console.WriteLine : null,
                        CancellationToken.None);
                    ExportMaps(island, path);
                    index.Append($"<p>{island.Rejections.Count} rejected fits · <a href='{digits}/inspector.md'>Inspector examples</a></p><section>");
                    foreach (var chapter in Chapters)
                        index.Append($"<a href='{digits}/{chapter.File}.svg'><img loading=lazy alt='{chapter.Title}' src='{digits}/{chapter.File}.svg'></a>");
                    index.Append("</section>");
                    Console.WriteLine($"Maps {digits} · 6 plates · {island.Rejections.Count} rejected fits · {path}");
                }
                catch (Exception error) when (error is InvalidDataException || error is SiteRejected)
                {
                    failed++;
                    File.WriteAllText(Path.Combine(path, "failure.txt"), error.ToString());
                    index.Append($"<a href='{digits}/failure.txt'>Survey rejected · recorded failure</a>");
                    Console.Error.WriteLine($"Maps {digits} failed · {path}/failure.txt");
                }
                // Leave a usable partial gallery even if a long survey stops.
                File.WriteAllText(Path.Combine(folder, "index.html"), index + "</html>");
            }
            Require(failed == 0, $"{failed} of {count} map surveys failed. See {folder}");
        }

        static readonly (string File, string Title, AtlasPage First, AtlasPage? Second)[] Chapters =
        {
            ("01-land", "Land and water", AtlasPage.Land, null),
            ("02-plants", "Plant succession", AtlasPage.Plants, AtlasPage.Regrowth),
            ("03-animals", "Animal communities", AtlasPage.Animals, AtlasPage.Wildlife),
            ("04-ancients", "Ancient works", AtlasPage.Ancients, null),
            ("05-ruins", "Weathering and loss", AtlasPage.Ruins, null),
            ("06-town", "The occupied island", AtlasPage.Town, null)
        };

        // Call directly to export a survey already accepted by the workshop.
        internal static void ExportMaps(SurveyedIsland island, string folder)
        {
            var atlas = island.Atlas;
            Require(atlas != null, "Cannot export a chart without a survey atlas");
            Directory.CreateDirectory(folder);
            for (int i = 0; i < Chapters.Length; ++i)
            {
                var chapter = Chapters[i];
                var first = new AtlasMap(atlas, chapter.First);
                var second = chapter.Second.HasValue ? new AtlasMap(atlas, chapter.Second.Value) : null;
                Require(first.Counts.Sum() == SurveyGrid.Count && (second == null || second.Counts.Sum() == SurveyGrid.Count),
                    "A map is missing survey nodes");
                string svg = Plate(island, i, first, second);
                File.WriteAllText(Path.Combine(folder, chapter.File + ".svg"), svg);
            }
            File.WriteAllText(Path.Combine(folder, "inspector.md"), Examples(island));
        }

        static string Plate(SurveyedIsland island, int number, AtlasMap first, AtlasMap second)
        {
            const int side = SurveyGrid.Side, width = side * 2, left = 60, right = left + width + 52, top = 172;
            const string linen = "#ffe3a2", light = "#c5dfd5", gold = "#f4ac50";
            var svg = new StringBuilder();
            void Label(int x, int y, string text, int size = 18, string colour = light, bool bold = false) =>
                svg.Append($"<text x='{x}' y='{y}' fill='{colour}' font-size='{size}' font-weight='{(bold ? 700 : 400)}'>{WebUtility.HtmlEncode(text)}</text>");
            void Box(int x, int y, int w, int h, string colour) =>
                svg.Append($"<rect x='{x}' y='{y}' width='{w}' height='{h}' fill='{colour}'/>");
            var chapter = Chapters[number];
            svg.Append("<svg xmlns='http://www.w3.org/2000/svg' xmlns:xlink='http://www.w3.org/1999/xlink' " +
                "width='1584' height='1130' viewBox='0 0 1584 1130' font-family='DejaVu Sans, sans-serif'>");
            svg.Append($"<title>{chapter.Title} · seed {island.Seed} · offline survey</title>");
            Box(0, 0, 1584, 1130, "#0b2530");
            Label(left, 43, $"LABYRINTH     /     OFFLINE SURVEY     /     0{number + 1} OF 06", 16, gold, true);
            Label(left, 96, chapter.Title, 42, linen, true);
            Label(right, 44, $"SEED   {island.Seed}", 19, linen, true);
            Label(right, 82, "NORTH UP     ↑ N      → E      /      4 m nodes      /      ±704 m", 18);
            Label(left, 144, AtlasMap.Title(first.Page) + "   ·   2 m/px", 20, linen, true);
            Label(left, 912, first.Summary, 19, linen);
            Label(right, 144, second != null ? AtlasMap.Title(second.Page) + "   ·   2 m/px" : "Detail   ·   4× enlargement", 20, linen, true);
            void Image(AtlasMap map, int x, int col, int row, int zoom)
            {
                // An explicit clip keeps the detail panel aligned in SVG
                // viewers which do not implement CSS image-rendering.
                string name = "window" + x;
                svg.Append($"<clipPath id='{name}'><rect x='{x}' y='{top}' width='{width}' height='{width}'/></clipPath>");
                svg.Append($"<g clip-path='url(#{name})'><image x='{x - col * 2 * zoom}' y='{top - row * 2 * zoom}' " +
                    $"width='{width * zoom}' height='{width * zoom}' image-rendering='pixelated' xlink:href='data:image/png;base64,{MapPng(map)}'/></g>");
                Box(x + 15, top + width - 55, 151, 39, "#0b2530");
                Box(x + 25, top + width - 36, 64, 4, linen);
                Label(x + 98, top + width - 29, $"{128 / zoom} m", 15, linen, true);
            }
            Image(first, left, 0, 0, 1);
            if (second == null)
            {
                var (col, row) = Detail(first);
                Image(first, right, col, row, 4);
                svg.Append($"<rect x='{left + 2 * col}' y='{top + 2 * row}' width='176.5' height='176.5' fill='none' stroke='#fff1bf' stroke-width='1.5'/>");
                var corner = SurveyGrid.At(AtlasProjection.Pixel(row * side + col));
                Label(right, 912, $"First node {corner} m E,N   /   same 4 m samples", 19, linen);
            }
            else
            {
                Image(second, right, 0, 0, 1);
                Label(right, 912, second.Summary, 19, linen);
            }
            Box(left, 938, 1464, 1, "#3f6067");
            Label(left, 974, "COLOUR KEY    /    SAMPLE COUNTS" + (second == null ? "" : "    ·    FIRST  /  RETURNING"), 15, gold, true);
            for (int j = 0; j < first.Legend.Count; ++j)
            {
                int x = left + j % 4 * 366, y = 1014 + j / 4 * 38;
                var key = first.Legend[j];
                Box(x, y - 17, 21, 21, $"#{key.Rgb:x6}");
                string counts = first.Counts[j].ToString("N0", CultureInfo.InvariantCulture);
                if (second != null) counts += " / " + second.Counts[j].ToString("N0", CultureInfo.InvariantCulture);
                Label(x + 33, y, key.Label + "   " + counts, 16);
            }
            string note = first.Page == AtlasPage.Land
                ? "Heights above sea level. Depths below the local water surface. The inset shows coastal detail."
                : "Later colours take precedence where processes overlap. Inspect a cell for its full measurements.";
            Label(left, 1098, note, 16);
            return svg.Append("</svg>").ToString();
        }

        // Show the densest window of activity, or of coast transitions.
        // This is an inset of an already completed map and never a site bid.
        static (int X, int Y) Detail(AtlasMap map)
        {
            const int side = SurveyGrid.Side, window = side / 4, stride = side + 1;
            var sum = new int[stride * stride];
            int best = 0, x0 = (side - window) / 2, y0 = x0;
            for (int y = 0; y < side; ++y)
            for (int x = 0; x < side; ++x)
            {
                int i = y * side + x, k = (y + 1) * stride + x + 1;
                bool Wet(int index) => map.Pixels[index] == map.Legend[0].Rgb ||
                    map.Pixels[index] == map.Legend[1].Rgb || map.Pixels[index] == map.Legend[2].Rgb;
                bool active = map.Page == AtlasPage.Land
                    ? (x > 0 && Wet(i) != Wet(i - 1)) || (y > 0 && Wet(i) != Wet(i - side))
                    : map.Pixels[i] != map.Legend[0].Rgb && map.Pixels[i] != map.Legend[1].Rgb;
                sum[k] = sum[k - 1] + sum[k - stride] - sum[k - stride - 1] + (active ? 1 : 0);
                if (x + 1 < window || y + 1 < window) continue;
                int count = sum[k] - sum[k - window] - sum[k - window * stride] + sum[k - window * stride - window];
                if (count <= best) continue;
                best = count; x0 = x + 1 - window; y0 = y + 1 - window;
            }
            return (x0, y0);
        }

        // A tiny RGB PNG writer keeps each plate self-contained without
        // shipping imaging libraries or hundreds of thousands of SVG nodes.
        static string MapPng(AtlasMap map)
        {
            using var output = new MemoryStream();
            output.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
            void Chunk(string type, byte[] data)
            {
                byte[] word = new byte[4];
                BinaryPrimitives.WriteInt32BigEndian(word, data.Length);
                output.Write(word);
                uint check = uint.MaxValue;
                foreach (byte[] part in new[] { Encoding.ASCII.GetBytes(type), data })
                {
                    output.Write(part);
                    foreach (byte value in part)
                    {
                        check ^= value;
                        for (int bit = 0; bit < 8; bit++)
                            check = (check & 1) == 0 ? check >> 1 : (check >> 1) ^ 0xedb88320u;
                    }
                }
                BinaryPrimitives.WriteUInt32BigEndian(word, ~check);
                output.Write(word);
            }
            var header = new byte[13];
            BinaryPrimitives.WriteInt32BigEndian(header, SurveyGrid.Side);
            BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), SurveyGrid.Side);
            header[8] = 8; header[9] = 2;
            Chunk("IHDR", header);
            using var pixels = new MemoryStream();
            using (var deflate = new ZLibStream(pixels, CompressionLevel.Fastest, true))
            {
                var line = new byte[1 + 3 * SurveyGrid.Side];
                for (int row = 0; row < SurveyGrid.Side; ++row)
                {
                    int pos = 1;
                    for (int x = 0; x < SurveyGrid.Side; ++x)
                    {
                        int c = map.Pixels[row * SurveyGrid.Side + x];
                        line[pos++] = (byte)(c >> 16); line[pos++] = (byte)(c >> 8); line[pos++] = (byte)c;
                    }
                    deflate.Write(line);
                }
            }
            Chunk("IDAT", pixels.ToArray());
            Chunk("IEND", Array.Empty<byte>());
            return Convert.ToBase64String(output.ToArray());
        }

        static string Examples(SurveyedIsland island)
        {
            var atlas = island.Atlas;
            var s = new StringBuilder($"# Survey {island.Seed}\n\nOffline workshop. Coordinates are metres east and north. ");
            s.AppendLine("Site and colony IDs start at one. Cells start at zero. Only recorded links are followed.\n");
            void Record(AtlasAddress at, int level, HashSet<AtlasAddress> seen)
            {
                if (!seen.Add(at)) return;
                var note = AtlasInspector.Read(atlas, at);
                s.AppendLine("### " + note.Heading).AppendLine().AppendLine("~~~").AppendLine(note.Text).AppendLine("~~~");
                foreach (var link in note.Links.Where(x => x.Recorded))
                    s.AppendLine($"- {link.Label} → {AtlasMap.Title(link.To.Page)}, cell {link.To.Cell}");
                s.AppendLine();
                // A watershed may lead several thousand metres to the sea.
                // Keep the examples finite, leaving every next address visible.
                if (level < 3)
                    foreach (var link in note.Links.Where(x => x.Recorded)) Record(link.To, level + 1, seen);
            }
            void Example(string label, AtlasPage page, Feature kind, Point fallback)
            {
                s.AppendLine("## " + label).AppendLine();
                var sites = AtlasMap.Sites(atlas, page);
                int cell = AtlasProjection.FromScene(island.Frame, fallback), site = 0, home = 0;
                for (int j = 0; j < sites.Count; ++j)
                    if (sites[j].Kind == kind) { cell = sites[j].Cell; site = j + 1; break; }
                if (kind == Feature.Colony)
                {
                    var bank = page == AtlasPage.Animals ? atlas.Animals : atlas.Wildlife;
                    if (bank.Homes.Count > 0)
                    {
                        var colony = bank.Homes[0];
                        home = 1; cell = colony.Cell; site = 0;
                        for (int i = 0; i < sites.Count; ++i)
                            if (sites[i].Kind == Feature.Colony && sites[i].Subtype == colony.Species &&
                                sites[i].At.Equals(colony.Root)) { site = i + 1; break; }
                    }
                }
                if (site == 0 && home == 0) s.AppendLine($"No {kind} record. Showing the measured comparison cell.\n");
                Record(new AtlasAddress(page, cell, site, home), 0, new HashSet<AtlasAddress>());
            }
            Point tree = island.Trees.Count > 0 ? island.Trees[0].At : island.Port.Center;
            Point wall = island.Walls.Count > 0 ? island.Walls[0].Center : island.Port.Center;
            Point plot = island.Plots.Count > 0 ? island.Plots[0].Walls.Center : island.Port.Center;
            Example("Water supply", AtlasPage.Land, Feature.Spring, island.Port.Well);
            Example("Original tree", AtlasPage.Plants, Feature.Tree, tree);
            Example("First colony", AtlasPage.Animals, Feature.Colony, tree);
            Example("First animal trail", AtlasPage.Animals, Feature.Trail, tree);
            Example("Original wall", AtlasPage.Ancients, Feature.Wall, wall);
            Example("Mechanism", AtlasPage.Ancients, Feature.Mechanism, island.Works.Lock.Center);
            Example("After weathering", AtlasPage.Ruins, Feature.Ruin, wall);
            Example("Renewed tree", AtlasPage.Regrowth, Feature.Tree, tree);
            Example("Climbing support", AtlasPage.Regrowth, Feature.Vine, tree);
            Example("Returning colony", AtlasPage.Wildlife, Feature.Colony, tree);
            Example("Returning animal trail", AtlasPage.Wildlife, Feature.Trail, tree);
            Example("Occupied plot", AtlasPage.Town, Feature.House, plot);
            Example("Resident and livelihood", AtlasPage.Town, Feature.Resident, plot);
            // Exercise the same address lookup as a browser surface hit.
            // The workshop supplies measured chart points. It has no camera,
            // visibility conclusion, renderer, player or simulation route.
            s.AppendLine("## Surface lookup examples").AppendLine();
            s.AppendLine("Chart coordinates supplied directly. Occlusion and picking require a browser check.").AppendLine();
            void Surface(AtlasHit hit, AtlasPage expected, Feature kind)
            {
                var note = AtlasInspector.Visible(island, hit, false);
                var sites = AtlasMap.Sites(atlas, expected);
                Require(note.At.Page == expected, $"Surface {hit.Object} resolved to {note.Heading} instead of {expected}");
                if (sites.Any(x => x.Kind == kind))
                    Require(note.At.Site > 0 && sites[note.At.Site - 1].Kind == kind,
                        $"Surface {hit.Object} has no {kind} site at {hit.World}");
                var publicNote = AtlasInspector.Visible(island, hit, true);
                Require(publicNote.Links.All(x => !AtlasMap.Protected(x.To.Page) ||
                    (x.Witnessed && x.Recorded && x.To.Cell == publicNote.At.Cell) ||
                    (!x.Recorded && x.To.Site == 0 && x.To.Home == 0 && x.To.Cell == publicNote.At.Cell)),
                    "Click disclosed a concealed neighbouring site");
                s.AppendLine("### " + note.Heading).AppendLine().AppendLine("~~~").AppendLine(note.Text).AppendLine("~~~");
                foreach (var link in note.Links.Where(x => x.Recorded))
                    s.AppendLine($"- {link.Label} → {AtlasMap.Title(link.To.Page)}, cell {link.To.Cell}");
                s.AppendLine();
            }
            if (island.Trees.Count > 0)
                Surface(new AtlasHit(tree, island.Sample(tree).Y + 0.4f, AtlasSurface.Bark, "District stem"),
                        AtlasPage.Regrowth, Feature.Tree);
            foreach (var vine in atlas.Regrowth.Sites)
            {
                if (vine.Kind != Feature.Vine) continue;
                Point root = island.Frame.ToWorld(vine.At);
                var plants = atlas.Regrowth[vine.Cell];
                if (plants.Climber != vine.Subtype || PlantSupport.Remaining(plants.Cover, atlas.Town[vine.Cell]) == 0 ||
                    (vine.Parent == 0 && !island.Trees.Any(t => t.At.Distance(root) <= 0.025f))) continue;
                float y = vine.Y + 0.5f * vine.Height;
                if (PlantSupport.VisibleFlower(island, atlas, vine.Cell, out var flower))
                {
                    PlantSupport.Bloom(flower, out _, out float pollen);
                    if (MathF.Abs(pollen - y) <= 0.15f) continue;
                }
                Surface(new AtlasHit(root, y, AtlasSurface.Leaf, "District climber"),
                    AtlasPage.Regrowth, Feature.Vine);
                break;
            }
            for (int i = 0; i < SurveyGrid.Count; ++i)
            {
                if (!PlantSupport.VisibleFlower(island, atlas, i, out var flower)) continue;
                PlantSupport.Bloom(flower, out var tip, out float pollen);
                var bloom = new AtlasHit(island.Frame.ToWorld(tip), pollen, AtlasSurface.Meadow, "District flower");
                var note = AtlasInspector.Visible(island, bloom, false);
                Require(note.At.Page == AtlasPage.Regrowth && note.At.Cell == i &&
                    note.Heading == AtlasInspector.Plant(flower.Subtype), "Lost a supported flower head");
                break;
            }
            if (island.Plots.Count > 0)
                Surface(new AtlasHit(plot, island.Plots[0].Walls.Top, AtlasSurface.Wood, "District plot"),
                        AtlasPage.Town, Feature.House);
            if (island.Walls.Count > 0)
            {
                var masonry = new AtlasHit(wall, island.FittedWalls()[0].Top, AtlasSurface.Stone, "District wall");
                if (atlas.Ruins.Sites.Any(x => x.Kind == Feature.Ruin))
                {
                    Surface(masonry, AtlasPage.Ruins, Feature.Ruin);
                    var seen = AtlasInspector.Visible(island, masonry, true);
                    var support = seen.Links.First(x => x.Witnessed);
                    var parent = AtlasInspector.Follow(atlas, support, new AtlasMap(atlas, AtlasPage.Ancients, true));
                    Require(parent.At.Site > 0 && atlas.Ancients.Sites[parent.At.Site - 1].Kind == Feature.Wall &&
                        parent.At.Cell == seen.At.Cell, "Lost original bearing behind observed wall");
                }
                else Surface(masonry, AtlasPage.Ancients, Feature.Wall);
            }
            Surface(new AtlasHit(island.Works.Plate, island.Sample(island.Works.Plate).Y, AtlasSurface.Metal, "Scale"),
                    AtlasPage.Ancients, Feature.Mechanism);
            if (atlas.Wildlife.Homes.Count > 0)
            {
                var root = island.Frame.ToWorld(atlas.Wildlife.Homes[0].Root);
                Surface(new AtlasHit(root, island.Sample(root).Y, AtlasSurface.Animal, "Wildlife", colony: 1),
                        AtlasPage.Wildlife, Feature.Colony);
            }
            s.AppendLine("## Rejected fits").AppendLine();
            foreach (string reason in island.Rejections) s.AppendLine("- " + reason);
            return s.ToString();
        }

        static void MapFixtures()
        {
            const int side = SurveyGrid.Side, count = SurveyGrid.Count, middle = count / 2;
            Require(AtlasProjection.Cell(0, 0) == count - side && AtlasProjection.Cell(0.9999f, 0.9999f) == side - 1 &&
                AtlasProjection.Cell(-0.01f, 0) < 0 && AtlasProjection.Cell(0, 1) < 0 &&
                AtlasProjection.Cell(float.NaN, 0) < 0, "Map bounds or north changed");
            var frame = new Geography(new Point(153, -241), new Point(-0.6f, 0.8f));
            for (int i = 0; i < count; ++i)
            {
                var uv = AtlasProjection.Centre(i);
                Require(AtlasProjection.Cell(uv.X, uv.Z) == i &&
                    AtlasProjection.FromScene(frame, frame.ToWorld(SurveyGrid.At(i))) == i, "Map inverse drift");
            }
            Require(AtlasInspector.Read(null, default).Text == AtlasInspector.Legacy, "Invented legacy survey");
            Require(new AtlasHit(default, 0, AtlasSurface.Animal, "Wildlife", colony: 17).Colony == 17 &&
                new AtlasHit(default, 0, AtlasSurface.Animal, "Wildlife").Colony == 0 &&
                new AtlasHit(default, 0, default, "District 17").Colony == 0, "Actor identities aliased a colony");
            var land = new LandCell[count];
            land[middle] = new LandCell { BedCm = 1725, WaterCm = 1725, Downstream = -1, Grade = 121 };
            var first = new PlantCell[count];
            first[middle] = new PlantCell { Tree = 1, HeightCm = 832, Source = 0, Canopy = 240 };
            var works = new AncientCell[count];
            works[middle] = new AncientCell { LevelCm = 2523, Floor = 9, WallCm = 430, Zone = Precinct.Gate };
            var ruins = new RuinCell[count];
            ruins[middle + 1] = new RuinCell { Debris = 212, WallCm = 129 };
            var homes = new[] { new Colony { Species = 1, Cell = middle, Food = 0, Water = 2, Prey = 2, Population = 3 },
                                new Colony { Cell = 17, Food = 6, Water = 4 } };
            var animals = new AnimalMap(new LayerMap<AnimalCell>(new AnimalCell[count], new[] {
                new SiteRecord { Kind = Feature.Colony, Subtype = 1, At = default, Source = middle, From = Epoch.Plants, Parent = 1 },
                new SiteRecord { Kind = Feature.Trail, At = SurveyGrid.At(7), Source = 2, From = Epoch.Land, Parent = 1 }
            }), homes);
            var original = new LayerMap<PlantCell>(first, new[] {
                new SiteRecord { Kind = Feature.Tree, At = default, Source = middle, From = Epoch.Land } });
            var walls = new LayerMap<AncientCell>(works, new[] {
                new SiteRecord { Kind = Feature.Wall, At = default, Source = middle, From = Epoch.Plants, Parent = 1 } });
            var decay = new LayerMap<RuinCell>(ruins, new[] {
                new SiteRecord { Kind = Feature.Ruin, At = SurveyGrid.At(middle + 1), Why = Cause.Collapse,
                    From = Epoch.Ancients, Parent = 1, Source = middle + 2 } });
            var bed = new LayerMap<LandCell>(land);
            var dated = new TownCell[count];
            for (int i = 0; i < 5; i++) dated[middle + i] = new TownCell { Clearing = 64, Year = 7 };
            dated[middle + 1].Traffic = 1;
            dated[middle + 2].Traffic = 180;
            dated[middle + 3].Cultivation = 200;
            var town = new LayerMap<TownCell>(dated, new[] {
                new SiteRecord { Kind = Feature.House, At = SurveyGrid.At(middle + 4), From = Epoch.Plants, Source = middle }
            });
            IslandAtlas Fixture(int donor)
            {
                var returned = new PlantCell[count];
                returned[middle] = new PlantCell { Tree = 2, HeightCm = 542, Source = donor };
                return new IslandAtlas(bed, original, animals, walls, decay, new LayerMap<PlantCell>(returned, new[] {
                    new SiteRecord { Kind = Feature.Tree, At = default, Source = middle, From = Epoch.Ruins } }),
                    animals, town);
            }
            var a = Fixture(35);
            var gate = AtlasInspector.Read(a, new AtlasAddress(AtlasPage.Ancients, middle));
            var wild = AtlasInspector.Read(a, new AtlasAddress(AtlasPage.Ancients, middle + 1));
            Require(gate.Text.Contains("level 25.23 m") && gate.Text.Contains("Height band 9  ·  3 m") &&
                    wild.Text.Contains("no ancient floor") && !wild.Text.Contains("Height band"),
                    "Confused an ancient elevation band with a floor level or a fraction");
            var b = Fixture(36);
            // Reuse a detailed sheet for concealed views and back again.
            // Every pixel, including the far corners, must be overwritten.
            var sheet = new int[count];
            foreach (bool shielded in new[] { false, true, false })
            for (AtlasPage p = AtlasPage.Land; p <= AtlasPage.Town; ++p)
            {
                var reference = new AtlasMap(a, p, shielded);
                Array.Fill(sheet, -1);
                var shown = new AtlasMap(a, p, shielded, sheet);
                // The Web player lost inequality signs and range separators on
                // the M5. A missing glyph can reverse a land or depth reading.
                foreach (var key in shown.Legend)
                    Require(key.Label.All(c => c >= ' ' && c <= '~'), $"Unsupported map key {key.Label}");
                Require(ReferenceEquals(shown.Pixels, sheet) && !sheet.Contains(-1) &&
                        sheet.SequenceEqual(reference.Pixels) && shown.Counts.SequenceEqual(reference.Counts) &&
                        shown.Summary == reference.Summary && shown.Regional == (shielded && AtlasMap.Protected(p)),
                        $"Stale survey surface on {p}");
            }
            var settlement = new AtlasMap(a, AtlasPage.Town);
            Require(settlement.Counts.Skip(2).All(x => x == 1) &&
                AtlasInspector.Read(a, new AtlasAddress(AtlasPage.Town, middle + 4, site: 1)).Links
                    .Any(x => x.Recorded && x.To.Page == AtlasPage.Regrowth && x.To.Cell == middle),
                "Founding dates obscured land uses or a household lost its renewed support");
            var tree = new AtlasAddress(AtlasPage.Regrowth, middle);
            var prior = new AtlasAddress(AtlasPage.Plants, middle);
            Require(AtlasInspector.Read(a, tree).Links.Any(x => x.Recorded && x.To.Cell == 35) &&
                AtlasInspector.Read(b, tree).Links.Any(x => x.Recorded && x.To.Cell == 36) &&
                AtlasInspector.Read(a, prior).Links.Any(x => x.Recorded && x.To.Cell == 0) &&
                AtlasInspector.Read(a, prior).Text == AtlasInspector.Read(b, prior).Text &&
                new AtlasMap(a, AtlasPage.Land).Pixels.SequenceEqual(new AtlasMap(b, AtlasPage.Land).Pixels),
                "Changing a renewed donor affected another pass");
            var ruin = new AtlasAddress(AtlasPage.Ruins, middle + 1, site: 1);
            var note = AtlasInspector.Read(a, ruin);
            Require(note.Text.Contains("Collapse") && note.Links.Any(x => x.Recorded && x.To.Cell == middle + 2) &&
                note.Links.Any(x => x.Recorded && x.To.Site == 1 && x.To.Cell == middle &&
                    AtlasInspector.Read(a, x.To).Links.Any(y => y.To.Page == AtlasPage.Plants && y.To.Site == 1)),
                "Support root and source measurement conflated");
            foreach (var bank in new[] { AtlasPage.Animals, AtlasPage.Wildlife })
            {
                var trail = AtlasInspector.Read(a, new AtlasAddress(bank, 7, site: 2));
                var forest = bank == AtlasPage.Animals ? AtlasPage.Plants : AtlasPage.Regrowth;
                Require(trail.Links.Any(x => x.Recorded && x.To.Cell == 2 && x.To.Page == AtlasPage.Land) &&
                    trail.Links.Any(x => x.Recorded && x.To.Page == bank && x.To.Site == 1 &&
                        AtlasInspector.Read(a, x.To).Links.Any(y => y.To.Page == forest && y.To.Site == 1)),
                    "A trail lost its local colony, earlier resource or corresponding tree");
            }
            var colony = AtlasInspector.Read(a, new AtlasAddress(AtlasPage.Wildlife, middle, home: 1));
            Require(colony.Links.Any(x => x.To.Page == AtlasPage.Wildlife && x.To.Site == 1 &&
                    AtlasInspector.Read(a, x.To).Links.Any(y => y.To.Home == 1)) &&
                colony.Links.Any(x => x.To.Page == AtlasPage.Regrowth && x.To.Cell == 0) &&
                colony.Links.Any(x => x.To.Page == AtlasPage.Land && x.To.Cell == 2) &&
                colony.Links.Any(x => x.To.Home == 2 && x.To.Cell == 17), "Colony food, water or prey switched banks");
            var shield = new AtlasMap(a, AtlasPage.Ruins, true);
            var hidden = AtlasInspector.Read(a, ruin, shield);
            Require(shield.Pixels[AtlasProjection.Pixel(middle)] == shield.Pixels[AtlasProjection.Pixel(middle + 1)] &&
                hidden.At.Site == 0 && !hidden.Text.Contains("Collapse") &&
                hidden.Links.All(x => !x.Recorded && !AtlasMap.Protected(x.To.Page)), "Concealed works disclosed");
            Require(AtlasInspector.Read(a, new AtlasAddress(AtlasPage.Ruins, middle + 1, 2)).Text.Contains("unavailable"),
                "Substituted an unrelated site");
            Console.WriteLine($"Map fixtures · {count} projection pairs · donor, support, colony, legacy and shared views");
        }
    }
}
