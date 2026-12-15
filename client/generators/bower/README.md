# The court bower

The crooked crown, pale flowering thicket and brake are three **local
models**, each with two indexed levels of detail. No site or world seed is
chosen here. The owner of the place selects kinds, roots, rotations and
uniform scales from the survey, keeps the route clear and supplies any solid
trunk or visual cover to the appropriate simulation owner.

| Model | Height × radius in metres | Near / far triangles | Ceiling per LOD | Survey range | Median / worst absolute area change |
|---|---|---|---|---|---|
| Tree | 10.466 × 3.205 | 4,968 / 892 | 5,000 / 900 | 24 m | 1.0% / 1.6% |
| Shrub | 1.436 × 0.866 | 1,788 / 340 | 1,800 / 350 | 10 m | 1.6% / 2.8% |
| Fern | 0.625 × 0.881 | 1,119 / 200 | 1,200 / 220 | 6 m | 1.2% / 7.1% |

Bounds are rounded here. Use the returned unrounded values across both
rest poses. Scale about the base, keeping the existing Bevy frame.
The trunk leans toward local +X. Its reach from the pivot at ground,
1.60 and 2.15 m is about 0.48, 0.48 and 0.55 m. Leave another 0.22 m
for the shared shader's world-space horizontal gust at the tips.
The largest projected area change was the fern at 30 degrees. Area alone
cannot measure a moving silhouette or the visibility of a flower stem.

## Sources and rights

- [Quaternius, Stylized Nature MegaKit](https://quaternius.com/packs/stylizednaturemegakit.html),
  [Standard-1.0](https://store.godotengine.org/asset/quaternius/stylized-nature-megakit/).
  Only the free Standard archive was used. Its `License_Standard.txt`
  names Quaternius and CC0 1.0. The importer reads only that file and the
  glTF mesh documents and buffers for `TwistedTree_2` and
  `Bush_Common_Flowers`. Paid editions, engine shaders and source textures
  are outside this recipe.
- [Poly Haven, Fern 02](https://polyhaven.com/a/fern_02) by Rico Cilliers
  (modeling) and Rob Tuytel (scanning). The [asset license](https://polyhaven.com/license)
  is CC0. The 1K glTF document references the shared binary under the 8K
  path. Only geometry and UVs of `fern_02_b` are used.
- [CC0 1.0 Universal](https://creativecommons.org/publicdomain/zero/1.0/)
  allows adaptation and commercial redistribution. [sources.json](sources.json)
  pins the published URLs, archive and member SHA-256 digests and the
  individual fern files. Only the reduced, repainted derivative geometry is
  checked in. No source archive is shipped.

The silhouette study compared all five common and five twisted crowns in the free edition.
The second twisted tree retained a narrow opening between its tall lower
forks. Its tilted sprays suited a windward bank. The flowering bush supplies
the much lower screen. Poly Haven's small tree exceeded two million input
triangles and its shrub had 156,012. Their fine detail would mostly disappear
in this budget. The Poly Haven fern was especially useful because each frond
curves in three dimensions and can carry a new cut edge.

## Import and bake

Run at the repository root. The first line is the only network operation,
explicitly requested with `--fetch`. Python 3.11+ standard library only.
Use `--sources DIR` to point at a local cache of the three pinned files.
Without `--fetch` a missing or mismatched file fails the import.

```sh
python3 client/generators/bower/import.py --fetch --check
python3 client/generators/bower/import.py --check
# After editing the adaptation, regenerate the committed intermediate.
python3 client/generators/bower/import.py
export CARGO_BUILD_JOBS=1 RUST_TEST_THREADS=1
cargo test --locked -j1 -p lab-paint --example bower
python3 tools/content.py bake bower --out .local/bower --rebuild
python3 tools/content.py check bower --out .local/bower
cp content/current/leafage.pack .local/bower/
LAB_CONTENT="$PWD/.local/bower" cargo run --release --locked -j1 -p lab-paint --example bower -- --study .local/bower/study
```

The independent recipe consumes `shapes.bin` without invoking Python or
accessing the network. The intermediate begins with `STEM0001`. In tree,
shrub, fern order, each near and far mesh stores little-endian u16 vertex
and triangle counts, 12-byte vertices and u16 indices. Each vertex holds
three signed i16 coordinates in 1/2048 m, three signed i8 normal components
in 1/127, a botanical part and two u8 paint controls. Geometry is already
in the right-handed glTF/Bevy frame. The compiler passes through survey
coordinates once for Paint's sRGB conversion.

The checked `MILLB001` bank contains six Paint buffers with the optional
surface attributes preserved explicitly. One mesh handle per kind and
detail level can be shared across all sites. Use the district's two-sided
masked material from `wild::crowns`. Bark uses the vertical timber family
(8), leaves and flowers use the plain pigment family (0). Negative alpha
selects the two crown thresholds. Positive alpha encodes rigidity. Ground
contact and wetness are local foot gradients. There is no live plant system
or new shader. The game owns weather and the site owns visibility and LOD.
During first assembly, the release owner replaces the isolated `BUNDLED`
marker in `client/src/bower.rs` with the generated pack include after baking.
The marker deliberately fails closed when no external release is supplied.

## Adaptation and checks

The importer welds the UV seams and attaches each open fork collar to its
parent before reducing the wood by [quadric error](https://www.cs.cmu.edu/~garland/quadrics/).
Root constraints protect the base through both reductions. Farthest-first
selection over the artist's spray centres keeps isolated boughs in view.
Three curved shoots replace each retained card nearby. One broader stroke
stands in at distance. The original flower cups follow the shortened
sprays. Crossed stems and paired bracts support them. Transverse UV
sections recover the axis and spread of all twenty fern fronds. Paired
leaflets replace the original alpha-mapped sheets. At distance each frond
uses a single curved ribbon. Stiffness increases toward the foot, following
[Zioma's discussion of wind and instancing](https://developer.nvidia.com/gpugems/gpugems3/part-i-geometry/chapter-6-gpu-generated-procedural-wind-animations-trees).

The compiler checks the decoded result for supported roots, joined wood,
nonzero triangles, normalized normals, consistent material and wind class
per face, bounds and budgets. The 1 MiB limit includes the header and
BLAKE3 checksum. The study writes six matched PPMs with a 1.60 m eye and
reports projected area changes from twelve bearings for every species.
The light CPU rasterizer samples the real leafage pack with a nearest mip
and bilinear filtering. It approximates diffuse light and floor contact.
It omits actual wind, shadow cascades, pigment textures, fog and camera
post-processing. Review the assembled site and transitions in native play.
No CPU study establishes a frame budget or creative approval.
