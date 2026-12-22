# Scanned rocks, wood, plants and props

Turns a pinned set of free models into one small file the browser can draw
instanced. Runs in the workshop only. Nothing here ships in the player except
the finished pack and its index.

```sh
dotnet run --project tools/scans -c Release -- bake OUT      # fetch, check, reduce, write
dotnet run --project tools/scans -c Release -- preview OUT/scans.pack OUT
dotnet run --project tools/scans -c Release -- try OUT PART  # one part, its painting and its levels
dotnet run --project tools/scans -c Release -- list          # write shipped.tsv from the committed pack
dotnet run --project tools/scans -c Release -- check         # compare the two, write nothing
```

```sh
dotnet run --project tools/checks -c Release -- scans        # every part lies somewhere on four islands
```

`bake` reads the 1k glTF downloads listed in [pins.tsv](pins.tsv) from
`.local/scans` (or `SCANS_CACHE`), fetching what is missing. A file whose size
or SHA-256 differs stops the run. FFmpeg decodes the pictures. The downloads
never enter Git or a build. Two bakes of one checkout give the same bytes.

`OUT/scans.pack` is the pack and belongs in `tools/ingredients/Scans`, where the
`scans` ingredient family takes it up. `OUT/ScansTable.cs` is its index and
belongs in `Assets/Labyrinth/Contracts`. Always replace both together. Change a
recipe in [Catalogue.cs](Catalogue.cs), never the table. Parts on its `Idle` list
are drawn by nobody yet. They keep their recipes and stay out of the pack.

[shipped.tsv](shipped.tsv) says for every part in the pack where it comes from,
under which licence, and the SHA-256 of its sources and of its own bytes. It is
read from the pack. A part without a recipe, pin or credit, or a byte that
belongs to nobody, stops it. Run `list` after a bake and commit it with the pack.

## From a scan to a part

1. The chosen pieces are placed in metres on their footing. Loose things roll
   to where their middle lies lowest.
2. Solids are welded and simplified by quadric error. Vessels made of staves
   and props in many pieces first get one closed skin. The skin is cut into
   charts, and colour, normal, roughness and open sky are cast onto it from
   the full scan.
3. Leaves keep their published cards, thinned along the blade. Variants of a
   plant share a painting.
4. Trees keep a simplified trunk. Limbs become thin tubes along their centre
   lines. Leaves are gathered into clusters, and each cluster shows a
   photograph of a typical one on small crossing cards.
5. Paintings are seated on shared pages of 1024 texels, each part on one page,
   and coded with the coder of the ground materials. A leaf keeps the area it
   covers in every mip.

Things with hoops are painted from outside in (`Rim`), or the dark stave under a
hoop would show through it in patches.

Colours are graded in the recipe so stone from different deserts and forests
sits together on one temperate coast. Shape is never changed, only scaled.

`bake` prints a line for each part. `turned` is the share of a level with no
surface of the scan facing its way nearby. `behind` is the share in pieces that
see more sky from their backs than from their fronts. `published` is the share
of the download's faces that turn away from its own normals. `normals` says how
well normals and faces agree on each level.

A part that shows its inside stops the bake. For a download, `published` decides,
since an open sheet such as a cliff can see more sky from its back. For a part
made here, `behind` decides. The ingredient tool inspects the finished pack again
and refuses a closed piece whose volume is negative.

The committed pack holds 41 parts on 6 pages: 3,089,511 bytes, of which 741,260
are shapes. Unpacked it takes about 17 MB of textures. `Catalogue.Idle` names the
34 parts that nothing draws. They stay in the recipes, not in the pack. Drop a
name from that list and bake again to ship it.

The far levels are approximations. Each level's error in the pack is the
greatest distance the simplifier accepted, not a measured Hausdorff distance.

## Reading the pack

| Piece | Where |
| --- | --- |
| Index without an engine | `Contracts/Scans.cs`: `Scans.All`, `Find(name)`, `Of(kind)`, `Pick(kind, draw)`. Box, `Radius`, `Height`, `Levels`, `Triangles(level)` and `Cutout`, in metres |
| Reader | `Art/Scans/ScanPack.cs` over `library.Load("scans").Scans`: `Part(i)` gives page and levels, `Pages` the coded paintings |
| Loader | `Rendering/Engine/ScanMeshes.cs`: take the shared `ScanMeshes.For(library)`. The player and `DistrictView` step it, taking turns with the ground materials. From `Ready` on, draw `At(part, level)` with `Graphics.RenderMeshInstanced` and the block that `Describe(part, block)` fills. The pages are bound for every shader |
| Shader | `Rendering/Resources/LabyrinthScan.hlsl` |
| Drawn by | `CoverView` on the land, `PropView` from `Rendering/Props.cs` at the quay, the traders and the doors. `props --seed 7` of `tools/checks` verifies the latter |

The order of the index changes with the catalogue, so look parts up by name or
kind. A part has one to three levels. The origin lies on the ground under the
middle. Everything below zero belongs in the ground.

A corner takes 20 bytes: position as 16-bit shares of the box, octahedral
normal and tangent in signed bytes, then wind response, open sky, sway phase
and light let through, then the place on the page. `cross(b - a, c - a)` points
out. The second tangent is `cross(normal, tangent)`. Only a mirrored instance
needs its sign turned.

The two texture arrays are laid out and loaded like the leaf pages: sRGB albedo
with coverage in alpha, then normal X and Y, roughness and open sky. Row 0 lies
at the bottom. Cut leaves at 0.5. Use the
corner's open sky far away or the map's close by, never both.

A level is good while its error in metres times the pixels per metre stays
below about 1.5. Close to a rock (100 to 300 texels per metre) lay a tiling
ground material over it and fade that out by 8 m.

## Methods

- Garland and Heckbert, "Surface Simplification Using Quadric Error Metrics", 1997.
- Cohen-Steiner, Alliez and Desbrun, "Variational Shape Approximation", 2004, for growing charts.
- Toksvig, "Mipmapping Normal Maps", 2005, for roughness.
- Castaño, "Computing Alpha Mipmaps", 2010, for coverage.
- Cigolle and others, "A Survey of Efficient Representations for Independent Unit Vectors", 2014.
- Khronos Data Format Specification 1.3, section 20, for BC7.
- Forsyth, "Linear-Speed Vertex Cache Optimisation", 2006, for the order of the triangles.
- Pavlov, LZMA SDK (public domain), for the arithmetic of the range coder that keeps the shapes.

## Credits

Every download is a Poly Haven model under [CC0 1.0](https://polyhaven.com/license).
URLs, sizes and digests are in `pins.tsv`.

| Model | Authors | Parts |
| --- | --- | --- |
| [Anthurium Botany 01](https://polyhaven.com/a/anthurium_botany_01) | Rob Tuytel, Rico Cilliers | anthurium-a, anthurium-b |
| [Bark Debris 01](https://polyhaven.com/a/bark_debris_01) | Greg Zaal, Jenelle van Heerden | bark-a, bark-b |
| [Brass Pot 02](https://polyhaven.com/a/brass_pot_02) | Rico Cilliers | pot-c |
| [Calathea Orbifolia 01](https://polyhaven.com/a/calathea_orbifolia_01) | Rob Tuytel, Rico Cilliers | calathea-a |
| [Celandine 01](https://polyhaven.com/a/celandine_01) | Rob Tuytel, Rico Cilliers | celandine-a, celandine-b |
| [Ceramic Pot](https://polyhaven.com/a/ceramic_pot) | Aron Łyczek | pot-b |
| [Coast Land Rocks 02](https://polyhaven.com/a/coast_land_rocks_02) | Rob Tuytel, Rico Cilliers | coast-rocks-b |
| [Coast Land Rocks 03](https://polyhaven.com/a/coast_land_rocks_03) | Rob Tuytel, Rico Cilliers | coast-rocks-c |
| [Coast Rocks 05](https://polyhaven.com/a/coast_rocks_05) | Rob Tuytel | coast-rocks-a |
| [Dandelion 01](https://polyhaven.com/a/dandelion_01) | Rob Tuytel, Rico Cilliers | dandelion-a |
| [Dead Tree Trunk](https://polyhaven.com/a/dead_tree_trunk) | Rob Tuytel | log-b |
| [Dead Tree Trunk 02](https://polyhaven.com/a/dead_tree_trunk_02) | Jenelle van Heerden, Rico Cilliers | log-a |
| [Dry Branches Medium 01](https://polyhaven.com/a/dry_branches_medium_01) | Rico Cilliers | driftwood-a, driftwood-b, driftwood-c |
| [Fern 02](https://polyhaven.com/a/fern_02) | Rob Tuytel, Rico Cilliers | fern-a, fern-b, fern-c |
| [Fir Sapling Medium](https://polyhaven.com/a/fir_sapling_medium) | Rob Tuytel, Rico Cilliers | fir-a, fir-b |
| [Grass Bermuda 01](https://polyhaven.com/a/grass_bermuda_01) | Rico Cilliers | kelp-a, kelp-b |
| [Grass Medium 01](https://polyhaven.com/a/grass_medium_01) | Rob Tuytel, Rico Cilliers | grass-c, grass-d |
| [Grass Medium 02](https://polyhaven.com/a/grass_medium_02) | Rico Cilliers | grass-a, grass-b |
| [Hamburger Buns](https://polyhaven.com/a/hamburger_buns) | Alexander Shulha | bread-a |
| [Island Tree 01](https://polyhaven.com/a/island_tree_01) | Rob Tuytel, Rico Cilliers | tree-b |
| [Island Tree 02](https://polyhaven.com/a/island_tree_02) | Rob Tuytel, Rico Cilliers | tree-c |
| [Lambis Shell](https://polyhaven.com/a/lambis_shell) | Kuutti Siitonen | conch-a |
| [Moss 01](https://polyhaven.com/a/moss_01) | Rob Tuytel | wrack-a, wrack-b |
| [Namaqualand Boulder 05](https://polyhaven.com/a/namaqualand_boulder_05) | Jenelle van Heerden, Dario Barresi | boulder-e |
| [Namaqualand Cliff 02](https://polyhaven.com/a/namaqualand_cliff_02) | Dario Barresi, Rico Cilliers | cliff-c |
| [Nettle Plant](https://polyhaven.com/a/nettle_plant) | Rob Tuytel, Rico Cilliers | nettle-a, nettle-b |
| [Planter Pot Clay](https://polyhaven.com/a/planter_pot_clay) | Amal Kumar | pot-a |
| [Rock Face 01](https://polyhaven.com/a/rock_face_01) | Dario Barresi | cliff-a |
| [Rock Face 02](https://polyhaven.com/a/rock_face_02) | Dario Barresi, Rico Cilliers | cliff-b |
| [Rock Moss Set 01](https://polyhaven.com/a/rock_moss_set_01) | Kless Gyzen | boulder-a, boulder-b |
| [Rock Moss Set 02](https://polyhaven.com/a/rock_moss_set_02) | Kless Gyzen | boulder-c, boulder-d |
| [Root Cluster 01](https://polyhaven.com/a/root_cluster_01) | Jenelle van Heerden, Rico Cilliers | roots-a |
| [Sand Rocks Small 01](https://polyhaven.com/a/sand_rocks_small_01) | Rob Tuytel, Rico Cilliers | shingle-a |
| [Searsia Lucida](https://polyhaven.com/a/searsia_lucida) | James Ray Cock, Jenelle van Heerden | shrub-a, shrub-b |
| [Treasure Chest](https://polyhaven.com/a/treasure_chest) | Rico Cilliers | chest-a |
| [Tree Small 02](https://polyhaven.com/a/tree_small_02) | Rico Cilliers | tree-a |
| [Tree Stump 01](https://polyhaven.com/a/tree_stump_01) | Rob Tuytel | stump-a |
| [Tree Stump 02](https://polyhaven.com/a/tree_stump_02) | Rob Tuytel | stump-b |
| [Weed Plant 02](https://polyhaven.com/a/weed_plant_02) | Rob Tuytel, Rico Cilliers | dock-a, dock-b |
| [Wicker Basket 01](https://polyhaven.com/a/wicker_basket_01) | Kuutti Siitonen | basket-a |
| [Wicker Basket 02](https://polyhaven.com/a/wicker_basket_02) | Kuutti Siitonen | basket-b |
| [Wine Barrel 01](https://polyhaven.com/a/wine_barrel_01) | James Ray Cock | barrel-a |
| [Wooden Barrels 01](https://polyhaven.com/a/wooden_barrels_01) | James Ray Cock | barrel-b |
| [Wooden Bucket 01](https://polyhaven.com/a/wooden_bucket_01) | James Ray Cock | bucket-a |
| [Wooden Bucket 02](https://polyhaven.com/a/wooden_bucket_02) | James Ray Cock | bucket-b |
| [Wooden Crate 01](https://polyhaven.com/a/wooden_crate_01) | James Ray Cock | crate-b |
| [Wooden Crate 02](https://polyhaven.com/a/wooden_crate_02) | James Ray Cock, Jurita Burger | crate-a |
| [Wooden Lantern 01](https://polyhaven.com/a/wooden_lantern_01) | James Ray Cock | lantern-a |

No free scan covers cockles-a, grapnel-a, mushrooms-a, mushrooms-b, net-a, oar-a, rope-a, stone-a, stone-b, stone-c. [Made.cs](Made.cs) builds those from curves.
The seaweeds are reworked from the published grass and moss.
