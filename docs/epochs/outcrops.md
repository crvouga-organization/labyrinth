# From a scar to a resting stone

## Principles

* Joint sets intersect to free angular blocks. Water reaches a corner from
  more faces than it reaches a flat surface. The corners retreat first.
  [The National Park Service at Joshua Tree](https://www.nps.gov/jotr/learn/nature/geologicformations.htm)
  describes both processes in granite. Retain broad joint faces on coherent
  blocks and cut back the exposed edges preferentially.
* [Utah Geological Survey on rockfalls](https://geology.utah.gov/hazards/landslides/rockfalls/)
  distinguishes a steep source, descent and talus at the toe. A fall carries
  the source mineral onto a different substrate. In a stream abrasion can
  round corners well before it shortens a long axis, as
  [Domokos and colleagues measured](https://journals.plos.org/plosone/article?id=10.1371/journal.pone.0088657).
  Separate transport history from the depth of the present water.
* Water enlarges joints and bedding contacts in soluble stone. A passage
  that grows wider can capture flow from smaller passages.
  [The National Park Service](https://www.nps.gov/subjects/caves/solution-caves.htm)
  describes the role of head, fractures, flow and scour.
  [Self-Organized Permeability in Carbonate Aquifers](https://doi.org/10.1111/j.1745-6584.2009.00551.x)
  motivates competition among outlets on a shared limestone face.

## Decisions and limits

Use the bare [land survey](land.md) in geographic metres. Retain the
source and receiver, their heights above datum, eroded centimetres, rock
type and resistance, contributing area at 16 m² per node, the descent
bearing and the fall across the slope. Only these observations can move
a block or cut a recess. A change in seasonal rain can alter the patina.
It cannot move the stone. A later quarry can consume a recorded stone.

Resolve the bearing, root, half-span and height in the creation worker.
Keep each footprint inside its supporting half-cell and retain the
original source even when the centre moves between soundings. Fit the
same indexed fractures for sight, excavation, movement, physics and the
visible surface. Base shading follows actual ground contact. Distinguish
source bedding, weathered joint edges and staining where water gathers.
Keep historical contacts on earlier charts. No new live state, texture
library or stream of random placements is needed.

Resolve competing dry lips **before** admitting falls and roots. Account
for cover across the rear of the vault, free room along its approach,
and a pillar of intact stone. Keep the winning recess accessible both
ways. Its ceiling and walls are a cut through the measured ground.
Surface catchment is a proxy for recharge. This bounded model cannot
infer fracture ages, groundwater chemistry or a deeper cave system.
Joint spacing and shape are game approximations at four-metre resolution.

## How to challenge it

Run `./lab check world --epochs --seed 0 --count 20`, then repeat with
`--archive` for 11, 14, 32 and 11051827116961782724 and an unseen seed.
Check unique roots, bounds, slope, source material, support, shared
facets, mineral response, a loaded approach, headroom, rear cover and
separation. Change just one source on a fixed survey. Replacing limestone
with granite must remove its mouth and leave distant sites fixed.
Compare the same rock after changing its resistance. Check unrelated
heights and the original chart stay fixed.

Compare equal daylight views at the same positions. Include the row of
fall blocks on 11 and the grouped openings on 14 and 11051827116961782724.
Report the number of distinct normalised profiles, closest pair, repeated
spacing, inaccessible mouths and the worst disagreement in metres.
Keep fitted mesh counts and creation time separate from player frame
time. A Mesa study cannot verify the M5 target or engine contacts.

## What the compiler keeps

* A fractured ledge takes its long axis from the strike across the slope.
  For a fall, trace at most four downhill edges from the bare scar. The
  receiver slope, incoming direction, transverse slope, drop in metres
  and soil depth determine the stopping point. Bound the radius with the
  volume stripped at the source. For overlapping falls from neighbouring
  scar cells compare drop × radius² × height, a proxy for impact energy
  at equal density. Adjacent scar cells can measure the same slip.
  Count them together when the falls run within about 24 degrees of one
  another, maintain their lateral order and reach the same toe within
  six metres. An energy maximum can retain an intact block. Its weaker
  neighbours confined on both sides grind down to fines, while a free
  shoulder can shed a thinner, deflected chip. Two arrivals competing
  for one root leave only the stronger block. Recheck each displaced
  footprint for support. Treating a slip as local keeps distant changes
  from cascading along an entire escarpment.
* A river deposit requires a loss of stream power. Sample the submerged
  footing and use flow and change in direction to fit its size and
  bearing. A tip may break the water surface. Abrasion cuts a second
  bevel where two joint faces meet. A thinly bedded source produces a
  narrower fragment. Exposure and fall height alter corner retreat.
* For a recess estimate recharge with the square root of the contributing
  area in cells. Multiply by head gradient, half-span and clearance.
  Compare this relative discharge across nearby candidates before opening
  any of them. The search distance includes both depths plus three
  half-spans from each. Keep a local maximum. Check the dry approach on
  three tracks, then cover across three transverse sections one metre
  apart. The crossing slopes tilt the vault, throw the shoulders apart
  and narrow the rear with two additional planes. Blend the outer floor
  back into the intact bank at each shoulder.

The chart records each site in geographic metres with its original
source, process and mineral. `IslandAtlas.JointedRock` selects the
contact rule. `IslandRelief` fits the indexed upper hull and buried heels
to the occupied bank. The same plan serves the quarry and excavation.
House foundations, thresholds, passages and animal movements can
therefore reject a projecting corner. The roof is the minimum height
of the upper planes at a point. Expand the supporting planes for a
passing body, clip an entire animal stride against them, and retain
a conservative margin at sharp corners. The occupied player collider,
visible rock, line of sight and foot contacts use the resulting facets.
Exposure, wetness, elevation above the fitted bed and source bedding
control staining. Face angles weight normal blending on abraded edges.
No surface is regenerated during motion.

The offline check caps one block at 84 triangles and permits at most
3 mm of roof disagreement at vertices and centroids. It checks heels,
doors and the loaded road, sweeps 65 positions per approach to within
54 cm of the rear, checks sight both ways, and changes the resistance of
one source without moving its site. Include `--coast` for fitted vertex,
winding and chunk checks. The old mineral-only profiles remain active on
earlier charts. Sampled dry footing and cover are finite tests of the
height field. The survey models a shallow recess at a soluble face and
makes no claim about passage connectivity below it.

## Offline survey

The trial on the `a2596ff` banks used consecutive seeds 0 through 19
and 32, 33, 67, 11051827116961782724, 18446744073709551615, 4294967296
and 97133660481176983. The earlier survey used `dd63f2f`. Changes in
which sites survive occupation also reflect intervening settlement and
bank revisions. The comparison samples the actual mounted profiles in
their own axes. At 24 bearings, measure radius and five roof ordinates
from centre to edge. Divide by site radius and height respectively.
Group observations within 0.001 on all 144 channels.

| Measurement over 27 occupied islands | Earlier survey | Individual falls | Shared slips |
|---|---:|---:|---:|
| Exposed blocks | 2,076 | 2,236 | 1,728 |
| Distinct profiles | 7 | 2,236 | 1,728 |
| Triangles across all blocks | 116,256 | 104,563 | 80,792 |
| Fallen pairs within 2 mm of 4 m apart | 284 | 6 | 1 |
| Fallen pairs within 15 cm of 4 m apart | 433 | 305 | 7 |
| Four-stone windows within 15 cm of 4 m grid | 86 | 21 | 0 |
| Dry recesses | 28 | 17 | 17 |
| Closest two mouths on one island | 4.00 m | 24.86 m | 24.86 m |

The individual falls on `225c418` passed the profile check. Looking
along the slope on 1, 11 and 32 revealed near-regular ranks, including
a shrub behind each block on 1. A single slip now yields a core and
possible edge chips. The new check rejects a run of four fallen blocks
at 4 m pitch within 15 cm of the same geographic grid, in either
direction. It finds no such run in these 27 surveys. This is a test
of the output. The release rule never consults a pattern detector.

The closest pair in shape was sites 37 and 36 on 0, with a maximum
channel difference of 0.01529. On 0 through 19 the 1,221 exposed blocks
passed the shared contact tests. The worst roof difference was 0.206 mm
on 13. All ten recesses cleared the sampled approach, with 1.832 m least
headroom on 14. Reading the earlier seed 13 chart preserved its exact
bytes, 117 exposed profiles and three cave sections.

Hold `a2596ff` fixed and change only the slip rule on 1, 3, 7, 8, 11,
32 and 67. At the original 454 exposed fall centres, the sailor contact
predicate now blocks 217. Sweep a 3.2 m transverse walk through each of
those original positions with the mounted pedestrian query and a
sailor’s radius. Check water every 20 cm. The number of dry crossings
passable both ways rises from zero to 187. Arrival positions, road
lengths to a millimetre and house counts stay fixed. This measures local
access, without inferring a connected route. A separate two-island trip
on 7 and 8 replays 33,810 steps with the same cargo and checkpoints and
returns after both nights.

Two failures remain useful controls. A wider run found the same 0.345 m
road step on 93 with either slip rule at this revision. Reducing the
number of rock roots on 1 exposed a long coarse ground triangle outside
the fitted rock patch. Keep both for the road and ground owners.

The local review gallery `overhaul/outcrops-01` keeps the offline camera
positions, survey traces, command scripts and matched Mesa studies.
The aperture and dry footing checks exercise geometry. Engine movement
and sustained player frame time require a separate play run.
