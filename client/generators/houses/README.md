# Mill quarter elevations

This workshop owns the original street frontage. No imported art or third-party
data. The art direction is in [the district guide](../../../docs/art.md).
Run from the checkout root.

```sh
cargo test --locked -p houses -- --nocapture
cargo run --locked -p houses -- 0 1 2 3
python3 tools/content.py bake houses
python3 tools/content.py check houses
python3 tools/studio.py entry 7
python3 tools/studio.py edge 7
```

Open `.local/review/houses/index.html` for orthographic comparisons. Supply
any construction seeds for exploration. The offline release uses four of these
families. Terrain seed and construction seed are separate. The client chooses
a baked family from the world seed. Change `front.rs` to change its recipe.
Compare the ordinary middle lot, the shallowest house and the high loft in the
gallery, then check the actual daylight and lantern frames at eye height.

Work in metres. Local +u follows the front, +y points up, depth faces the
street. Start with the real lot, fixed sill, central door and supporting
members. Divide remaining wall spans into bays. Fit the upper ties, sash,
shutters, planted boxes, canopies, repairs and store openings to that structure.
Keep splash courses higher near the stream. Preserve the stairs and collision
footprint. Use new random keys for independent details. No single master draw
sequence. The gallery and the build call the same generator.

The batch validates finite, nondegenerate faces, lot limits, projection depth,
positive stock dimensions, repeatability and a maximum of 1,800 triangles
per facade. The compiler caps the set at 2 MB. The compiler caches its
output by hash in .local/content-cache. Only the compact baked faces ship. No file
index or generated Rust is committed. The ordinary server never builds this
crate. These buildings currently have closed doors and exterior facades only.
