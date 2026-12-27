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
            Require(ReferenceEquals(tiles.Wetness, library.Load("pigments").Tile("wetness")), "district replaced a mounted tile");
            var dyes = new PigmentRows(tiles);
            byte[] palette = tiles.Wetness.Rgba;
            string digest = IngredientLibrary.Digest(palette);
            Swatches(dyes, palette);
            var ship = library.Load("flagship").Model("schooner").Geometry;
            var frond = library.Load("bower").Model("frond-0").Geometry;
            Upload(dyes, ship, frond);
            Cords(dyes, ship);
            Currents(dyes);
            Hoists(library, dyes);
            Lamp(dyes, ship, false);
            Lamp(dyes, library.Load("flagship").Model("quarters").Geometry, true);
            Grain();
            BoardCuts(library.Load("surfaces").Surfaces[Finishes.Planks]);
            Panels(dyes, library.Load("houses"));
            DistrictChecks.Daymark(dyes);
            DistrictChecks.Houses(library);
            GroundCover();
            Swatches(dyes, palette);
            Require(IngredientLibrary.Digest(palette) == digest, "upload changed the mounted pigments");
            Drift();
            Spells();
            Mornings();
            Console.WriteLine($"Weathering checked {DistrictTiles.Rows} dyes, " +
                $"{ship.Vertices.Length} ship vertices, all leaf weights and a turning wind.");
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
                        corner.Material == Finishes.Family((int)v.Material) && corner.LeafFlex == 0 && corner.Wheel == 0 &&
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

        // The shader widens a cord that is thinner than a dot along the way its
        // corners face. Sides that share a corner have to agree on it, or the
        // cord opens along its seams. It bends a little from length to length.
        static void Cords(PigmentRows dyes, Chunk ship)
        {
            var corners = new ChunkCorners(ship, dyes, default, null);
            var seen = new System.Collections.Generic.Dictionary<V, V>();
            int sides = 0;
            for (int i = 0; i < corners.Length; i++)
            {
                if (ship.Vertices[i].Material != Finishes.RopeClad) continue;
                var corner = corners[i];
                Require(corner.Material == 3 && corner.Detail == Finishes.Lay && corner.Wheel == 0 && corner.LeafFlex == 0,
                    "the shader does not know a cord");
                Require(Math.Abs(corner.Normal.Length() - 1) < 1e-3f, "a cord's corner faces nowhere");
                if (seen.TryGetValue(corner.Position, out var other))
                    Require(V.Dot(corner.Normal, other) > .97f, "a widened cord would open along a seam");
                else seen[corner.Position] = corner.Normal;
                sides++;
            }
            Require(sides > 1000 && seen.Count < sides * .7f, $"{sides} corners of cords in {seen.Count} places");
        }

        static void Lamp(PigmentRows dyes, Chunk ship, bool rooms)
        {
            // A brass lantern at the forward post, a door light, a chart
            // lamp and one by each working aisle below. DistrictMeshes
            // puts one light in each contiguous run of glass.
            var lamps = new System.Collections.Generic.List<(Lantern Globe, float Dark, float Bright)>();
            bool glass = false;
            foreach (ref readonly var v in ship.Vertices.AsSpan())
            {
                if (v.Material != 5) { glass = false; continue; }
                var corner = new DistrictCorner(v, dyes, 0, false);
                if (!glass) lamps.Add((default, 1, 0));
                glass = true;
                var (globe, dark, bright) = lamps[^1];
                Require(corner.Detail == DistrictPanels.Lamp && globe.Accepts(corner.Position),
                    "a lamp band lost the dusk response or split the fitted light");
                globe.Extend(corner.Position);
                lamps[^1] = (globe, MathF.Min(dark, v.G), MathF.Max(bright, v.G));
            }
            V post = new V(-1.62f, Harbor.Deck + 1.02f, 9.42f);
            V jamb = new V(-1.665f, Harbor.Deck + 1.645f, ShipLayout.CabinFore + .268f);
            Require(lamps.Count == (rooms ? 4 : 2), $"expected {(rooms ? 4 : 2)} ship lights and found {lamps.Count}");
            int below = 0;
            foreach (var (globe, dark, bright) in lamps)
            {
                bool forward = V.Distance(globe.Center, post) < 1;
                bool lower = globe.Center.Y < Harbor.Deck;
                if (lower) ++below;
                float size = rooms ? lower ? .58f : .77f : forward ? .88f : .72f;
                V half = new V(.181f, .17f, .181f) * size;
                Require(bright - dark > .42f && MathF.Abs(globe.Radius - half.Length()) < .0001f &&
                        (rooms || V.Distance(globe.Center, (forward ? post : jamb) + V.UnitY * (.253f * size)) < .0001f),
                        "soot or rolled lips changed the lamp location or reach");
            }
            Require(below == (rooms ? 3 : 0), "lamp fitted to the wrong deck");
            for (int i = 1; i < lamps.Count; ++i)
            for (int j = 0; j < i; ++j)
                Require(V.Distance(lamps[i].Globe.Center, lamps[j].Globe.Center) > 3, "two lamps burn in one place");
            if (rooms) return;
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
        // The photographed joints have steep transverse slopes for nearly
        // their full length. A knot can be steep too, over a few rows only.
        // Check the regions used by Dress against the actual mounted scan.
        static void BoardCuts(IngredientSurface planks)
        {
            Require(planks.Name == "planks" && planks.Metres == 2, "board scan or scale changed");
            var relief = new SurfaceMips(false);
            int checkedSizes = 0;
            foreach (bool ready in relief.Run(planks, true, 1024))
            {
                if (!ready || relief.Level > 2) continue;
                int side = 1024 >> relief.Level;
                Require(relief.Length == 4 * side * side, $"missing relief at {side}");
                ++checkedSizes;
                int Steepest(float start, float width)
                {
                    int most = 0;
                    for (int x = (int)(start * side); x <= (int)((start + width) * side); ++x)
                    {
                        int steep = 0;
                        for (int y = 0; y < side; ++y)
                            if (Math.Abs(relief.Bytes[4 * (x + y * side)] - 128) > 40) ++steep;
                        most = Math.Max(steep, most);
                    }
                    return most;
                }
                for (int i = 0; i < 7; ++i)
                {
                    float origin = i / 7f;
                    Require(Steepest(origin + .040f, .096f) < side / 4, $"joint inside board {i} at {side}");
                    Require(Steepest(origin + .005f, .025f) > side / 2, $"missing reference joint {i} at {side}");
                }
            }
            Require(checkedSizes == 3, "board cuts need the first three texture sizes");
        }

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

        // One sky for the whole crew, whenever each of them looked up first.
        static void Drift()
        {
            const double hour = 3600;
            Point early = default;
            for (double t = 0; t <= hour; t += .25) early = CloudDrift.At(7, t);
            Require(early.Equals(CloudDrift.At(7, hour)), "somebody who joined late sees other clouds");
            Point past = CloudDrift.At(7, hour + 1);
            float metres = FrameFacts.Travel(early, past).Length / 10 / CloudDrift.TilesPerMetre;
            Require(metres > 1.5f && metres < 4, $"the deck went {metres:F1} m in a second");
            Require(FrameFacts.Travel(CloudDrift.At(7, 0), CloudDrift.At(8, 0)).Length > .1f, "two islands share one sky");
            for (double t = 0; t < 40 * hour; t += 977)
            {
                Point at = CloudDrift.At(7, t);
                Require(at.X >= 0 && at.X <= 1 && at.Z >= 0 && at.Z <= 1, "clouds left their pattern");
            }
            Reject(() => CloudDrift.At(7, double.NaN), "invalid sky time");
            Reject(() => CloudDrift.At(7, -1), "invalid sky time");
        }

        // A voyage opens under a fair sky, in clear air. Haze and gold belong
        // to the evening, and neither comes or goes with a jump.
        static void Mornings()
        {
            var climate = new Climate(100, .5f, 12, .7f, 20);
            foreach (var theme in new[] { Theme.Plague, Theme.Haunted, Theme.Ashen })
                for (ulong seed = 0; seed < 8; seed++)
                {
                    var facts = new FrameFacts();
                    facts.Settle(Themes.Card(theme));
                    float last = -1, before = 0, morning = 0, evening = 0;
                    for (int t = 0; t < 2 * (Rules.Day / Rules.Hz); t++)
                    {
                        float low = FrameFacts.Front(seed, t, 0);
                        facts.Pass(0, low);
                        float cover = facts.Cover(climate, 0, low);
                        facts.Light(new Daylight(t * Rules.Hz, new Point(0, 1), climate, 0), climate.Humidity, cover);
                        float haze = facts.Values[FrameFacts.Haze].X, gold = facts.Values[FrameFacts.Glow].W;
                        bool ash = facts.Values[FrameFacts.Land].Y > 0;
                        if (t < 120) Require(cover < (ash ? .35f : .25f), $"{theme} {seed}: the voyage opens under {cover:P0} cloud");
                        Require(!ash || cover > .2f, $"{theme} {seed}: a clean sky over the ash at {t} s");
                        if (t == 0) morning = haze;
                        if (t == 625) evening = haze;
                        if (t < 300) Require(gold <= .25f, $"{theme} {seed}: the morning is as golden as an evening");
                        Require(last < 0 || MathF.Abs(haze - last) < .0008f && MathF.Abs(gold - before) < .12f, $"{theme} {seed}: the air jumped at {t} s");
                        last = haze;
                        before = gold;
                    }
                    Require(morning < .0004f && evening > 1.3f * morning, $"{theme} {seed}: haze {morning:F5} in the first light and {evening:F5} at dusk");
                }
        }

        // What falls comes and goes, and what lies stays. Switched off, it
        // never stops. Everybody's sky agrees, whenever they came.
        static void Spells()
        {
            foreach (var theme in new[] { Theme.Frozen, Theme.Ashen })
                for (ulong seed = 0; seed < 6; seed++)
                {
                    var card = Themes.Card(theme);
                    var always = new FrameFacts { Spells = false };
                    var facts = new FrameFacts();
                    always.Settle(card);
                    facts.Settle(card);
                    int falls = 0, stops = 0, turns = 0, end = 10 * (Rules.Day / Rules.Hz);
                    float last = -1;
                    for (int t = 0; t < end; t++)
                    {
                        float low = Fronts.Low(seed, (ulong)t * Rules.Hz, out _, out _), rain = Rules.Clamp(low - .5f, 0, 1);
                        always.Pass(rain, low);
                        facts.Pass(rain, low);
                        var land = facts.Values[FrameFacts.Land];
                        Require(always.Values[FrameFacts.Land].Z == 1, "it let up with spells switched off");
                        Require(land.X == card.Snow && land.Y == card.Ash && land.W == (card.Cold ? 1 : 0), "a bright spell cleared the ground");
                        Require(land.Z >= 0 && land.Z <= 1 && (rain < .25f || land.Z == 1), "it rained out of a bright spell");
                        Require(last < 0 || MathF.Abs(land.Z - last) < .25f, "the weather jumped");
                        if (last >= 0 && last < .5f != land.Z < .5f) turns++;
                        last = land.Z;
                        if (land.Z > .9f) falls++;
                        if (land.Z < .1f) stops++;
                    }
                    Require(falls > .2f * end && stops > .2f * end, $"{theme} {seed}: it fell for {falls} of {end} s and let up for {stops}");
                    Require(turns is >= 20 and <= 120, $"{theme} {seed}: it turned {turns} times in ten days");
                }
        }
    }
}
