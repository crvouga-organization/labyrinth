# Fishing town

The pier's landward end, sea level, lamp footing, market, well, wheel,
race, crossing and the cartway out of the mill yard are surveyed in world
metres. The 56 × 50 m site has one 0.5 m triangulation because footing,
Rapier and the painted mesh use the same seedless height API. A seed
selects one of 32 settlement histories on that land. The authority owns
live inhabitants, collision and cargo. No walker is advanced by this bake.

* The sheltered quay sits between a short western shingle bank and the
  longer rock shoulder east of the light. Cut the stream bed under the
  bridge and keep the mill's bearing frame against the wheel. Match every
  outer sample to the line between the two adjoining 2 m vertices.
* Reject flooded, steep and obstructed plots. Fit the mill against its
  bearing and the inn between the landing and market. Split the fleet
  between shingle skiffs and deeper boats at the pier. The larger trade
  claims ground first. The skiff share shifts custom towards the stall.
  The remaining trades arrive in an independent order.
* Survey each neighbourhood on the paths and dry ground then available.
  A founding household needs a clear working strip along its frontage,
  2 m wide and 4 m long plus a metre per boat for nets. Ground on offer
  in that generation is approximated by four proposals per boat or six
  for other work. Traders value passing feet, growers value moisture
  near a water supply, gear and grain need draining ground. A late group
  with no room for its own court uses the existing public workplace.
* Keep a dry yard, face the accessible side and walk a real path to work.
  Neighbours favour openings towards the common or a preceding household
  on the same terrace. Each new walk adds trips to the shared haul route.
  No later house can occupy it. A door is a standing point one metre
  outside its facade. All positions, including door and wear queries, are
  in world space. The normal is `(door - block.center).unit()`.

[Émilien et al., 2012](https://perso.liris.cnrs.fr/egalin/Articles/2012-villages.pdf)
informed incremental site suitability and the feedback between settlement
and lanes. [Galin et al., 2010](https://perso.liris.cnrs.fr/egalin/Articles/2010-roads.pdf)
informed slope-dependent walking cost and obstacle avoidance. The
[Porthmeor survey](https://historicengland.org.uk/listing/the-list/list-entry/1390857)
informed the working court and upper net storage. Narrower bays can use
short strips of land. Restricted floor area (12–18 m²) and low ground
(first 3 m above the deck) favour a loft. These ranges are approximations,
as are the court sizes, runoff from local downhill accumulation, historical
use from weighted trips and buildings represented by axis-aligned plinths.

## Profiles and checks

The eight-neighbour search charges for distance, directional grade in
both directions, contributing area and breaking new ground. A Dijkstra
survey prices access in equivalent metres of packed lane at the time of
settlement. A* rechecks each actual walk with the proposed walls in place.
Water runs and market days add shortcuts after settlement. These founding
trades supply no destination, occupation or schedule to live inhabitants.

The shared walking mask needs 0.60 m of space to a solid, 0.30 m of dry
height above sea and a maximum adjacent triangle grade of 0.49. The
cartway check also covers both sides of the centre line and caps its
grade below 0.42. A yard's sampled grade may reach 0.32. Across its final
metre the ground may differ by at most 0.23 m from the sill. Keep 1.14 m
between neighbouring walls. A two-storey inn can use a broader plinth
and absorb up to 2.10 m of relief across the footprint. The corresponding
limit for a cottage is 1.72 m.

Each page needs 22–34 buildings, at least three facade directions and
at least three door approaches screened by another footprint in plan.
A second search floods the finished tread from the pier. It must reach
every door, the mill intake, bridge, market counter, well, lamp, western
beach, west rim and inland road. Compare every pair of pages. Fewer than
two thirds of building centres may coincide within a metre, and at
least 5% of the survey samples must change sides of the 100/255 tread
threshold. Compare non-mill building counts in 7 × 6 equal areas across
the site. Divide the sum of smaller counts in each area by the sum of
larger counts. The original survey had 835 working doors and median
overlap 59.4%. Preserve that door count or better and reject a median
of 59% or more. Report the most similar pair. The compiler also checks
the finished cartway shoulders and every rim sample on every page.

Against the original survey, the revised 32 pages have 879 reachable
doors and 23–33 buildings per page. All four cardinal facings occur on
every page. For the 496 pairs the median neighbourhood overlap is 54.5%
and the highest 75% (5/30, 7/26 and 15/30). Across 136 additional
histories the median is 52.8%, peaking at 86.2% for 1789441627487174395
and 3667392828751141448. This coarse measure can miss different lanes
through the same density. Inspect the upper shelf across the brook in
particular. The shared terrain still strongly favours a single row there.

## Reproduction

Run from the repository root. The last command grows the original 128
additional histories and eight held out before this revision, using full
seed values outside the release pages.

```sh
export CARGO_BUILD_JOBS=1 RUST_TEST_THREADS=1
python3 tools/content.py test town
python3 tools/content.py bake town --out .local/town-review
python3 tools/content.py bake town --out .local/town-review --rebuild
python3 tools/content.py check town --out .local/town-review
LAB_CONTENT="$PWD/.local/town-review" cargo test --locked -p wire terrain::
cargo test --locked -p wire --example town fresh_histories -- --ignored --nocapture
```

The paired fleet fixture fixes the survey, six boats, parcel pool and
random streams. Changing one to five shingle skiffs moves the inn door
14.14 m and shifts use from pier to beach. Both histories place 29
buildings. The dry-land detour fixture closes the bridge before settlement.
Both the access survey and actual walk find the longer western route.

Open [the survey gallery](gallery.html) and choose the checked
`.local/town-review/town.pack` to compare all pages at the same scale.
The heatmap counts buildings at half-metre samples. The gallery also
compares exact footprint intersection over union, excluding the mill.
Median overlap fell from 28.2% to 21.1%. The most similar pair went from
41.1% (14/28) to 33.6% (7/27). The narrower cottages also reduce the
median footprint, so use the density comparison alongside this result.
The offline plan view omits exterior terrain and separate
harbour and market structures. The reader selects `seed % 32`. The
56 × 50 m survey, pier, lamp, market, well, mill, bridge, cartway and
country connection stay shared. Moving those per page requires a shared
height and landmark contract. This generator assumes no maze location.
Review the integrated surface, traffic and loaded return in play.

## Release and ownership

`MILLt001` is 441,660 bytes within a 450,000-byte budget. The eight-byte
header precedes 113 × 101 little-endian f32 elevations, then 32 pages
and a BLAKE3 checksum. A page stores its u64 index, a one-byte count,
34 slots for seven f32 values per lot (centre x/z, half extents x/z,
absolute wall top, door x/z), and one byte of use per ground vertex.
Decode once. Plot and door lookups index the selected page. Tread and
elevation read at most three vertices from the shared triangles.

Use `terrain::plots(seed)` for collision and architecture,
`terrain::door(seed, i)` for standing positions and orientation, and
`terrain::wear(seed, p)` for normalized ground use. The mill and inn
occupy `terrain::MILL` and `terrain::INN`. The light, pier, race, well
and stall remain separate surveyed solids. Rebuild the coarse basin from
the same raw source and use the matching town bank for every pack that
reads these heights or footprints. The authority and client must embed
the same town bytes.
