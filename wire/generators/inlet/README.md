# Southern inlet workshop

The source is an unoccupied coast. The last pass searches that coast for
addresses. Its input is an immutable `&Land`. There is no town geometry,
lane, village seed list, human building operation or path to the maze in
the landform, water or soil calculations.

## Integration and review

From the repository root, with the pinned Rust toolchain and Python 3.11
or later, use one build worker on a shared host.

```sh
export CARGO_BUILD_JOBS=1
python3 tools/content.py bake inlet
python3 tools/content.py bake inlet --rebuild
python3 tools/content.py check inlet
python3 tools/content.py test inlet
cargo test -j1 --locked -p wire inlet
```

For the first bake the example includes the layout by path. It can be
compiled before exposing the reader in the library. The integrator owns
the production pack, receipt, module declaration, town dependency and
retirement of old cove and grading controls. For a scratch output, use
`--out .local/inlet` on the bake and check commands. The reader always
requires the matching bundled bytes.

Extended survey and counterfactual fixtures run separately.

```sh
cargo run -j1 --release --locked -p wire --example inlet -- --study .local/inlet/gallery 8071651 12031197
python3 wire/generators/inlet/gallery.py .local/inlet/gallery
cargo test -j1 --release --locked -p wire --example inlet -- --nocapture --test-threads=1
cargo run -j1 --release --locked -p wire --example inlet -- --audit 32 128
```

Open `index.html` in that gallery directory. Select each island or use the
arrows. Switch on **Sites** to see decisions on the unchanged ground. The
dashed box is the survey window available to the next compiler. The pier,
approach and span are measurements for review, not construction. The
adjacent `sample.html` includes consecutive islands, the median and the
weakest result. Soil and flood views use the exact quantized fields.
The map draws one pixel per 2 m vertex. Acceptance uses the triangles.

`--study` always includes all 32 production pages. Additional seeds are
compiled from scratch, without reducing them modulo 32. The optional
`--audit FIRST COUNT` tests a consecutive range without maps. Neither runs
on startup. A failed address search retains the natural map, exits nonzero
and reports counts for window bounds, mill power, crossing or travel,
fresh water, market, sight and land capacity, in that order. The normal
bake refuses to emit an incomplete pack.

## Natural history

1. **Bedding.** Tilt, offset, cap width, throw and jointing use independent
   draws from the page. A crushed seam crosses the softer material between
   resistant ribs. Exposed surfaces retreat differently. Marine attack on a
   cross-joint can breach the neck of a cape. The inclined contact continues
   beneath the waves. Vertices meet `country::survey` exactly at x ±192 m,
   z −246 m and z −448 m, with the south edge submerged. Adjacent layers
   outside the box must respect that same join.
2. **Old drainage.** The basin workshop supplies Priority-Flood spill heads,
   D8 contributing area and sediment from three storms. Two bounded erosion
   passes use the square root of contributing area times gradient, with
   stronger incision in soft beds and material settling at breaks of slope.
   Spill heads never become terrain. See
   [Barnes, Lehman and Mulla](https://arxiv.org/abs/1511.04463),
   [D8 flow direction](https://doc.arcgis.com/en/arcgis-online/analyze/how-flow-direction-works.htm)
   and [stream-power scaling](https://doi.org/10.1002/jgrf.20031).
3. **Freshwater.** A permeable outcrop supplies a spring. On this
   south-dipping reach a minimum-work path follows south, southwest or
   southeast links to salt water. Old rills are cheaper than cutting through
   resistant sills. Four lateral adjustments weight the upstream bends and
   local gravel bars. See the
   [curvature and migration study](https://agupubs.onlinelibrary.wiley.com/doi/full/10.1029/2008WR007533).
   The surface drops seaward through a scoured channel, spreading into a
   tidal mouth. The upper pool is approximately level. Discharge combines
   a prescribed seasonal aquifer flux with 8 µm/s over the contributing
   area. The short high-water season and the aquifer beyond this survey are
   assumptions, not annual water balance. Horizontal speed comes from
   discharge divided by the sampled wet section normal to flow. There is
   no live fluid simulation.
4. **Flood and soil.** The marine flood starts at the submerged edge.
   River floodwater spreads over connected ground, losing head laterally
   and capped by local channel stage downstream. Flood is relative risk,
   not a return period. Slope, retained fines, runoff, spray and the
   permeable seam influence root moisture, fertility and potential cover.
   Compare the [USGS inundation method and limitations](https://www.usgs.gov/mission-areas/water-resources/science/flood-inundation-mapping-fim-program).

## Human choices

- At the berth, 16 terrain rays measure up to 100 m of open water,
  weighted for the prevailing sea wind. This approximates the directional
  exposure method in [InVEST](https://storage.googleapis.com/releases.naturalcapitalproject.org/invest-userguide/latest/en/coastal_vulnerability.html).
  Rank the sheltered landings by fetch, fresh water, dry hinterland, bank
  grade, deck mismatch and least water depth. The full 27 m northward
  hull sweep includes bow and stern, a 1.20 m draft and 0.20 m under-keel
  clearance. The existing pier is 14.5 m long and 3.10 m wide. All
  supporting terrain vertices must be below the hull. No dredging occurs.
- The light must see the moving approach and nearby shoals. Test sight
  at every intervening triangle boundary from 10 positions and measure
  how many of the first shallow hazards on both sides are visible.
  A dry foothold, prominence, sea on several sides and land access favour
  headlands. See [terrain line of sight](https://pro.arcgis.com/en/pro-app/3.3/tool-reference/3d-analyst/how-line-of-sight-works.htm).
  Buildings, trees and atmosphere are outside this bare-earth sight test.
- A wheel needs a wet drive and dry west bank. Compare gross potential
  9.81 × discharge in m³/s × head in metres, yielding kW before losses.
  The gross head is measured 16 m upstream in survey z. Require at least
  0.48 m and 1 kW. See [DOE on flow and head](https://www.energy.gov/cmei/water/how-hydropower-works).
  The wheel and bridge may use any half-metre station. A bridge crosses
  east–west only on a nearly southward reach. Its two dry banks and
  3.30 m travel strip must meet without civic obstructions.
- Compare least-cost fish, flour and field journeys with and without the
  proposed span. A trip must save over 10 equivalent level metres and
  14% of its effort to justify construction. The market minimizes weighted
  hauling cost on a dry court. A well also needs a safe bank beside
  freshwater. Civil dimensions and goods weights are assumptions of the
  settlement pass, never inputs to natural history. Twenty disjoint 6 m
  dry footprints test capacity without assigning houses. A 2 m graph
  checks natural walking access. The downstream compiler owns detailed
  carrier clearances, decks, local grades, household growth and use.
- Fixtures obstruct the original hull sweep, close one trade landing
  without changing any natural bytes, and move groundwater conductivity
  12 m east with the same rock. The latter must move the mill and bridge
  while leaving distant elevations bit-identical. An independent rebuild
  replays the original choice.

## Release budget

The reader selects one of 32 pages by remainder. Each contains a seed and
nine survey vectors followed by 193 × 102 vertices. The 14-byte vertex
holds an exact f32 ground height, signed millimetres of river stage, two
signed mm/s flow components and four unit fractions as bytes. The reserved
stage −32768 means outside the river strip. Stage extends under the dry
banks for clipping. Only a surface above the ground is wet. Queries read
at most one triangle, with no per-query allocation. A different external
bank fails the compatibility check.

The complete MILLi001 file is 8,821,928 bytes including magic and BLAKE3,
below a 9,000,000-byte ceiling. The authority has no generator or extra
live state. These headless checks cannot certify native Metal frame time,
visual quality, the live mix or the loaded four-player expedition.
