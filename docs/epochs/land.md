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
