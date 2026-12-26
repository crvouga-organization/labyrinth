# Vegetation at walking height

## What can grow here

The ecology pass owns establishment, competition, dispersal and food.
The art pass reads the surviving community. This separation follows
[Deussen and colleagues](https://www.algorithmicbotany.org/papers/ecosys.sig98.html),
who fit representative organs to simulated plants. The procedural shapes
and masks in the workshop are original. No external media are required.

* A tree invests in the side of its crown with available light. Adjacent
  trees and exposure constrain its habit. Scarce resources near the
  [upper forest margin](https://www.nps.gov/olym/learn/nature/subalpine-forests.htm)
  favour short, wind-shaped crowns. Use the measured stand and the
  [local light response](https://www.algorithmicbotany.org/papers/selforg.sig2009.html)
  to shape the transition.
* Leaves and small branches overlap and shade lower layers. The
  [UVAFME growth model](https://uvafme.github.io/modelDescription/) connects
  available light, soil water and temperature to growth and litter return.
  Here the ecology map supplies the canopy, light and litter fractions.
  A meadow is the joined cover of its actual grasses and flowers.
* [Water depth, salinity and slope](https://repository.library.noaa.gov/view/noaa/439/noaa_439_DS2.pdf#page=601)
  shape distinct bands along a bank. Reed blades emerge from the bed.
  [Lily rhizomes](https://fermanagh.bsbi.org/nymphaea-alba-l) root in shallow,
  quiet water. Their notched pads lie at the water surface, with flowers on
  separate stalks.
* [Ivy on old masonry](https://www.communities-ni.gov.uk/sites/default/files/publications/doe/dealing-with-vegetation-historic-masonry-monuments.pdf#page=5)
  needs a continuous path up a supporting face. A wall in a nearby cell
  cannot hold a suspended runner. Retained moisture and shelter allow
  moss on exposed rock and broken stone.

## From map to mesh

Positions are metres east and north on the geographic survey. A 64 m tile
owns roots on its west and south edges. Read the adjacent 4 m samples
across its borders before choosing the growth direction. Use the measured
root for ownership. A branch can overhang the neighbouring tile. The
neighbour never emits another copy. Translate points and rotate directions
once into the mounted frame. Distances and heights stay in metres.

Use the plant layer before building and the new growth layer after decay.
Settlement can clear the latter locally. Stable species IDs refer to the
field guide. Each detailed clump must retain the stratum, competition or
donor cell, wetness or light and its actual support. Soil plants sit on the
rendered ground triangle. Quiet-water leaves use the interpolated stage.
The resting surface excludes live wave motion. Art does not add stems to
the chart, change food yields, move collision or close a doorway.

Each surveyed trunk still standing after [door
clearance](../../Assets/Labyrinth/Contracts/Woods/Glades.cs) owns a
[planned fan](../../Assets/Labyrinth/Contracts/RootFan.cs). At mounting,
fit the individual buttresses and mangrove stilts to the bank beneath
their knees and tips. Stone or a lane can suppress an arm. The planned
footprint remains a conservative clearance for travel. Palms have no
buttresses. Young recruits keep the fluted foot of their shared trunk.
The fitted arms use the local moisture and herbarium colour within the
dry bark hue of the trunk. [Finishes](../../Assets/Labyrinth/Rendering/Finishes.cs)
reads those hues on ground-level bark before rain or sunlight, from
yellow beech through brown oak to red pine. The same colours on sawn
wood still take plank or paint textures. The patch casts no separate
shadow. The game and Studio drop it more than 75 m from its nearest extent.
Regional charts keep that species through each season. On earlier charts
the roots keep the surveyed bark even when a frozen run changes the
crown and trunk above them. The shared island geometry outlives the run.

The [mounted tree reader](../../Assets/Labyrinth/Rendering/Nature/Trees/Forest.cs)
keeps the crown, branches and stem of the original ingredient. Only
the free-standing sample carries the generic roots at the end of the
close mesh. A duplicate root there could hide a visiting animal even
when it had reached a clear feeding spot. [The district
checks](../../tools/checks/District/PlantChecks.cs) compare those levels,
then add a stem at a tile edge and verify its root tips against the same
fan while the other trees stay fixed.

Near a working pier, the [sounded strips](../../Assets/Labyrinth/Contracts/Fairway.cs)
also reserve the outside of the launch's turn for both crossings. Each
strip encloses the projected half-length and half-beam of the changing
boat pose. The ship, side boarding gap and timber frontage have their own
footprints. Use the full radius of a crown or moving leaf when checking
these margins. Centreline launches keep their original clearances.

Fit details at creation or loading time. A moving camera must never
reseed a community. Keep stems and wood opaque. Group the flexible tips
in shared foliage batches with the existing [crossed leaf masks](https://developer.nvidia.com/gpugems/gpugems/part-i-natural-effects/chapter-7-rendering-countless-blades-waving-grass).
The masks approximate groups of blades, and the treatment of light
assumes that the recorded stand represents the growing season.

## Ground seen from the boat and on foot

On a regional chart [ground samples](../../Assets/Labyrinth/Art/GroundFacts.cs)
follow the triangle of the surveyed bank for soil depth in centimetres,
temperature in °C, salt, sun, exposure and the share of bank or broken
rock. Between 4 m survey nodes blend the renewed cover and light, retained
dampness, grazing pressure, trails, traffic and clearance. A clearing loses
its litter. The crowns left standing in this run still cast shade.

The [ground cover](../../Assets/Labyrinth/Rendering/Nature/RegionalCover.cs)
uses these fractions together with the fitted surface, water depth in
metres and current in metres per second. A strong flow scours rushes from
its bed. The damp shoulder can still carry sedges and willow. Thrift and
saltberry occupy the sand above the strand line. Pebbles accumulate on
shallow soils and scree. A shaded, warm stand favours glossy undergrowth.
Higher wind or less light changes the surviving shoots. Animal pressure
and clearing shorten grass where land has actually been used. No camera
or guest supplies these facts.

The little plants between measured colonies suggest the growth that a
4 m quadrat can hold. They supply no extra food or colliders. Surveyed
pollination contacts retain their own stem. A narrow paving joint may
carry the stem while its runners occupy soil beside it. Each shrub spray
starts on the ground or at a fork in a supporting stem and sways in phase
with that stem. These are approximations of groups of leaves. The brush
and grass textures reuse the existing painted pages and map channels.

The browser draws the three succulent herbs from the occupied survey.
At each offset, check salinity, moisture, temperature, light, grade and
rooting support again in the receiving cell. Check water at the actual
resting point of every displaced shoot. A fern can overhang the bank.
Its roots cannot sit in a stream. Glass saltwort tolerates up to 14 cm
of standing water in its field guide range.

The [folded leaves and stems](../../Assets/Labyrinth/Rendering/Nature/CoverSucculents.cs)
use a shared bend at each joint. The rosette's fleshy crown borrows the
shape of [coastal Dudleya](https://ucanr.edu/site/mg-sonoma/succulents).
Beach fig follows the trailing habit of
[iceplant](https://wric.ucdavis.edu/information/natural%20areas/wr_C/Carpobrotus.pdf#page=1).
Glass saltwort takes its paired branching joints from
[glasswort](https://pubs.usgs.gov/rp/0093/report.pdf#page=64).
The skin byte distinguishes painted cards, solid leaves and wrack.
At both detail levels the solid leaves carry linear colour where a card
would have texture coordinates and a leaf age.

## Meadow seed

On charts with `StandHistory`, read the grass species, surviving cover and
edible yield at each four-metre sample. The fine turf remains continuous. Where
a crop can mature, [standing stems](../../Assets/Labyrinth/Rendering/Nature/CoverHarvest.cs)
must pass the species' soil, water, temperature and light checks again
at the root. Up to four younger shoots can share the mature plant’s
sample if they each pass the same tests. Flood, farm rows, courtyard
clearances, traffic and grazing can shorten or remove the stand.
Older charts keep the original turf. No new obstacle or food inventory
is created.

Use the same [ordinary feeding visit](../../Assets/Labyrinth/Contracts/WildRange.cs)
as the animals. The first visitor must have time to feed, including its
reserved departure and return before sleep. Closing the trail or taking
too long can leave only a search. Once at mounting, read that visit for
each eligible grass or seed eater. Keep a visible shoot within its patch
radius of the feeding point, up to 36 cm. This represents standing seed
near a foraging spot. It approximates the footprint of a living clump
and fallen seed, with no claim of a particular stalk touching a mouth.
The survey records past use. A live interruption affects the animal and
does not regenerate its surroundings.

The [two growth forms](../../Assets/Labyrinth/Rendering/Nature/CoverMeadow.cs)
use loose heads with hanging grains on short grasses and upright plumes
on taller ones. The shape and contrast between reproductive growth and
leafy pasture draw on [Minnesota Extension's forage guide](https://extension.umn.edu/agriculture/crop-production/forages/forage-grasses-for-pasture-and-hay).
Four near stems share one wind phase. The first two stems carry
through to the distance. Budget 48 triangles up close and eight farther
away, with no shadow pass. The cover check follows the first wildlife
slot at one-second intervals across the day and compares feeding points
with the fitted grass. It also removes the yield while keeping the species
and compares rested, grazed, trampled and cleared ground.

## Filling a moving view

The browser gives [ground cover](../../Assets/Labyrinth/Rendering/Nature/CoverScatter.cs)
96 cells each time the turf map is up to date. Applying the occupied plant
survey to a 64 m tile costs one such turn. Record that step separately from
the 1,024 loose ground samples. A tile with zero loose samples may already
have all its plants. Repeating that work would add the same plants and their
shadows every frame.

Fill two rings around the eye and retain one more for return trips. On
entering another tile, release anything further away, even when interrupted
before finishing the previous view. This bounds the cache at 49 tiles.
Run `./lab check cover --seed 6 --stream` to compare the browser's budget,
one cell either side, double that budget, 1,024 and 4,096 cells against an
unlimited pass. Compare the actual mesh instances and detail levels after
waiting at the landing, moving up the road and returning from repeated
interruptions. Measure allocations while the settled view is stationary.

## Verification

Hold geography and the seed fixed. Remove the support for a vine and
check that no shoot hangs in the opening. Raise the flow through a shallow
pool and check that the lily pads disappear. A distant dry stand must keep
its species, roots and fitted geometry. Build adjoining tiles in opposite
orders and again on their own. Compare the owned observations and fitted
contacts, including a root exactly on an edge. Measure the busiest field
separately from the mean.

Run `./lab check cover --seed 7` for the two banks and the controlled
quadrat comparisons. Change temperature, shade, exposure, a traffic
source, the speed of a brook, its salinity or the soil thickness one at a
time. Check the independent resources, every shrub fork, occupied floors
and the actual roots that the scatter draws. Run
`./lab check world --epochs --seed 18446744073709551615 --meadow`
to check the trefoil at the paving joint.

## Mounted contacts

`PlantCut.Resolve` reads the north-up cohort before geometric fitting.
Use `Epoch.Plants`, `Epoch.Ruins` or `Epoch.Town` for the three snapshots.
The key is the source sample and stratum, with the one-based parent
site for supported growth. A runtime click can reconstruct this data.
The exact displayed point may move within the sample during fitting.
There is no second resident map of accepted or rejected shoots.

`Workshop.PlantBed` attaches the cohort before assigning tile ownership.
A stone runner uses a triangle with accessible face area and stops when
the next support runs out. A root in water must fit the species' depth
range on both the mounted survey and the rendered triangle. A failed
wet site can use a nearby point in the same 4 m square. For a lily,
probe the mounted half-metre contact lattice, reject motion that rounds
to a nonzero survey current and shorten the petiole at a narrow bank.
The check for a whole pad samples the centre and six points around its
rim. This approximates the disk and excludes live wave displacement.
A pollen head uses the same geographic point and absolute height as
the feeding route. Gates, swept equipment, doorways, fields and traffic
can remove the contact. Keep the half-metre contact grid under the
stem and feeding point when a colony uses a distant hollow.

For each 64 m tile, emit at most four batches. Bark and crowns remain
visible in the distance. The other two carry low solid details and
flexible leaves. These batches include animal shelters and tracks.
Load them once, then use distance from the eye to the bounding box to
omit detail beyond 75 m. The camera never chooses a plant.

Run `./lab verify --portable` for the mounted controls in
[PlantChecks](../../tools/checks/District/PlantChecks.cs). On the
layered district from `93e75e0` plus the bank fit, all 33 distinct
exposed pollination contacts on seed 7 occurred at the exact coordinates
of solid stem vertices. The fixture also moves a gate across an existing
head, adds a colony in a distant hollow, and trims a quiet pool back to
one side of the original sample.

## Offline scale study

The separate geometry comparison used `9e12450` with the stem footprint
from `77caa85`, then the changes from `18f6b61`. It measured consecutive
seeds 0 through 19 plus 32, 33, 104 and the maximum unsigned 64-bit seed.
Only the wet support rule changed. The 915 exposed pollination sites
all produced geometry in both fits. Of these, 813 had a complete
resource route. This counts available routes, without simulating a day.

| Growth form | Surveyed patches | Original fit | Fitted wet margins |
| --- | ---: | ---: | ---: |
| Waterlily | 4,998 | 4,585 | 4,915 |
| Submerged aquatic | 39,327 | 33,959 | 36,112 |
| Reed | 7,084 | 6,960 | 7,035 |
| Sedge | 7,873 | 7,553 | 7,758 |
| Grass | 195,862 | 193,656 | 193,656 |

The median load was 444,991 triangles in all four batches across
the island. The largest island load was 803,868 triangles on the
maximum seed, with up to 11,372 in one tile. Source vertex, index,
mask and wind arrays were approximately 41.0 MiB at the median and
71.3 MiB at the maximum. At the sampled eye positions up to 29 detail
batches or 72,565 low-detail triangles were within range before view
culling. These are individual maxima. This offline study does not
measure WebGL frame time, peak player memory or M5 performance.
