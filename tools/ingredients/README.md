# Labyrinth workshop

Bake the shared art once for a build. The .NET 10 workshop links the game's
geometry, tailoring, pose and contact synthesis code. It needs no Editor,
network, model service or island data. Run from the repository root.

```sh
out="$(mktemp -d)"
dotnet run --project tools/ingredients -c Release -- test
dotnet run --project tools/ingredients -c Release -- stage "$out/StreamingAssets" --cache "$out/cache" > "$out/receipt.json"
digest="$(python3 -c 'import json,sys; print(json.load(open(sys.argv[1]))["sha256"])' "$out/receipt.json")"
dotnet run --project tools/ingredients -c Release -- verify "$out/StreamingAssets" "$digest"
dotnet run --project tools/ingredients -c Release -- batch "$out/studies" 0,1,18446744073709551615 --variants 4 --grain 12 --cache "$out/cache"
```

`stage` uses the shipping recipe. It accepts an absolute StreamingAssets
directory containing other products. The `Ingredients` child must be absent.
The tool verifies a private sibling before renaming it into place. Failures
leave the previous build and every previously published cache entry intact.
`verify` accepts only the current shipping recipes. It checks every indexed
object and rejects missing, extra, oversized, linked or damaged files. For
installation and rollback, authenticate the expected digest through the
release before opening any files. The local command above checks a new bake.

`bake` accepts the same paths as `stage` plus optional `--seed`, `--variants`
and `--grain`. A study seed selects reusable art variations independently of
the island ID. Variant counts range from 1 to 8 and grain cycles from 4 to 32.
Crew identities, joinery, the paint palette and ship dimensions stay fixed.
`batch` accepts a new absolute output directory and one to eight distinct
unsigned 64-bit seeds in decimal order of interest. Each seed gets a receipt,
a standalone gallery and a package. The orthographic CPU thumbnails fit each
part separately. Crew use a standing pose with neutral facial attachments.
Audio controls stay silent until selected. This study cannot measure the
player's frame time, scene lighting, animated fit or live spatial mix.

## Receipts and provenance

The checked-in C# and shader sources are original work for
[Labyrinth](https://github.com/crvouga-organization/labyrinth).
The surface recipe also uses seven CC0 material inputs from ambientCG.
[Surface credits and reproduction](Swatches/README.md) record the author,
licence, exact inputs, conversion and shading methods. The tool embeds the
reduced swatches. The game distributes only the fitted tiles and other
compiled parts.

Successful commands emit a single JSON object. Stage and verify receipts
record the exact source hashes, per-family inputs and dependency lists,
host, tool version, byte counts, measured model bounds, triangles, texels,
audio peaks and RMS levels, budgets, working set, timings and a reproduction
command. The logical `Game/` sources are under `Assets/Labyrinth/`. The shader
comes from `Rendering/Resources/`. The logical `Recipes/` sources are under
this tool directory and its `Recipes/` child.

The private cache defaults to `.local/ingredients`. A platform directory
contains one immutable directory per recipe SHA-256. Each holds one
`<sha256>.ingredient`. Keys include normalized settings, the binary format,
runtime version, tool version, project definition and the actual embedded
generator and contract sources. A hit must pass filename, byte hash, family,
recipe, format, geometry and content checks. Concurrent writers must produce
identical bytes. A damaged cache fails closed. Use a clean cache for a new
independent bake and retain the damaged entry for diagnosis.

Publish a single verified package for every target of a release. Floating
point trigonometry and synthesis can differ across hosts. Preserve the
original package for rollback. Its SHA-256 covers the complete binary
`Ingredients/ingredients.index`, which binds every sorted family name to its
recipe SHA-256, payload SHA-256 and byte count. Build timings, hit counts,
galleries and source files stay outside StreamingAssets.

## Parts and frames

Mount with `Labyrinth.Art.IngredientLibrary.Open(read, digest)`. The read
callback receives paths relative to StreamingAssets. Bound the file read to
`IndexLimit` or `FamilyLimit` before allocating. Load the required families on
one loading thread and reuse the decoded data for the scene. Treat exposed
arrays as read-only. Use `Fleet(harbor)` for both vessels or `Load(family)`
followed by `Model(name)`, `Tile(name)` or `Sound(name)` for a single part.

| Family | Parts and placement |
| --- | --- |
| ashlar | `block-N` has a flat 0.295 m course, a centred bed and chipped arrises. Fit between surveyed joints. |
| bower | `near-N` and `far-N` share the same three primary shoots, basal pivot and top. The nearer tier adds three spreading shoots. Fit height and spread separately inside the stem's clearance. |
| flagship | `schooner` group 0 moves to the surveyed berth. `launch` group 1 stays in boat space. Both retain the authority's absolute deck height. |
| foliage | Thirteen coded 1024² pages of leaves, fronds, tufts and flowers. `Contracts/Leaves.cs` lists the cells and their size in life. See [Materials](Materials/README.md). |
| glazes | `stone`, `timber`, `linen`, `grass`, `soil`, `bark` and `moss` pair tangent normals and roughness with a `-dye` tile for colour and sky visibility. `ripples` carries a wind-aligned slope spectrum. `plaster` packs normal XY, shaded luminance and roughness in one layer. All tiles are 256² linear RGBA. |
| houses | `casement`, `shutter` and `loft` pivot at window centres. `awning`, `fishmonger` and `inn` hang from wall brackets. Local +Z faces out. `russets`, `pears` and `greens` rest on the base of a 626 × 479 mm crate in an occupied market. |
| leafage | `frond-N` roots at the petiole. Increasing moisture lengthens the stem and leaf pairs. `cutouts` packs original twig, seed grass, flower and fern silhouette coverage into the four linear channels of a 512 × 512 tile. |
| pigments | `wetness` has 32 dry-to-wet samples per sRGB row. Rows follow tar, iron, pine, jade, gold, brass, copper, red, linen, hemp, teak, oak, pitch, umber and glow. |
| scans | One pack of scanned rocks, wood, plants and props with their paintings. `Contracts/Scans.cs` lists the parts in metres. See [scans](../scans/README.md). |
| skerries | `outcrop-N` crosses local water level. The buried foot, undercut and crest share the same strike and bedding. |
| surfaces | The scanned materials, coded, in the order of `Contracts/Surfaces.cs`, each with metres per repeat and mean colour. See [Materials](Materials/README.md). |
| timbres | Twelve 48 kHz mono strikes cover five footings, bell, wheel, mechanism, latch, lift, discovery and banking. Live contacts still own timing, pressure, acoustics and selection. |
| trees | Every build a wood is made of, for `TreeStock`: sprays and rings of wood at three levels in whole numbers, the outlines leaf cards are cut to, a 1024² sheet of boughs and a 2048² sheet of far trees from eight sides. `Trees/` grows them from the leaf pages. |
| weather | `weather` is worked out by `NatureTiles` and `WaterTiles`: foam, bubbles and the light that ripples gather on the bed, and the billows of the clouds with their 64 layers side by side. `macro` is slow change over tens of metres: light, warmth, growth and wear, then broad slope, rain streaks and patches. |

Coordinates are metres in X, Y up and Z. Vertex colour is sRGB. Textures
contain bottom-row-first RGBA bytes. PCM is signed 16-bit. Numeric fields
are little endian. Files are small because they are fetched by a browser that
does not unpack them. [PackedRun](../../Assets/Labyrinth/Art/Ingredients/PackedRun.cs)
stores the columns of a mesh, its triangles, the samples of a sound and flat
pictures exactly. Pictures with fine grain are coded by the
[surface codec](../../Assets/Labyrinth/Art/Ingredients/SurfaceStream.cs) to a few parts in 255. The reader bounds allocations, rejects invalid indices,
bad normals, silent or clipped clips and unexpected trailing bytes. The bake
also checks both deck spans, mesh and colour-space budgets, posed garment
seams, crown tiers and every coded slice. These tests cover the reusable parts.
Placement, occupation, collision, animation and artistic review belong to the
assembled game.

### Fitting the wood and verge

The workshop grows a mask from connected strokes with tapered blades. Only
dedicated leaf meshes carry four corners per spray. The first two pin the
base, the upper pair inherit wind, and shadow and colour use the same mask.
The approach draws on [GPU Gems on botanical rendering](https://developer.nvidia.com/gpugems/gpugems2/part-i-geometric-complexity/chapter-1-toward-photorealism-virtual-botany)
and [vegetation shading and wind](https://developer.nvidia.com/gpugems/gpugems3/part-iii-rendering/chapter-16-vegetation-procedural-animation-and-shading-crysis).
The panels have fixed bearings in the plant. They never turn with the viewer.

The chart fixes stem position, identity and height in metres. Local cover and
fertility affect spread and shade. A small number of tapering branches divide
the available trunk section, following the pipe model discussed by
[Runions, Lane and Prusinkiewicz](https://www.algorithmicbotany.org/papers/colonization.egwnp2007.html).
The branch directions are a bounded approximation. No competition solver
or collision geometry runs in the renderer. The bank's grade and waterline
orient the skerries. Sparse fractured slabs follow the downslope direction
and thinner ground, inspired by [Paris and colleagues on rock placement](https://perso.liris.cnrs.fr/aparis/public_html/projects/paris2020_Blocks.html).

The same moisture, soil, wear and slope samples colour the ground and
locate the meadow. Taller herbs reserve the full wind sweep around roads,
gates and occupied sites. `./lab ingredients test` checks the mask occupancy,
petiole and tier budgets. The district checks in `./lab verify --portable`
change rainfall alone and test wet and dry ground cover against unchanged
terrain, inspect the root bearings, and test the lane and gate at full sway.

Where a valley folds inside a broad survey cell, compare the missing
diagonal against the chart and split the bed before seating trees and
stones. The road follows that same surface through the fine patches at
the gates. Each eight by eight block of open sea can use one triangle
fan when every sample is at least 1.8 metres deep and outside the launch
corridor. Keeping every perimeter vertex shared avoids opening a seam
as the surface moves. The district checks exercise both a steep test
bank and a surveyed landing, and inspect paired edges, the shallows and
the launch corridor.

### Shore and ruins

On each surveyed landing the shoreline cuts the terrain edges at sea
level. Slope affects the width of the exposed strand. The flood margin
stands in for recent run-up when placing damp sand, driftwood and weed.
Scrub can only root farther inland on an unworn face. The
[USGS beach survey](https://pubs.usgs.gov/of/1999/0524/report.pdf#page=137)
and the [Cape Cod beach habitat description](https://www.nps.gov/caco/learn/nature/beaches.htm)
informed those relationships. A district fixture changes only the western
grade, exposing a new beach and holding the opposite bank, vessels and
landing in place.

Fit the stonework to the chart's retained lifts, bed, opening and returns.
The dressed arch has two complete rings around the shutter slot. Upper
quarry courses use a pair of narrow wedges per stone for the joints.
Flood level and moisture affect the lost edges and mineral stains.
Cracks on the cooler faces retain more damp and feed the attached shoots.
This approximation uses the positions of the fitted ledges and joints.
The only movement is wind flex at the free ends. The approach draws on
[procedural masonry construction](https://diglib.eg.org/items/50718f84-39f9-42c2-97cd-35d9d17ad9da)
and [modeling weathered stone](https://graphics.cs.yale.edu/publications/modeling-and-rendering-weathered-stone).
The district checks in `./lab verify --portable` vary ruin wear, retain the
eroded profile and the independent wheel, check both rear arch faces and
test the attachment and wind clearance of the climbing plants.
