# People arriving by sea

## Why here

A fishing household weighs time afloat, a safe landing, fresh water and
the walk to a buyer. A ship can call where a family cannot live. The
[FAO guide to artisanal harbours](https://www.fao.org/4/V5270E/v5270e01.htm)
connects storm shelter and soundings to the cost of access on both sides of
a quay. Its [landing and marketing guide, sections 3.4 and 3.7](https://www.fao.org/4/T0388E/T0388E03.htm)
adds distance to catch, water, markets and space to expand. Keep the original
coast. A bad approach or an unreachable bank rules out a port. A poor trading
link can leave a landing and vacant buildings served by a passing boat.

A light has to be seen by a sailor following the approach, particularly
where a shoal can be mistaken for deep water. [Trinity House describes the
use of leading lights](https://www.trinityhouse.co.uk/lighthouses-and-lightvessels)
and [the effect of focal height](https://www.trinityhouse.co.uk/about-us/trinity-house-faq/why-are-lighthouses-different-colours-and-heights).
At this scale screen the rays against local terrain and obstructions. Ignore
curvature and atmospheric refraction. For a mill distinguish catchment power
from the current actually engaging the paddles. [The Microhydropower Handbook,
section 2.5](https://www1.eere.energy.gov/water/pdfs/doewater-10107-vol.1-pt1.pdf#page=47)
relates available power to discharge and head. The fitted undershot wheel
uses local velocity in metres per second, immersion and bed clearance. Its
turning rate is a proxy for work, without a measured grain throughput curve.

## Who comes next

[FAO's framework for land evaluation](https://www.fao.org/4/x5310e/x5310e02.htm)
compares the needs of each use with the ground that can support it. Tillage
needs a whole workable strip, root depth, moisture and tolerable flood and
salt exposure. Pasture needs forage, drinkable water and a way to shelter.
Hauling timber and returning with game require accessible woodland and
wildlife. A steep wet bank can supply water while remaining useless as a
foundation. Thresholds and yields here are game assumptions.

Build in time order. First hands unload and make homes. Water, pasture and
fields support more households. Trips to those places wear paths, and
specialists can then compete for a frontage where customers already pass.
[Helbing, Keltsch and Molnár](https://arxiv.org/abs/cond-mat/9805158) model
the feedback between walkers and the attractiveness of existing trails.
Use a bounded sequence of trips and route costs. Houses lose occupants
during shortages and a repair should use less wood than a new building.
Only surviving households create present demand. [Gaynor and colleagues](https://pubmed.ncbi.nlm.nih.gov/29903973/)
observed animals changing activity around people. Use local disturbance as
a pressure on daytime exposure. Keep the renewed animal map intact and let
live animals decide when to move.

## Trace and test

Work in the landing frame for buildings and crossings. Store geographic
metres, support height above datum, extent, orientation, year since arrival
and the earlier resource cell for each decision. Grid spacing is 4 m.
Fractions range from 0 to 255. Keep felling, tillage, traffic and safety
in the town overlay. Retain dated decisions when a dwelling empties.
The charter and stocks describe initial conditions. Life owns live trips,
animals, stock and exchange. A request for supplies confers no reward.

Run `./lab check world --epochs --seed 0 --count 20` in a private export.
Change access to one resource while keeping the original bed, harbor frame
and earlier maps fixed. Check the consequence, an independent invariant,
the earliest settlement and the worst rejected fit. Repeat the route and
contact checks on the actual fitted chart. A survey sight test is an offline
approximation. The player and live mix require separate review.

## What the charter records

The town's clock starts when the boats land. The quay, well and fishing
grounds date to year 1. Fishing and garden households occupy the first two
addresses in years 2 and 3. The holding opens in year 5. The first trip that
actually crosses midstream pays for the bridge, from year 6 onward. An axle
seat is reserved before construction. Only after the crop is available does
the mill go up, in year 9. A light, a common market, a seller and an inn
follow the first traffic in years 11–15. The chart keeps the six charter
plots in their issued order. Read the year on the site to recover chronology.

Each of eight 20-year intervals has one representative season. Two sacks
per occupied address pay for food. A fishing household's catch depends on
local depth, food, shelter and stock left after the previous catch and
renewal. Grain needs cultivated area, moisture, hands and milling capacity.
Imports depend on exposure, crew labour and exchangeable goods. Households
can spend the **previous** surplus. A repair uses one load of timber and a
new dwelling uses three. Cargo carries some loads. Local cutting needs a
real, uncut stem at least 3 m tall and a short dry haul to the yard. A cut
is recorded against that tree and the inventory loses it. The founding
expedition carries its first house frames.

Before another house can claim land, the yard reserves an actual stem in
the regrowth survey. Clearings, graded ground and the lantern's sightlines
exclude a root even if the surrounding four-metre cell looks wooded. A
new house leaves the root outside its foundation, the 4.3 m grading verge
and the metre lattice which supports the tree.

A timber haul can turn once around the seed tree. Both the direct route
and a detour have to fit the same 28 m dry haul, with at most 23 cm of
rise per half metre. Keep the worn strip and the adjacent metre samples
off the reserved root. A `Trail` with cause `Timber` follows the cut.
Each segment names the founding grove by source cell and the felled tree
by parent record. Later journeys pay for crossing the grove, allowing
2.45 m for freight wear, 1 m for adjacent roots and the diagonal of a
metre grid square for interpolation. A road can
still consume the last standing tree when no other route is affordable.
A depleted camp supplies no local shafts, even if the lease survives.

An occupied town keeps at least the six charter trades. Losses empty the
most recent addresses first. Repairs precede new construction. Repeated
shortage at the charter size closes the port. A trader on a passing boat
can still provision a visitor at a vacant landing. A permanent shop needs
at least 14 occupied addresses and eight incoming sacks. A smaller active
port has a travelling seller. The thresholds, 200 m one-way employment
limit and crop and stock curves are game assumptions.

## Records for play and inspection

Convert `SiteRecord.At` from geographic metres with `Frame.ToWorld`.
A source cell is zero-based. Parents are one-based indices into the named
bank. Town references to plants and animals use **regrowth and renewed
wildlife**. Addresses retain their date after a vacancy. Repairs receive
a fresh occupation date. `Feature.Workshop` also records the fold, repairs
and vacancies. Follow the resident's parent to select a workplace.

| Subtype | Livelihood | Issued trade | Station and source |
| --- | --- | --- | --- |
| 0 | Miller | Mill | Loading door and measured wheel current |
| 1 | Innkeeper | Inn | Market and its earlier court |
| 2 | Fisher | Fish | Landing and productive seawater |
| 3 | Shopkeeper | Market | Seller's side of the stand and incoming shipping |
| 4 | Gardener | Garden | Kitchen plot and soil |
| 5 | Farmer | Grain | Crop via the field gate and cultivated soil |
| 6 | Sailor | Fish | Landing and ship berth |
| 7 | Hunter | Grain | Camp, grazing range and a huntable colony |
| 8 | Forester | Grain | Camp, woodland and an individual tree |
| 9 | Merchant | Market | Moving seller's stop and incoming shipping |

* Filter `Town.Sites` by `Feature.Resident` in order for occupied plot IDs.
  Each bed points to a workplace in the same bank. Both carry the job ID.
  A trail with cause `Occupation` points to the resident. Its subtype is the
  one-based plot number. The ordered vertices run from the outer doorstep
  to the work station. The reverse is also checked. Life can replan around
  changed contacts and record delays. Income counts sailors, hunters and
  foresters as contributors to exchange.
* A `Shop` at the counter identifies the supplier. `Stock` at the seller
  carries initial sacks, linked to shipping. Use the port's price and the
  actual attendant, walking route, stall and boat state for a purchase.
  `Quest` at the counter records evidence of access or salvage, linked to
  the entrance or damage there. Its existence neither marks the destination
  nor proves any live exchange.
* A bridge or road segment extends from `At - Direction * Radius` to
  `At + Direction * Radius`. Subtype gives width in decimetres. For a
  bridge, Y is the top and height the deck thickness. The first sounding
  describes a possible crossing at midstream. At construction, dry supports
  must carry the entire 3.8 m width between guards. Extend by up
  to 2 m per bank to reach firm metre samples, with a 16 m overall limit.
  Measure stage across the entire deck at intervals of at most 12.5 cm.
  Allow 19 cm above the highest measured water. Grade the dry seats 8 cm
  below this level and measure the ground again. If a ridge intrudes, lift
  the boards to leave 4 cm over the crest. The deck can rise by at most
  55 cm and the centre of each dry seat can change by at most 1.35 m.
  Allow a step of up to 20 cm. Keep the metre of land beyond both ends
  dry through to each guard, reserving its supporting grid corners
  against later grading. A road can approach at an angle or turn away
  before the span. Check the full deck and these two transfers against
  the joints of each exposed rock. Sweep the loaded shoulders around the
  four edges using the same planes as a walking body. A blocking stone is
  split for the crossing in its construction year. The town's quarry
  points back to the original rock, which remains in the land survey.
  Recheck the finished crossing after construction.
  A wet or steep approach rules out the crossing. A dry bench is a
  `Terrace` with peak cut or fill in metres. After exhausting the ordinary
  freight field, a second field from the old entrance can identify one
  contour crossing up to 18 m long. It must retain both dry shoulders.
  Cut plus fill is bounded at 52 m³ on the metre lattice, the largest
  correction at 1.7 m, and imported fill at 4 m³. It cannot overwrite
  old foundations, reserved ground, flowing water or a log's bearing.
* `TownCell.Year` is first ground use. Clearing, cultivation and traffic
  are coverage or pressure fractions. Timber counts surviving roots.
  Fish records residual local capacity. Game starts with a reachable
  grazing range of hare, deer, goat, boar or waterbird. Human traffic and
  clearance reduce daytime exposure to game and predators. Residual
  pressure at an abandoned port is 12% of peak. Seasonal stock, habitat
  pressure and the short timber haul are approximations. Live population,
  deliveries, purchases and reactions remain separate state.

The flock browses on discrete patches. A 2.2 m strip from the fold to
the drinking bank stays free of grazing stations. The centre of that
strip is also the farmer's hay pickup. Without room to pass an ewe there,
a farmer on an otherwise open route can miss the delivery. The checks
sweep from each patch back to the pickup. Live sheep still cross the
strip and can delay a worker.

The offline comparison replays the original inlet and aging, then sets the
accepted shore's shelter to zero. The charter's one fishing boat must bring
in less and imports cannot rise. Check both loads before rounding and match
the whole sacks in each census. Grain yield, the first six plots, water
source, field and ancient walls stay fixed. The full checks also compare
each ordered walk against the mounted collision query in both directions,
the swept shop approach, the light from three positions at sea, and every
timber cut against surviving stems.

On the `27a93c1` survey both of these exposed quays eventually emptied.
The original check required a whole sack to disappear. Both lost fishing
time without crossing a rounding threshold. Use
`./lab check world --epochs --seed 142 --day --market --archive` and repeat
with seed 192 to exercise the passing boat, purchases and request.

| Seed | Shelter removed | Catch in sacks | Imports in sacks | Fish, imports and grain in either census |
| --- | ---: | ---: | ---: | ---: |
| 142 | 0.289 | 2.486 → 1.734 | 0.182 → 0 | 2, 0, 6 |
| 192 | 0.205 | 2.487 → 1.903 | 0 → 0 | 2, 0, 8 |

## Dry floors and transmitted power

The candidate bank and the finished sill describe different surfaces.
A dry, sloping lot can admit water when cut flat. Compare the river stage
with the proposed pad before bidding, then check the fitted surface after
the market and last house have graded their margins. A sound pad stays as
built. For a disturbed one, restore only the dry metre samples supporting
the building. The rotated terrain and those metre triangles can leave a
crease between level corners. Trim at most 8 cm on the three contributing
supports, in proportion to their interpolation weights. This allowance
explains why a 6 cm difference from the centre does not by itself rule
out a lot. Neither the river stage nor a submerged vertex is changed.

Keep the lower surface of the 18.8 cm slab in the ground and turf below
the boards, 2.8 cm above the sill. Sample all occupied and vacant floors
at intervals of at most 17 cm before chart approval. An independent 6 cm
grid checks the installed result. Both are finite measurements. They
cannot certify every point between probes.

The mill competes on both sides of the measured current. A candidate
requires a dry bank, room for a bearing on a long wall and a reachable
loading door. Reserve 64 cm from the prepared pad to the axle, allowing
for the sill, floor, 49.3 cm bearing clearance and uneven terrain. Relative
to the centre, lower the grade at most 80 cm or raise it at most 45 cm.
Keep 9 cm above the highest stage measured under the proposed mill.
Fit the wheel to the finished paddle sweep. Its year 9 site retains the
commission and source cell, with the final axle and wheel dimensions.

Measure the full rotating envelope from the outboard bearing to the near
wall, including the 14.3 cm shaft radius and the wider 24.1 cm sleeve.
The independent check also builds the bearing for an occupied mill and
measures where its feet meet the floor. These checks cover ground and
water clearance. Moving bodies require their own collision tests.

### Paired bank studies

On the same unoccupied survey as revision `a3405c2`, the seed 43 mill
needed a 35 cm lift. An initial bid rule also discarded a dry garden by
comparing its upstream corner with its centre. The changed garden shifted
traffic and lost a freight approach, taking the shore search from 94 to 95
rejections. Measuring the actual support retained the first inlet, all
16 addresses and 353 m of one-way work travel. Seed 5 had a submerged
vertex beyond a mill corner. Uniform fill raised a neighbouring ridge
and cost ten further rejected shores. Weighting just the contributing
supports retained the first usable fit with three rejections.

On seed 15 the original shaft passed 10 cm below the bank. Lowering the
foundation by 60 cm retained the current and 34 cm of paddle immersion.
The nearest ground was then more than 47 cm below the bounding box of
the shaft. These are portable chart and mesh studies. No camera or seed
participates in the placement rule.

### The low tree at the stern

Start `10000000000000016` exposed a false alarm in the horizontal
tree test. A 7.14 m stem grew at (216, −664), on a bank 6.04 m below
datum. Its axis lay 0.761 m from the stern sightline, inside the old
0.857 m exclusion. The ray was 7.72 m high at the projection. Even the
highest vertex of the earlier crown reached only 1.24 m above datum.
Conversely, a wide crown beside the shoal could touch the beam without
its stem entering either service strip.

Retain the two three-metre strips for boat operations. At the stern,
ship centre, berth and charted shoal, trace the inclined sightline from
eye height to the bottom of the lit band. Reserve a vertical cylinder
through the full tree envelope, allowing 12 cm for horizontal gusts and
2 mm for vertical rounding. This is conservative where a tree has a bare
lower trunk. Run the test when granting a forester's lease and again at
the last felling. Keep the living parent in the renewal map. Existing
charts keep their original stems.

The independent check solves the entire horizontal chord and compares its
lower eye height with the crown. The synthetic control grows one tree
10 cm until its near edge screens the lamp, then moves it two metres
sideways. On the measured 17bfc8b comparison the four bearings removed
one additional tree on each of 2, 6, 16 and 17, with unchanged counts on
the other sixteen. Check the moving envelope and the open view together.

```sh
./lab check world --epochs --canopy --archive --seed 10000000000000016
./lab check world --epochs --canopy --archive --seed 0 --count 20
```
