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
dotnet run --project tools/ingredients -c Release -- batch "$out/studies" 0,1,18446744073709551615 --variants 4 --cache "$out/cache"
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
The scanned surfaces, leaves and models are CC0. [Materials](Materials/README.md)
and [scans](../scans/README.md) record the author, licence, exact inputs and
conversion of each. The tool embeds only the reduced inputs. The game
distributes only the compiled parts.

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
| bower | `near-N` and `far-N` share the same three primary shoots, basal pivot and top. The nearer tier adds three spreading shoots. Fit height and spread separately inside the stem's clearance. `frond-N` roots at the petiole. Increasing moisture lengthens the stem and leaf pairs. |
| flagship | `coastal`, `davits` and `quarters` mount at the sounded berth. The clinker boat, planks, purchase and sweeps follow the live passage. Issued charts retain `schooner`, `launch` and `traction`. |
| foes | The body of every kind that lives in the maze, for `FoesStock`: joints, skin and faces in whole numbers, near and from far off. `Foes/` grows them with the game's own `FoesForms*.cs`. Places are within 0.11 mm and normals within 0.08° of what was grown. |
| foliage | Fourteen coded 1024² pages of leaves, fronds, tufts and flowers. `Contracts/Leaves.cs` lists the cells and their size in life. See [Materials](Materials/README.md). |
| houses | `casement`, `shutter` and `loft` pivot at window centres. `awning`, `fishmonger` and `inn` hang from wall brackets. Local +Z faces out. `russets`, `pears` and `greens` rest on the base of a 626 × 479 mm crate in an occupied market. |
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

### Fitting the ship and launch

The bow points along +Z toward the landing. [ShipLayout](../../Assets/Labyrinth/Contracts/ShipLayout.cs)
owns the openings, supports and fitted furniture in metres from the weather
deck. The 21 m ship has a 2.22 m drop to its lower sole through 14 treads over
4.20 m. The stair bearing follows the line of the nosings. Walkers use that
pitch and the same beam, headers and room intervals used for sight and reach.
Small details such as the cordage and chart dividers have no separate
colliders. Occupied fixtures wait for a returning player to step clear.
A five-bay issued berth gets a 1.58 m keel. A newly sounded berth permits
1.80 m. This changes the bottom strakes while the floor and crew seats stay put.

On new charts [Tender](../../Assets/Labyrinth/Contracts/Tender.cs) keeps a
5.76 m clinker boat alongside at the schooner's port rail. The four-part
purchases let it down 0.91 m. Both hooks turn clear before the falls
gather. The keeper pushes off, ships the sweeps and backs water on return.
The gate folds twice and the cleated brow runs flat between the fore
thwarts until the last 3.8 m of the approach. Arm, sleeve, eye, shutter,
plank and hull are baked in local metres. The live pose comes from the current
phase of the crossing.

At observation time [Rowing](../../Assets/Labyrinth/Contracts/Rowing.cs)
fits a pair of oars to their rowlocks. Each 30 s crossing includes eleven
pulls with feathered recovery. The loaded spoon, grip and 0.045 immersion
threshold serve the keeper's pose, blade pools and sounds. The store of
water displaced by the flared planks is approximated by an inset bilge
in the sea shader. The authority drives movement from bell orders and
elapsed ticks. The course is kinematic, with the catch and recovery
redistributing travel within each stroke. Waves affect the ride and
the bodies above it. They leave the authority's reference sole level.
The keeper has no player seat, inventory, vote or part of a payout.
Any volunteer aboard can initiate a crossing. An empty boat answers the
opposite bell.

The after brake, fixed breast hook, moving brow and two lifting eyes use
the same coordinates for hand contact, installation and passage. With
the boat at the pier a boot straddling the sill delays departure. During
separation the sill's contact at the round toe depends on how far the
plank has dropped. A blocked rider shares the moving hull's drift. The
forward bridle bears on the solid stem beyond the sill, leaving the way
aft clear after hoisting. The keeper and the standing watch share none
of the four player accounts.

[The standing watch](../../Assets/Labyrinth/Motion/ShipWatch.cs) attends
the brake, watches the approach, checks the case lashings below and reads
the chart. At midday and in the second half of the watch a free chest
at the mess table gives them somewhere to sit. Face across the table
and stand still between table and chest to use the seat yourself. Walking
or using your hands releases the posture. The clerk follows the measured stair and door and yields to
crew and cargo. A return interrupts an inspection. At night the watch
can take a free berth and rises for the boat. These ambient duties use
observed game time. The observer starts at the brake on mounting the
scene and is outside the authority's inventory and checkpoint. Pausing,
looking at a person or moving the camera never selects a duty. The
offline study advances the ordinary watch from dawn. The test in
`./lab check presentation day` compares a delivery to the same empty
cradle and replays an obstruction from a copy of the watch state.

The foredeck windlass, ratchet and cheeks take their arrangement from
[the Rijksmuseum windlass study](https://www.rijksmuseum.nl/en/collection/object/Model-of-a-Windlass--aa175b2a61e416848ad5914188ebe5f4).
This one has handspike sockets at both ends. The spare anchor hangs
under a separate cathead, while four turns of the loaded cable lead
to the starboard hawse. This is stationary gear. The cable ends below
water, without simulating a buried anchor. The two chests and the
windlass use the same measurements for reach, contact and construction.
Walk through both mess places and sight across the drum in `--ship`.
`presentation day` occupies the port seat and checks that the clerk
walks to the other. The compiler reads back the tops of the cushions,
the spindle, the ring, the hawse and the submerged cable.

The [pilot's sheet](../../Assets/Labyrinth/Rendering/PilotChart.cs)
mounts once when the island comes into view. It uses the settled bed,
geographic north, the pier and its wharf. At a scale of 1 to 250, the
printed area covers 225 by 120 metres. Each of the 2013 stations sounds
the bed relative to mean sea level. The clipped washes mark the shore
and both clearance limits from [Harbor](../../Assets/Labyrinth/Contracts/Harbor.cs).
The davit boat needs 1.00 m and the schooner 1.96 m. Earlier launches
keep 0.57 m and original short piers keep 1.60 m for the ship. The
[metre and decimetre convention in U.S. Chart No. 1](https://nauticalcharts.noaa.gov/publications/docs/us-chart-1/ChartNo1.pdf#page=6)
uses a smaller digit for tenths below ten metres. Deeper soundings
give whole metres. Round down in both cases. A rule has five ten-metre
divisions. A figure beside the dividers must belong to an actual nearby
station with space for the pen.

This is a generalization at 3.75 m spacing. Smaller rocks may disappear.
The sailing survey still checks the whole swept path. Inland detail,
routes and player positions are absent. The [watch](../../Assets/Labyrinth/Motion/ShipWatch.cs)
follows the pier across the same [paper](../../Assets/Labyrinth/Art/PilotSheet.cs)
with a fingertip. Run `./lab check presentation day fittings` for hand
contact, a changed launch on the same shoal, a submerged skerry and the
bearing of both red arrows. The district check reads back a surveyed
island. Studio prints the time to assemble and counts of depth stations,
labels and triangles beside the matching 3D view.

Issued charts keep [LaunchLayout](../../Assets/Labyrinth/Contracts/LaunchLayout.cs),
the 0.88 m transfer decks, fixed warp, 0.365 m wheel pitch radius and their
measured crossing time. No new survey installs that equipment.

The workshop reads the decoded hull, stair and door openings, oar and eye
dimensions. It mounts all moving parts every half tick on both passages.
Changing the number of pier bays translates the anchorage and fairway
without changing the landing, local stroke or routing. The swept strips
cover handles, blades and hull. Use `./lab check journey --seed 7 --ship`
and `ShipVisitTests` for the player route. `./lab check presentation day`
measures the four seats and keeper's hands. `./lab check water marks`
counts wet contacts and moves a hull away from a low eye without moving
the ocean.

The arrangement draws on the [Ernestina survey](https://npgallery.nps.gov/NRHP/GetAsset/NHLS/85000022_text#page=5)
and [Adventure survey](https://npgallery.nps.gov/GetAsset/2e98a3bb-6125-4b43-b749-0163e881a8d0#page=4)
for the relation between aft cabin, work hold and forecastle. The
[Britannia Sailing Trust](https://britanniasailingtrust.org/nibs-and-joggles-laying-a-deck-the-good-old-fashioned-way/)
explains why the planks have blunt ends where they meet the covering board.
The [Royal Museums Greenwich cutter](https://www.rmg.co.uk/collections/objects/rmgc-object-66733)
shows the relationship between clinker planking, bottom boards and thwarts.
The [seamanship manual](https://legacy.maritime.org/doc/pdf/seaman.pdf#page=89)
informed the lifting tackle. [Royal Museums Greenwich](https://www.rmg.co.uk/stories/maritime-history/what-are-watches-on-board-ship)
describes the division between shipboard work and rest. The small
anchored crew keeps shorter rounds in the game's compressed day. [British Rowing](https://www.britishrowing.org/knowledge/rower-development/british-rowing-technique/water-rowing-technique/)
informed the catch, drive, extraction and recovery, here adapted to a fixed seat.
For the issued vessel, the [Medina ferry study](https://maritimearchaeologytrust.org/wp-content/uploads/2021/02/Forton-Lake-Popular-Publication.pdf#page=14)
and [Torpoint refit](https://www.tamarcrossings.org.uk/wp-content/uploads/2020/11/Tamar-Crossings-Newsletter-November-2020.pdf#page=2)
informed the two-ended boarding route, fairleads and tensioned drive.
All geometry is original. No external drawings or photographs are distributed.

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
