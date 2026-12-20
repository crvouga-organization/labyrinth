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
The actual walking surface still needs a separate check at both shoulders.
A second refuge lies outside the works where cover, wind shelter, rock
and forage support it.

Only a rock that intersects a work or its access is quarried. Retain the
original rock with its one-based parent, position, dimensions and lithology.

The six-by-four-metre collector drains toward a two-metre rill with a
six-percent fall. The nine-square-metre cistern stores up to 0.85 m.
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

In the independent export of `5b3b09f` with the deck clearance from
`55af9d8`, `./lab check world --epochs --seed 0 --count 70` passed all
seventy surveys. There were 10–11 occupied precinct types per island.
The reported relief includes the outer posts. The two measures of new
floor use distinct sampling intervals for the same locked district.

| Measured quantity | Least | Median | Greatest |
| --- | ---: | ---: | ---: |
| Relief of the works | 10.6 m | 27.9 m | 45.4 m |
| Service roads and spans | 58.6 m | 152.4 m | 324.9 m |
| Monthly stored depth | 0.13 m | 0.33 m | 0.63 m |
| Newly reachable dry floor at 1 m | 5,504 m² | 6,486 m² | 7,188 m² |
| Newly reachable dry floor at 0.5 m | 5,806 m² | 6,835 m² | 7,547 m² |

A crossing paid for itself on 27 islands. Roots obstructed two intact
spans before the deck clearing, on 21 and 52. All thirteen lanes passed
afterwards. The only naturally required rock extraction in this run was
on 67. Island 20 took 98 rejected fits. Island 62 had the smallest new
floor. Checking only the four corners missed up to 11 mm of daylight
between the bearings at the outer shrine on 61. Bedding the plinth below
the lowest sounding left about 109 mm of embedment on that edge.

The public sight sweep at `5b3b09f` confirmed all 58 islands. Starting at
the maximum unsigned seed with `--count 51 --sight` also confirmed the wrap
and 0–50. A station can still be a short glimpse. On the recorded walk to
50 the longest continuous view was 19 ticks at 30 Hz. Recheck with
`./lab check journey --seed 49` followed by
`./lab check world --seed 49 --sight --recorded`. The same paired checks
starting on 45 and 6182856564822687579 gave 277 and 119 consecutive ticks
on the previously missed islands 45 and 6182856564822687580.

On `88f8a7c` the public creation benchmark used a single .NET worker on
Linux x64. Running `Budget --release --seed 0 --count 20 --passes 2 --edges`
measured 54 two-island builds. Pair times were 3.61 s at p50, 6.95 s at
p95 and 9.30 s at worst, on 19/20. The ancient construction phase peaked
at 0.34 s across both islands. The 27 chart hashes matched on the second
pass. These figures precede the deeper plinth beds and exclude browser
startup, rendering and network transfer.
