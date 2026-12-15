# Rain on the island

Two folded ridges rise on either side of a saddle. A stream cuts west
around the oak. A shorter stream drains the eastern flank. At the landing,
the lower western bank gives way to a broad bay while a more resistant
spur reaches out to sea on the other side. Lengths and elevations are in
metres. Positive z points inland from the arriving boat.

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

Set `BASIN_SURVEYS=1024` to extend this same sequence. The regular
32-page check measures the area that changes between dry and wet in
all 496 pairs, estimated from the 2 m survey. It also measures the range
of outer summit elevations and the north-south spread of the strongest
western discharge. Ties in the runoff byte use the first vertex in grid
order. These tests catch changes that leave one outline under a different
surface texture. The walking checks follow dry triangle edges, allowing
0.5 m of rise per metre. They omit buildings, trunks and moving obstacles.

## What shapes the ground

- [Cordonnier et al., Large Scale Terrain Generation from Tectonic Uplift and Fluvial Erosion](https://doi.org/10.1111/cgf.12820)
  informed the use of broad uplift to control ridges and drainage together.
  Here each flank has its own tilt, strike, width and uplift. Displacing a
  crest north moves the outlet south. The high ground continues into a
  longer point, and the lower valley admits a tidal inlet. These are
  analytical landforms. The bake does not integrate a geological time
  series or solve the stream power equation.
- [Génevaux et al., Terrain Generation Using Procedural Models Based on Hydrology](https://www.cs.purdue.edu/cgvlab/www/resources/papers/Genevaux-ACM_Trans_Graph-2013-Terrain_Generation_Using_Procedural_Models_Based_on_Hydrology.pdf)
  informed carving a continuous valley along a watercourse before sampling
  the ground. The nominal beds fall 8 mm per metre westward and 21 mm
  per metre eastward. Surface runoff supplies the tributaries. The rock
  model uses no road, waypoint or boat progress.
- The [National Park Service description of rocky coasts](https://www.nps.gov/articles/rocky-coast-landforms.htm)
  informed the contrast between sheltered beaches, wave-cut shelves and
  resistant faces. Uplift, folding and shorter cross joints displace the
  shoreline. The same beds determine how far the wave-cut platform extends
  and where the scarp rises. Contacts have unequal spacing and dip across
  the exposed rock. Local dip changes the arc of the sheltered bay. Its
  weaker backshore slopes gently beyond the shingle. The length and
  height of the outer cape vary with resistance. Tide level is fixed at
  `harbor::SEA`. The horizontal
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
