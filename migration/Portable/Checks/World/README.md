# Island survey checks

Use the `world` check on a development machine. The survey has no file, scene or network dependency. Only the check command exports studies.

| Arguments | Observation |
| --- | --- |
| `--seed 7 --stage water` | Unoccupied north-up rock, bed, drainage, water level, wind exposure and soil |
| `--seed 7 --stage reserve` | The same initial survey with connected upland bays |
| `--seed 7 --stage coast` | Ranked coastal offers with bearings, river crossings, power, shelter and food |
| `--seed 7 --study` | Both landfalls, a sealed chart and a north-up study of the requested island |
| `--seed 7 --mount` | Verify the local chart, walk both landfalls and compare the bytes |
| `--seed 0 --count 12` | Twelve consecutive pairs, preserving unsigned wrap |
| `--sweep --sight` | Wider voyage checks and the walking-height approach study |

Study files go under `.local/survey`. Copy a study you want to keep before exporting the same seed again. Each bare stage uses the initial scale. Inspect the occupied study's scale and rejected fits when comparing the final plan. Its rock, bed and water arrays describe the unoccupied island at the accepted scale. The half-metre walking survey uses settled surfaces.

## Shared measurements

- Elevation and water stage use centimetres relative to the same game datum. A north-up sample spans four metres. Horizontal current is stored in 25 mm/s increments. The game transforms velocities as vectors and positions as points. The world X shaft receives only the world Z component of the surveyed current.
- A reserved bay spans eight metres. Distances and widths are in metres. The joining width follows the broadest pair of cuts at least 24 m apart between the main connected parts of each band. It includes the tightest approach from the heart, deducts 1.6 m for a load and excludes ground outside the allocation. A band is a capacity estimate. The accessible floor behind the first lock is measured again with the shortcut and sluice closed. The independent walk starts outside and repeats the flood on a half-metre grid.
- Household IDs follow founding order. The census counts occupied addresses separately from surviving buildings. Provisions use seasonal sacks. Door, sill, sleeping floor, bed, work and street positions are in metres. The local seller walks from their own approach to the seller's stand. A visiting boat hires nobody ashore.
- The compiled survey owns the paddle sweep and both angular water contacts. The clock advances in seconds. The generation checks measure clearances and static walks. Moving obstructions, live deliveries, rendered visibility, sound timing and frame intervals require gameplay evidence.

## Method references

The geological study draws on [Cordonnier and colleagues on uplift and erosion](https://doi.org/10.1111/cgf.12820). The local catchment pass uses a priority queue for depressions, following the [Priority-Flood method](https://arxiv.org/abs/1511.04463), and single-neighbour drainage as described in the [RichDEM flow metrics](https://richdem.readthedocs.io/en/latest/flow_metrics.html). The footprint and shoulder checks draw on [Harabor and Botea on clearance-aware pathfinding](https://www.harabor.net/data/papers/harabor-botea-cig08.pdf). The numerical thresholds here are game design estimates.
