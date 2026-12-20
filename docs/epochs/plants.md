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

## Falsifiable checks

Run `./lab check world --epochs --seed 0 --count 20` in a private export.
Hold the land fixed. Block one occupied site with masonry, check that the
bole goes away and compare the understory with an unchanged distant cell.
Remove support and check its climber. Give the same pool a current or salt
and check its lilies. Verify donors, crown separation, height, light,
resources and the final exclusions against the actual maps. Keep the first
survey byte-for-byte intact across regrowth and retries. Report both
growth costs separately from the full two-island creation ceiling of 20 s.
