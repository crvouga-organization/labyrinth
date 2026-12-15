# A port over eight generations

The input is one complete, unoccupied island. The inlet compiler owns the
coast, water, soil and feasible public sites. The town compiler refines
the measured 112 × 96 m landing district on a 0.5 m lattice and returns
one freight walk, a bridge, foundations, building addresses, cultivated
parcels, wear, a census and household records. It never edits the natural
survey. The inlet and town keys must identify the same installed island.

## What caused the town

- Measure nearshore nursery area, dry plant cover, soil fertility after
  flood exposure, and the longitudinal current through the wheel. The
  original soil channels include the wider watershed. D8 drainage on the
  fine patch supplies an extra local penalty for concentrated runoff.
- Survey the cheapest sound crossing with two dry abutments. The water
  remains under a separate timber slab. The charter supplies the first
  mill and lodging work. Consignments break ground in descending order of
  demand. Every route is searched over the real slopes, wet ground and
  buildings. A bridge needs journeys reaching both ends of the span.
  The crossing is surveyed up front and reserved for trade. A settlement
  can stay on one bank for several generations. The study shows the
  bridge once full crossings first occur. Earthwork and access estimates
  assume the potential span throughout, with no separate construction delay.
- Each step covers 20 years of household succession and one representative
  trading season. An incoming family or a younger branch can take up work
  if there are sufficient orders and timbers. A split carries its own
  people and stores. Empty buildings spend at least one census vacant.
  Repair costs less timber, but conversion and haulage still matter.
- Households bid on measured parcels. Price the actual routes to suppliers
  and customers, access to water, frontage, relief, flood risk, shared
  courts, crowding and floor area. A busy bench can pay for a loft. The
  available floor space then constrains the next household. Gardeners
  reclaim fallow beds or cultivate an accessible fertile patch with its
  own gate. New roofs and gardens reduce future woodlot regrowth.
- Fishing effort removes stock. Survivors and nursery area determine the
  next return. Crops respond to soil, rainfall, grade and flood exposure.
  Inland grain is limited by the wheel's throughput and yields four
  sacks of flour per five milled. Exports of spare catch pay for imported
  provisions and timbers. People earn from actual work and pay for long
  walks through reduced productive time. Stocks, need and income affect
  births, departure and subsequent work.
- Business and water journeys preserve their easements. Public carriers
  can reroute each generation. Repeated passages lower travel cost and
  broaden tread, while a disused frontage fades. No candidate may cut
  across existing journeys. Only occupied walls, the pier and the deck
  bearings justify foundations or grading. Trampling compacts soil by
  at most 32 mm, bounded by dry height and each triangle's slope margin.
  The wet bed and outer two metres keep their original elevations.

The exposure and productivity curves are authored approximations for a
small game port. A food sack represents one person's provisions for the
sampled trading season. Timber units represent framing material. Plant
cover is a proxy for a coppice, sheltered shallows for fishing potential
and the local valley soil for the inland grain trade. A census tracks a
working pair and up to one further pair per address, plus dependants.
These quantities do not specify a live actor count. The fixed mill and
inn indices, civic sites, rectangular foundations, cardinal doors, timber
span, outgoing track joint, census and active address capacity and local +z approach
are compatibility constraints. The counts of families and jobs emerge
from investment, succession and production. An unsupportable district
fails validation.

Before anyone moves in, test both bridge bearings after grading and
check access from the landing with the mill in place. If the mill,
market or well is cut off, or a loaded journey inland is impossible,
`try_bake` reports the rejected island ID. The caller can consider the
next landing on that island. No partial catalogue is returned. The
ordinary standalone bake still fails on a rejected site. A control
closes and reopens the mill entrance on the same occupied survey.

Workers first try the midpoint of each side of the well or counter.
If those positions are blocked, they can move along a face within reach.
Every choice still needs a walk from the landing. After compaction, the
mill's fixed wheel alignment can leave its doorway partway between survey
vertices. If the rise exceeds 26 cm, the mason cuts or packs the foundation
under the sill to leave 20 cm. The walking surface supplies the interpolation
weights. The lane and streambed keep their levels. The compiler tests both
signs of the rise, a level approach and an obstruction at each midpoint.

## What is available in play

Keep the terrain, bridge and carriage interfaces together. All positions,
heights and route distances use game metres. The mill is plot 0 and the
inn plot 1. Later plots keep construction order even through vacancy.
The public market stand is separate from merchants' homes.

- `terrain::plots(seed)`, `terrain::door(seed, i)` and
  `terrain::town::trade(seed, i)` give a footprint, a standing position
  one metre outside its facade and its original trade.
- `terrain::town::history(seed)` returns the optional settlement history.
  `household(seed, i)` indexes precisely the same standing buildings,
  including vacancies. Zero residents means vacant. `vacant_for` counts
  cohorts since departure, with one for the first vacant census. Age at
  the last census is `(generations.len() - founded) * COHORT_YEARS`
  using the one-based founding number. `work` is the last use,
  `workplace` the actual destination and `work_m` the rounded one-way
  walk. `trips` counts the last season's work, supply and water journeys.
  `income`, `stores` and `shortfall` are provision sacks.
- A `Holding` gives a field rectangle, gate, last tenant index and last
  yield. `tended(&history.households)` distinguishes active fields.
  Initial life and navigation compilers can use occupied addresses,
  adults, gates and local surpluses. Live work, stock, memory and
  ownership remain in the simulation. The history never schedules an
  encounter or a harvest during play.
- `terrain::town::route(seed)` begins at the dry pier end and meets the
  inland connection exactly. The next four metres have 1.35 m of side
  clearance. `bridge(seed)` supplies the slab and `rails(seed)` its solids.
  Deck half-width is 1.65 m, rail centres are ±1.50 m, rail half-thickness
  0.08 m and height 1.05 m. `well_side(seed)` and `stall(seed)` are
  unobstructed positions outside the corresponding solids.
- `inside(seed, q)` selects the fine site. `height(seed, q)` gives the earth
  on the same triangles as collision. `terrain::wear(seed, q)` gives
  historical tread in [0, 1] and zero outside. The reader borrows both
  heavy grids directly. No fitting or history simulation runs in play.

## Compatibility and rejection

`MILLt002` keeps its original directory and stride. With 32 installed
islands this is 7,082,728 bytes of a 7,100,000-byte budget including the
BLAKE3 digest. Each page stores its exact u64 key, public stands, bridge
half-span and top, counts, 38 plot slots and 384 waypoint slots, then
225 × 193 f32 elevations and u8 tread. The little-endian `LOG1` record
uses the previously zero-filled space after the last waypoint. Old
pages return `None`. Earlier readers skip the record. Exceeding the
available bytes rejects the bake before writing a pack. Never truncate a
walk or select a substitute seed.

The observer independently floods finished tread at 0.60 m pedestrian
clearance. Require every doorstep, active workplace and public stand to
be reachable, both service buildings staffed, an active merchant, and
enough occupied addresses and working adults to anchor the resident cast.
Check the people, property and provision balances and decode each new
record. Loading reserves 1.34 m during pathfinding. Sweep the final
route both ways every 0.125 m or less, including turning reach. Reject
more than 0.42 rise per metre or a 0.26 m doorstep step. Check all
pairs for repeating centres and lane area. These are offline geometric
and economic checks. Native delivery, save migration, play, presentation
and the four-player M5 Metal performance floor need separate verification.

## Reproduce

Run in the checkout containing the matching inlet. Write studies to an
empty local directory. The first command runs the small fixtures. The
last one is a separate survey of independent histories on every page.

```sh
cargo test -j1 --release --locked -p wire --example town -- --test-threads=1
mkdir -p .local/town
cargo run -j1 --release --locked -p wire --example town -- .local/town/town.pack
cargo run -j1 --release --locked -p wire --example town -- --study .local/town/pairs 0 1 2 3 7
python3 wire/generators/town/gallery.py .local/town/pairs
cargo run -j1 --release --locked -p wire --example town -- --histories .local/town/families 0 0 32 9130617016477 16866438420112199329
cargo test -j1 --release --locked -p wire --example town fresh_histories -- --ignored --test-threads=1 --nocapture
```

Omit the study keys to include every installed island in order.
`--histories DIR ISLAND KEY...` holds geography fixed and changes only
family and trade streams. A new history on island 0 is still island 0.
Only the island compiler can supply an additional physical world.
Every pair changes just the export price from 100% to 55%. The study
writes `census.tsv`, `comparison.tsv`, footprint and address tables,
and the exact unoccupied, early, mature and changed ground samples.
The local `index.html` and SVGs use identical framing with inland +z up.
Lane area counts cells crossing the 64/255 tread threshold. A changed
address is a lost or added foundation centre. Keep every reported
rejection when reviewing a batch. The older standalone pack viewer
in `gallery.html` reads the original inlet layout only.

## Methods

[Émilien et al.](https://perso.liris.cnrs.fr/egalin/Articles/2012-villages.pdf)
informed alternating settlement and road growth.
[Galin et al.](https://diglib.eg.org/items/0aba12a9-bdbc-43a2-982c-5d1a9a43a2ba)
informed terrain-dependent travel cost.
[Helbing, Keltsch and Molnár](https://arxiv.org/abs/cond-mat/9805158)
informed feedback between traffic and later walks.
[The D8 flow model](https://pro.arcgis.com/en/pro-app/3.3/tool-reference/spatial-analyst/how-flow-direction-works.htm)
informed steepest-descent drainage.
[Axtell et al.](https://doi.org/10.1073/pnas.092080799)
informed the coupling of subsistence, household succession and movement.
[FAO on stock and recruitment](https://www.fao.org/4/x8498e/x8498e0b.htm)
informed the bounded Beverton–Holt return from the surviving stock.
The coefficients describe the fictional island. No external datasets or
art assets are distributed with the recipe.
