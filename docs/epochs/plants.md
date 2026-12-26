# How the island grows back

Begin with the unoccupied, north-up [land survey](../epochs.md). A sheltered
valley with deep, moist soil can support tall crowns. Their shadows leave
very different opportunities for the next cohort than a sunny, shallow
bank a short walk away. The same valley after construction has lost some
of its seed trees. Its wet, shaded stone now offers a foothold for moss.

## What informs the model

- [Connell and Slatyer (1977)](https://www.journals.uchicago.edu/doi/10.1086/283241)
  distinguish facilitation, tolerance and inhibition in succession. A
  surviving tree provides support and sheds leaves while also occupying
  space and intercepting light. Lost crowns can release a meadow.
- [Ribbens, Silander and Pacala (1994)](https://sortie-nd.org/research/pubs/ribbens_et_al_1994_ecology.pdf)
  relate seedling recruitment to distances from adults. [SORTIE's dispersal
  model](https://sortie-nd.org/help/manuals/help/data/disperse_behaviors/spatial_disperse.html)
  distinguishes recruitment in gaps and under canopy.
  [Pacala and colleagues (1996)](https://www.sortie-nd.org/research/pubs/Pacala_et_al_1996_Ecol_Monogr_66_1-43.pdf)
  couple neighbourhood light to tree performance. Use finite neighbourhoods,
  species-specific reach and interception by actual crowns. These studies
  inform the mechanisms. The island has its own species and coefficients.
- [NOAA on mangroves](https://repository.library.noaa.gov/view/noaa/877/noaa_877_DS1.pdf#page=16)
  describes their intertidal competitive advantage. [Olympic National
  Park's treeline account](https://www.nps.gov/olym/learn/nature/subalpine-forests.htm)
  describes cold and exposure stunting trees. Shore salt, inundation, heat,
  rooting depth and wind should change stature and competitive success.
- The [British Bryological Society's account of *Rhynchostegium confertum*](https://www.britishbryologicalsociety.org.uk/wp-content/uploads/2021/01/Atlas-of-British-and-Irish-Bryophytes-V2-494.pdf)
  places sheltered colonies on stone and masonry. The [RHS guide to
  climbers](https://www.rhs.org.uk/plants/types/climbers/for-shade) describes
  attachment to supports. Require damp, shaded stone for this island's moss
  and an actual stem or wall for a climbing shoot. Reserve shallow, still
  fresh water for [waterlilies](https://www.rhs.org.uk/plants/waterlilies).

## Source facts and handoff

At each 4 m node compare elevation **above sea level** in metres
(`LandCell.Height - Harbor.Sea`) with the plant's limits. Sea level is
−6.18 m in the game datum. Keep `SiteRecord.Y` in that original datum.
Measure soil thickness and water depth in metres, slope as rise over run,
temperature in °C and current in m/s. Sun,
wind, salinity, fertility and moisture are unit fractions. Screen the
[field guide](../../Assets/Labyrinth/Contracts/FieldGuide.cs) by substrate
and all nine closed tolerances. Competition chooses the occupants of the
tree, shrub, herb and climber strata. A local refuge can found a population.
Spread requires suitable conditions and nearby propagules. Crown size,
available light, ground cover, litter and food are consequences of the
occupants. Yield bytes measure relative availability, never calories.

Record each bole in geographic metres. Keep the donor of the leading
stratum in the plant cell, with its own index for a founder. The site
points back to its supporting survey cell. Small plants share the cell's
provenance. Wildlife reads these resources. Decay sees the original plants.
Regrowth reads surviving communities, damaged surfaces, seepage, flooding
and shade. Town clearing acts on renewed stems after the works and travel
are known. Presentation can fit a species to its recorded support. The
survey is baked once and owns no live state. The existing simulation owns
subsequent activity.

This is a succession model in coarse cohorts. One winner per stratum
summarises many small plants. The model cannot resolve individual roots,
annual growth, nutrient cycling or a complete dispersal history. No seed,
camera, route or future building chooses a wild plant.

## How a stand changes

Trees compete first for rooting space. A deep, sheltered soil can carry
a wider, taller crown. A dry root seeks deeper soil and lee shelter on
a stable grade within its 4 m quadrat. Wind exposure and rock resistance
describe lasting differences in anchorage. Seasonal water and nutrients
can change which species survives, but a surviving trunk keeps its
geographic position. The trunk stays in that quadrat with up to 55 cm
of clearance for its radius. Exclude rock footprints and the whole tunnel
from the approach apron to the back of the roof. Mangroves stay on the
surveyed sounding. They need saline fine sediment or marsh, tidal flooding,
and no current. A dry tidal bank can have a flooded neighbour. Use that
same bank test after rotating a stem into the port frame.

Rank suitable patches by resource supply and fit. Nearby adults can tip
the contest between the two best candidates. A propagule has to reach
the node and, for trees, the displaced root. Break exact ties in survey
order and then guide order. Once the upper canopy has intercepted light,
let shade-dependent trees that tolerate litter compete for smaller gaps.
Shrubs intercept another share before herbs and climbers establish.
Climbers use the actual tree position or a point on a surviving wall,
with a one-based reference to the supporting masonry record.

Regrowth copies the first survey and reopens disturbed patches and the
footprints of lost or new crowns. A surviving tree can become its own
seed source if its parent is lost. The town then tests the actual stem
against grading, clearing, traffic, buildings and the swept boat lane.
Only the remaining stems enter the physical inventory. The old chart
recipe remains callable separately.

## From the inventory to the woods on foot

On a regional chart the [same root test](../../Assets/Labyrinth/Contracts/Woods/PlantHabitat.cs)
serves establishment in the survey and recruitment between the surviving
trees. Fruiting palms require a warm growing season. The model approximates
this with an annual temperature of at least 19.5 °C in the lee, rising to
22 °C in full exposure. [FAO's coconut profile](https://ecocrop.apps.fao.org/ecocrop/srv/en/dataSheet?id=744)
distinguishes optimal and absolute growing temperatures. The flowering
threshold and the effect of wind are assumptions for our fictional palms.

On charts with stand history, the temperate conifers need a cool season
to seed a stand. [US Forest Service observations of pitch pine](https://research.fs.usda.gov/silvics/pitch-pine)
describe strong seasonal temperature contrasts in its native range. Our
proxy for the island conifers uses a mean annual temperature at most
19 °C in shelter, up to 21 °C on a fully exposed slope. This leaves room
for a cool ridge above a warm bay. The thresholds are design assumptions.

On saline ground, the 70 cm high-water mark and its 7 cm swash give
the highest unsafe height for a terrestrial tree. Test both the survey
node and the displaced root in whole centimetres. A root at exactly
77 cm is on the crest, even after the harbour frame rotates.
Salinity below 1% of the chart scale
allows a fresh stream mouth at the same elevation. Mangroves instead
require measured tidal mud. The renderer follows the last local wave
within this range when laying the wrack.

At mount time each retained inland tree contributes seed to nearby 4 m
squares. [Seed supply](../../Assets/Labyrinth/Contracts/Woods/Nursery.cs)
falls as the square of the remaining fraction of squared reach. Reserve
2.83 m of the guide's dispersal distance for a root at the far corner.
The byte sum saturates in a closed grove. Heat, moisture, soil thickness
and wind reduce competitive success. A narrow gap in shade can admit a
litter-tolerant tree. A denser stand can reach a poor bank, but its seed
cannot cross a physiological limit. Check the actual root against graded
ground, paths, the water surface and the species' elevation band before
the stem can claim space. The survey and the charts retain no seed arrays.

With stand history, a donor's height relative to a mature specimen and
its seed or fruit yield scale that contribution. A beach can carry new
trees only if their roots can hold loose sand. In the woods, use the
light remaining below the surveyed crowns and shrubs. Discard candidates
receiving less than half the minimum light needed by a mature specimen.
The rest compete for room in two passes. Older trees take the larger
gaps first. Shade-tolerant saplings can stay closer to them and survive
under thinner crowns. [Beckage and colleagues](https://research.fs.usda.gov/treesearch/31587)
describe how gaps in different layers influence recruitment. The age
distribution, half-light cutoff and relative spread of neighbours are
design approximations.

The [pasture](../../Assets/Labyrinth/Contracts/Woods/Pasture.cs) reads
wildlife use, hoof traffic, farming, felling and human traffic in that same
square. A sheltered hollow can close over again. A busy drinking trail can
keep it open. Relief measures centimetres above the mean in a 48 m reach,
with flooded sea cells held at sea level. Grazing has less effect under a
dense canopy. The pressure weights and the extra growth in deep sheltered
soil are approximations of years of use. The farm also reserves the actual
grazing stations and the livestock run between shelter and water.

Existing trees keep the surveyed height and crown radius in metres and the
butt radius shared with [perch and root support](../../Assets/Labyrinth/Contracts/PlantSupport.cs).
For younger cohorts use the field guide's mature dimensions as an upper
bound. A wind-pruned crown retains more of its spread than its height. A
sapling starts narrower. Stem spacing, canopy shade and the next
generation all see the same dimensions. The fraction of light intercepted
by a mature tree follows leaf yield in both the atlas and the mounted
wood. A young tree catches 62% of that fraction. The ground beneath
overlapping crowns receives the product of the remaining light from each.
The district's soft shade uses the same leaf yield over a wider footprint.

The resulting `Woods` supplies both trunks on screen and contacts in play.
Run clearings can remove trees for a doorway or a work site. These cohorts
represent the history at arrival. There is no annual fruiting simulation.
Previously issued charts replay their original placement and species rules
so saved routes and contacts stay intact.

For a [rendered tree](../../Assets/Labyrinth/Rendering/Nature/Trees/Forest.cs)
fit the envelope of its three baked levels to the measured height and
spread. The workshop leaves 1% above the highest tip and 2% beyond the
longest lateral branch. The turn carries that horizontal scale relative to
height. The variation value carries both a leaf tone byte and a fractional
correction to the nominal butt. The corrections taper out into the limbs.
Real flares, leaning branches and moving foliage still extend beyond the
circular contact at the foot. Faraway views use the same envelope on the
rotating plate. Issued charts keep their original uniform scale.

Resolve [leaf tone](../../Assets/Labyrinth/Rendering/Nature/Trees/Forest.cs)
once at mount. A younger tree uses the light below the canopy. Mature
leaves see the surveyed sun softened by the neighbouring crowns. The
greater of soil moisture and damp retained by old works offsets the
bleaching effect of heat, salt and dry wind. These are artistic colour
weights. The near mesh and distant plate use the same byte. In a plate
the low bit of each corner coordinate still locates the corner. Seven
bits above the horizontal coordinate and one above the vertical carry
the tone. Bearing still selects the two views to blend as the player
turns. Earlier recipes use the individual tree's original colour draw.

## Falsifiable checks

Run `./lab check world --epochs --seed 0 --count 40 --archive` in a private export.
Hold the land fixed. Block one occupied site with masonry, check that the
bole goes away and compare the understory with an unchanged distant cell.
Remove support and check its climber. Give the same pool a current or salt
and check its lilies. Verify donors, crown separation, height, light,
resources and the final exclusions against the actual maps. Keep the first
survey byte-for-byte intact across regrowth and retries. Report both
growth costs separately from the full two-island creation ceiling of 20 s.
Change only exposure around a warm cove. Check that a palm stand loses
its source of seed and the distant ridge still carries the same trees.
For every mounted recruit, measure distance to an actual retained adult,
check suitability and ensure the root is dry and clear of wear.
On the same occupied island increase hoof traffic on one quadrat. Check
that the mature recruits leave it, distant trees stay fixed and that
neither the graded bank nor its original inventory changed.
Run `./lab check presentation levels` to vary the crown while preserving
height, butt and all 256 variations. The `surfaces --assets` check also
measures plate dimensions in the mounted trees and checks a warmed
all-around view with two shadow lists for allocations. The district root
check measures actual bark vertices against the fitted ground triangles.

In the offline survey at `b3d0d6b`, seeds 0–39 supported all 74 species
in each cohort. Brook beard first appeared on seed 21. Its nine original
and ten renewed patches occupied five islands. The largest renewed map
had 3,760 sites. A separate survey of unoccupied seeds 0–99 at each of
the four scales peaked at 6,063 original sites. The measured maxima
can change on other islands. On a shared Linux host, 51 first passes averaged 59 ms and
119 regrowth passes averaged 7.3 ms across twenty first-and-successor
pairs including retries. The slowest pair took 8.59 s through encoding
and reload. This measures offline creation only.
