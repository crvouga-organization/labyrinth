# Island survey checks

Use the `world` check on a development machine. The survey has no file, scene or network dependency. Only the check command exports studies.

| Arguments | Observation |
| --- | --- |
| `--seed 7 --stage water` | Unoccupied north-up rock, bed, drainage, water level, wind exposure and soil |
| `--seed 7 --stage reserve` | The same initial survey with connected upland bays |
| `--seed 7 --stage coast` | Ranked coastal offers with bearings, river crossings, power, shelter and food |
| `--seed 7 --study` | Both landfalls, a sealed chart and a north-up study of the requested island |
| `--seed 7 --mount` | Verify the local chart, walk both landfalls and compare the bytes |
| `--seed 7 --mount --sight` | Measure the approaches on that exact chart, including any missing views |
| `--seed 7 --sight --recorded` | Check both outbound walks against the eyes in a matching journey recording |
| `--seed 0 --count 12` | Twelve consecutive pairs, preserving unsigned wrap |
| `--sweep --sight` | Wider voyage checks and the walking-height approach study |

Study files go under `.local/survey`. Copy a study you want to keep before exporting the same seed again. Each bare stage uses the initial scale. Inspect the occupied study's scale and rejected fits when comparing the final plan. Its rock, bed and water arrays describe the unoccupied island at the accepted scale. The half-metre walking survey uses settled surfaces.

## Shared measurements

- Elevation and water stage use centimetres relative to the same game datum. A north-up sample spans four metres. Horizontal current is stored in 25 mm/s increments. The game transforms velocities as vectors and positions as points. The world X shaft receives only the world Z component of the surveyed current.
- A reserved bay spans eight metres. Distances and widths are in metres. The joining width follows the broadest pair of cuts at least 24 m apart between the main connected parts of each band. It includes the tightest approach from the heart, deducts 1.6 m for a load and excludes ground outside the allocation. A band is a capacity estimate. The accessible floor behind the first lock is measured again with the shortcut and sluice closed. The independent walk starts outside and repeats the flood on a half-metre grid.
- Household IDs follow founding order. The census counts occupied addresses separately from surviving buildings. Provisions use seasonal sacks. Door, sill, sleeping floor, bed, work and street positions are in metres. The local seller walks from their own approach to the seller's stand. A visiting boat hires nobody ashore.
- The compiled survey owns the paddle sweep and both angular water contacts. The clock advances in seconds. The generation checks measure clearances and static walks. Moving obstructions, live deliveries, rendered visibility, sound timing and frame intervals require gameplay evidence.

## Walking-height stone study

Run `./lab verify --contracts` and then `dotnet migration/Portable/bin/Release/net10.0/Portable.dll world --sweep --sight`. Use `--seed 35 --count 16 --sight` and `--seed 52 --count 16 --sight` for the next two batches. Each pair includes the successor.

The observer walks the actual road from the village exit every 4 m with eyes 1.60 m above ground. It looks along the road, using the inner 78° and retaining the 28 m minimum distance from the entrance. Beyond 180 m from the works centre the forward vector must have a dot product of at least 0.25 with the direction towards that centre. A ray must show three courses, each at least 0.005 radians high above the terrain, nearer stone and tree silhouettes. Five rays must qualify, three adjacent. The first range uses 2 m terrain samples. Confirmation repeats that station at 0.5 m spacing and requires 4 m of depth between counted faces. The strongest confirmed station has the longest unbroken run, then the most qualifying rays. An intervening trunk must block all of them. The separate 90 m village check measures from plot to wall footprints.

The stone survey uses the difference in elevation between adjacent founded bays, the depth from the nearest broken edge and the returns tying each run. An interior wall retains the bank step plus up to three 6 m lifts. Exposed runs retain only their weathered base. These are design estimates. The chart stores the resulting top in metres for masonry, contact and occlusion. Changing a course leaves its footprint and identity in place. The road and trees are fitted afterwards.

### Matched coordinates

The table compares `stone-12m-2` and `stone-12m-3` from identical positions and headings. Each row uses the strongest confirmed view on `stone-12m-3`. Use world XYZ metres, level pitch, positive yaw from +Z towards +X. Counts are qualifying rays and longest adjacent run. Ranges are horizontal metres to the entrance. These are offline sightlines. Lighting, foliage detail and the view in motion need player review.

| Island | Eye XYZ | Yaw | Range | Earlier rays/run | Current rays/run | Confirmed stations |
| --- | --- | ---: | ---: | ---: | ---: | ---: |
| 6 | 32.963417, 18.32759, -104.96342 | -45° | 34.2 | 0/0 | 8/4 | 4 |
| 17 | 78.80404, 26.960981, -112.80404 | -45° | 39.6 | 0/0 | 10/5 | 7 |
| 21 | -13.007141, 41.80011, -124.99286 | -45° | 85.1 | 0/0 | 5/5 | 3 |
| 25 | 149.30865, 41.865986, -48 | -90° | 86.0 | 0/0 | 26/14 | 44 |
| 18446744073709551615 | 17.81266, 27.623596, -91.81266 | -45° | 31.4 | 0/0 | 6/5 | 1 |
| 11818475212806224830 | -8, 43.128113, -126.73506 | 0° | 37.6 | 0/0 | 11/9 | 11 |
| 48 | -69.4487, 23.429628, -135.4487 | 45° | 56.4 | 2/2 | 11/7 | 17 |
| 64 | -89.03954, 59.369354, -41.039543 | 45° | 28.7 | 0/0 | 28/16 | 22 |
| 7 | -129.81624, 21.994715, -129.81624 | 45° | 86.1 | 1/1 | 10/7 | 9 |
| 53 | -96.4487, 49.463005, -31.5513 | 135° | 75.6 | 6/6 | 6/6 | 1 |
| 43 | 4, 25.316624, -107.28427 | 0° | 35.5 | 23/20 | 25/18 | 22 |
| 4624918920710724542 | -54, 34.091164, -58.325912 | 0° | 40.8 | 39/30 | 25/9 | 8 |

The 54-island sweep had six earlier misses. Confirmation exposed three more on 18, 26 and 27. All 54 now pass both measurements. The closest house is 142.7 m from stone on 12031198. Of 8,200 wall blocks, 5,106 changed height. The 44 chart pairs kept their lengths and remounted with the original bytes. Fresh surveys changed 32,002 of 187,074,409 bytes across wall tops, the recipe digest, district digests and whole-chart digests. Site choices and rejections, terrain, occupation, households, tree inventory and routes matched.

The two extra batches found earlier misses on 48 and 64. The finer pass also caught 61. Those 34 landfalls and four further pairs beginning at 4624918920710724541, 14339056135827801086, 17006951096688645352 and 10939870154853133065 all passed the new study. Across the 96 islands, 71 gained confirmed stations, 12 held steady and 13 lost some. Island 43 went from 32 to 22. On 4624918920710724542 the longest run narrowed from 30 to 9 rays with eight stations in both surveys.

### Recorded walks

Record and replay the two voyages, then use that exact chart for the sight check. Keep the same seed in both commands.

```sh
checks=migration/Portable/bin/Release/net10.0/Portable.dll
dotnet "$checks" journey --seed 25 --actions --replay
dotnet "$checks" world --seed 25 --sight --recorded
```

The second command checks the chart digest, both island IDs, clock and eye height. It uses each outbound country step's recorded position, yaw and pitch in radians. The confirmation also clips visible stone to the default vertical field of view. It reports the longest continuous glimpse at 30 Hz and the strongest tick for each island. These measurements use portable contacts and synthetic input.

The six regression starts gave continuous glimpses of 131, 55, 34, 1,120, 22 and 172 ticks respectively, in table order. On 18446744073709551615 the player was turning at the only qualifying road station. The strongest recorded view was at tick 2724 with eye (17.151041, 27.879116, -91.15193), yaw -0.47461325 and pitch -0.08. Use that pose to review the short glimpse in motion.

## Method references

The approach uses the [terrain horizon method of Wang, Robinson and White](https://www.asprs.org/wp-content/uploads/pers/1996journal/oct/1996_oct_1157-1164.pdf#page=1) with angular intervals for stems and crowns.

The geological study draws on [Cordonnier and colleagues on uplift and erosion](https://doi.org/10.1111/cgf.12820). The local catchment pass uses a priority queue for depressions, following the [Priority-Flood method](https://arxiv.org/abs/1511.04463), and single-neighbour drainage as described in the [RichDEM flow metrics](https://richdem.readthedocs.io/en/latest/flow_metrics.html). The footprint and shoulder checks draw on [Harabor and Botea on clearance-aware pathfinding](https://www.harabor.net/data/papers/harabor-botea-cig08.pdf). The numerical thresholds here are game design estimates.
