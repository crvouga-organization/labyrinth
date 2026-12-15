# Fishing town

The island exists before the first boat lands. The inlet survey supplies
a measured coast and river, the soil after erosion, a landing, a headland
light, a working wheel, a potential crossing, a well, a market and a dry
inland connection. Each of the 32 physical pages has its own 112 × 96 m
window. The half-metre mesh shares the diagonal of the two-metre survey.
The outer two metres and every wet river vertex keep their original height.

## From a catch to a lane

1. Accumulate local downslope area on the unbuilt land. The original soil
   channels retain the wider catchment's influence. Fit a mill west of the
   wheel and price dry load-bearing abutments on both banks. More exposed
   timber, unstable banks and greater cuts all cost more. A separate deck
   crosses the untouched bed. Grade short ramps to the deck and landing.
2. Price the founders' fish, flour, water and grain trips on this common
   starting surface. Walk around solids and water. Charge for distance,
   directional slope, vegetation, flood exposure, runoff and unbroken soil.
   A bridge earns traffic only when a journey reaches both ends of its span.
   Reject a page without demand. A loaded inland shipment can follow those
   early streets or break fresh ground. Its actual walk supplies the outward
   and return polyline. Neither the route nor any camera controls the search.
3. Give an inn and successive households competing bids on surviving
   parcels. Building area, relief across the full footprint, soil, access
   to work and water, and buyers passing a junction change the price.
   Grain factors and merchants taking inland deliveries price both legs
   of the haul. Nearby facing doors can share a paved court. Unloading
   against a blank wall costs more. A crowded neighborhood raises rents
   and encourages lofts. A household must be able to
   walk to work with its own walls in place. Its deliveries and errands
   then change the choices for the next arrival. A wall cannot cross a
   used lane. The fleet, arrival order and candidate parcels have separate
   random streams.
4. Bench dry foundations inside the walls. Compact paths by up to 32 mm,
   subject to a dry margin and flush bridge and pier joints. Lateral spread
   of tread depends on traffic, runoff and branching. The finished terrain
   and occupied lots are checked again, independently of the growth search.

The simplified model uses dry stone courses, axis-aligned walls, a level
timber deck, a D8 contributing area confined to the window and weighted
historical journeys. The encoded trade is the original use of a plot.
Inhabitants, their current work and their inventories remain live decisions.

## Readers and integration

Build and expose the matching inlet before baking the town. Keep
`terrain::format` and `terrain::town` public, and re-export `plots`,
`door` and `wear` from `terrain`. All horizontal positions and heights
are in world metres.

- `terrain::town::inside(seed, q)` selects the fine site.
  `height(seed, q)` returns earth, including the bed under the bridge.
  `Grid(site.origin).point(i)` enumerates the 225 × 193 samples.
- `terrain::plots(seed)` includes the mill and inn at indices 0 and 1,
  followed by households in growth order. Each block has an absolute top.
  `terrain::door(seed, i)` is a standing point one metre from its facade.
  `terrain::town::trade(seed, i)` supplies the founding occupation.
- `terrain::town::bridge(seed)` supplies a separate slab with absolute deck
  level and half-width 1.65 m. Include it in foot support and contacts.
  `rails(seed)` supplies both solids, half-thickness 0.08 m at ±1.50 m,
  rising 1.05 m above the deck. `stall(seed)` and `well_side(seed)` are
  accessible standing points outside the corresponding solids.
- `terrain::wear(seed, q)` returns 0–1 tread and zero outside the window.
  `terrain::town::route(seed)` starts exactly at the dry end of the pier
  and ends exactly at the inlet's inland connection. Leave 1.35 m either
  side of the next four metres for the island tracks.

The reader validates the bundle once, borrows both grids directly and
decodes the selected page's small directory on first access. Each point
query reads at most three samples. No search or fitting runs in play.

## Reproduction and limits

After the integrator installs the matching inlet sources and pack, run
from the repository root. Set the release path only after embedding the
matching banks. The final command runs a separate extended test.

```sh
export CARGO_BUILD_JOBS=1 RUST_TEST_THREADS=1
python3 tools/content.py test town
python3 tools/content.py bake town
python3 tools/content.py bake town --rebuild
python3 tools/content.py check town
cargo test --locked -j1 -p wire terrain::town::
cargo test --locked -j1 --release -p wire --example town fresh_histories -- --ignored --nocapture
```

Choose the matching, verified inlet and town packs together in the
[offline gallery](gallery.html). It shows every page in order before and
after occupation. The optional freight overlay is for inspection only.
The extended test grows four fresh histories on each physical page,
plus two reserved histories and the maximum u64 seed. These are new
economic histories on the available geography. New island geography
requires an independent inlet bake.

The ordinary fixtures repeat a complete page byte for byte, change only
fleet demand, close a crossing, reopen it and compare light and heavy use.
The compiler independently floods final tread from the landing to every
door, the public stands and the inland exit. A pedestrian requires 0.60 m
solid clearance and 0.30 m of dry ground above sea level. The freight search
reserves 1.34 m and checks shoulders. Verify the carried radius, local
grade and dry support along the finished line at most 0.125 m apart.
Reject more than 0.42 rise per metre on that line or 0.26 m of rise from
yard to sill. Require 22–38 occupied plots, three or more facade directions,
all six occupations and at least four doors away from the freight street.
Compare every pair of pages for shared centres and changed worn area.

`MILLt002` uses 7,082,728 bytes of its 7,100,000-byte budget. The header
precedes 32 fixed-size pages and a BLAKE3 checksum. Each page stores its
u64 index, two standing positions, bridge half-span and top, plot and
route counts, 38 records of seven f32 values and one trade byte, 384
waypoint slots, f32 earth heights and u8 tread. All numbers are
little-endian. The selected inlet owns the origin and bridge axis.

## Methods

[Émilien et al.](https://perso.liris.cnrs.fr/egalin/Articles/2012-villages.pdf)
informed the alternating growth of houses and paths.
[Galin et al.](https://diglib.eg.org/items/0aba12a9-bdbc-43a2-982c-5d1a9a43a2ba)
informed terrain-dependent travel cost.
[Helbing, Keltsch and Molnár](https://arxiv.org/abs/cond-mat/9805158)
informed the feedback from prior use to future walks.
[The D8 flow model](https://pro.arcgis.com/en/pro-app/3.3/tool-reference/spatial-analyst/how-flow-direction-works.htm)
informed the local steepest-descent calculation.
