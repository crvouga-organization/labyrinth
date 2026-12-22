using System;
using System.Runtime.InteropServices;
using Labyrinth.Art;
using Labyrinth.Contracts;
using Labyrinth.Rendering;
using static Labyrinth.Checks.Program;
using V = System.Numerics.Vector3;

namespace Labyrinth.Checks
{
    internal static class WeatheringChecks
    {
        public static void Run(IngredientLibrary library)
        {
            var tiles = new DistrictTiles(library);
            var glazes = library.Load("glazes");
            Require(ReferenceEquals(tiles.Stone, glazes.Tile("stone")) &&
                    ReferenceEquals(tiles.Timber, glazes.Tile("timber")) &&
                    ReferenceEquals(tiles.Linen, glazes.Tile("linen")) &&
                    ReferenceEquals(tiles.Glazes[17], glazes.Tile("patina")) &&
                    ReferenceEquals(tiles.Glazes[16], glazes.Tile("skin")) &&
                    ReferenceEquals(tiles.Glazes[15], glazes.Tile("plaster")) &&
                    ReferenceEquals(tiles.Clouds, library.Load("cumulus").Tile("clouds")) &&
                    ReferenceEquals(tiles.Cutouts, library.Load("leafage").Tile("cutouts")) &&
                    ReferenceEquals(tiles.Wetness, library.Load("pigments").Tile("wetness")),
                    "district replaced a mounted tile");
            string[] names = { "stone", "timber", "linen", "grass", "soil", "bark", "moss" };
            Require(tiles.Glazes.Length == 18 && ReferenceEquals(tiles.Glazes[7], glazes.Tile("ripples")),
                    "missing wave spectrum");
            for (int i = 0; i < names.Length; ++i)
                Require(ReferenceEquals(tiles.Glazes[i], glazes.Tile(names[i])) &&
                        ReferenceEquals(tiles.Glazes[i + 8], glazes.Tile(names[i] + "-dye")),
                        "normal and dye array order for " + names[i]);
            var dyes = new PigmentRows(tiles);
            Roughness(tiles);
            byte[] palette = tiles.Wetness.Rgba;
            string digest = IngredientLibrary.Digest(palette);
            Swatches(dyes, palette);
            var ship = library.Load("flagship").Model("schooner").Geometry;
            var frond = library.Load("leafage").Model("frond-0").Geometry;
            Upload(dyes, ship, frond);
            Currents(dyes);
            Hoists(library, dyes);
            Lamp(dyes, ship);
            Grain();
            Panels(dyes, library.Load("houses"));
            DistrictChecks.Daymark(dyes);
            DistrictChecks.Houses(library);
            GroundCover();
            ReflectedShore();
            Swatches(dyes, palette);
            Require(IngredientLibrary.Digest(palette) == digest, "upload changed the mounted pigments");
            Drift();
            Console.WriteLine($"Weathering checked {tiles.Glazes.Length + 3} mounted tiles, {DistrictTiles.Rows} dyes, " +
                $"{ship.Vertices.Length} ship vertices, all leaf weights and a turning wind.");
        }

        static void Roughness(in DistrictTiles tiles)
        {
            static void Neutral(IngredientTile tile, float mean)
            {
                double bias = 0;
                for (int i = 3; i < tile.Rgba.Length; i += 4) bias += mean - tile.Rgba[i] / 255d;
                Require(Math.Abs(bias * 4 / tile.Rgba.Length) < 1e-7,
                        "near and distant roughness disagree for " + tile.Name);
            }
            var means = tiles.MeanRoughness;
            Neutral(tiles.Stone, means.X);
            Neutral(tiles.Timber, means.Y);
            Neutral(tiles.Linen, means.Z);
            var changed = (byte[])tiles.Timber.Rgba.Clone();
            for (int i = 0; i < changed.Length; i += 4) changed[i + 1] ^= 255;
            Require(DistrictTiles.MeanAlpha(changed) == means.Y, "a normal changed distant roughness");
            for (int i = 3; i < changed.Length; i += 4) changed[i] = 153;
            Require(DistrictTiles.MeanAlpha(changed) == 0.6f &&
                    DistrictTiles.MeanAlpha(tiles.Timber.Rgba) == means.Y, "tile edit lost or leaked");
        }

        static void Swatches(PigmentRows dyes, byte[] rgba)
        {
            for (int row = 0; row < DistrictTiles.Rows; ++row)
            {
                int dry = row * DistrictTiles.Steps * 4, wet = dry + (DistrictTiles.Steps - 1) * 4;
                Require(dyes.Row(rgba[dry], rgba[dry + 1], rgba[dry + 2]) == row + 1,
                    "dry dye selected another ramp");
                Require(rgba[wet] + rgba[wet + 1] + rgba[wet + 2] < rgba[dry] + rgba[dry + 1] + rgba[dry + 2],
                    "soaked pigment did not darken");
            }
        }

        static void Hoists(IngredientLibrary library, PigmentRows dyes)
        {
            // Move the landing by several kilometres. The local launch
            // carries the same free cloth and the world-space ship follows it.
            var near = new Harbor(new Point(4, 91));
            var far = new Harbor(new Point(-1549, 1931));
            var a = new Pennants(near);
            var b = new Pennants(far);
            using var moved = library.Fleet(far).GetEnumerator();
            int tips = 0, panels = 0;
            foreach (var piece in library.Fleet(near))
            {
                Require(moved.MoveNext(), "missing second vessel");
                byte group = piece.Group;
                int count = 0;
                for (int i = 0; i < piece.Vertices.Length; i++)
                {
                    ref readonly var v = ref piece.Vertices[i];
                    byte reach = a.Flex(v, group);
                    byte translated = b.Flex(moved.Current.Vertices[i], group);
                    Require(Math.Abs(translated - reach) <= 1, "moved hoist");
                    if (reach == 0) continue;
                    var packed = new DistrictCorner(v, dyes, 0, false, hem: reach);
                    Require(packed.LeafFlex == reach && packed.Material == 3 && v.Y > Harbor.Deck + 5.4f,
                        "wind detached the rigging");
                    Require(group == 1 || b.Flex(v, group) == 0, "rig moved without its ship");
                    if (reach == 255) tips++;
                    if (reach > 48 && reach < 192) panels++;
                    count++;
                }
                Require(count > 40 && count <= (group == 1 ? 224 : 448), "missing or oversize pennant");
            }
            Require(!moved.MoveNext() && tips >= 6 && panels > 80, "pennant tips or folds");
        }

        sealed class Reach : ILayeredIsland
        {
            internal readonly LandCell[] Cells = new LandCell[SurveyGrid.Count];
            public IslandAtlas Atlas { get; }
            public Geography Frame { get; set; } = new Geography(new Point(52,-144),new Point(0,1));
            public Reach()
            {
                Atlas = new IslandAtlas(new LayerMap<LandCell>(Cells),null,null,
                    new LayerMap<AncientCell>(new AncientCell[SurveyGrid.Count]),null,null,null,
                    new LayerMap<TownCell>(new TownCell[SurveyGrid.Count]));
            }
        }

        static void Currents(PigmentRows dyes)
        {
            var soil = new Vertex(new V(0,2,0),V.UnitY,0x95865b,7);
            var dry = new DistrictCorner(soil,dyes,0,false);
            var wet = new DistrictCorner(soil,dyes,0,false,panel:128);
            Require(dry.LeafFlex == 0 && wet.LeafFlex == 128 && wet.Detail == 0 &&
                    dry.Material == wet.Material && dry.Position == wet.Position && dry.Normal == wet.Normal &&
                    dry.Pigment == wet.Pigment && dry.R == wet.R && dry.G == wet.G && dry.B == wet.B,
                    "the waterline moved a ground corner, its grain or its pigment");
            var map = new Reach();
            int source = SurveyGrid.Index(default), next = source+1;
            var cells = map.Cells;
            cells[source] = new LandCell { Form = Landform.Channel, WaterCm = 445, BedCm = 358,
                Vx = 68, Vz = -17, Wind = 205, Downstream = next };
            cells[next].WaterCm = 335;

            DistrictCorner Reading(float stage = 4.45f)
            {
                Point p = map.Frame.ToWorld(default);
                var sample = new Vertex(new V(p.X,stage,p.Z), V.UnitY,0xb87f59,6);
                return new DistrictCorner(sample,dyes,0,false,water:map);
            }
            var channel = Reading();
            Require(channel.Material == 6 && channel.LeafFlex == 196 && channel.Pigment == 111 &&
                    channel.Detail > 128,"running water lost its downstream drop or velocity");
            map.Frame = new Geography(map.Frame.Origin,new Point(1,0));
            var rotated = Reading();
            Require(rotated.LeafFlex == 111 && rotated.Pigment == 60 &&
                    rotated.Detail == channel.Detail && rotated.Wheel == channel.Wheel &&
                    rotated.Position.Y == channel.Position.Y,"current did not turn with the world");

            // Half of this point's support belongs to the wet source,
            // the other half to a still receiver and a dry shoulder.
            Point between = map.Frame.ToWorld(new Point(2,1));
            var bank = new WaterFlow(map,between,2);
            Require(bank.X == 120 && bank.Z == 94,"drift did not decay toward the fitted bank");
            cells[next].WaterCm = 441;
            var calm = Reading();
            Require(calm.Detail < rotated.Detail && calm.Wheel == rotated.Wheel &&
                    calm.Position == rotated.Position && calm.LeafFlex == rotated.LeafFlex &&
                    calm.Pigment == rotated.Pigment,"the receiver did not control white water independently");
            cells[source].Form = Landform.Lake;
            cells[source].Vx = cells[source].Vz = 0;
            var lake = Reading();
            cells[source].Wind = 32;
            var lee = Reading();
            var tank = Reading(5);
            Require(lake.LeafFlex == 128 && lake.Pigment == 128 && lake.Detail == 0 &&
                    lee.Wheel < lake.Wheel && tank.Wheel < lee.Wheel &&
                    lee.Detail == 0 && lee.Position == lake.Position,
                    "a quiet pool inherited a current or ignored its wind shelter");
            var legacy = new DistrictCorner(new Vertex(lee.Position,V.UnitY,0x559068,6),dyes,0,false);
            Require(legacy.LeafFlex == 0 && legacy.Pigment == 0 && legacy.Wheel == 0 &&
                    legacy.Detail == 0 && legacy.Material == 6,"invented currents for an archived chart");
        }

        static void Upload(PigmentRows dyes, Chunk ship, Chunk frond)
        {
            var extent = new DistrictExtent();
            var offset = new System.Numerics.Vector3(230, 1, -450);
            for (int i = 0; i <= 16384; i++)
                extent.Include(offset + new System.Numerics.Vector3(i % 9, i == 16384 ? 14 : 3, i == 0 ? -7 : 2));
            Require(extent.Min == offset + new System.Numerics.Vector3(0, 3, -7) &&
                    extent.Max == offset + new System.Numerics.Vector3(8, 14, 2),
                    "translated mesh lost a page or included the world origin");
            Require(Marshal.SizeOf<DistrictCorner>() == 32 &&
                    Marshal.OffsetOf<DistrictCorner>(nameof(DistrictCorner.Normal)).ToInt32() == 12 &&
                    Marshal.OffsetOf<DistrictCorner>(nameof(DistrictCorner.R)).ToInt32() == 24 &&
                    Marshal.OffsetOf<DistrictCorner>(nameof(DistrictCorner.LeafFlex)).ToInt32() == 28 &&
                    Marshal.OffsetOf<DistrictCorner>(nameof(DistrictCorner.Detail)).ToInt32() == 31,
                    "district vertex layout changed");
            foreach (ref readonly var v in ship.Vertices.AsSpan())
            {
                var corner = new DistrictCorner(v, dyes, 255, false);
                Require(corner.Position.X == v.X && corner.Position.Y == v.Y && corner.Position.Z == v.Z &&
                        corner.Normal.X == v.NX && corner.Normal.Y == v.NY && corner.Normal.Z == v.NZ &&
                        corner.Material == v.Material && corner.LeafFlex == 0 && corner.Wheel == 0 &&
                        (corner.Pigment > 0 || corner.Material == 5) && corner.Pigment <= Finishes.Iron + 1 &&
                        corner.R == MeshPolicy.Channel(v.R) && corner.G == MeshPolicy.Channel(v.G) &&
                        corner.B == MeshPolicy.Channel(v.B), "hull position, normal, pigment or material changed");
            }
            var leaf = frond.Vertices[0];
            var pinned = new DistrictCorner(leaf, dyes, 0, false);
            for (byte tag = 1; tag <= 16; ++tag)
            {
                var crown = new DistrictCorner(leaf, dyes, 93, false, tag);
                var meadow = new DistrictCorner(leaf, dyes, 93, false, tag, false, true);
                Require(crown.Detail == tag && meadow.Detail == (tag | 32) &&
                        crown.LeafFlex == meadow.LeafFlex && meadow.LeafFlex == 93 &&
                        crown.Pigment == pinned.Pigment && meadow.Pigment == pinned.Pigment,
                        "ground cover lost its corner, wind or dye");
            }
            var timber = Array.Find(ship.Vertices, v => v.Material == 1);
            var deck = new DistrictCorner(timber, dyes, 0, false);
            var bark = new DistrictCorner(timber, dyes, 0, false, 0, true);
            Require(deck.Detail == 0 && bark.Detail == 17 && bark.Pigment == Finishes.Oak + 1 &&
                    deck.Pigment is Finishes.Planks + 1 or Finishes.Paint + 1 &&
                    deck.Position == bark.Position && deck.Normal == bark.Normal,
                    "bark changed the wood geometry or pigment");
            for (int i = 0; i <= byte.MaxValue; ++i)
            {
                var tip = new DistrictCorner(leaf, dyes, (byte)i, false);
                Require(tip.Material == 4 && tip.LeafFlex == i && tip.Pigment == pinned.Pigment &&
                        tip.Position == pinned.Position && tip.Normal == pinned.Normal, "flex changed the leaf");
            }
            var rotating = new DistrictCorner(ship.Vertices[0], dyes, 0, true);
            Require(rotating.Wheel == 255 && rotating.LeafFlex == 0, "wheel lost the local water level");
        }

        static void Lamp(PigmentRows dyes, Chunk ship)
        {
            // One brass lantern at the forward post. Each glass band remains
            // in the same run measured by DistrictMeshes at upload.
            Lantern globe = default;
            int bands = 0;
            bool glass = false;
            float dark = 1, bright = 0;
            foreach (ref readonly var v in ship.Vertices.AsSpan())
            {
                if (v.Material != 5) { glass = false; continue; }
                var corner = new DistrictCorner(v, dyes, 0, false);
                Require(corner.Detail == DistrictPanels.Lamp && globe.Accepts(corner.Position),
                    "a lamp band lost the dusk response or split the fitted light");
                if (!glass) ++bands;
                glass = true;
                globe.Extend(corner.Position);
                dark = MathF.Min(dark, v.G);
                bright = MathF.Max(bright, v.G);
            }
            const float size = .88f;
            V post = new V(-1.62f, Harbor.Deck + 1.02f, 9.42f);
            V half = new V(.181f, .17f, .181f) * size;
            Require(bands == 1 && bright - dark > .42f &&
                    V.Distance(globe.Center, post + V.UnitY * (.253f * size)) < .0001f &&
                    MathF.Abs(globe.Radius - half.Length()) < .0001f,
                    "soot or rolled lips changed the lamp location or reach");
            int facets = 0;
            foreach (var v in Fittings.Tideglass().Vertices)
                if (v.Material == 5)
                {
                    Require(new DistrictCorner(v, dyes).Detail == 0, "the Tideglass became a night light");
                    ++facets;
                }
            Require(facets > 0, "the Tideglass lost its own light");
        }

        // A leaning brace keeps its fibres along its length, a level or an
        // upright one needs no correction, and one piece shares one cut.
        static void Grain()
        {
            foreach (float lean in new[] { 0f, .4f, MathF.PI / 4, 1.1f, MathF.PI / 2 })
            {
                var way = new V(MathF.Sin(lean), MathF.Cos(lean), 0);
                var side = new V(way.Y, -way.X, 0) * .1f;
                var a = new V(31, 4, -12);
                Vertex At(V p) => new Vertex(p, V.UnitZ, 0x955332, 1);
                var beam = new Chunk(0, new[] { At(a), At(a + side), At(a + side + way * 2.4f), At(a + way * 2.4f) },
                    new[] { 0, 1, 2, 0, 2, 3 });
                var panels = DistrictPanels.Fit(beam);
                var cuts = Finishes.Cuts(beam, panels);
                Require(cuts.Length == 4 && cuts[0] == cuts[1] && cuts[0] == cuts[2] && cuts[0] == cuts[3], "a board changed its cut");
                int turn = cuts[0] >> 3;
                float angle = (turn > 15 ? turn - 32 : turn) * MathF.PI / 32 +
                    ((panels[0] & 60) == DistrictPanels.Timber ? MathF.PI / 2 : 0);
                Finishes.Frame(V.UnitZ, out var across, out var rise);
                var grain = rise * MathF.Cos(angle) + across * MathF.Sin(angle);
                Require(MathF.Abs(V.Dot(grain, way)) > .998f, $"fibres run {MathF.Acos(MathF.Abs(V.Dot(grain, way)))} off a brace at {lean}");
            }
        }

        static void Panels(PigmentRows dyes, IngredientFamily houses)
        {
            static Chunk Board(float width, float height, int material = 1, bool runoff = false, float x0 = 0)
            {
                float drip = runoff ? .004f : 0;
                var normal = V.Normalize(new V(0, drip, 1));
                Vertex At(float x, float y) => new Vertex(new V(x0+x, y, 5.25f - drip*y), normal, 0xefd8ac, material);
                var vertices = new[] { At(0, 0), At(width, 0), At(width, height), At(0, height) };
                return new Chunk(0, vertices, new[] { 0, 1, 2, 0, 2, 3 });
            }
            static int Kind(byte detail) => detail & 60;
            var beam = Board(3, .15f);
            var post = Board(.15f, 3);
            var wall = Board(3, 3, 0, true);
            var board = DistrictPanels.Fit(beam);
            var pole = DistrictPanels.Fit(post);
            var plaster = DistrictPanels.Fit(wall);
            Require(Kind(DistrictPanels.Fit(Board(.65f, 1.12f, 0))[0]) >= DistrictPanels.Stone &&
                    Kind(DistrictPanels.Fit(Board(3, 3, 0))[0]) >= DistrictPanels.Stone,
                    "a pale gate block received wall plaster");
            var cuts = new bool[256];
            for (int x = 0; x < 16; x++)
            {
                byte[] stone = DistrictPanels.Fit(Board(3.7f, 2.3f, 0, x0: 5*x));
                Require(!cuts[stone[0]] && Kind(stone[0]) >= DistrictPanels.Stone,
                        "adjacent gate blocks repeat the same quarry cut");
                cuts[stone[0]] = true;
                for (int k = 1; k < 4; k++)
                    Require(stone[k] == stone[0]+k, "a quarry cut varied across one block");
            }
            for (int i = 0; i < 4; ++i)
            {
                Require(Kind(board[i]) == DistrictPanels.Timber && Kind(pole[i]) == DistrictPanels.CrossGrain &&
                        Kind(plaster[i]) == DistrictPanels.Plaster, "panel size did not orient fibres or limewash");
                Require((board[i] & 3) == i && board[i] - i == board[0] && pole[i] - i == pole[0],
                        "adjacent corners sampled different cuts");
                var a = new DistrictCorner(post.Vertices[i], dyes, 0, false);
                var b = new DistrictCorner(post.Vertices[i], dyes, 0, false, panel: pole[i]);
                Require(a.Position == b.Position && a.Normal == b.Normal && a.Pigment == b.Pigment &&
                        a.Material == b.Material && b.Detail == pole[i], "grain changed an uploaded beam");
            }
            // The same stone colours from a wet cut can also occur across
            // a long diagonal. Only the heights of the uprights vary here.
            static int Finish(float left, float right, float climb)
            {
                Vertex At(float x, float y, int dye) => new Vertex(new V(x, y, 0), V.UnitZ, dye, 0);
                var v = new[] { At(0, 0, 0x373c3a), At(.45f, climb, 0x373c3a),
                    At(.45f, climb+right, 0x7b817f), At(0, left, 0x7b817f) };
                return Kind(DistrictPanels.Fit(new Chunk(0, v, new[] { 0, 1, 2, 0, 2, 3 }))[0]);
            }
            Require(Finish(.33f, .33f, 0) == DistrictPanels.Pane &&
                    Finish(.012f, .012f, 0) >= DistrictPanels.Stone &&
                    Finish(.012f, .012f, .5f) >= DistrictPanels.Stone &&
                    Finish(.012f, .33f, 0) >= DistrictPanels.Stone &&
                    Finish(.33f, .012f, .33f) >= DistrictPanels.Stone,
                    "the blue edge of a watercourse received window glass");
            byte[] glazed = DistrictPanels.Fit(houses.Model("casement").Geometry);
            byte[] closed = DistrictPanels.Fit(houses.Model("shutter").Geometry);
            Require(Array.Exists(glazed, tag => Kind(tag) == DistrictPanels.Pane) &&
                    !Array.Exists(closed, tag => Kind(tag) == DistrictPanels.Pane),
                    "painted shutters confused with glazing");
            Require(DistrictPanels.Fit(new Chunk(0, post.Vertices, new[] { 0, 1, 2 })).Length == 0,
                    "a split panel invented a fourth corner");
            var shared = new Chunk(0, wall.Vertices, new[] { 0, 1, 2, 0, 2, 3, 3, 1, 2 });
            Require(!Array.Exists(DistrictPanels.Fit(shared), detail => detail != 0),
                    "a welded corner carried the neighbouring finish across a diagonal");
        }

        static void ReflectedShore()
        {
            // For a grazing ray, the two filtered samples are capped at 20
            // and 94 metres. Flood only the lower bank. The fixed hillside
            // and a non-terrain object standing in the channel stay put.
            Point sea = new Point(-41, 201), ray = new Point(.6f, .8f);
            Point near = sea + ray * 20, far = sea + ray * 94;
            static Chunk Patch(Point p, float rise, int dye, int material = 7)
            {
                Vertex At(float x, float z) => new Vertex(new V(p.X+x, Harbor.Sea+rise, p.Z+z), V.UnitY, dye, material);
                var corners = new[] { At(-4,-4), At(-4,4), At(4,4), At(4,-4) };
                return new Chunk(0, corners, new[] { 0,1,2,0,2,3 });
            }
            static uint Sample(DistrictCoast map, Point p)
            {
                int x = (int)(DistrictCoast.Size * (p.X * map.Scale.X + map.Offset.X));
                int z = (int)(DistrictCoast.Size * (p.Z * map.Scale.Z + map.Offset.Z));
                int at = (z * DistrictCoast.Size + x) * 4;
                var c = map.Rgba;
                return ((uint)c[at] << 24) | ((uint)c[at+1] << 16) | ((uint)c[at+2] << 8) | c[at+3];
            }
            var bluff = Patch(far, 12, 0x647a4a);
            var dry = Patch(near, 2.5f, 0xa89371);
            var flooded = Patch(near, -.5f, 0xa89371);
            var mechanism = Patch(near, 4.5f, 0xffccaa, 2);
            var land = DistrictCoast.Fit(new[] { dry, bluff, mechanism });
            var tide = DistrictCoast.Fit(new[] { mechanism, bluff, flooded });
            Require(land.Rgba.Length == 1 << 20 && tide.Rgba.Length == land.Rgba.Length &&
                    Sample(land, near) == 0xa893710a && Sample(tide, near) == 0 &&
                    Sample(land, far) == 0x647a4a30 && Sample(tide, far) == Sample(land, far) &&
                    Sample(land, sea) == 0 && Sample(tide, sea) == 0,
                    "a submerged bank, distant slope or moving part appeared at the wrong reflection sample");
        }

        static void GroundCover()
        {
            const int size = DistrictShade.Size;
            Point low = new Point(-160, 211), high = new Point(80, 433);
            static byte At(DistrictShade field, Point p)
            {
                int x = (int)((p.X * field.Scale.X + field.Offset.X) * size);
                int z = (int)((p.Z * field.Scale.Z + field.Offset.Z) * size);
                return field.Cover[z * size + x];
            }
            var tree = new Stem(new Point(-40, 322), 10, 13);
            var wall = new Block(new Point(-67, 310), new Point(3, 1), 17);
            var field = new DistrictShade(low, high);
            field.Shelter(tree);
            int rooted = At(field, tree.At), canopy = At(field, tree.At + new Point(2, 0));
            Require(rooted > 170 && canopy > 8 && canopy < rooted && At(field, wall.Center) == 0,
                    "a distant tree cast no local shade or obscured another site");
            field.Shelter(wall);
            Require(At(field, tree.At) == rooted && At(field, wall.Center) == 188 &&
                    At(field, wall.Center + new Point(3.6f, 0)) < 188 &&
                    At(field, wall.Center + new Point(6, 0)) == 0, "shade escaped the foundation");
            var other = new DistrictShade(low, high);
            other.Shelter(wall);
            other.Shelter(tree);
            other.Shelter(tree);
            Require(field.Cover.AsSpan().SequenceEqual(other.Cover), "overlap or upload order changed ground cover");
            var twig = new[] {
                new Vertex(new V(-10, 0, 320), V.UnitY, 0x456933, 4),
                new Vertex(new V(-9, 0, 320), V.UnitY, 0x456933, 4),
                new Vertex(new V(-9, 1, 320), V.UnitY, 0x53932d, 4),
                new Vertex(new V(-10, 1, 320), V.UnitY, 0x53932d, 4)
            };
            Chunk Plant(bool high) => new Chunk(0, twig, new[] { 0, 1, 2, 0, 2, 3 },
                castsShadow: high, leafCorners: new byte[] { 1, 2, 3, 4 });
            var contact = new Point(-9.5f, 320);
            field.Undergrowth(Plant(true));
            Require(At(field, contact) == 0, "high branches stamped the ground");
            field.Undergrowth(Plant(false));
            Require(At(field, contact) > 90 && At(field, tree.At) == rooted && At(field, wall.Center) == 188,
                    "moving the same branch to the ground lost its own contact or moved unrelated cover");
            // Keep both root points fixed, but widen the upper spray.
            var fringe = contact + new Point(1.47f, 0);
            Require(At(field, fringe) == 0, "a narrow spray covered its neighbour");
            twig[2] = new Vertex(new V(-8.32f, 1, 320), V.UnitY, 0x53932d, 4);
            twig[3] = new Vertex(new V(-10.68f, 1, 320), V.UnitY, 0x53932d, 4);
            field.Undergrowth(Plant(false));
            Require(At(field, fringe) > 0 && At(field, contact + new Point(2.2f, 0)) == 0 &&
                    At(field, tree.At) == rooted && At(field, wall.Center) == 188,
                    "a spreading spray failed to shade its fringe or moved another footing");
            var rock = new Point(-53, 299);
            static Chunk Riser(Point p, float level, float rise, bool casts = false)
            {
                var side = new[] {
                    new Vertex(new V(p.X - .6f, level, p.Z), V.UnitZ, 0x998672, 0),
                    new Vertex(new V(p.X + .6f, level, p.Z), V.UnitZ, 0x998672, 0),
                    new Vertex(new V(p.X, level + rise, p.Z), V.UnitZ, 0xb5a496, 0)
                };
                return new Chunk(0, side, new[] { 0, 1, 2 }, castsShadow: casts);
            }
            int rootCover = At(field, contact);
            field.Ledges(Riser(rock, Harbor.Sea - 1, .84f));
            field.Ledges(Riser(rock, 17, .14f));
            field.Ledges(Riser(rock, 17, .84f, true));
            Require(At(field, rock) == 0, "a submerged ledge, path chip or shadow caster obscured open ground");
            field.Ledges(Riser(rock, 17, .84f));
            Require(At(field, rock) > 100 && At(field, rock + new Point(0, 2)) == 0 &&
                    At(field, contact) == rootCover && At(field, tree.At) == rooted && At(field, wall.Center) == 188,
                    "a scarp lost its contact or darkened another footing");
            Require(field.Cover.Length == 1024 * 1024 && field.Cover[0] == 0 &&
                    field.Cover[field.Cover.Length - 1] == 0, "ground shelter escaped its one-MiB border");
        }

        static void Drift()
        {
            var wind = new Point(5, -2);
            var deck = new CloudDrift();
            Point first = deck.Advance(4000, wind);
            Point turn = new Point(0, 6);
            Require(first.Equals(deck.Advance(4000, turn)), "wind teleported the cloud deck while paused");
            Point second = deck.Advance(4001, turn);
            Require(first.X == second.X && MathF.Abs(second.Z - first.Z - 6 * 0.71f * CloudDrift.TilesPerMetre) < 1e-6f,
                    "crosswind applied to the whole voyage");
            Require(deck.Advance(0, default).Equals(default), "rewind retained cloud travel");
            var steady = deck.Advance(30, wind);
            foreach (int hz in new[] { 30, 60, 120 })
            {
                deck = default;
                Point at = default;
                for (int i = 1; i <= 30 * hz; ++i) at = deck.Advance((double)i / hz, wind);
                Require(at.Distance(steady) < 0.000001f, "frame rate changed steady cloud travel");
            }
            Reject(() => deck.Advance(double.NaN, wind), "invalid sky time");
            Reject(() => deck.Advance(1, new Point(float.PositiveInfinity, 0)), "invalid wind");
        }
    }
}
