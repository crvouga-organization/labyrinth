# The keepers of the high water

Start at the foot of the works. Where heavy loads can climb, a worn approach
turns along a bench and passes a lookout. The outer yard has room to shift a
stone. Across the sill a different set of courts guards the water. Follow
the fall of the supply to the inner lock. A side walk can end in a place of
worship or a sheltered lair without promising another door.

## What the builders can know

Use the dry connected reservation, the natural approach in the survey frame,
rock, soil depth, runoff, exposure, the first plant cover and animal tracks.
The later settlement, its road, the player's walk and the weathered remains
are unknown. The reservation is room for future work. Only one district with
two working locks is built. Keep the reader for previously issued charts.

* Moving a load costs distance, rise and difficult footing. The
  [GRASS walking cost model](https://grass.osgeo.org/grass85/manuals/r.walk.html)
  separates slope from friction. The [US Forest Service trail notebook,
  chapters 2 and 6](https://www.fs.usda.gov/sites/default/files/fs_media/fs_document/trail-maintenance-notebook.pdf)
  explains contour routing and cutting a full bench into a hillside. Compare
  local routes using horizontal metres, climb per metre, vegetation to clear
  and existing tracks. Use the resulting bids only to compare alternatives.
* An embankment needs support. Water behind a wall adds load. See
  [USACE, Retaining and Flood Walls, §6-6](https://www.publications.usace.army.mil/Portals/76/Publications/EngineerManuals/EM_1110-2-2502.pdf#page=154).
  Measure natural height across the footprint, distinguish cut from fill,
  charge for the difference between finished floors, and prefer firm, dry
  foundations. A bonded return supports the high courses. A cell's bond
  estimates relative resistance to loss. It is no calculation of bearing
  capacity, pore pressure, sliding or overturning.
* A high double-faced wall needs transverse ties. The [Stone Trust's
  description of through-stones and hearting](https://thestonetrust.org/resource-information/how-to/)
  informs the distinction between the strength of a foundation and the
  continuity of the wall above it. At each wall thickness of rise
  (1.30 m), allow a course of ties across the faces. Use local resistance
  to estimate how much of that course can carry load. The spacing and
  strength curve are game assumptions. The reference describes smaller
  dry-stone work and cannot certify a monumental wall.
* A crossing needs banks on opposite sides of an actual gap. The
  [FHWA discussion of abutment location and scour](https://www.fhwa.dot.gov/publications/research/infrastructure/structures/bridge/17013/011.cfm)
  motivates keeping the supports out of the channel. Check bank heights,
  clear span and the bed or water under the deck. Leave a level valley
  without a bridge. The grid cannot predict flood return periods or scour.
* An open channel needs head along its length. The
  [FAO treatment of hydraulic gradient, §2.1.4](https://www.fao.org/4/ah810e/AH810E04.htm)
  relates fall to length and separates supply from conveyance. A water
  surface downhill of a high court cannot feed it by gravity. The alternative
  is a real collector above storage, as in the
  [FAO account of rainwater harvesting](https://www.fao.org/4/t0122e/t0122e0c.htm).
  Separate intercepted runoff from a perennial source. Moist soil is not a
  spring. No claim of potable water, steady discharge or a live aquifer.

## What is built

The connected reservation sets an origin. The original inlet fixes the
bearing. Sample dry support every three metres across each twelve-metre
bay. Bay centres stay within 84 m of each local axis. The centre of the
four storage bays stays within 36 m of the reservation origin. These are
limits on the building window. Compare cuts, projecting rock to split,
exposure, flood, soil, vegetation and trails. A sheltered pair of water
courts needs two further bays for the latch and coffer, plus a dry shoulder
all round. Grow both zones by comparing the cost of hauling stone
between founded neighbours.
Keep enough turning and floor area on both sides of a closed sill. Open
an extra crossway where it pays for itself in avoided detour.

The gate has to serve the store. Include the measured bid from the
water courts to its first interior bay, in the eight-metre stations of
the inlet survey. A low gate on a reverse slope can demand an extra
climb and a descent under load. Average the inland fall over all pairs
of occupied bays along the inlet bearing. Charge that grade over the
distance inland to the outer end of each dry thirty-metre apron. The
common starting datum cancels. Cap the charge at one metre of descent
per eight metres, the assumed cost of a contour detour. This compares
building sites. It cannot predict an actual overland journey.

Fit the rigid shutter and load beds before grading the intervening
passages. Where a pan takes half a bay, fit the free landing to the
remaining run at 42 cm per metre before grading neighbouring links.
A short transverse screen conceals an offering. A separate dead end
shelters a lair.

A lookout must see back to the original approach over intervening land.
The outer shrine needs footing and a service road. A bridge needs an
actual watercourse or ravine, two dry banks, a clear underside and a
cost advantage over reaching the same shrine by land. The deck meets
graded bank seats. The deck excludes stems below it without applying
footfall wear to the channel bed. After regrowth, cross both ways from
bank to bank on thirteen tracks. Where the road meets a span obliquely,
deduct the projection of the deck edge and supporting one-metre tiles
from the available climbing distance. A rigid plinth can also take most of
a four-metre road segment. Spread excess rise back through the preceding
links, aiming for at most 30 cm per metre of free run.
At a fork the first bays can occupy the same shoulder. Limit their
crossfall by the same grade without building another path. The first
three metres from an outer gate belong to its level foundation. The
approach from eight metres away therefore has five metres for the climb.

Check the final floor along the centre and 72 cm to either side at
intervals no longer than half a metre. On 93 a shared shoulder rose
34.5 cm in 47.1 cm at the fork. On 110 an incline laid out to the
centre of the gate rose 37.8 cm in the first half metre off the slab.
The pre-fix `--epochs` checks fail at those locations. Both now pass the
same checks and paired archive round trips with the new grade constraints.

Where a short link joins the lane to a doorstep, its two end caps may
overlap. There is then no spare run to project its slope past either end.
Use the closest end height there. On 222 the 89 cm tie from the gate
approach had projected its rise two whole lengths beyond the junction.
At (−26.57, −97.35) the outer shoulder now rises 32.06 cm in 47.14 cm,
down from 33.4 cm against an unchanged 32.84 cm limit. The paired survey
still records 61 rejections. Run `./lab check world --epochs --archive
--seed 222` to check both shoulders, the central lane and both banks.

A second refuge lies outside the works where cover, wind shelter, rock
and forage support it.

Test the original rock profile against each level bench, wall, plinth,
deck and road. A wall straddling a bench edge projects 65 cm beyond
the graded soil. Include that toe and the ends of each jamb. A rock can
stay under a bridge when its crown clears the underside. Record each
cut once with the original position, dimensions and lithology, the
one-based geological parent and the rock's cell.

In the [water court](water-court.md) the six-by-four-metre collector
feeds a two-metre rill. The builder adapts its fall to the bank, from
4 to 14 percent. A nominal nine-square-metre tank sets a design depth
up to 0.85 m.
For the surveyed month, multiply rain in metres by 24 m² and a runoff
coefficient between 0.55 and 0.80 set by stone resistance. Divide that
volume by the nominal tank area. The metre grid approximates the rim and
sloping sides. The water and bed surfaces are baked. This collection
does not refill the player's barrel or operate a lock by itself.

## Handoff and falsification

Bake the works in metres. Use the same floor for the builder's record and
the fitted chart. Keep geographic roots and unit directions, a source in
the earlier survey and the physical extent of each object. The four real
apertures, controls, movable loads and chest belong to the existing Works
and simulation. The builder records their resting places. Never export
the search graph, a solution order or a second set of lock states. Keep
the precise centre and span of each solid for decay. Animal refuges are
habitat evidence for the next owner, never a cue to spawn an encounter.

* The four-metre cells store the actual support in centimetres. `Floor`
  counts three-metre elevation bands from the lowest occupied level.
  Adjacent terraces can occupy different bands. Covered galleries have
  real soffits and two bearing walls. A band alone adds no walkable roof.
* `WallCm` is the tallest local run. Weathering receives one wall record
  per block, in order, with centre, half-length, base, clear rise and rock.
  The natural rating discounts stone resistance for soil and flood. For
  a wall let `n` count tie courses and `r` be resistance in [0, 1].
  Divide the remaining weakness by `1 + n × r` to estimate the bonded
  fraction. Paths and untied footings retain the natural rating.
* Gate subtypes 0–3 identify the outer aperture, grille, shortcut and
  sluice. The radius is half the clear width. Mechanism subtypes 1–5
  locate the pan, ballast, plate, cask and latch. The treasure record
  marks the closed chest. The live load and gate states stay with the
  expedition. Guardian 1 takes a sheltered inner branch. Guardian 2
  takes a reachable slope beyond the walls. Their site orientations face
  the accessible approach. See [the refuge checks](guardians.md).
* Roads, causeways and stairs carry uphill direction and grade in
  half-percent units. Their height is paving thickness. A stair uses a
  continuous ramp for movement. Bridge height is deck thickness below
  its top, radius is half-span and subtype is full width in decimetres.
  Towers and shrines use square footprints inscribed in their radius.
  Set the base one 12 cm paving course below the lowest sounding to seat
  the corners and the ground between them. Keep the intended crown height.
  Roof height runs up from the soffit. The immutable survey still contains
  the original hills.

Run `./lab check world --epochs --seed 0 --count 20`. Compare actual walls,
thresholds, controls, supply, route profiles, distinct foundations and
vertical separation. Halve the collector rain on a copy and check the
water level against the same gates and walls. Place a rock under the
tower on a second copy and demand the precise quarry record while every
other work stays put. These interventions run in the checks only. For the
occupied approach, export a pair with
`./lab check world --epochs --seed 12 --archive --export .local/landfalls`.
Run `./lab check world --seed 12 --mount .local/landfalls/12.chart --sight`
to measure both walks, then repeat in pairs. Sight and the later town
route stay outside the builder. Keep failed sites and report the slowest
adjacent pair against 20 seconds for both landfalls. A 1.60 m sightline
in a portable check is a proxy. It cannot establish the player's view,
animation, mix or frame time.

## Portable field notes

The `8f2f676` construction rules passed all seventy surveys in the
independent `./lab check world --epochs --seed 0 --count 70` run. Each had
10–11 occupied precinct types. Relief includes the outer posts. The two
measures of newly accessible floor refer to the same district after
opening the grille.

| Measured quantity | Least | Median | Greatest |
| --- | ---: | ---: | ---: |
| Relief of the works | 10.6 m | 27.9 m | 44.9 m |
| Service roads and spans | 58.6 m | 155.6 m | 324.9 m |
| Monthly stored depth | 0.13 m | 0.33 m | 0.63 m |
| Newly reachable dry floor at 1 m | 5,487 m² | 6,486 m² | 7,188 m² |
| Newly reachable dry floor at 0.5 m | 5,804 m² | 6,836.5 m² | 7,547 m² |

A crossing paid for itself on 29 islands. Regrowth had obstructed two
intact spans on 21 and 52. All thirteen lanes passed after excluding
stems from the deck footprint. A corner check missed 11 mm of daylight
at the outer shrine on 61. The deeper bed left about 109 mm of embedment
on that edge. No country road failed on a pier. Island 20 took the most
rejected fits at 98.

Checking the wall faces separately on 67 exposed four rock overlaps
of 7–54 cm beyond the level bench. On `8f2f676` this gave five quarry
records in total. All 515 original sites, both grids and the 365
weathered sites matched after resolving the 166 shifted wall references
to their parents. Floor area and the 469 m outward and 129 m return
passages stayed fixed. On 46 a rock in a terrace cell had 67 cm of
clearance from the wall and stayed in place. Restoring the old excavation
in isolation made the new check reject the rock at (51.68, −55.58) on
67. The same check passed on 46. Recheck both with
`./lab check world --epochs --seed 67 --stone-art` and seed 46.

An improved settlement crossing can admit an earlier candidate on the
same island. On 45 the fit that passed after 30 rejections on `88f8a7c`
gave way to one accepted after four. The new site had the least new
floor in this sample and two clear views at four-metre intervals.
Rebuilding with just that original bearing and no landing or later
occupation reproduced its intact records. Across all seventy islands,
deepening the plinth beds preserved the counts of viewing stations,
floor area, service road length and water depth.

The public `./lab check world --sweep --sight` passed 58/58 islands on
both `fa77dcd` and `8f2f676`. On `fa77dcd` five further surveys beginning
on 2026122007485311 also passed. To recheck a recorded approach,
run `./lab check journey --seed 45` followed by
`./lab check world --seed 45 --sight --recorded`. Each pair includes
its successor. On the recorded approaches to 12, 16, 19, 45 and
6182856564822687580 three courses stayed visible for 50, 90, 161,
72 and 119 consecutive ticks at 30 Hz. Start the last pair on
6182856564822687579.

A successful sight check can still be a short glimpse. Starting on 49
and 8071651 gave only 19 and four consecutive ticks respectively on
their second islands. An offline check sampled 198 stations one metre
apart on 8071652 between 28 and 220 m from the entrance. With an eye at
1.60 m and pitch of −0.08 rad, four stations passed looking forward and
21 passed allowing turns of up to 45 degrees. Omitting tree silhouettes
only in the observer gave 175 clear forward stations. Replacing worn
walls with their intact forms instead gave ten. No trees were removed
from play to improve this view.

On `fa77dcd` the portable `./lab check journey --sweep` completed 37
two-island journeys, including 1,110 reloads. The loaded shortcut saved
22.23–108.77 s, with a median saving of 37.45 s. The shortest saving
was on 30. Seed 7 with four sailors, `--actions --replay --overnight`,
reproduced 33,788 steps with two trophies per sailor. On `8f2f676`,
the overnight 67/68 replay matched 38,016 steps. Four sailors banked
both rewards once each. The loaded shortcuts saved 75.57 and 107.73 s.

On Linux x64 with .NET 10.0.14 and one logical processor exposed to
the runtime, `Budget --release --seed 0 --count 20 --passes 2 --edges`
measured 54 two-island builds on `8f2f676`, including encode and
readback. Pair times were 2.88 s at p50, 6.46 s at p95 and 7.79 s at
worst on 19/20. Raising the ancient works peaked at 360 ms across both
islands and all retries. The 27 chart hashes matched on the second pass.
Cumulative allocation reached 992 MiB for a pair, including at most
28 MiB in the ancient phase. This is allocation over time. Peak live
memory, browser startup, rendering and network transfer were unmeasured.
