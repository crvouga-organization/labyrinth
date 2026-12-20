# Read the survey

The map is a read-only observation of the admitted chart. The workshop
and the player share the projection, legend and explanations. Neither
uses a validation walk, a solution, elapsed time or camera placement to
generate a fact. Work began at `7b176e2` on `overhaul`.

## Measurements and provenance

* [GDAL's pixel convention](https://gdal.org/en/stable/tutorials/geotransforms_tut.html)
  places the first sample at the middle of the first pixel. Here that is
  704 m west and 704 m north. One step right adds 4 m east. One step down
  subtracts 4 m north. All six maps use the same 353 by 353 nodes. Rotate
  a world hit back with `IIsland.Frame.ToGeographic` before indexing.
* Following [Brewer's distinction between ordered and nominal data](https://colorbrewer2.org/learnmore/schemes_full.html),
  use lightness for magnitude, different hues for different processes and
  the same thresholds on every seed. Exact values accompany the colours.
  The map records original bed and water levels, plant strata and yield,
  animal use and colonies, intact construction, decay and settlement.
  Keep first growth and animal ranges separate from the returns after decay.
* [Atlas](../../Assets/Labyrinth/Contracts/Atlas.cs) owns cell values, site
  reasons, source cells and one-based support and colony references.
  [FieldGuide](../../Assets/Labyrinth/Contracts/FieldGuide.cs) owns species
  traits. Cells are zero-based. Heights, ranges and radii are metres,
  current is east and north in m/s, temperature is Celsius, grade is
  rise/run and byte fractions are measured against 255. A spatial match
  is evidence of proximity only. Follow recorded links for provenance.
  A missing parent, missing species or older chart must stay missing.
* Only an explicit inspection reads the rendered surface. The player owns
  selection and input focus. The session continues with neutral commands.
  Do not create colliders, keep a second district in memory or change
  simulation, room traffic, saves, route visibility or the camera.

## In the browser

Press **Shift + I** in play. Choose one of six chapters. Plants and Animals
each have **Before ruins** and **After ruins**. Click a node, use **+** or
**−** to zoom around it and **Fit** to see the coastline. Changing chapters
keeps the selection. **←** and **→** step through time. **1–8** select
land, first plants, first animals, intact works, ruins, regrowth,
returning wildlife and town, in that order. A review that already
opened the book can call `DeckUI.InspectPage(AtlasPage)` to select a
pass without moving the camera. Follow gold links for recorded causes
and blue links for comparisons. **Back** retraces up to 64 selections.

Choose **Inspect scene** and click the visible surface you want to examine.
Sky leaves the picker open. **Back to map** restores the book. **Esc** or
**Resume** returns to play. The chord stays inactive in forms, menus, loading
screens and offscreen recordings. A legacy chart reports the missing atlas
without running a survey. No marker, cue or map appears in normal play.

In a hosted expedition, free browsing from Ancient works onward uses 64 m
sectors until victory. Each sector shows the most frequent active class,
falling back to the prevailing background. Post-ruin plant loss and trail
gaps can also disclose a passage, so this includes both returning banks.
Direct picks can show the seen object and its coincident supports. A link
to a different concealed location stays withheld. Reopen after victory
for full detail. The original land, plants and animals predate the puzzle.

## How a click is resolved

[AtlasMap](../../Assets/Labyrinth/Player/AtlasMap.cs) owns projection,
colour thresholds and node totals. The land legend and peak use sea level.
Depth uses local water. The notes include the absolute chart datum.
Town cells retain the year of first use separately from clearing,
light and heavy traffic, cultivation and the nodes holding house roots.
[AtlasInspector](../../Assets/Labyrinth/Player/AtlasInspector.cs) keeps
the sampled source cell separate from the support site. Each animal trail
points to its own bank's colony site and to a predecessor resource cell.
Colony numbers and site numbers differ. Match the species and exact root
to find the refuge. Its tree uses the corresponding plant pass.

The district discards CPU triangles after upload. On a scene click
[AtlasPicker](../../Assets/Labyrinth/Player/Engine/AtlasPicker.cs) draws
intersecting renderers through a three-pixel camera crop using Unity's
[renderer command](https://docs.unity.com/en-us/engine/6000.7/script-reference/unityengine/rendering/commandbuffer/drawrenderer)
and [GPU projection](https://docs.unity.com/en-us/engine/6000.7/script-reference/unityengine/gl/getgpuprojectionmatrix).
Depth chooses the foremost surface. [One pixel of readback](https://docs.unity.com/en-us/engine/6000.7/script-reference/unityengine/texture2d/readpixels)
returns a draw ID, material and square-root distance in two 16-bit pairs.
Readback is synchronous and can stall that click. No per-frame buffer is
allocated. The map texture lives only while the book is open. Keep cutout
coverage, flags, waves and leaf motion in the [pick pass](../../Assets/Labyrinth/Player/Resources/Labyrinth/AtlasPick.shader)
aligned with the district shader.

[AtlasScene](../../Assets/Labyrinth/Player/AtlasScene.cs) joins the hit
to the chart. Moving parts use their rendered identity. All wildlife
shares one draw. The [vertex ID](https://docs.unity.com/en-us/engine/6000.3/manual/materials-and-shaders/shaders/reference/sl-hlslsemantics)
of a winning triangle identifies an exact [mesh vertex](https://docs.unity.com/en-us/engine/6000.0/script-reference/unityengine/mesh/vertices).
Only after such a click, [AtlasWildlife](../../Assets/Labyrinth/Player/AtlasWildlife.cs)
reads the chart journeys, poses compatible species at the observed clock
and tests exact vertex equality at both detail levels. A missing or
ambiguous colony gives local habitat only. Individuals sharing a vertex
in the same colony resolve to their common refuge. No animal, active
batch or clock is changed. This relies on the dynamic wildlife mesh remaining CPU-readable
and below 32,769 vertices. The ordinary draw index admits 2,047 intersecting
renderers per pick. A new mesh layout needs a new correspondence check.

Merged geometry uses measured footprints, altitude, material, mounted
relief and the nearest compatible stem. Small foliage near an exposed
flower head or a climbing root follows its chart record first. The
[plant support model](../../Assets/Labyrinth/Contracts/PlantSupport.cs)
checks clearance and the resting head. A climb on a removed tree is
excluded. Moving leaves, overlapping crowns, climbing roots and roof
edges remain approximate. Quantised range and a single sample can differ slightly
from the antialiased edge of a moving silhouette.

## Reproduce

From the project root export five consecutive workshop surveys with

```sh
./lab check world --maps .local/atlas-tools/maps --seed 0 --count 5
```

Open the batch's `index.html` locally. Each seed directory contains six
self-contained SVG plates and an `inspector.md` with source chains,
surface lookup examples and rejected fits. Keep these offline studies
private. Use a fresh destination for each comparison. The [exporter](../../tools/checks/World/MapExport.cs)
also exposes `WorldSuite.ExportMaps(SurveyedIsland, string)` to reuse a
completed survey. The CLI calls `Chronology.Survey` once per requested
seed, records each failure and returns a failing status for the batch.

The fixture changes a donor, checks the matching explanation changes
and preserves the original coast, orientation and prior plant pass.
Check both corners, off-chart clicks, trail supports, one-based links
and an absent atlas. Review the packaged browser separately for focus,
moving objects, occlusion, readback stalls and room secrecy.
