# Haven’s standing trees

The compiler places the trunks used by both Rapier and the canopy renderer.
The [Haven survey](../haven/README.md) provides pasture, wet banks, farmland
and woodland. The compiler computes those facts from source in its own job,
so the two domains can bake in parallel without reading each other’s output.

```sh
python3 tools/content.py check grove
python3 tools/content.py test grove
cargo test --locked -p sim --test haven -- --nocapture
python3 tools/content.py bake grove --out .local/grove/trial --rebuild
python3 tools/content.py check grove --out .local/grove/trial
```

Compare seeds 7 and 8 in the [land-use gallery](../haven/README.md). It
shows the habitat weights. Check actual trunks, shadows and sightlines in
play after updating the bundled pack with `python3 tools/content.py bake grove`.
Walk from the field edge into the darkest stand and out across the plain.
Look across tile joins for lines of trees or pairs crowding the path.
Recheck every approach to the wall. The forest walk test exercises a real
player, while the all-page survey measures a connected footprint.

## Placement

Keep the old oak and its clearing. Elsewhere the moisture and woodland
weight influence both survival and height. Reject steep grades, wet shore,
crop rows, pasture, houses, cart tracks, portal approaches and the wall’s
footing. The galleries beyond the wall are bare stone.

The sampler uses bounded dart throwing and borrows the grid-based neighbour
search from [Bridson’s Poisson disk sampler](https://www.cs.ubc.ca/~rbridson/docs/bridson-siggraph07-poissondisk.pdf).
It retains the original seed streams and tests 24 candidates per tile,
42 in woods. Check 4.3 m spacing across tile seams on millimetre-rounded
positions. Each page must have at least 350 trunks above 80% woodland
suitability. The build rejects duplicate variant IDs across the bank.

## MILLg001

The 2,000,000-byte budget includes the header and BLAKE3 trailer. A
little-endian u32 directory gives cumulative record counts, starting at
zero. There are 32 pages in seed order. Each has 23 rows of 24 tiles
from (−12, −22) through (11, 0), increasing x first. Outside these
coordinates lookup returns an empty list.

Each seven-byte entry holds local x, local z and height as little-endian
u16 millimetres, then a one-byte variant key. Key zero identifies the oak.
Keys 100 through 141 recover the old 64-bit appearance seed from the page
and tile. Only the requested tile is decoded. Changing any trunk can
affect movement and replay, so use matching authority and client packs.
