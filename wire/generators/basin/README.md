# Rain on the island

Start with the [unbuilt island](../inlet/README.md). Its survey records the
seabed, rivers, soils and a landing chosen from the navigable coast. The
[reservation](../reserve/README.md) protects space for future rings before
settlement. The basin then measures runoff over the island with the town
and first district's earthworks in place. It keeps the exact support heights
alongside the soil observations.

Coordinates are metres in the boat's frame. Positive z follows the arriving
boat. Use `inlet::frame(id).geographic(q)` to recover geographic coordinates
for comparisons between coasts.

## Reproduce a study

Run from the workspace root with current `worlds`, `inlet`, `reserve` and
`town` packs. Use three distinct installed IDs for a local study. Omit
the IDs for a complete bake. Only the full bank can serve the game.

```sh
export CARGO_BUILD_JOBS=1 RUST_TEST_THREADS=1
mkdir -p .local/review/basin
cargo test --locked --release -p wire --example basin -- --nocapture
cargo test --locked --release -p wire --lib basin::
BASIN_GALLERY=.local/review/basin/index.html cargo run --locked --release -p wire --example basin -- .local/review/basin/study.pack 0 32 16662648413935325156
python3 tools/content.py bake basin --out .local/review/basin --rebuild
python3 tools/content.py check basin --out .local/review/basin
cargo run --locked --release -p wire --example basin -- .local/review/basin/repeat.pack
cmp .local/review/basin/repeat.pack .local/review/basin/basin.pack
```

The gallery compares initial moisture, upstream area, trapped silt and
final dampness. Hover for elevation and sea depth. Despite its old north
label, the top of this sheet is game +z. Use the inlet study for north-up
coastlines and for new IDs before installing a matching set of inputs.

The ordinary comparison checks that the dry footprints of 0 and 32, and
of 1 and 33, differ by at least 8,000 m² per pair. Run the full two-pass
survey separately.

```sh
cargo test --locked --release -p wire --example basin bank_keeps_exact_vertex_bits_and_all_pages_are_repeatable -- --ignored --nocapture
```

That test compares every elevation bit with its source, rejects duplicate
surfaces and reclaimed sea, and checks repeatable bytes. From each town exit
it follows dry cardinal edges at grades up to 0.5 m/m. It requires at least
130,000 m² connected and reaches the entrance, lock and central court.
This estimate omits buildings, trunks, later pond grading and moving
obstacles. The loaded return still needs a [physical walk](../../../docs/review.md).

## What shapes the ground

- [Cordonnier et al., Large Scale Terrain Generation from Tectonic Uplift and Fluvial Erosion](https://doi.org/10.1111/cgf.12820)
  informed the link between uplift, ridges and drainage.
- [Génevaux et al., Terrain Generation Using Procedural Models Based on Hydrology](https://www.cs.purdue.edu/cgvlab/www/resources/papers/Genevaux-ACM_Trans_Graph-2013-Terrain_Generation_Using_Procedural_Models_Based_on_Hydrology.pdf)
  informed the relationship between watercourses and valley shape.
- The [National Park Service description of rocky coasts](https://www.nps.gov/articles/rocky-coast-landforms.htm)
  informed the contrast between sheltered shores and resistant faces.
  The inlet owns these landforms. A height field cannot represent overhangs.
- `region::source_sample` combines the inlet with the detailed town,
  terraced court, cistern and adjacent graded ground. The town moves with
  its site. The central court retains fixed bounds in game coordinates.
  The compiler checks the entire hull sweep against an outward-rounded
  rectangle of supporting vertices. It requires 20 cm below the 1.20 m
  draft and a dry pier landing within 25 cm of deck height.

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

The [land-use compiler](../haven/README.md) chooses a pond later. Its bank
displacements in millimetres affect the ground triangles, and its wetness
overlay affects planting. Basin runoff stays at the pre-pond estimate.

## Bank and consumers

`MILLb004` uses 75,908,156 of the 96,000,000 allowed bytes for the
[38 installed IDs](../worlds/recipe.json). The eight-byte header precedes
one record per ID in catalogue order. Each starts with the little-endian
u64 ID followed by 577 × 577 vertices, x fastest, from (−576, −576) to
(576, 576) inclusive at 2 m spacing. Each vertex stores a little-endian f32 elevation, one byte of
dampness and one of contributing area. The last 32 bytes are a BLAKE3
digest of the header and body. Dry-land runoff encodes
`round(255 × min(1, log2(cell count) / 12))`. A cell covers 4 m², so
255 represents at least about 16,384 m². Silt remains in the study.

Iterate `wire::worlds::installed()` and validate external IDs with
`worlds::try_slot` before lookup. `region::height` interpolates the
collision triangles. `region::sea_depth` uses that surface and the
still-water line. All outer edges meet the constant submerged floor.
`basin::sample` and `basin::island_soil` are the same bilinear soil
lookup across the full survey. Both return `None` outside it.

The bundled basin contributes to `worlds::signature()` for the desktop
client and authority. The reader permits external soil changes only with
matching IDs and identical elevation bytes. Rebuild dependent packs
together under the [release procedure](../../../docs/content.md).
