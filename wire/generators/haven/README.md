# Island land use

This compiler resolves a cultivable parcel, freshwater hollow and two
competing habitats from the same two-metre watershed used for collision.
A normal build reads the result. Regeneration needs no Bevy, display or
network. The island survey, town, millrace, basin and works reservation
must already be compiled. Prefer sites beyond the maze grid and 200 m
from the selected high point. Vacant flanks may carry woodland, pasture,
water or crops. Protect every occupied bay, the yard and an eight-metre
apron. Each use needs a dry route from town around the works.

```sh
python3 tools/content.py bake haven --out .local/haven/trial --rebuild
python3 wire/generators/haven/gallery.py --bank .local/haven/trial
```

Before rebaking, measure the land available outside the reservation.
Run the complete allocation across every island to list failures together.
Neither check writes a partial release.

```sh
cargo run --locked --release -p wire --example haven -- --audit
cargo run --locked --release -p wire --example haven -- --feasibility
```

Open `.local/haven/gallery.html`. With no arguments the gallery includes
every installed world. Pass exact world IDs to compare a subset. Save the
first gallery before a second bake. Each grid square spans 100 m. The
weighted habitat area includes the feathered margins. Blue includes the
damp shore. The gallery does not show terrain or final routes.

To accept a compiled trial in the owning worktree, update the release
and check the public reader. The extended test rebakes all land use
and compares the digest. Run the physical survey after the downstream
walls, tracks, woodland and port are current.

```sh
python3 tools/content.py bake haven
python3 tools/content.py check haven
python3 tools/content.py test haven
cargo test --release --locked -p wire --example haven -- --include-ignored --test-threads=1
cargo test --release --locked -p sim --test haven -- --nocapture
```

## How the island is divided

- Work from whole land units following [FAO land evaluation](https://www.fao.org/4/t0715e/t0715e06.htm).
  Count every vertex of each 68 m by 40 m field with summed area tables.
  Compare flood risk, fertility, moisture, slope and the cost of a laden cart
  from the village exit. Follow the half-metre town survey between
  buildings, mill equipment and bridge rails to the terrain seam. In the
  countryside, diagonal travel requires two clear corners and a safe
  grade on both terrain triangles. Keep carts out of the river.
- [Priority-Flood](https://arxiv.org/abs/1511.04463) finds the lowest spill
  elevation from each dry vertex to the existing sea or river. Rank the
  hollows by retained depth, local moisture, contributing runoff and the
  earthwork needed to form a shallow pool. Grade the bank in millimetres.
  A shortest-path pass lowers sharp ridges. A second pass propagates fill
  from the unchanged exterior, the dry rim and the wading depth limit.
  Never steepen a bank beyond the 48% walking grade. Recheck cart access
  after filling the pond. Reject a hollow if the remaining ground cannot
  support both habitats and try a distinct depression. The standing water
  is a static approximation.
- Moist, sheltered stands compete with gentler open grazing. A shared
  [least-cost surface](https://grass.osgeo.org/grass-stable/manuals/r.cost.html)
  spreads both from productive neighbourhoods. Intermediate two-metre
  samples rule out wet crossings. Each four-metre patch has one owner.
  Check the connected components first. At this spacing, a two-metre
  sample can exceed 80% habitat cover only if every contributing corner
  belongs to that habitat. This gives an upper bound on space in each
  stand without counting across an uncrossable slope or stream.
  There is no requirement to put the two habitats on opposite sides.
- Each bake reports the smallest, median and largest accessible interior on
  each measure. Reserve 24,000 m² for woodland and 21,000 m² for pasture
  before planting. More space is lost to solid trunks under the canopy.
  On tighter ground divide productive land in proportion to those two
  requirements. Keep four-metre verges where possible. Edges can move to
  one two-metre step outside a plot if the root and a majority of its
  surrounding soil samples are viable. Interpolate the edge as usual.
  Require 2,200 m² inside the field and 900 m² of wading water. The final
  physical survey must still reach 20,000 m² of each habitat around the
  actual trunks, rocks and walls.

Inspect the least successful island alongside the median at eye level.
Walk from the village to the field, look under the canopy, cross the open
grass and follow the wet bank through a complete circuit. Compare the
same locations and time of day across bakes. Do not edit individual sites.

## Storage

`MILLn003` starts with eight magic bytes, a little-endian u16 world count,
four bytes giving mask side, mask spacing, bank side and bank spacing, then
two zero bytes. Each 39,405-byte record begins with its exact little-endian
u64 world ID and ten f32 values giving pond centre, stage and nominal
radius, followed by forest, plain and field centres. Two 129 × 129 byte
masks use four-metre spacing. The 45 × 45 bank contains signed
little-endian i16 height corrections in millimetres and a dampness byte
per two-metre vertex. All grids run x first, then increasing z.

The complete bank including the 32-byte BLAKE3 trailer must fit 1.7 MB.
Forty worlds take 1,576,248 bytes. Runtime reads only the selected local
samples. Contact and rendering use the same corrected terrain vertices.
