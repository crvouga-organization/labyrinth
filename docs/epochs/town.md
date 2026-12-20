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

A timber haul can turn once around the seed tree. Both the direct route
and a detour have to fit the same 28 m dry haul, with at most 23 cm of
rise per half metre. Keep the worn strip and the adjacent metre samples
off the reserved root. A `Trail` with cause `Timber` follows the cut.
Each segment names the founding grove by source cell and the felled tree
by parent record. Later journeys pay for crossing the grove. A road can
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
  against later grading. Recheck the finished crossing after construction.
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
accepted shore's shelter to zero. It checks a loss of maritime supply while
grain yield, the first six plots, water source, field and ancient walls stay
fixed. The full checks also compare each ordered walk against the mounted
collision query in both directions, the swept shop approach, the light from
three positions at sea, and every timber cut against surviving stems.
