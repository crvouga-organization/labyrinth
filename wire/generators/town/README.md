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
* Reject flooded, steep and obstructed plots. Fit the mill and inn first.
  Fishing households need the landing, traders need passing custom,
  growers need water, mill workers need the crossing. Existing frontages
  and used lanes influence the cost of the next parcel.
* Keep a dry yard, face the accessible side and walk a real path to work.
  Later households may share it but may never build across it. Vary the
  width and depth of tread with traffic. A door is a standing point one
  metre outside its facade. All positions, including door and wear queries,
  are in world space. The normal is `(door - block.center).unit()`.

[Émilien et al., 2012](https://perso.liris.cnrs.fr/egalin/Articles/2012-villages.pdf)
informed incremental site suitability and the feedback between settlement
and lanes. [Galin et al., 2010](https://perso.liris.cnrs.fr/egalin/Articles/2010-roads.pdf)
informed slope-dependent walking cost and obstacle avoidance. The model
approximates drainage by local downhill accumulation, buildings by
axis-aligned stone plinths, and historical use by weighted trips.

## Profiles and checks

The eight-neighbour search charges for distance, directional grade in
both directions, contributing area and breaking new ground. Already
established lanes attract later work trips. Water runs and market days
add shortcuts after settlement. The weighted trip counts describe past
use. They supply no destination or schedule to live inhabitants.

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
threshold. The compiler compares every rim sample to the corresponding
two-metre source edge on every page. These are geometric checks. Review
the integrated surface, exterior seam, traffic and loaded return in play.

## Reproduction

Run from the repository root. The last command deliberately grows 128
additional histories with full seed values, outside the release pages.

```sh
export CARGO_BUILD_JOBS=1
python3 tools/content.py test town
python3 tools/content.py bake town --out .local/town-review
python3 tools/content.py bake town --out .local/town-review --rebuild
python3 tools/content.py check town --out .local/town-review
LAB_CONTENT="$PWD/.local/town-review" cargo test --locked -p wire terrain::
cargo test --locked -p wire --example town fresh_histories -- --ignored --nocapture
```

Open [the survey gallery](gallery.html) and choose the checked
`.local/town-review/town.pack` to compare all pages at the same scale.
It is an offline plan view. It omits exterior terrain and separate
harbour and market structures.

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
