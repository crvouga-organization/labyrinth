# Island habitats and climate

The compiler reads the original inlet at every 2 m lattice point above
mean sea level, including the ground under freshwater. The port, crops,
jobs and camera never enter the census. On each sample, flood risk and
retained water determine the wet share. Potential tree cover divides the
remaining ground into wood and exposed ground. The largest integrated share
chooses Grove, Reed or Crag, with the existing tie order and the same
Linden, Nacre or Flint community. No climate draw chooses a people or
changes a person's individual features.

## What the survey measures

* Shoreline connectivity follows the inlet mesh edges, including only
  its southwest to northeast diagonal. An islet needs 256 m² of emerged
  samples. A group has at least 5% of its land in qualifying components
  outside the largest. Area uses sample counts times 4 m², so rocks and
  channels finer than the lattice can disappear.
* Relief measures the highest ground above sea level. The cliff fraction
  counts points with an above-water drop of at least 1.8 m over a 2 m
  cardinal edge. Plains require a local grade of at most 10% and at most
  2 m of relief over eight emerged probes spanning about 24 m. These are
  terrain indicators. They make no promise of a navigable route or a
  buildable site.
* River area counts samples with actual water above ground. Moisture,
  cover and wet river area estimate the water available to the air.
  Windward rise uses the original compass, including the island's
  rotation into the arriving boat's frame.

## Calendar and forest

The inlet has a local metre grid and compass but no planetary address.
An independent `latitude` stream maps the full world ID to an equal-area
sample between 60° south and 60° north. That is a simulated coordinate.
It never changes the coastline. Monthly day length comes from solar
declination and sunset hour angle, following the method in
[Allen et al., FAO Irrigation and Drainage Paper 56, chapter 3](https://www.fao.org/4/x0490e/x0490e07.htm).
Air temperature follows latitude, elevation and seasonal ocean lag.
Trade winds and westerlies rise over measured slopes. A moving tropical
rain belt, temperate storm track, air temperature and stored moisture
drive monthly rainfall, relative humidity and cloud fraction. The
coefficients are game design estimates. The model supplies seasonal
conditions without changing the surveyed rivers or predicting a
particular day's storm.

A jungle is a Grove whose coldest month reaches 18 °C, driest month
receives at least 60 mm and mean relative humidity reaches 70%. The
temperature and precipitation limits follow the tropical rainforest
category in [Peel et al. (2007), Table 1](https://doi.org/10.5194/hess-11-1633-2007).
The humidity requirement is local to the game. The continuous forest
potential uses the most limiting of the three. Local stands also require
moisture, drainage, cover and fertility, so exposed or wetland islands
can still have pockets of humid forest. `biome::jungle_at` excludes sea
and wetted river beds.

`Climate::season` interpolates January at year fraction zero through
December and back. Daylight is in hours, temperature in °C and monthly
rain in millimetres. The simulation owns the clock. Runtime lookups use
the twelve baked samples and never resurvey the land.

## Current 38-world study

The 8,712-byte study pack contains 38 distinct censuses over 2,731,759
above-sea samples. All original soil and habitat totals agree with the
inlet. The 20 Crag, eight Reed and ten Grove votes include five jungle
Groves on IDs 5, 10, 20, 25 and 32. Seventeen islands meet the climate
limits alone. The wettest, 16662648413935325156, remains Reed.

| World | Habitat | Latitude | Mean °C | Rain mm/year | Longest day h |
| --- | --- | ---: | ---: | ---: | ---: |
| 0 | Crag | 31.60° N | 18.92 | 1,054.0 | 14.05 |
| 32 | Grove, jungle | 15.76° S | 25.16 | 1,701.9 | 12.93 |
| 1 | Crag | 50.53° N | 8.97 | 1,325.1 | 16.22 |
| 33 | Grove | 58.02° N | 5.13 | 1,011.6 | 17.82 |
| 6182856564822687579 | Crag | 37.17° N | 16.13 | 1,146.0 | 14.55 |
| 16662648413935325156 | Reed | 2.05° S | 27.41 | 2,597.4 | 12.12 |

Annual mean temperatures span 4.63–27.45 °C and annual rainfall spans
951.9–2,597.4 mm. Day length reaches 5 h 52 min in winter and 18 h 8 min
in summer on ID 18. Local rooting potential varies even within the
jungle group. At the same 2 m survey pitch, excluding river and sea,
23.4% of points on ID 10 score at least 0.5, compared with 1.8% on
ID 20. These values describe potential growth before settlement.

The current landforms favor a single rolling island. Sixteen have a
qualifying islet. Only 24 and 30 meet the group threshold, with 7.86%
and 5.03% in satellites respectively. Emerged area ranges from 0.226 to
0.373 km², highest ground from 23.11 to 43.37 m and the plains indicator
from 6.36% to 28.52%. The compiler measures existing geography and
creates no additional coast or cliffs.

The cliff indicator is intentionally strict. Comparing the drop to the
lowest cardinal neighbor, clipped at sea level, on the original 2 mm
height codes gives median shares of 3.40% at 50% grade, 0.475% at
67% grade and 0.022% at 90% grade. Cardinal edges miss angled faces.
Counting fully emerged mesh triangles by the magnitude of their planar
gradient instead gives a median of 0.052% and a maximum of 1.27% on
ID 0 at 90% grade. The terrain supports localized scarps. The Crag
habitat vote measures exposed ground and need not imply steep rock.

## Reproduce and check

Run from the repository root. The last command writes a separate study
pack and prints the decoded conditions for every installed ID in order.

```sh
python3 tools/content.py test biome
python3 tools/content.py bake biome --out .local/biome-study
cargo run --release --locked -j1 -p wire --example biome -- .local/biome-study/survey.pack
```

The first perturbation reduces root-zone moisture to 40% across the
installed catalogue. Topography, watercourses and day length stay fixed.
Humidity and rainfall fall in all 38 cases. Sixteen habitat votes change,
eight Crag to Grove, seven Reed to Grove and one Reed to Crag. These
describe alternate histories only. A separate fixture moves
the same woodland between the equator and 55° north. Day length,
rainfall and viable tree cover respond while landform, habitat shares
and people stay fixed. Synthetic high IDs exercise the coordinate
stream and byte layout only. They do not count as installed worlds.

Recipe 2 preserves the nine-word `MILLB201` row for every island, then
appends `CLIMv001` and 156 bytes per ID. This costs 58,416 bytes at
256 worlds under the 65,536-byte limit, including header and checksum.
The reader accepts the original census alone with a neutral, constant
calendar for bootstrapping. A partial or malformed extension fails
validation. The world signature includes the bank digest, so ship the
same compiled bank to the authority and native clients.
