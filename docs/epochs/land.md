# Land before habitation

Start with a north-up section through the bare island. The same bed must
support a tree, a foot, a wheel race and a cliff. A harbour candidate can
fail on that bed. It cannot move the river. The creation worker owns this
survey until it hands the immutable land map to the first plant community.
Weather and people subsequently act on the chart. Mounting an old chart
must never run these rules.

## Build the rock

* A bent uplift belt, displaced spurs and a slipping fault set relief and
  expose layers at different heights. Erosion cuts weak interbeds faster
  than resistant caps. The same material that survives as a ledge should
  supply the fragments below it. See the [USGS account of differential
  erosion and coastal relief](https://pubs.usgs.gov/of/2003/of03-337/morphology.html).
* Where a fracture admits magma, repeated flows and ash build flanks around
  a vent. A crater can collect water. Its rim must exist in the measured
  section before it appears on a map. The [USGS description of volcanic
  forms](https://www.usgs.gov/programs/VHP/about-volcanoes) informs the
  distinction between mobile lava and loose ejecta. Volcanic supply,
  structural dimensions, dips, grain, wind and climate are seed inputs.
  No draw chooses a finished feature or its position.
* Scarps shed material when relief exceeds what the exposed rock can hold.
  Follow the descent to a place that can arrest the block and retain the
  source face. A river can leave coarse material where transport slackens.
  [The Utah Geological Survey](https://geology.utah.gov/hazards/landslides/rockfalls/)
  describes detachment, weathering and accumulations at the foot of a cliff.
  A bare hillside alone cannot supply a boulder.
* Water entering a soluble bed can enlarge fractures. Look for a head
  difference, a limestone exposure, downhill access and sufficient rock
  over the opening. See [USGS on karst aquifers](https://www.usgs.gov/mission-areas/water-resources/science/karst-aquifers)
  and [NPS on solution caves](https://www.nps.gov/subjects/caves/solution-caves.htm).
  A cavern record describes a supported recess. A single height field
  cannot represent a walkable passage below a second floor.

## Follow the water

Survey nodes are 4 m apart. Heights and water stages are centimetres above
the game datum. `LandCell.Height` and site `Y` are metres in that same frame.
`Harbor.Sea` is −6.18 m. Compare every plant's elevation limits to
`cell.Height - Harbor.Sea`, in metres **above sea level**. For example, a
coastal plant at deck height grows 0.74 m above the sea. Establish the
connected sea first. Flood inland in order
of increasing spill elevation, retaining the actual bed below each pool.
Use the steepest descent per metre and resolve ties toward an earlier
outlet. Accumulate contributing area upstream to downstream, at 16 m² per
node. A standing basin has a common stage and zero current. A moving reach
needs a positive drop and a receiver that leads to open water. The method
follows [Barnes, Lehman and Mulla on Priority-Flood](https://arxiv.org/abs/1511.04463).

Each node has six neighbours joined by edges of the terrain triangles.
The missing diagonal biases flow on a broad slope. Inspired by
[Tarboton's triangular facets](https://hydrology.usu.edu/taudem/taudem5/help/DInfinityFlowDirections.html),
compare a turn around the corner with a straight run. Both legs must
descend. The shallower leg limits the effective grade, so a large fall
beyond a sill cannot pull water across it. Store one immediate receiver
per node. Only connected sea has receiver −1. Inside a pool, receivers
describe the spill path even where the surface is level. On dry banks
the stage lies below the bed to interpolate the waterline. Use the
greater of stage and bed for hydraulic head.

At 360 contributing nodes (5,760 m²), the channel cuts into its bed.
Only a positive fall drives a current. Connected standing water at one
stage covers at least 640 m² for a lake. Smaller basins are ponds.

Approximate storm power by the square root of accumulated runoff times
gradient. Resistance limits detachment. Move the load along the drainage
graph, leave sediment as carrying capacity falls, then measure drainage
again. [Shobe, Tucker and Barnhart](https://gmd.copernicus.org/articles/10/4577/2017/)
distinguish detachment, transport and deposition. Two bounded weathering
passes approximate long-term processes. The model does not solve a
continuous sediment column or assign geological ages. Seasonal rain in
millimetres changes current and soil water after this work. The chart
stores each east and north current component in units of 0.025 m/s.

Measure shelter against surrounding relief and the reach of open sea.
A low, sheltered bank can retain sand while an exposed promontory loses
it. [USGS on pocket beaches](https://pubs.usgs.gov/circ/c1075/types.html)
and [wave action](https://pubs.usgs.gov/of/2003/of03-337/waves.html)
inform that distinction. Salt follows the sea and spray inland. Fresh
standing water can saturate a bank without salting it. Poor drainage on
low ground permits marsh.

## Hand over the survey

Report grade in thousandths of rise per run, rootable depth in centimetres,
temperature in tenths of a degree Celsius and other fractions from 0 to
255. Use slope, aspect and the terrain horizon for available light, informed
by [the GRASS solar model](https://grass.osgeo.org/grass-stable/manuals/r.sun.html).
Light is a relative exposure, wind a shelter-adjusted fraction and salt a
relative marine influence. These are inputs to succession, habitat, soil
and settlement suitability. Neither vegetation nor a later road gets to
define its own substrate. Art and movement use the same measured heights.
Discrete sites retain geographic support, extent, direction, material,
process and source cell. Resolve overlapping roots before handoff.

* The grade uses the steepest of eight neighbouring bed slopes. Three
  sun directions sample the horizon at 4, 8, 16, 32 and 64 m. Upwind
  relief reduces wind. Sea fetch and the distribution of land around
  the shore distinguish sheltered bays from exposed headlands. These
  are local measures, so a small islet can also have a headland.
* A spring requires an upstream permeable bed without surface inflow.
  A river boulder requires a resistant upstream bed, a drop in transport
  power to less than 42% and a submerged footprint. A fallen block
  descends from a weathered scarp to a supported dry toe within four
  edges. Its volume is bounded by a quarter of the stripped source.
* A cavern's `At` and `Y` mark the dry lip. `Direction` points outward
  from the limestone `Source`. Use the horizontal distance to the source
  centre for throat length. The open approach extends in front of the
  lip. `Radius` is the maximum half-span and `Height` the clearance above
  the axis. At the rear, three cross sections with seven samples each
  require at least 1.90 m of clearance plus 0.55 m and 30% of the radius
  in rock cover. Reserve both cells and at least 0.70 m between openings.
  [Outcrops](outcrops.md) describes competing outlets and the occupied
  section shared by the cut, walking surface, sight and lining.

The survey estimates seepage from rock and catchment. It has no evolving
groundwater table. Incision, exported fines and coarse fragments are
estimates, so the chart cannot give a closed sediment budget.

## Falsification

Run `./lab check world --epochs --seed 0 --count 20` and compare the bare
outlines with `./lab check world --stage coast --seed 0 --count 20` at
equal metres per pixel, north up. Keep failures and the closest pair.
Trace receivers, recompute contributing area, check the level of adjoining
still water and test each site's support and separation. Halve seasonal
rain on the same seed. Flow and moisture should fall while rock, bed,
catchment and spill heights stay fixed. Change the long-term runoff input
separately. Erosion and deposition should respond on the same uplift.
Report creation time separately from these offline checks. The two complete
landfalls together have a 20 second budget.

For the site test, replace a soluble source with granite and refit the
same survey. Its recess must disappear while distant sites stay fixed.
The plant test covers a coastal elevation interval and established roots.
The bend test raises one leg of a synthetic descent to form a sill.

## Reproduce the comparisons

Run in an independent source export. Supply the path of a previously
saved 7/8 chart for the last command.

```sh
./lab verify --contracts
python3 -B tools/assemblies/check.py
./lab check world --stage coast --seed 0 --count 20
./lab check world --epochs --seed 0 --count 20
for seed in 43 82 89 104 4294967296
do
    ./lab check world --epochs --seed "$seed" --archive
done
./lab check world --sweep --sight
./lab check journey --seed 7 --actions --replay --overnight
./lab check world --seed 7 --mount "$OLD_CHART"
```

In the first-scale survey of seeds 0–19, the closest bare outlines were
10 and 19 at 68.49% overlap. Seed 5 had no viable first-scale landing.
The same twenty bare surveys contained 31 stream junctions, 12 supported
recesses, 54 springs, 848 fallen blocks and 35 river boulders. In the
seed 43 comparison from `48d8302` to `031725f`, the same point on the
western reach gained contributing area from 3,056 to 6,448 m² and went
from dry to 0.51 m deep. The later mill could use that reach. No settlement
location enters the routing rule.

The original workshop with the revised land passed 58 distinct island
and sightline checks. The integrated export at `12cee2d` passed the
twenty consecutive epoch checks and the five archive cases above,
including seed 82 after measured failures at the smaller scales. The
original 7/8 chart mounted with its original digest. These are offline
measurements. They do not measure player frame time or live contacts.

## Bank facets and the quay

A stream links elevations across the landscape. Connecting survey points
by a single diagonal everywhere can turn a diagonal channel into a row of
right angles. Use the surveyed thalweg as a line of constraint. This is a
small fixed-grid adaptation of the use of terrain breaklines in the
[HEC-GeoRAS terrain guidance](https://www.hec.usace.army.mil/software/hec-georas/documentation/HEC-GeoRAS42_UsersManual.pdf#page=49).
There is no new fluid simulation when a player joins.

A reach may follow the other diagonal if two consecutive wet receiver
edges cross a tile by one corner. Preserve those two edges. Require a dry
catchment on the far bank. Let the adjacent dry shoulders meet across
the same diagonal where the previous split would introduce a new kink.
A zero-depth tidal outlet still belongs to the sea. Without a measured
reach keep the old division. Terrain, light, currents and roots must
read the same three vertices. Every survey height, water stage and
downstream pointer is unchanged.

The field test for seed 3 follows geographic cells 39378 to 37617. Across
401 sections in the middle 16 metres, the earlier shore oscillated by up
to 1.41 m from the reach axis. In the fitted trial the midpoint stayed
within 1 cm and the wet width was 5.42–5.46 m. This smooths small bends
with little space for lateral erosion. The rule does not predict meanders.
Changing just the second receiver in the synthetic test removes the new
connection and preserves all four measured elevations.

Before accepting a berth, compare the entire rotated pier with the water
sheet. A plane over a clipped triangle reaches its high point at a vertex.
Check the corners, interior soundings and intersections of the four edges
with both families of survey diagonals and the grid lines. Allow 17 cm
for the timber plus 1 cm for tolerance. A second check in boat coordinates
samples the occupied pier at 10 cm spacing. On 45, 0.139 square metres
of quay had sat under water. Rejecting the exposed head of the pier moved
the landing within the bay.

Run `./lab check world --epochs --seed 0 --count 40 --archive`. The
cross-bank bits are derived when the new recipe reads the same receiver
bank. The check compares all of them in each pair. Earlier charts keep
their archived split, wall validation and clearance rules.

## Relief across the survey grid

A sailor follows the surface in the chart. The view uses an indexed mesh
in the boat frame. A ridge can pass through the middle of a face whose
three corners all agree with the chart. The larger the difference between
the two slopes, the further the apparent ground slips from the boot.

The refinement follows two published ideas. Measure vertical residuals
against the source height field as in [Garland and Heckbert, 1995](https://www.cs.cmu.edu/~garland/scape/scape.pdf).
Keep a conforming split across neighbouring triangles, a constraint also
used by [Duchaineau et al., 1997](https://ieeexplore.ieee.org/abstract/document/663860).
Here each decision belongs to an undirected edge at island fit time.
Camera position and travel have no input.

1. On jointed surveys, transform the two endpoints back to geography.
   Check where the edge crosses four-metre sample rows, columns and the
   two possible diagonals. Check the middle of an otherwise unbroken
   edge as well. Use the occupied surface, including local grading.
2. Above 46 mm of error, sample the terrain again at a shared midpoint
   or quarter point and split the incident faces. Keep the new point
   collinear on the 1/1024 m grid and use the shorter interior connection
   when two sides split. Repeat down to short edges of 13 cm or the limit
   of exact subdivision. The trigger measures sampled error. Unsampled peaks can differ.
3. Keep the original coarse relief in deep water. Fit the shallow sheet,
   banks, hollow cuts, rock contacts and planting against the resulting
   faces. The survey, hydraulic levels, routes and saved bytes stay fixed.

Run `./lab check world --epochs --coast --seed 0 --count 20` for the
open-country comparison. A rotated synthetic ridge adds 4,225 independent
quarter-metre checks against the final faces. The ordinary check at dry
nodes and offsets of two metres now fails at 15 cm, down from 1.6 m.
The occupied shore can still sit lower under the pier. Keep this in the
measurements. A second control in the ingredient checks visits a low
flower. On earlier terrain only the visit refines the hollow. The new
fit exposes its head in both cases. The distant bed must match throughout.

## Where the river crosses the last bar

An incised channel used to end as soon as the drainage graph reached
connected sea. Even a one-centimetre shoal counted. Water still flowed
downhill but could lose almost its whole cross-section in the last metre.
[Leopold and Maddock](https://pubs.usgs.gov/publication/pp252) relate
river geometry to discharge. [Fagherazzi and colleagues](https://agupubs.onlinelibrary.wiley.com/doi/full/10.1002/2014RG000451)
describe the competition between mouth-bar growth and erosion around an
outflow. We borrow the direction and spreading of the jet. This is a
fixed formation rule. It has no sediment budget or moving tide.

On the final downhill edge, use the channel depth already cut by the
upstream catchment. Retain at least 61% of it at the receiving sea node.
The fraction grows with the square root of the head gradient and falls
with the receiving bed's resistance. Hard rock attenuates that increase
by up to 64%. Keep the bed at least one centimetre below the last channel
bed. Lower an existing bar only where it would otherwise obstruct this
section.

A jet can scour neighbouring sea nodes in the forward half-plane. Reduce depth
by the squared alignment with the current and divide by the ratio of
spread to original section. Allow 19 cm of spread per metre. Use the
deepest cut where jets meet. The coefficients are modelling choices at
a four-metre spacing. Keep inland beds, contributing area, receivers and
the water surface fixed. The cutting rule never reads a boat, bridge,
village or route. Plants and the navigable coast see the result through
the usual survey. Returning crews keep their chart.

Run `./lab check world --epochs --seed 0 --count 20 --archive --coast`.
The small basin in the bank checks varies drainage area, slope and
resistance independently, checks the wet section and leaves a cross-stream
control and the distant bed intact. The land check follows every running
channel into the sea.

Across the first twenty scale-zero surveys we followed 211 final edges.
At 21 stations along each edge, probe every 25 mm up to five metres each
side until depth falls to 4 mm. The median narrowest connected width
grew from 3.40 to 4.00 m. The worst grew from zero to 1.825 m. On 2
the receiver at 49540 deepened from 1 to 42 cm and the minimum width
rose from 0.15 to 2.00 m. On 3 at 37264 the equivalents were 1 to 49 cm
and 0.325 to 3.85 m. The straight reach farther inland on 3 stayed straight.

Across 37 occupied surveys on the same scales, 388 of 4,610,533
soundings deepened, all at sea. Six began holding water. No rock,
resistance, inland bed, stage, catchment, flow vector, survey diagonal
or receiver changed. Of 403 final edges, 149 met a level or higher bed
and 243 met a receiver less than five centimetres deep before the change.
Neither condition remained. Four landings moved and five freight routes
changed. On 20, a bank that had failed the dry crossing test became
viable. The accepted landing moved 491 m and its road shortened from
858.75 to 554.13 m. The 850 rejected offers in both runs include changed
sequences on twelve surveys. Count failures as well as successes when
comparing later founding rules.

## A steep return at a common edge

A narrow strip of cliff can turn away from the slope on its other side.
Averaging the two directions and then tilting the result until it faces
both surfaces can point the broad face up at the sky. This happened on
7 at (568, 96). A triangle with less than 0.001 m² of plan area changed
the light on a face two metres across.

Keep the measured slope wherever it faces the triangle. At a corner that
would face away, use that triangle's own normal on a copy of the corner.
This uses the [face corner convention in Blender](https://projects.blender.org/blender/blender/issues/93551).
The two sides share their exact position and water level. Place chips
using the original support. The new normal can change how much sky the
nearby stone blocks, which in turn changes the baked shade there.

The ingredient consumer adds a one-millimetre fold beside a sloping bank.
The slope must keep its lighting, both sides must face out and no gap in
the bed or split in stage is allowed. Across 27 paired offline studies
this added 13,157 vertices to 6,940,678 and left all 13,718,405 triangles
in place. Among the 679,022 steep faces with at least 0.09 m² of plan area
and upward component at most 0.8, 1,188 had a mean normal with upward
component over 0.99 before the change and 961 afterwards. All 27 position,
material, colour and water-depth comparisons matched with the local
rock shading disabled. With shading active, colours differed on 17.
Eight paired software views of 7 had identical depth, water coverage
and stencil. Check this again on the device with the final planting.
