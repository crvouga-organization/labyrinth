# Whole-island inlet survey

The release page is the **unbuilt** island. The port addresses and its compass
are metadata. The town, fields, walls and roads are later workshops. Changing
a berth, the demand for a bridge or the direction of the arriving ship never
runs terrain erosion again.

## Offline reproduction

From the workspace root, use a release build and a single worker. Keep
experiments out of the installed content directory.

```sh
cargo test --locked --release -j 1 -p wire --example inlet -- --test-threads=1
cargo test --locked --release -j 1 -p wire --example inlet -- intermediate_bearings --ignored --nocapture
cargo build --locked --release -j 1 -p wire --example inlet
mkdir -p .local/inlet
target/release/examples/inlet --capacity 0 1 2 32 33 8071651 12031197
target/release/examples/inlet --exterior content/current/inlet.pack
target/release/examples/inlet --audit 0 96
target/release/examples/inlet --audit-ids 8071651 12031197 6182856564822687579 16662648413935325156
ids="$(seq 0 33) 8071651 12031197 6182856564822687579 16662648413935325156"
target/release/examples/inlet --study .local/inlet $ids 35 55 59 74 95
python3 -B wire/generators/inlet/report.py .local/inlet $ids
python3 -B wire/generators/inlet/report.py .local/inlet
python3 wire/generators/inlet/gallery.py .local/inlet 0 32 1 33 2 24 8071651 12031197 74 95
```

These are fixtures for review. The extra cases include the closest
pair in the earlier audit and the intermediate-bearing regression. The study
keeps failures. It emits a north-up survey for each key, the ranked
coast, the chosen plans in geographic metres, pairwise silhouette overlap
and the actual connected bay counts. The gallery reads those files without
running gameplay, predicting an expedition or picking IDs. Each panel has
the same 2 m sampling and geographic orientation. In each comparison hold
the geography constant and separately close a 12 m radius around the quay
or reduce discharge in just the winning watershed to 5%. The latter is an
abrupt supply change at fixed stage, bed shape, deposited sediment and
vegetation. Only velocity and the available hydraulic power respond.

## Current river survey

The 38 installed keys produce 38 different north-up surveys. The coast
search ranks 195,703 proposals. The nearest pair by dry-mask intersection
over union is 27 and 8071651 at 0.711. Aligning principal axes changes
the nearest pair to 18 and 8071651 at 0.802. The north-up overlap is
0.533 for 0 and 32 and 0.515 for 1 and 33. The 38 winning landings span
all eight octants. Keep the same bounds, scale and north when comparing.

The narrowest town gap is 90.55 m. The smallest connected reservation
has 1,202 bays. Exterior access after exclusions ranges from 69,088 to
180,712 m². These are planning measurements before physical play tests.
Closing a 12 m radius around the chosen landing shifted the next viable
landing by a median 15.44 m. Reducing the winning catchment's flow by 95%
changed watershed on all 38 islands. In the extended study, island 59
now fits the ordinary and closed-quay trials but has no viable port
under reduced flow. Keep that rejected trial in the study.

River direction remains biased. Of 41,871 wet vertices, 12,768 (30.5%)
are within two degrees of a grid axis or diagonal, down from 54.7% in
the early survey. The earlier studies below describe intermediate
compiler revisions and their failures.

## Post-reservation check before river refinement

On the original d3f9ce4 pages the new inlet probe reproduced the habitat
workshop's reached area on all 38 islands. Eighteen were below 68,000 m².
The worst were 20 and 25 with 31,212 and 33,040 m². Searching other viable
placements alone rescued 17 of the 18. On 24 the 2 m origin search still
lost all 4,484 coastal proposals, including 58 at the exterior test.

The platform budget below changed three unbuilt surveys. The horizontal
factors were 1.004609 on 0, 1.042778 on 12 and 1.108522 on 24. All 38
pages passed the new tests, including on a second read of the packed
terrain. Connected exterior reached 115,496 m² on 20 and 92,928 m² on
25. The lower bound was 69,096 m² on 33. The new 24 has 71,544 m² and
1,255 reserved bays, of which 1,196 can be reached from the intake with
the yard closed. The minimum global reservation was 1,200 bays on 12.
The smallest intake component was 1,089 bays on 1. The minimum town gap
was 90.6 m on 5. Closing the bridge alone did not change total exterior
area on these 38 islands. The bridge still affects freight distances.
A synthetic divided valley tests closure where only the bridge connects
the two banks.

## Intermediate bearings before river refinement

On 59 the 36 ordinary bearings exhausted 5,098 ranked proposals, even
after testing the upland origin every 2 m. Of these, 3,078 failed the
town gap, 1,014 the crossing, 664 the mill, 92 the survey bounds, 87
the light, 11 the lot count and four the hull sweep. The other 148 failed
exterior access. The largest connected exterior among them was 62,756 m²
after reserving the works and their apron. That proposal had 109,100 m²
outside 200 m before blocking the works.

The compiler then checked bearings halfway between the originals. The
797th of 5,055 new proposals passed, giving rank 5,895 of 10,153 across
both searches. The same survey gives 1,202 reserved bays, 1,145 connected
to the intake, 74,284 m² of reachable exterior, a 106 m town gap and a
290 m loaded walk to the apron. Closing a 12 m radius around that quay
leaves no viable port among all 10,153 proposals. The unbuilt survey
remains byte-identical. This is compiler coverage. The 38 installed IDs
require only the original bearings.

## Matched baseline at d3f9ce4

The following comparison predates the new reservation and platform tests.
Use the original generator revision to reproduce those measurements.

On the 38 exact keys, the compiler considered 188,934 ranked
shore, heading and catchment combinations. It passed over 1,025 before
the winners. Landings occupied all eight geographical octants. The counts
from geographic north clockwise were 2, 5, 5, 6, 5, 3, 5 and 7.
The independent reader reproduced all 38 bay counts. The town compiler
with the matching ID list made 23–35 buildings per town. Its narrowest
loaded clearance was 1.35 m on island 21. Its longest freight walk was
136.3 m on 31. These checks ran on x86-64 Linux with release Rust.

| Before settlement | Minimum | Median | Maximum |
| --- | ---: | ---: | ---: |
| Connected 8 m bays | 1,207 | 1,450 | 1,603 |
| Town gap in metres | 90 | 106.66 | 214 |
| Gross outer land before blocking the works in m² | 64,184 | 150,278 | 227,968 |
| Cardinal loaded route to a possible apron in metres | 152 | 335 | 730 |

The longest approach was on 20. The tightest reserve was on 24, whose
first feasible proposal ranked 480th. Closures moved all 38 landings by a
median 19.14 m and switched watersheds on ten islands. A 95% loss of flow
produced 37 alternate plans, all in different watersheds. The median landing
shift among those plans was 215.30 m. No proposal survived on 24 after that
loss. The additional audit case 74 also lost all viable ports. On island 0
alone, closure moved the landing 14.0 m and the market 27.0 m. Reduced flow
instead moved the landing 502.4 m and the market 455.4 m.

All 96 consecutive keys produced distinct silhouettes. Seed 74 had the
lowest winning score, with 1,719 rejections before a valid plan. Seed 95
had the fewest connected bays at 1,201. Similarity is intersection over
union of the exposed land mask. The north-up comparison uses 2 m cells.
The second comparison centers each mask, aligns its principal axis at 4 m
resolution and takes the better of its two possible signs. Both preserve
scale and handedness.

| Pair | North up | Principal axes aligned |
| --- | ---: | ---: |
| 0 and 32 | 53.17% | 63.63% |
| 1 and 33 | 51.54% | 60.24% |
| 20 and 55, closest north up | 75.33% | 72.66% |
| 35 and 55, closest after alignment | 60.24% | 80.57% |

**Remaining limitations.** The gravel channels retain conspicuously
straight reaches. Of 44,367 wet river vertices above sea level in the
38 geographic surveys, 24,277 (54.7%) have a velocity within 2° of a
multiple of 45°. This measures the directional bias of eight-neighbour
drainage even after rounding its bends. The mill requires a west-bank
building in ship coordinates, the bridge spans local x and the town exits
on its local +z edge.

The earlier 55,000 m² test counted land from the clear exit before
subtracting the inner 200 m. Two exterior pieces could therefore share
a path through the future maze. A field option is a dry,
reachable alignment, so neighboring options can overlap. Pond space is
a preference. These tests make no claim about the continuous woodland
area remaining after the actual holdings, tracks and walls are laid out.

## What the survey measures

1. A full 64-bit key sets strain, strike and the offsets, dip and throw of
   overlapping blocks. A bent fold belt and independently placed spurs
   intersect younger cross faults. Differences in resistance, jointing,
   exposure and sea inundation form a submerged shelf, steep coasts,
   drowned saddles, beaches and detached rock. There is no coast radius
   about the origin. Horizontal scale applies to the basement before a
   single stream has been selected. Talus transfer and two passes of
   runoff, incision and deposition follow the initial inundation.
2. Priority flood and D8 route storms. Reverse least-cost drainage from
   **every** marine outfall finds perennial routes through fracture zones,
   including the work of cutting through sills. A catchment contributes
   area once. Springs compete over shared aquifers. A smoothed chain with
   increasing upstream stage yields alluvial terraces, parabolic channel
   cuts and depth-averaged downstream velocity. River power uses a measured
   16 m upstream reach and discharge. It is gross potential before losses.
3. Long-term soil values combine storm history, fines, wetness, sea spray,
   gradient and overbank exposure. Flood head dissipates across the banks
   and follows the descending terrain. It cannot carry the absolute stage
   of a high tributary across the entire coastal plain.
4. Sample dry deck-height coast vertices with a 36-bearing compass tied to
   the prevailing wind. Require an ocean-connected turning area for the
   hull, then the swept hull from 27 m out to its berth. Rank proposals by
   directional fetch, water depth, distance to freshwater, available
   power, dry bank area, grade, fertility, exposure and inland travel.
   The weather and geology vary independently. Geographic north is stored,
   so the local preference for arriving along +z never restricts the
   search to one geographic shore.
5. Before considering a town in each projected frame, measure contiguous
   dry bays on the actual 8 m valley grid. The central 56 × 94 m envelope
   must be dry. A bay needs all 25 vertices and all 40 cardinal grades
   inside its footprint. It has at least 0.35 m freeboard, no river and
   at most 48% longitudinal grade. Search the cardinal component connected
   to the center within 210 m. Require 1,200 bays (76,800 m²), extensive
   ground in several directions and room for an approach at the elder
   divide. Valley bearings use lower bays with transverse relief on each
   side at a 16 or 32 m scale. Opposing directions count only once.
   The valley workshop consumes the same test via
   `bays::connected(seed)` or `bays::on_terrain(|point| (height, wet))`.
   These are capacity measurements. The actual rings and paths belong to
   the valley compiler.
6. A survey window competes on measured bank area and haul effort while
   protecting at least 90 m of country beyond the connected bay edges.
   Screen the wheel along true river chainage, including its paddle sweep
   and dry mill foundation. A bridge must reduce a real journey among
   landing, mill and inland trade. A light must see the moving approach
   and at least one mapped shoal. Reserve a clear exit and test connected
   exterior, whole 68 × 40 m field options and space for a separate pond
   catchment. Test a 4 m wide loaded route onto the apron along the three
   lines of each strip, checking 48% longitudinal and 55% cross grades.
   A final whole-cell translation chooses the high point without
   resampling, grading or clipping the shelf.

## Interface and limits

The unweathered platform budget uses 76,800 m² of connected bays, a
90,000 m² countryside target and the 112 × 96 m port survey. Reserve one
fifth of gross land for inundation, slopes, disconnected spurs and the wall
apron. Measure vertices more than 35 cm above sea level. If the resulting
area is less than 221,940 m², resample the same geological field with a
uniform horizontal scale of √(221,940 / area) before storms or river
routing. This estimates gross space to within the lattice error. It does
not establish connectivity. `PLATFORM` records both measured areas and
the linear factor whenever this applies.

Retain the complete dry bay component. From the intake at (0, −42), test
the same component again with the fine yard removed. The preflight gate
and the first bay inland must both remain reachable. `INTAKE` counts this
second component. The normal origin search uses an 8 m pitch. If it cannot
place a port, `REFINE` logs the failed counts and the compiler checks every
2 m terrain alignment. If those bearings still fail, `INTERLEAVE` records
the fine-grid counts and the compiler surveys the full coast at 36 more
bearings offset by 5°. The new bearings use the 2 m origin search directly.
Changing the ship's frame rotates the bay grid on the original geographic
survey. This can leave different passes open between the works and the sea.

Each set of bearings is ranked independently. `coast.tsv` keeps the original
proposals first and appends the extra ones if the baseline needed them.
`REJECTIONS` counts each proposal once, using its final decision. The quay
closure applies to both sets in geographic metres. Reduced flow repeats the
coast survey using the changed discharge.

Block the connected reservation, the yard and an extra 8 m around both
**before** measuring exterior access from the village exit. The surveyed
bridge can connect its actual dry bearings. The known mill, wheel, market,
well and light occupy space. Count dry vertices outside town, allowing
48% slopes on cardinal edges. Any diagonal admitted by the habitat survey
also has both side vertices free and all four edge grades within that
limit. Its shortcuts affect travel cost only. Require 68,000 m² connected
and favor 90,000 m². Recheck entire prospective fields in the reached set
and the core and surrounding area of each prospective pond. Finished plots
and street grades are still unknown, so verify access again after building
the town. `--exterior` reads a checksummed inlet pack and compares the
available area with the same bridge closed and open, without rebaking.

`build_page(seed, bytes)` accepts the exact unsigned 64-bit key and appends
one page only on success. An unavailable key cannot silently select another
island. The center of the inland dry core is game (0,0).
`inlet::frame(seed).geographic(game_point)` and the inverse `.game(point)`
are rigid transforms. `.origin` is the source location of the game datum,
`.north` is true north in game coordinates. The town survey retains its own
`inlet::site(seed).origin`. All site points are in metres.

The 577 × 577 survey covers ±576 m on both axes in 2 m increments. The
public reader shares its triangle diagonal with the terrain mesh. Natural
height and stage resolve to 2 mm, velocities to 1 mm/s and each of the four
soil fractions to 1/63. A 32-vertex bitmap and population prefix index sparse
river stations. The 96-byte page header contains one exact key and eleven
points. The page is 1,923,779 bytes including a 32,768-station allowance.
At 38 keys the bank and checksum occupy 73,103,642 bytes of an 80 MB budget.
Only the compiled reader, site metadata and triangle sampling belong at
runtime. These headless measurements establish no GPU frame time.

`FRAME` reports the ID, game x/z for landing, town origin and exit, then
cart-accessible bounds (min/max x then min/max z), nearest point reached
by the load, connected area, center height above sea and intact upland
options. `RESERVE` reports connected bays, exterior m², minimum town gap,
the tested entrance, potential field centers and room for a separate pond
catchment. `CARGO` reports cardinal-grid route length from the exit to that
entrance and the count of non-collinear valley axes. It measures access
before later walls, planting and roads.
`REJECTIONS` counts earlier proposals in rank order by recorded rejection,
with columns for survey bounds, hull sweep, mill, crossing, well, market,
light, dry plots, inland reserve, countryside gap, gate access, exterior
area, farm and closure. Multiple headings and catchments can compete for
the same shoreline vertex.

## Sources and approximations

- [Cordonnier et al., uplift and fluvial erosion](https://doi.org/10.1111/cgf.12820)
  informed the separation of uplift and stream power. This implementation
  uses overlapping finite blocks and a bounded erosion step.
- [Barnes, Lehman and Mulla, Priority-Flood](https://arxiv.org/abs/1511.04463)
  and [RichDEM flow metrics](https://richdem.readthedocs.io/en/latest/flow_metrics.html)
  describe depression handling and steepest-downslope drainage. The
  perennial aquifer routing adds a separate least-work model.
- [Tarboton on flow directions](https://hydrology.usu.edu/dtarb/96wr03137.pdf)
  motivates checking for grid bias. Count wet samples near all eight
  compass axes in the original geographic frame, before harbor rotation.
  [Sylvester, Durkin and Covault on river migration](https://doi.org/10.1130/G45608.1)
  informed the bend treatment downstream of a change in curvature. This
  bake approximates lateral migration and keeps the channel tied to its
  catchment. The runtime water surface uses the resulting survey.
- [Šťava et al., hydraulic erosion](https://diglib.eg.org/items/60afda0c-a666-4df8-90dd-9b80afc554c2)
  informed the separation of slope failure and hydraulic erosion.
  Soil, weathering and storm magnitudes are artistic parameters.
- [USGS weighted wind fetch](https://www.usgs.gov/centers/upper-midwest-environmental-sciences-center/science/upper-mississippi-river-system-weighted)
  informed the directional shelter calculation. Reach is sampled to
  100 m over sixteen directions with a seeded prevailing wind.
- [US Department of Energy, hydropower](https://www.energy.gov/cmei/water/how-hydropower-works)
  describes the role of head and flow. The site test uses 9.81 × m³/s × m
  in gross kW. No turbine efficiency or live flood prediction is implied.
