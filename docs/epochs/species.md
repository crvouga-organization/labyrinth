# A field guide for the islands

The regional pool spans cool headlands, seasonal rain shadows, warm wet forest,
freshwater catchments and the inshore sea. A species in the book is a possible
colonist. Even a large island need not support a top predator. These are
original, fictional species. The studies below inform the relationships.
The names, limits, yields, hours and distances are design estimates for this
region, with no imported assets or copied trait tables.

## What limits a plant

* In [Gaviria and Engelbrecht's seed transplants](https://repository.si.edu/items/5c66c1a5-ca20-4d42-ad5c-f7981f10a295),
  drought reduced survival of wet-forest seedlings in the drier forest.
  [The Panama shade and drought study](https://www.nature.com/articles/s41598-019-55256-x)
  found different responses to shade and dry seasons among species. The guide
  separates water supply from light. A gap can admit a sun-loving tree or
  grass while excluding a shade fern. A wet root zone alone cannot make
  a warm-forest palm survive a cold ridge.
* [Thirty years of planted conifers](https://pubmed.ncbi.nlm.nih.gov/22624320/)
  showed that survival and height growth responded differently to site
  conditions. Upland forms here tolerate thinner soils and include shorter,
  spreading crowns. Elevation limits describe local ridge habitats in metres
  above sea level. These small islands have no assumed alpine snow line.
* [Bertness and Ellison's marsh transplants](https://www.jstor.org/stable/1942621)
  distinguish exposure to flooding and salt from the outcome of competition.
  A dry salt strand, a tidal root bed and a freshwater marsh have different
  recruits. [Water lily experiments at several depths](https://bsapubs.onlinelibrary.wiley.com/doi/10.3732/ajb.1200269)
  relate petiole structure to water depth. Pads need quiet water over a
  submerged bed. The leaves sit at the water surface. A reed can emerge
  from wet mud without a pool.
* [Muller-Landau and colleagues' seed traps](https://stri-sites.si.edu/docs/publications/pdfs/Muller-Landau-et-al_2008_JEcology.pdf)
  measured large differences in dispersal among tree species. Crown radius
  and local propagule reach are separate. A fern releases spores, a rush
  can spread by rhizome and a conifer sheds winged seed. The reach bounds
  one local step and omits rare crossings between islands.

## What feeds an animal

[Lobel and Ogden observed a fish grazing seagrass](https://digitalcommons.usf.edu/bin_facpub/404/).
[Bui's feeding experiments](https://doi.org/10.25904/1912/56) examined how
mangrove crabs use leaf litter. Give coastal grazers and detritivores a
plant source of food before considering a fish hunter. Inland, flowers supply
nectar, grasses supply blades and grain, and fallen leaves feed scavengers.
Pollinators can themselves feed spiders, bats and birds. The plant potential
in the first pass is independent of later animal visits.

[Cohen and colleagues measured predator and prey sizes](https://lab.rockefeller.edu/cohenje/PDFs/204CohenPimmYodzisSaldanaBodySizesPredatorsPreyInFoodWebsJAn.pdf).
Most predators were larger than their prey, with exceptions. Each hunter
here names actual prey species. A large carnivore can take young ungulates.
A fish eater cannot take every fish by virtue of its diet flag. The inverse
list comes from those same links. Feeding paths end in plant production or
detritus. This simplified network omits cannibalism and life-stage cycles.
[Radio tracking of bumblebees](https://pubmed.ncbi.nlm.nih.gov/21603569/)
also illustrates why a small animal can forage far beyond its nest. Flight,
ground travel and the need for water have different spatial scales.

## Units, ownership and checks

[FieldGuide](../../Assets/Labyrinth/Contracts/FieldGuide.cs) returns copies
by species ID. Zero means empty. Each plant needs one compatible support and
must meet all nine inclusive bounds. Soil and water depth are metres at the
root, slope is rise over run and temperature is °C. Elevation is bed height
**above sea level** in metres, `cell.Height - Harbor.Sea`. The game datum
places mean sea level at −6.18 m. A bed at −6.58 m has elevation −0.40 m
and a 0.40 m water column when its surface is at sea level.
Moisture, fertility, salt exposure, light and canopy cover are fractions
from 0 to 1. The survey stores these fractions in bytes. Salt is an exposure
index, without a conversion to seawater concentration. Light is what reaches
the stratum after shading. Height, horizontal radius and dispersal are metres.
The rectangular limits approximate establishment, omitting seasonal extremes,
water chemistry, disturbance history and interactions within each band.

Fruit, seed, nectar and leaf values are potential food indices at maturity
on a 0–255 scale. Zero means that food is unavailable. The plant layer owns
actual yields, light and accumulated litter. Leaves can become litter even
when a species bears no edible seed. Grass and roots describe feeding on
vegetation already present. No additional food is created by the guide.

Animal length is typical adult anterior-to-posterior body length in metres,
excluding wings, legs, antennae and other projecting appendages. Snakes and
fish include the axial tail. Radius and water range
are local foraging and water-access distances in metres. Demand is relative
food cost per animal per survey period, with no conversion to calories. Times are local whole
hours from waking inclusive to sleep exclusive, wrapping over midnight.
The window approximates the active season and misses split dawn/dusk peaks.
One refuge represents the main resting or breeding site. The food web owns
actual colonies, water routes and prey availability. Later art, movement and
sound read the species and occupied sites. The guide has no live clock,
random stream, world state or placement decisions.

Run `WorldSuite.CheckSpecies()` once before the epoch sweep. Change only
the salinity of a quiet freshwater bed. Its lily should lose eligibility
while the water depth and the traits of a dry ridge tree remain fixed.
Check every link in both directions and trace every hunter back to a food
source. These are tests of the guide. The plant and animal passes must still
demonstrate reachable food, support, water and shelter on each surveyed island.
