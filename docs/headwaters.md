# Follow a stream uphill

The bare survey owns the river. `Watershed.Build` establishes normal monthly
rainfall, erodes the rock twice and routes the resulting bed to the sea.
`Drainage` uses the edges of the actual terrain triangles. Each upstream
sample contributes 16 m². Nothing in this calculation reads a settlement,
mill, camera or route.

A valley collecting 5,760 m² sustains a perennial channel. On smaller
tributaries, estimate depth to saturated soil from that valley floor.
Allow two centimetres of recession per metre of path and four per metre
of ascent. The wet surface layer reaches 36 cm plus 0.08 cm per mm of
normal monthly rain. Within it, steep or rainy hollows can expose a
runnel with less contributing area (48 to 112 samples). This slope and
area relationship follows [Montgomery and Dietrich](https://doi.org/10.1029/WR025i008p01907).
The dimensions are game approximations for a four-metre grid. They do
not model aquifers or predict discharge in litres per second.

Trace forward from the divides. Seepage starts with a 5–12 cm section.
Incision increases by at most 12 cm per step up to the depth supported by
contributing area. Local constrictions slow shallow water. Interpolating
the cut against either bank gives its width. Pond surfaces stay level
until their spillways. A wet incoming reach never becomes dry on its
way to the sea. A permeable feeder above a flowing head can supply a
spring under the existing rock survey rules.

Dry hollows retain water according to upstream area and seasonal rain.
Soil moisture and flood exposure feed fertility, marsh, cover and plant
succession. Halving seasonal rainfall reduces currents and dries feeders
without moving the bed, stage, rock, catchment or receiver. The authority
stores these samples once in the chart. Terrain sampling, coast selection,
the brook mesh and water contacts share them. The live water system owns
the response to weather.

## Reproduce

Run `./lab check world --epochs --seed 7 --count 2` for the focused land
checks within both island histories. The checks rebuild contributing
areas, inspect every flowing reach through quiet spills at eighth-edge
intervals and compare half rain and reduced historical transport.
Use `./lab check world --stage reserve --seed 0 --count 2` to inspect
connected dry ground before founding a port. Use the same north-up
scale for comparisons. New landing choices can move the world frame.

## Matched offline study

Against `efab2484`, the first trial exposed every qualifying tributary
back to the area threshold. On seed 0 at scale index 0 that changed 280
flowing stations to 1,039 and split the usable uplands on all four scales.
With recession there are 430, leaving 1,305 reserved bays. Seed 32 keeps
1,403 bays at index 0 but loses its former fits at 1 and 3. The maximum
unsigned seed still fails at index 0 and passes at 1. Across all four
scales for these seeds and 7 and 8, bedrock, resistance, contributing
area and receiver were unchanged at every sample.

At the original mill sites, follow these geographic cells north-up.
Widths are contiguous wet samples every centimetre across the current,
so bends can include another arm. These are terrain checks before grading.

| Seed and scale index | Feeder moisture out of 255 | Spring cell | Depth and width | Wheel cell | Sea cell |
| --- | --- | --- | --- | --- | --- |
| 7, 1 | 124 → 183 | 75016 | 10 cm, 0.66 m | 75724 | 77489 |
| 8, 0 | 139 → 206 | 70346 | 10 cm, 0.94 m | 75634 | 79517 |

Previously 7 began at the wheel, 52 cm deep. Its new spring is 11.31 m
upstream, with 2.88 m of water surface drop to the wheel. On 8 a marsh
feeds a spring 16 m upstream of the previous start. Both classifications
come from rock and soil tests. Rendering, vegetation visibility and
sound still require a walking review.

## Withhold the first harvest

Run `./lab check world --seed 7 --mill-demand` to compare both landfalls.
Run it on 0 to include a different pair of watersheds. The check rebuilds
each bare survey at the accepted scale, recovers the original shore and
follows the first seven years of occupation. With zero sacks brought for
grinding, the reserved bank carries no drive, address, miller or mill.
Delivering the field's normal yield installs the axle and grades its floor.
All 124,609 natural cells on each of 0, 1, 7 and 8 retained their bed,
stage, catchment, drainage link, current, moisture and landform. The check
also follows the strongest wet feeder and the downstream path to salt
water. Available hydraulic power at the two wheel sites above was 21.15
and 45.45 kW respectively, before conversion losses.

This comparison stops at the commissioning decision. A complete port
still requires a workable bank and a farm. The reach can influence which
landing succeeds. A dry interval after settlement reduces the work of
the existing mill. No diversion or artificial source is cut.
