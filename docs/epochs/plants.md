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

## Falsifiable checks

Run `./lab check world --epochs --seed 0 --count 40 --archive` in a private export.
Hold the land fixed. Block one occupied site with masonry, check that the
bole goes away and compare the understory with an unchanged distant cell.
Remove support and check its climber. Give the same pool a current or salt
and check its lilies. Verify donors, crown separation, height, light,
resources and the final exclusions against the actual maps. Keep the first
survey byte-for-byte intact across regrowth and retries. Report both
growth costs separately from the full two-island creation ceiling of 20 s.

In the offline survey at `b3d0d6b`, seeds 0–39 supported all 74 species
in each cohort. Brook beard first appeared on seed 21. Its nine original
and ten renewed patches occupied five islands. The largest renewed map
had 3,760 sites. A separate survey of unoccupied seeds 0–99 at each of
the four scales peaked at 6,063 original sites. The measured maxima
can change on other islands. On a shared Linux host, 51 first passes averaged 59 ms and
119 regrowth passes averaged 7.3 ms across twenty first-and-successor
pairs including retries. The slowest pair took 8.59 s through encoding
and reload. This measures offline creation only.
