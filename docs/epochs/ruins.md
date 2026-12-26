# How a wall becomes a habitat

Begin with the work as the builders left it. An exposed wall head lets
water into the core. Repeated wetting and drying can deposit salts in the
pores and wash binder from joints. A tall, thin or badly bonded run is
especially vulnerable when its footing settles or an adjoining return
falls. Short remnants can stand for a long time. See Historic England's
[conservation of ruined stonework](https://historicengland.org.uk/images-books/publications/stone-conservation/stone-marketing-spreads/#page=15)
and [structural assessment of ruined walls](https://historicengland.org.uk/images-books/publications/structural-conservation-ruins/).
Use accumulated loss of bond and the remaining support at each interval.
A neighbour that fails in one interval can expose the next in a later one.

Moisture in the soil can persist well above the saturated zone. Water
standing in a cut floor needs a hydraulic head above that floor. In
humid terrain the water table tends to approach the surface near a
stream and lie deeper beneath a ridge. A stream can also lose water to
its bed. The [USGS account of recharge and the capillary fringe](https://pubs.usgs.gov/circ/circ1186/html/gen_facts.html)
informs the distinction between damp stone and inundation. Compare
estimated head and original floor in centimetres above the same datum.
Report only the positive difference as depth. This is a long-term
shallow groundwater approximation. It cannot predict individual storms,
karst conduits or seasonal drawdown.

Fine material and moisture collect in broken joints. These pockets make
establishment easier. Woody roots exploiting them can in turn force
stones apart. Exposure, shade and water retention create very different
habitats on adjacent faces. The [review of colonisation on historic masonry](https://pmc.ncbi.nlm.nih.gov/articles/PMC9781475/)
describes succession from small pioneers to vascular plants and the
importance of existing fissures. Use the first plant communities as
potential sources and animal trails as evidence of disturbance. Preserve
the resulting fissures, ledges, cover and dampness for the next plant and
animal surveys. Those surveys own the species and occupied refuges.

Bank erosion and windthrow supply wood to streams. A tree can lodge
across a narrow channel when its length, direction and the shape of the
banks allow it. See [Ruiz-Villanueva and colleagues on wood in river basins](https://doi.org/10.1002/2015RG000514)
and [windthrow in riparian stands](https://www.sciencedirect.com/science/article/pii/S0378112710001052).
Trace each spanning trunk to a real stand. Require support on both
sides and enough length to cross. A recent fall represents the latest
generation in that stand. Timber exposed to the weather would rarely
last through the entire abandonment.

## What to measure

Keep the original ground, communities, walls and roads immutable.
Accumulate change over millennia on the occupied footprint. Use geographic
metres for roots and spans, centimetres for surviving height and flood
depth, and byte fractions for damage, root pressure, masonry shade,
retained damp, remaining road and fallen stone. Record material changes
with a cause, source cell, earlier site when identifiable, and years since
abandonment. These are comparative indices and design time steps. They
are neither dated archaeology nor a structural safety calculation.

Test identical inputs twice. Remove a source of water or root pressure
while keeping the original masonry, independent ground and distant
exposure fixed. Check that vulnerable work weakens earlier, that road
traces persist and that dry high floors stay dry. On a physical change
test the actual opening or obstruction in both directions, keep closed
mechanisms effective and require a way back under load. The creation
worker owns these deltas. Movement and interaction remain live decisions.
Run `./lab check world --epochs --seed 0 --count 20` and retain failed
proposals along with the ordinary and worst accepted cases.

## The stored survey

[AfterTime](../../Assets/Labyrinth/World/AfterTime.cs) advances sixteen
200-year intervals. The seasons of an individual storm and the growth of
individual roots are below this resolution. Wind, wetting cycles, salt,
frost, foundation weakness, initial bond and contact with perpendicular
returns set the rate of deterioration. Roots enter damaged joints more
readily. Each interval sees only the surviving heights from the previous
one. The driver recorded for a wall accumulates only the damage it
actually caused, up to the first failure.

On a long exposed bank, the two outer lines of a footing can settle
unequally. At the end of weathering, [the masonry survey](../../Assets/Labyrinth/World/RuinMasonry.cs)
measures the signed fall across 1.30 m at the two joints and at the
middle. Averaging along the span gives the middle reading twice the
weight of either end. Opposite dips can cancel. Only an unfailed
full bay with a straight continuation on both ends can shed a local
course this way. A return, opening or working water court interrupts it.

[Historic England's explanation of the middle third](https://historicengland.org.uk/education/training-skills/training/webinars/recordings/structural-conservation-ruins-masonry-walls-pt1/)
informs the load test. Approximate the mass as uniform over the remaining
height `h`. At damage fraction `d` the wall takes up a fraction `d` of
the measured crossfall `s` and retains a bonded width `1.30 × (1 − d)` in
metres. If `h × |s| × d / 2` exceeds one sixth of that width, shed whole
through courses from the free head. A stepped crack rising one metre per
metre from each end limits the loss to half the span, at most five courses.
Retain the bank, the original roof seat and a through course over its
mortises. These are estimates for the game. The fitted face stays plumb.
Only a full panel failure can lodge stone across a passage. The local
loss feeds the wall top, shade, crevices and apron in the survey below.

The builders' map and site order stay fixed. A `Ruin` points back to its
`Wall` by a one-based parent. The top of its surviving structural block
is `Y + Height` in metres. `Year` is the first failure interval or 3200 at
the survey horizon, so a last-interval failure needs the measured loss
to distinguish it. The existing fitted crown can add courses on mount.
Each remaining `Roof` has two full bearings that still reach the slab.
Read this list for contacts and cover. A missing roof leaves fragments
in the court and opens its former shade to the sky.

The 4 m map records the tallest sampled support in `WallCm`. `Fracture`
and `Roots` describe openings and intrusion. `Shade` includes surviving
roofs and projected stone on the poleward side. `Damp` describes retained
moisture. `Debris` below 192 can shelter an animal beside solid masonry.
`Road` measures the strongest remaining wear of a paved metre vertex
in the cell. Shared vertices lose wear once. Surviving road, stair and
causeway records keep the measured span and retained thickness. Plant
and animal surveys decide which sites are occupied. None of these
fractions drives a scripted encounter.

## Replaying the footing

`./lab check world --epochs --stone-art --seed 7` includes a controlled
replay of an exposed stretch. Where a standing panel has lost more than
ordinary weathering can explain, raise the low side and cut the high side
by the same amount. Re-age the whole district with its original centreline,
loads, water and wind. Count the courses saved and check a distant wall
exactly. The replay on 7 kept another 6.50 m of stone. On 105 it kept
2.60 m. The independent section check varies bond, slope direction and
the height of the retained bank.

The paired offline survey against `a67affaa` used the 58 pages in
[the walking study](../woodland-rides.md) and 8100–8115, counting each
page once. On 7, nine of 178 runs shortened. The largest count was 23
of 211 on 6745047826038638358. A first unbounded estimate lost 16.90 m
on a single panel of 18. Limiting the stepped fracture to its own bay
kept every local loss at or below 6.50 m.

| Pages | Runs shortened | Full road before and after | Qualifying 4 m stations | Missed walks | Rejections in both surveys |
| --- | ---: | ---: | ---: | ---: | ---: |
| Earlier 58 | 603 / 10,804 | 38,520.9 → 38,511.9 m | 1,152 → 1,170 | 2 → 2 | 1,391 |
| New 16 | 130 / 3,013 | 9,918.5 → 9,916.8 m | 442 → 443 | 0 → 0 | 514 |

As shade, rubble and regrowth changed, roads moved on 28, 34, 105, 8114
and 12031197. The landings, gates, as-built sites, surviving roofs,
lodged panels, plot counts and rejected candidates stayed fixed. The
longest rejection history was still 247 on 15. On 14 and
8147427626743219373 the longest three-tier views were still only
8 m and 4 m respectively. The walking observer has no role in siting
or ageing the works. Returning crews keep the heights in their chart.

## Where travel changes

* **Fall.** Test the lost length, wind, downhill fall and remaining brace
  of failed courses. A lodged prism needs a far wall, sufficient volume
  and a former paved passage. Resolve at most the strongest qualifying
  overturn in this district. Keep other broken stone as apron cover.
  `Rubble` names the failed run, spans between the two bearings and adds
  a solid block. With all gates shut, both sides need a dry connection
  within the larger district dimension. Retest it after flooding.
* **Pool.** Estimate shallow head from the natural stage, moisture,
  contributing area, grade and flood history. Resolve the deepest
  qualifying enclosed court. Concentrated runoff removes bedding, with
  greater loss on a weak, fractured substrate. Preserve the rim and
  lower only the interior. The flat stage stays at least 15 cm below
  the lowest sampled sill. `WaterRise` is the difference in centimetres
  from the local natural stage. For `Flood`, `Y` is the centre bed,
  `Height` the actual centre depth and `Direction` the approach into the
  room. `FloodCm` measures the depth at the geographic survey node.
  The shallowest line between the two sides of the room determines
  whether a sailor must swim. Some chambers end at a wall.
* **Wood.** A saturated, undercut bank and a cross-channel fall can
  leave a recent tree lodged between dry banks. `FallenTree` references
  the first stand and species. `At ± Direction × Radius` gives its ends,
  from root to crown. `Height` is the diameter, `Y + Height` the middle
  of the walking surface. A [lodged stem](log-crossings.md) carries
  its own tread on two bank seats. The metre grid clears the roots and
  preserves the stream bed and current under the wood. Issued erosion
  sites keep their original single raised surface. The fit and
  `CrossingsHold` examine both bank transfers and three foot lines
  across the ground, edit, timber and half-metre contact grids.

The existing passage proof runs after each new barrier and after the
group of bank crossings. It tests the closed perimeter, both unsolved
locks, reach to working controls, usable floor and the loaded return
through each opening independently. [The offline check](../../tools/checks/World/LayerRuins.cs)
reconstructs the intact survey, follows the surviving road segments
independently, steps the portable contact fixture over each trunk both
ways and tries an 80 cm cut under one span. It separately shelters a
wall, removes a lone shrub, removes traffic from a grazed joint and
drains a source where those comparisons exist. A distant wall or the
original bed provides the independent control. A nearby wall can gain
shade when a shrub is removed.

## Reproduction and limits

Run the offline checks on an independent export. Each observation starts
from the supplied seed. No check supplies an input to production.

```sh
./lab check world --epochs --seed 0 --count 20 --archive
./lab check world --epochs --seed 33 --archive
dotnet run --project tools/budget -c Release -- --archive --seed 0 --count 20 --edges --passes 2
```

The first 40 consecutive island checks used the decay rules in
`d8adf95` with the upstream inputs at `9f871a2`. Of 7,506 original
structural runs, 7,395 lost height. Of 1,353 roofs, 472 retained both
bearings. Thirty-nine falls obstructed a paved opening. The longest
independently measured alternative measured 180 m on seed 21. Seed 23
had no matching overturn and kept all 42 roofs. Water covered the
usable width of 35 rooms, 17 above swimming depth throughout that
section. Forty-seven lodged trunks on 22 islands passed both directions.
Sheltering one wall retained an extra 0.43–3.35 m of masonry. The
traffic comparison had enough local disturbance to resolve a change
on 30 islands. Roots contributed to damage without being the largest
lifetime driver of a wall in this sample.

A coarse stride initially passed short steep sections of timber.
Testing all intersected faces also revealed bank cuts after the initial
fit. On seed 33 a later cut lowered one crossing by 77 cm. The final
fit checks the banks again. On another proposal for that seed a floor
cut exposed a 0.666 grade in the approach. A failed basin now discards
only its private ground tiles. The next eligible basin left a 0.88 m
wading section and a 108 m dry way around the collapsed link. Seed 28
lost a marginal pool in the stricter check.

The occupied site can change when upstream support or access changes.
On the integrated `d8adf95` survey, seed 21 had a 108 m diversion and
seed 32 required swimming through a 1.73 m minimum section. Seed 34
had seven spanning trunks and no inundated room. The portable journey
on the sealed 7/8 chart replayed 33,221 matching steps with 16 and 14
reloads. Its loaded shortcuts saved 61.97 and 35.67 seconds respectively.
These are offline contact and survey results. Renderer alignment, sound,
rigid body response and hardware frame time require separate review.

On Linux x86-64 with .NET 10 and `DOTNET_PROCESSOR_COUNT=1`, the stock
budget check at `8821fba` built, encoded and mounted 27 pairs including
the unsigned wrap. The first pair took 4.51 s. Across all pairs the
median was 2.00 s, p95 7.33 s and worst 8.78 s on 2/3. All 27 hashes
matched a separate run with the same world producers and an explicit
include for the presentation types. Replaying only the accepted aging
phase on 0–19 took 20.9 ms median and 48.8 ms p95. That last figure
excludes failed fits. The pair times include them.

The integrated 0–19 checks at `8821fba` measured 20 distinct pairs of
return distances and 20 obstructions with two-way alternatives of
84–156 m. Eight rooms required swimming across the entire usable width,
ten required wading and two islands stayed dry. Twenty-one trunks on
11 islands passed both directions. The longest budget case included
80 rejected sites on seed 2, with mill foundations and freight access
among the failed constraints. The worst district detour in that run
was 156 m on seed 14.
