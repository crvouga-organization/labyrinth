# Skerries

Five reusable bedrock meshes for the coast and the shoulders of the ancient
works. The cuts in the scan determine the silhouette, the retention of water
in a cleft and the pale, weathered stone along an exposed lip. A single opaque
paint per level carries the wash and the local surface conditions. The live
material supplies the finer projected detail, sky, sun and weather.

## Fit to a surveyed site

Use `skerries::load()` once, then upload each `Outcrop.near` and `.far` with
`.mesh()` and share their handles. Use the opaque bedrock material with
surface family 1. The renderer owns placement and distance selection.

All dimensions are metres. The bottom pivot is at (0, 0, 0), centred in XZ.
X runs along the ridge from −1 to +1, Y points up and +Z goes inland in survey
coordinates. At zero yaw the principal face looks out towards −Z. The returned
`Paint` is already in Bevy coordinates. Both levels have the same six bounds.

| Order | Kind and source | Height | Half-depth | Radius | Bury | Near / far triangles |
|---|---|---:|---:|---:|---:|---:|
| 1 | Crag · Boulder | 1.415 | 0.719 | 1.040 | 0.326 | 2360 / 376 |
| 2 | Crag · Moss 4 | 1.786 | 0.920 | 1.200 | 0.572 | 1540 / 258 |
| 3 | Ledge · Moss 5 | 0.880 | 0.604 | 1.007 | 0.273 | 1270 / 206 |
| 4 | Ledge · Moss 1 | 0.949 | 0.599 | 1.123 | 0.323 | 1230 / 196 |
| 5 | Talus · Moss 6 | 1.040 | 0.832 | 1.263 | 0.343 | 980 / 162 |

Use the exact fields from the bank. For uniform scale `s`, the horizontal
box has half-axes `(s, s * half_depth)`. The conservative radius is
`s * radius` at any yaw, including overhangs and the buried foot. On flat
ground put the pivot at `support_y - s * bury`. On sloping ground sample
the downhill support as well. Keep the box inside the surveyed obstacle or
outside playable space and reject unsupported sites and clearance conflicts.
The bank adds no solid, navigation rule, per-frame system or world state.

## Release build and checks

Run from the worktree root. The example uses the same reader as the client.
It needs only the locked Rust dependencies and the checked-in scan measurements.

```sh
export CARGO_BUILD_JOBS=1 RUST_TEST_THREADS=1
python3 tools/content.py test skerries
python3 tools/content.py bake skerries --out .local/skerries-pack
python3 tools/content.py bake skerries --out .local/skerries-pack --rebuild
python3 tools/content.py check skerries --out .local/skerries-pack
```

The release owner runs `python3 tools/content.py bake skerries` before wiring
the client module. The standard reader checks the 8-byte `MILLS001` magic,
192,000-byte limit and BLAKE3 trailer. There are 2,400 near and 400 far
triangles available per shape. The compiler checks the shared frame, closed
edges, winding, smooth normals, rigid alpha, bedrock tags, 4× minimum reduction
and less than 8% change in enclosed volume. Nine vertical probes through
the central 30 cm square require at least 8 cm of stone on either side of
the recommended ground line. Check slope exposure and the real LOD transition
on the native route before approving any placement.

## Re-import or review on CPU

The [source receipts](sources) pin the original download URLs and SHA-256 of
each glTF, buffer and image. Use the staged `~/.cache/labyrinth-art/sources/polyhaven`
library or give `--root DIR`. For a new library, make one directory per receipt
using the receipt's stem, copy the receipt there as `source.json` and save each
listed URL at its relative key, including `textures/`. The offline import was
verified with CPython 3.11.18 on x86-64 Linux. Leave all originals and review
media outside Git.

```sh
uv venv --python 3.11 .local/skerries
uv pip install --python .local/skerries/bin/python -r client/generators/skerries/requirements.txt
export OPENBLAS_NUM_THREADS=1 OMP_NUM_THREADS=1 MKL_NUM_THREADS=1
.local/skerries/bin/python client/generators/skerries/gallery.py --sources --out .local/review/skerries-sources.png
.local/skerries/bin/python client/generators/skerries/import_scans.py --check
.local/skerries/bin/python client/generators/skerries/gallery.py --survey
```

The first sheet shows every candidate from five directions with diffuse
colour sampled at the scan vertices. The second, `.local/review/skerries.png`,
uses the baked pack. Each pair shows near and far at identical magnification.
The survey measures the intersection over union of the two visible silhouettes
above the embed line every 30° at elevations of 5° and 24°. These are
orthographic CPU studies with a fixed diffuse light. They omit the live
bedrock texture, mist, shadows, audio and motion. They cannot certify Metal
frame times or art direction.

At 56 pixels per metre the 120 comparisons gave 96.675% median overlap.
The lowest was 93.870% on the fractured crag at yaw 300°, elevation 5°.
The central crack remains visible, but the finer chips along the crest
merge on the distant mesh. Start native testing with the far level below
about 50 pixels of projected width. Keep the near level for large landmarks.

To change the shape recipe, edit `FORMS` and run the import without `--check`
to replace `scans.bin`. Rebuild and review the release. The importer reads the
pinned mesh-local glTF primitives, ignores display translations, welds UV seams
and reduces the near mesh, then the far mesh, by
[quadric error](https://www.cs.cmu.edu/~garland/quadrics/quadrics.html)
using [fast-simplification](https://pypi.org/project/fast-simplification/).
It splits normals at fractures and preserves the scan's broad folds.

The intermediate stores positions in 1/16384 m, signed 8-bit normals, five
measurements and 16-bit indices. Diffuse value and green cast come from the
original UVs. Relief approximates the signed distance from a local mean plane.
Together with upward slope and proximity to the foot, it controls pigment,
contact darkening and dampness. This is a local approximation inspired by
[Dorsey, Pedersen and Hanrahan](https://graphics.stanford.edu/papers/flow/).
The Rust palette pass converts those five measurements to RGB, contact and
dampness offline. The client expands the bank into indexed Paint arrays.

## Sources and selection

Poly Haven releases its models and textures under
[CC0 1.0](https://creativecommons.org/publicdomain/zero/1.0/).
Its [asset licence](https://polyhaven.com/license) permits adaptation and
redistribution. All four receipts retain the original asset links.

* [Boulder 01](https://polyhaven.com/a/boulder_01) by Rico Cilliers supplies
  the broken face and deep vertical crack of the first crag.
* [Rock Moss Set 01](https://polyhaven.com/a/rock_moss_set_01) by Kless Gyzen
  supplies the raised spine, two low ledges and the wedge. The second and
  third shapes had simpler, more regular profiles at walking height.
* [Rock Face 01](https://polyhaven.com/a/rock_face_01) by Dario Barresi has
  useful strata but an open back. It disappears on the reverse approach.
* [Coast Rocks 01](https://polyhaven.com/a/coast_rocks_01) by Rob Tuytel
  and Rico Cilliers includes a broad, open beach. Fitting it to this bank
  would introduce a second ground surface. Both open scans stay in the
  comparison only.
