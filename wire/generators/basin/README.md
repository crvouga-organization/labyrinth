# Rain on the island

The source is a folded rock mass cut by a westward stream and a drowned
inlet. The lower western bank gives way to a broad bay. On the other side
of the landing a more resistant spur reaches out to sea. Lengths and
elevations are in metres. Positive z points inland from the arriving boat.

## Reproduce a study

Run from the workspace root. Keep the test bank separate from the game.

```sh
export CARGO_BUILD_JOBS=1 RUST_TEST_THREADS=1
mkdir -p .local/review/basin
cargo test --locked --release -p wire --example basin -- --nocapture
BASIN_GALLERY=.local/review/basin/index.html cargo run --locked --release -p wire --example basin -- .local/review/basin/study.pack 7 118 241
python3 tools/content.py bake basin --out .local/review/basin --rebuild
python3 tools/content.py check basin --out .local/review/basin
cargo run --locked --release -p wire --example basin -- .local/review/basin/repeat.pack
cmp .local/review/basin/repeat.pack .local/review/basin/basin.pack
```

The gallery compares the original moisture, upstream area, trapped silt
and final dampness over the measured relief. Point at a cell for its
location, elevation, water depth and soil bytes. Inspect the contact between
the inlet and settlement, the shore around the headland, the creek at the
oak, and the tread on both sides of a divide. A gallery is a diagnostic.
Judge the scale and silhouette from the native game in motion.

Exactly three distinct optional seeds build a small study from source,
without reducing them modulo 32. Omit those arguments to bake the full
bank. To sample 128 further source seeds run this separate survey.

```sh
cargo test --locked --release -p wire --example basin unseen_islands -- --ignored --nocapture
```

## What shapes the ground

- [Génevaux et al., Terrain Generation Using Procedural Models Based on Hydrology](https://www.cs.purdue.edu/cgvlab/www/resources/papers/Genevaux-ACM_Trans_Graph-2013-Terrain_Generation_Using_Procedural_Models_Based_on_Hydrology.pdf)
  informed carving a continuous valley along a watercourse before sampling
  the ground. Here a single primary channel bends around the oak spur.
  Its nominal bed falls 8 mm per metre westward. Surface runoff supplies
  the tributaries. The road and the boat's progress never shape the relief.
- The [National Park Service description of rocky coasts](https://www.nps.gov/articles/rocky-coast-landforms.htm)
  informed the contrast between sheltered beaches, wave-cut shelves and
  resistant faces. Uplift, folding and shorter cross joints displace the
  shoreline. The same beds determine how far the wave-cut platform extends
  and where the scarp rises. Contacts have unequal spacing and dip across
  the exposed rock. Tide level is fixed at `harbor::SEA`. The horizontal
  distance used to form the shelf approximates distance along the normal.
  This height field cannot represent caves or overhangs.
- `region::source_sample` meets the half-metre village and mill survey
  on their exact two-metre perimeter vertices. Outside each perimeter a
  widening stencil turns around corners, losing fine detail with distance.
  The mill floor and the lift sill keep their shared elevations. The
  compiler checks the entire swept hull with an outward-rounded rectangle
  of supporting vertices, including 20 cm under the 1.20 m draft, and
  verifies the dry end of the pier.

## Where rain goes

The [Priority-Flood algorithm of Barnes, Lehman and Mulla](https://arxiv.org/abs/1511.04463)
informed the flood from the shore to each lowest spill. The resulting water
level is temporary. Ground heights stay bit-identical to the source. On a
slope [D8](https://saga-gis.sourceforge.io/saga_tool_doc/9.11.4/ta_hydrology_0.html)
sends each cell down the steepest grade using the diagonal distance where
appropriate. A seeded tie break avoids compass bias. On a flooded flat the
predecessor in the flood reaches the spill first. Accumulating in reverse
order counts each dry cell once. The compiler checks that the sea receives
the entire contributing area. Submerged cells supply no rainfall.

Three showers of decreasing strength transport loose soil. Infiltration
reduces the flow. Falling capacity leaves silt on gentle slopes. Seepage
spreads along similar elevations, with reduced influence across a steep
bank. Soil response and the depth of the offshore floor are stylized.
The model estimates drainage after saturation. It does not simulate
individual tides, streams in real time or a mass budget for the mill wheel.

The land-use compiler operates on smaller windows. Where such a window
has no marine outlet, closed pits retain their water. The pond's separate
bank and wetness overlay comes from `haven` after the geological survey.
The basin models runoff on the original relief. It does not feed that
later local excavation back into the land-use decision.

## Bank and consumers

`MILLb003` occupies 26,293,736 bytes. The eight-byte header precedes 32
pages in seed order. Each starts with a little-endian u64 followed by
449 × 305 vertices, x fastest, from (−448, −448) to (448, 160) inclusive
at 2 m spacing. Each vertex stores a little-endian f32 elevation, one byte of
dampness and one of contributing area. The last 32 bytes are a BLAKE3
digest of the header and body. Dry-land runoff encodes
`round(255 × min(1, log2(cell count) / 12))`. A cell covers 4 m², so
255 represents at least about 16,384 m². Silt remains in the study.

Gameplay chooses a page by seed remainder. `region::height` interpolates
the collision triangles. `region::sea_depth` uses that surface and the
still-water line. `region::offshore` can reject whole tiles outside the
bank. All four outer edges must meet the constant submerged floor.
`basin::island_soil` provides bilinear soil values across the whole bank.
`basin::sample` preserves the central survey's old extent and 16 m transition
for callers that switch to other measurements beyond it.

Rebake the basin, dependent land use, trunks, stone and harbor products
together before running the game or the bundled reader tests. Runtime
loading rejects earlier formats, changed elevation bytes, wrong page
identities and invalid checksums. Do not install a study as a release.
