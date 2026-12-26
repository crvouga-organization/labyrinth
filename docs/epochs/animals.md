# What can live here?

Begin with the harvest. A patch can feed only so many mouths, and only
some of their production can support hunters. Follow each hunter back
through actual prey to vegetation. This is the energy accounting idea in
[Lindeman's trophic dynamics](https://doi.org/10.2307/1930126). The field
guide describes fictional species. Its demand and the island's yields are
relative food units per survey period. Converting them to calories,
kill rates or real animal abundance would require field measurements.

Food alone cannot establish a population. A colony needs a suitable place
to rear young or shelter, compatible moisture, canopy and temperature, and
a way to get to fresh water. For example, a patch of flowers can feed bees
without providing a cavity or a bank for a nest. See the
[Xerces nesting guide](https://xerces.org/pollinator-conservation/nesting-resources)
and [Penn State's account of wild bee foraging](https://extension.psu.edu/orchard-pollination-wild-bees).
Use the island's vegetation, soil depth, rock, water and surviving ruins to
test the particular refuge. A failed test leaves that opportunity vacant.

Treat a nest or den as a centre for repeated journeys. Distance, gradient
and obstacles constrain both the catchment and the return. Ground traffic
can leave a visible path. A flying insect should not wear a road into the
soil. [Observed ungulate pathways](https://www.sciencedirect.com/science/article/abs/pii/S1616504712000523)
motivate looking at cover and water together. A route calculated on 4 m
survey samples is a planning approximation. It cannot resolve individual
branches, body contacts, seasonal movements or an animal's intentions.

## Trace and disproof

The creation worker reads the unoccupied land and first vegetation, then
repeats the calculation using the same land, regrowth and ruin surface.
Keep the two results separate. Work in geographic metres east and north,
centimetres for the stored bed and water surface, degrees Celsius for heat,
and fractions for canopy and moisture. The same earlier maps must produce
the same homes irrespective of the calling seed, camera or later town.

Record each group's population, supported refuge, feeding and drinking
cells, prey link and range. Preserve the routes as ordered corners from
home to resource and accumulate actual ground passages in the trail map.
Later builders and artists can read the same evidence. Live movement,
encounters and decisions belong to the simulation. This stage neither
spawns a chase nor promises a creature will be at home when visited.

Remove the food on a fixed survey and check for the loss of dependent
groups through the web. Keep the bed and water unchanged. Obstruct a
route on the ruin pass and check that no group uses the obstruction,
while the first survey stays intact. Check every accepted site's support,
every leg, the two food budgets and the bounds of each reference across
consecutive islands. Reproduce with
`./lab check world --epochs --seed 0 --count 20`.

## What one group represents

[FoodWeb](../../Assets/Labyrinth/World/FoodWeb.cs) reads the guide in
prey-first order. A feeding station has a limited crop of fruit, seeds,
leaves, nectar and litter. Grazing and rooting use the same leaf budget
as browse, and require grasses or plants rooted in soil respectively.
Pollinators need an actual open flowering herb. Each group reserves the
edible channels at one station and supports the whole number of animals
that its harvest can feed. This leaves the other channels for competitors.
Each fed group releases a quarter of its consumed food units as renewable
prey production. All of its hunters share that allowance. The quarter
share is a modelling assumption for this fictional food web.

Within one species, seek the richest station in feeding range over
reachable ground. Round each harvest down to sixteenths of a food unit.
For equal harvests, one point of cover offsets 0.8 m of travel to water
up to 204.7 m. A geographic cell index breaks remaining ties. A group
occupies one range and one unoccupied refuge in it. An animal on foot
needs at least the area of a disk with half the feeding radius, allowing
for a return trip. Swimmers need a stretch at least a quarter of the
radius long. These are minimum room tests. Fragmenting a large range can
sometimes leave separate viable groups on opposite sides of a wall.

A nest also needs time for the return. The survey and each mounted
[range](../../Assets/Labyrinth/Contracts/WildRange.cs) share the species'
walking pace in metres per second, waking hours, meal and pause lengths,
and 0.42 s for acceleration and braking on each leg. Measure the steps
over the grade to the dry bank. Rank suitable shelters by whether the
group can finish both return trips, only the food trip, or neither.
Compare cover, exposure and distance within the same class.

If even the best shelter cannot reach the richest plant harvest and
return in time, try the other available crops inside the original
territory. Test the path and area again from each candidate. Charge
the chosen harvest once and derive the population from its actual
yield. Without a viable alternative, retain the original search. A
predator still depends on its own prey. Queues, fitted crossings, heat
and later occupation can still delay or prevent visits.

A wood snail can cross less than a metre each way before sleeping.
Four metres separate adjacent samples. For a ground hollow sharing a
food sample, allow up to half the feeding reach towards a connected
neighbour with more shade and moisture, limited by the distance left
to water. Interpolate the entrance height along the same slope. With
no better side, keep the shelter and food together. This estimates a
crevice inside a sample. It adds no food to the survey. The original
sealed charts keep their recorded roots and paths.

[AnimalGround](../../Assets/Labyrinth/World/AnimalGround.cs) measures
temperature, moisture, canopy, cover, rooting surface and water at a
possible refuge. A hive needs a tree with a crown. Hollows and roosts
require a tree or a rock or masonry crevice. Burrows need dry diggable
soil. Reed beds need surviving reeds or sedges near water. A fish or
turtle can forage in a flood but needs a pool deep enough before the
flood. Most animals must reach nonmarine water with salt at most 32/255.
For marine fish and turtles, the water record denotes their own waters.
An exposed sea sample at exactly zero depth is still tidal. Seed 20
exposed a false inland reed bed on such a sounding. The audit compares
identical sedges beside equally productive ponds, changing only the
marine designation of one site.

After culling, [the batch](../../Assets/Labyrinth/Art/WildBatch.cs)
and [the survey picker](../../Assets/Labyrinth/Player/AtlasWildlife.cs)
fit the same visitor to the [moving sea](../../Assets/Labyrinth/Contracts/Sea/Waters.cs)
at the frame time in seconds. The authority owns the route, activity and
horizontal position. Dry feet, freshwater and the centres of submerged
fish keep their own support.

The [olive turtle](../../Assets/Labyrinth/Art/WildRidley.cs) is 84 cm
long. Its 63 cm shell is broadest near the shoulders. At rest in calm
water the crown stands 6.7 cm proud and the rim is 6.3 cm below the
surface. Five central plates, six pairs on the sides and the outer
band share one continuous skin. The shape and colour follow the
[NOAA olive ridley description](https://www.fisheries.noaa.gov/species/olive-ridley-turtle).
The paired shoulder sweep and delayed elbow recovery take cues from
[measurements of swimming green turtles](https://www.nature.com/articles/s41598-022-21459-y).
Stroke timing and joint angles are artistic approximations for this animal.

[The supporting water](../../Assets/Labyrinth/Rendering/Nature/Swimmers.cs)
samples swell and wind across the animal. At each point it blends the same
eight [wind samples](../../Assets/Labyrinth/Rendering/Nature/WaterTiles.cs)
as the rendered sea, including the pair of adjacent frames. The slope
tips the shell about its waterline. The unbroken shoulder of a wave carries
it and a thrown lip can wash over it. The continuous surface approximates the triangles
of the visible sea. On a shoal the belly settles on the local bed at a
draft of 14 cm. Each outstretched foreflipper tests the ground again
after the shoulder lifts, since the tip now reaches farther up the slope.
[The motion tests](../../tools/checks/Presentation/TurtleChecks.cs) reverse
the heading, change the wind, uncover a bank on one side and check the
same visible animal through the survey picker. Run
`./lab check presentation motion` to exercise both skin resolutions and
the moving-water batch.

[AnimalPaths](../../Assets/Labyrinth/World/AnimalPaths.cs) builds separate
links for walking, flight, shore travel, crawling and the two swimming
environments. A crab follows the bed even underwater. On seed 8, using
the level surface sent one across a 3.88 m drop to food. The audit now
checks the submerged grade and the height of the recorded corners.
It budgets 400 cm per axial step and 566 cm per diagonal. Every side of a
diagonal square must be passable. A wall, boulder or outcrop closes a
sample. Ground travel needs a grade at most 0.6 and debris below 192/255.
Swimming reserves 30% of the longest local guide body length as draft in
each water type. A walking animal stops where the last bank edge meets
water. The budget still includes the whole step. A dry round trip adds
twice the population times squared body length in metres, rounded to a
byte and saturated, to every visited dry sample. This contact proxy
leaves negligible wear for tiny insects. Flight and swimming add none.

## Gulls at work on the quay

[Researchers at Exeter](https://news-archive.exeter.ac.uk/2020/february/title_779427_en.html)
found that seeing a person handle food can inform a gull's choice.
A working fisher with a basket on the pier is a visible opportunity here.
The published resident pose supplies identity, load in kg, height, position,
heading and velocity. The market supplies the fisher's role. The flock
cannot inspect the goods inside and takes nothing out of the village.

The wicker rim is 41.4 cm across on a 1.72 m bearer. The hands close over
both ends even on a light errand. Weight still changes effort and gait.
A bird outside the view can use the same signal. It estimates the centre
of the moving hands from the measured stride. The 1.25 degree threshold
is a design choice, about 19 m in clear daylight at that size. Rain and
dusk shorten it. People, posts, ground and the pier rooms screen the load.
A conservative box encloses each pitched roof.

One gull at a time can call and approach an empty post. It checks the
flight and the carrier's direction, turning back if the perch fills.
It can remember the last visible bearing for 1.8 seconds. This short
memory lives with the rendered flock. A joining guest starts afresh.
Studio observes up to 30 seconds of actual village history on a roofed
pier before drawing the first picture.

Use `./lab check animals --quay --seed 7 --minutes 5` to follow two
landfalls. The check covers the loads in one view, puts a crew member
on the intended post in another and replays the village from a checkpoint.
It checks sight, calls, clearance, landings, allocations and unaffected
crows. A quiet port can go the whole watch without a visit.
`./lab check presentation day motion` checks both grips over different
heights, walking speeds and loads.

## Reading the records

* `AnimalCell.Home` and `Colony.Prey` are one-based entries in `Homes`.
  A resident keeps its own home cell. Elsewhere the strongest reachable
  use wins. Pressure falls with the travel remaining after a food trip
  and a return excursion. Insects, grazers and predators retain separate
  maxima. Ground wear also survives outside these territories.
* Match `Feature.Colony` by species subtype and precise geographic root.
  An arboreal home uses the tree root and its one-based site in the
  corresponding plant bank, including regrowth. The branch contact is
  resolved by the wildlife reader. Other homes use the surveyed node.
* Each colony site is followed by two ordered `Feature.Trail` polylines.
  Subtype 1 goes to food and 2 to water. Both include the root. A single
  point suffices when already at the resource. `Parent` on a trail is the
  one-based **colony site in this same site list**. `Source` names the
  resource cell, even when the endpoint lies on the dry bank. `From`
  identifies the surface used, plants first and ruins on recolonisation.
* Ancient access costs and stone weathering read first-pass traffic.
  Settlement reads the renewed ranges and traffic. Later clearing, grade
  changes or a new wall can interrupt an earlier trip. The live reader
  retains the reason a path stops.

The [offline audit](../../tools/checks/World/LayerAnimals.cs) reconstructs
both plant and prey balances, checks support and references, walks every
omitted step, and compares wear sample by sample. It repeats the renewed
survey with a different calling seed, closes a busy sample and removes
all plant yields in separate trials. The working budget is a few hundred
groups and about 500 KiB per bank. Check the actual archive separately
with `./lab check world --epochs --seed 7 --archive`.
