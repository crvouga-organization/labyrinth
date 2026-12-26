# The road beyond the last house

A laden party needs dry footing in both directions. The way the island
supports that load should also explain the long gaps in the canopy, the
close wood beside a sheltered bank and the occasional glimpse of several
old stone courses across the valley.

## Who owns the road

- The creation worker starts with the fitted port exit and outer gate.
  [Travel](../Assets/Labyrinth/World/Travel.cs) searches the two-metre
  country grid in the existing island frame. Neither the gate nor a
  sightline can request a crest, exposure, clearing or different port.
  The village and working footpaths keep their own costs.
- [Rides](../Assets/Labyrinth/World/Rides.cs) reads the unoccupied
  four-metre survey, regrowth and weathered ruins. It estimates relative
  elevation against eight dry samples 24 m away along the axes and about
  34 m on diagonals. The sea cannot make a coastal edge look like a ridge.
  Hollows, wet ground and canopy add effort where an old road has not
  already paid some of that cost. Broken courses add a hazard strongest
  downhill and close to stone. The maximum runout comes from the woodland
  [rubble model](../Assets/Labyrinth/Contracts/Woods/Growth.cs), one and
  a half times wall height above the original bed, capped at 24 m.
- The planner already measures height at four points 1.30 m around a
  loaded stance. Opposite pairs now give the local gradient. Its component
  across travel charges for carrying on a side slope. Longitudinal rise
  remains the height difference between successive stances. A change of
  direction costs the load radius times one minus the cosine of the turn.
  These are relative costs in equivalent level metres. The cheapest arrival
  supplies each node's heading, an approximation to searching all headings.
- [Freight](../Assets/Labyrinth/World/Freight.cs) samples the chosen edges
  at most 25 cm apart on the centre and both 85 cm shoulders, including
  bridge support. If a lip or wet corner fits between the cheap probes, the
  same field retries with exact sweeps touching the failed link. An existing
  cut-and-fill bench can join two disconnected fields. The separate
  [road proof](../Assets/Labyrinth/World/Proof.cs) still checks the full
  reduced polyline through settled ground, connectors, masonry and the gate.
  A failed site stays in the rejection ledger.

### Fitting a loaded turn

The exit and gate are fixed. The worker tries a tangent circle at each
change of course, leaving half of each straight for the bend at its other
end and 25 cm between them. With a turn of angle θ and a setback of
T metres, the radius is T / tan(θ/2). The inside cut at the midpoint is
T tan(θ/4), bounded by the tread radius plus the load radius. The load
must fit the circle. Each chord and both shoulders must stay supported.
Successive headings move the end of the load by at most 25 cm. The
worker also tests the intermediate bearing inside each turn.

Where short links meet a long traverse, try leaving or joining it up to
three grid strides earlier or later. Price both fitted routes in the
same terrain. A cheaper alternative that worsens the largest unresolved
change of direction loses. The original footway can survive at a tight
corner where a continuous rolling turn would leave the bank.

The chosen points become the road in the sealed chart. They feed the
clearing, historical wear, wheel marks, footsteps, off-road walks and
the [search for clearings](../Assets/Labyrinth/Contracts/Run/RunPlan.Island.cs).
On 8 the first survey and the fitted survey kept the same market.
The hut moved about 20.5 m and acquired two steps. Its walk from the
new branch measures 43 m. Loading the earlier chart keeps its old road.

## Where the trees changed

The 2.45 m tread radius, journey wear and the recorded turn are independent
of the width left open overhead. On each span of up to 8 m the survey
measures the tallest stand within three cells on each axis. Wet ground,
low light and turns call for more space. Latitude and the true north-up
frame put more of that opening on the side facing the midday sun. This
approximates a maintained woodland ride with uneven edges. It does not
trace every branch shadow or change the geology.

A low thicket beside the road can succeed to taller forest. For each
sample the survey also looks beyond the local stand for a parent whose
seeds can reach that bank. The opened bank must support both growth
and reproduction under the [habitat rules](../Assets/Labyrinth/Contracts/Woods/PlantHabitat.cs).
For a parent of measured height H, range R and distance d between survey
cell centres, the shade estimate is H × (1 − d²/R²) inside that range
and zero beyond. The tallest estimate brings its species' crown spread.
This uses the distance term of the [seed rain model](../Assets/Labyrinth/Contracts/Woods/Nursery.cs).
It estimates shade before occupation. Cutting a parent can still change
which seed wins a gap in the final nursery.

The town records clearance separately from foot traffic. Water, severe
flood exposure, steep banks and the reserved seed tree constrain the work.
The survey also records cuts at the actual tree roots. A strong clearance
on a four-metre cell alone does not prove the one-metre ground under a
particular stem was touched. [Woodland](../Assets/Labyrinth/World/Woodland.cs)
checks those roots before sealing the chart. The same cells constrain later
recruitment in [Growth](../Assets/Labyrinth/Contracts/Woods/Growth.cs).
Road samples, ground changes and retained trees persist in the existing
chart. There is no new live timer, generation pass in a frame, camera input,
quest marker or save field. On a return the authority mounts the issued
road. Rendering, contact and sight use the same resulting stands.

## Evidence and reproduction

The paired offline study held the colony and lightkeeper changes fixed.
It compared the 58 distinct pages of the extended survey and a separate
16 consecutive new pages, 8100 through 8115. Each page counted once,
including overlapping pairs. The ordinary walking diagnostic samples every
four metres at a 1.60 m eye and asks for at least 16 m of uninterrupted
three-course sight. It remains an observer outside the survey.

| Cohort | Missed walks | Confirmed stations | Sum of longest stretches | Full roads | Rejections |
| --- | --- | --- | --- | --- | --- |
| 58, prior road | 19 | 675 | 1,788 m | 37.57 km | 1,523 |
| 58, loaded shoulders and rides | 2 | 1,150 | 3,212 m | 38.52 km | 1,392 |
| 16, prior road | 5 | 281 | 640 m | 9.73 km | 601 |
| 16, loaded shoulders and rides | 0 | 442 | 1,176 m | 9.92 km | 514 |

The two remaining misses were 14 (8 m) and 8147427626743219373 (4 m).
On 14 the road turns across the shoulder and further wood still masks
the courses. The second approach has close secondary growth at a bend.
Removing all trees diagnostically would give 28 m and 20 m respectively.
Both woods stand. The earlier survey before colony and lighting edits
had 18 misses in 58 pages. On 7 that earlier walk managed 12 m, the paired
control reached 16 m and the revised road reached 52 m.

The worst candidate count fell from 277 rejections to 247 on 15. Earlier
feasible landings changed the result on 10, 15, 16, 17, 16662648413935325156,
16662648413935325157, 8105 and 8113. No page gained rejections. The longest
new road was 1,257.1 m on 1537956816260202374. On 7679935856108734579 a
higher route gained a 36 m view and added 91.3 m of walking and 27.2 m of
climb. The first 58 pages retained 563,407 standing trees against 576,414
on the control. The additional 16 retained 132,200 against 135,186.

The [isolated shoulder check](../tools/checks/World/WoodlandRide.cs)
puts a 1.25 m lip one metre off the line on a measured dry bank. The coarse
route and centre height must stay fixed. The loaded search must take a
detour in both directions and recover the original route after repair.
The same check varies light, stand height and bend independently. It
replays the felling pass without the tread and checks for false wear,
earthworks and surviving cut stems.

```sh
./lab check world --epochs --seed 7 --count 2
./lab check journey --seed 7 --actions --replay --overnight
./lab check world --seed 7 --study --sight --recorded
./lab check world --seed 7 --mount --sight
./lab turn verify -- ./lab check world --sweep --sight
./lab turn verify -- ./lab check world --seed 8100 --count 15 --sight
```

The two-island portable replay matched 40,646 fixed steps. The recorded
walks saw the courses for 1,028 ticks on 7 and 1,163 on 8, with uninterrupted
windows of 417 and 1,082 ticks at 30 Hz. These observations cover replay
eyes and survey contacts. Native frame time and Unity Physics need their
own runs.

## Loaded bends and seed sources

These measurements use the later fitted banks and forest. The walking
test still runs independently after the site and the road are sealed.
Turn counts cover the exit through the last approach to the gate. They
exclude street corners inside town.

| Fresh pages | Country km | Turns over 40° | Roads with none | Worst turn | Missed views |
| --- | --- | --- | --- | --- | --- |
| 0–33 | 17.372 | 17 | 23 | 109.8° | 1 |
| Full sweep, including 0–33 | 30.738 | 38 | 39 | 126.9° | 1 |
| 8100–8115 | 7.992 | 8 | 13 | 98.1° | 0 |

On 0–33 the preceding road had 344 turns over 40°, including a 180°
backtrack from a snapped exit. The hardest remaining turn in the full
sweep is on 6745047826038638358. The longest stretch outside town is
1,114.5 m on 1537956816260202374. All 58 layouts were distinct. The
closest coast pair was 4 and 33 with 68.60% overlap. The most rejected
sites were on 15 (247). Five settlements used a visiting crew.

On 31, a 3.74 m juniper stand beside the road left room for an 11.35 m
pine to advance from beyond the stand. Accounting for its seed source
extended the regular view from 12 to 40 m without moving the route.
For diagnosis only, repeating the observer every 25 cm gave a longest
continuous run of 13 m before and 32.75 m after. The four-metre check
can count across a short interruption. On 14 the new road lost a
station on a steep bend, from 16 to 12 m. The finer observation fell
from 14.75 to 12.25 m. The missed view remains in the ledger. Neither
the observer nor its measurements feed the generator.

```sh
./lab turn verify -- ./lab check world --sweep --sight
./lab turn verify -- ./lab check world --seed 8100 --count 15 --sight
./lab check journey --seed 7 --actions --replay --overnight
```

## Method references

- [A Landowner's Guide to Building Forest Access Roads, p. 8](https://efotg.sc.egov.usda.gov/references/Delete/2017-6-24/No_45_A_Landowners_Guide_to_Building_Forest_Access_Roads.pdf#page=8)
  informed the use of surveyed tangents and the turning room of the load.
  The [MassDOT alignment guide](https://www.mass.gov/info-details/pddg-chapter-4-horizontal-and-vertical-alignment)
  describes the circular geometry. The limits here use the game's
  carrying dimensions and cost model.

- [Historic England on pre-industrial trackways](https://historicengland.org.uk/images-books/publications/iha-preindustrial-roads-trackways-canals/heag224-pre-industrial-roads-trackways-canals/#page=6)
  informed the distinction between repeated travel and cleared ground.
- [Herzog on archaeological least-cost analysis](https://www.archcalc.cnr.it/indice/PDF25/12_Herzog.pdf#page=5)
  informed the comparison of route costs. [Topographic position](https://doc.esri.com/en/arcgis-pro/3.7/tool-reference/spatial-analyst/how-topographic-position-index-works.html)
  informed the local height difference. The coefficients here are gameplay
  approximations.
- [Forestry Commission Bulletin 123](https://cdn.forestresearch.gov.uk/2000/04/fcbu123.pdf#page=66)
  informed variation in ride edges, sunlight and the widening of corners.
- [Dellin on lazy edge evaluation](https://publications.ri.cmu.edu/storage/publications/pub_files/2016/9/thesis-Dellin.pdf#page=28)
  informed the choice to spend detailed support samples on candidate
  paths first. No third-party code or assets are bundled.
