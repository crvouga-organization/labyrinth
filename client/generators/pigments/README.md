# Island yard pigments

At a wet landing, look for pale salt just above the wash, dark water held in
open joints and silver streaks along the handled wood. The Labyrinth team
authored the strokes, palette and loom pattern here. There are no imported
textures. The recipe generates art for the whole district independently of
world selection. It never runs on startup.

## Local proof

Run at the repository root. The gallery uses the Rust toolchain already
required by the workshop and Python's standard library. It leaves the current
release untouched.

```sh
export CARGO_BUILD_JOBS=1
python3 tools/content.py test pigments
python3 tools/content.py bake pigments --out .local/pigments/1649 --rebuild
python3 tools/content.py check pigments --out .local/pigments/1649
python3 client/generators/pigments/gallery.py
python3 client/generators/pigments/gallery.py 1977846402
python3 client/generators/pigments/gallery.py 3149851538
```

Open `.local/pigments/1649/index.html`. Switch **Cloud brush → Dry** to
compare the previous two cloud lookups against material-specific detail.
Switch **Dry → Sun** to add only moisture. Sun, shade and lantern keep the
same camera, planes, paint, moisture and contact. Check both the wall and
the receding yard. **Ancient stone** applies the same bedrock to weathered
caps and dark cuts. **12 m spans** exposes repeated marks over longer runs.
The square swatches below show the raw repeats under neutral illumination.
The additional galleries use both seeds reserved before authoring.

This is a 1152 × 648 CPU study with a 1.60 m eye and the client's 1.17 rad
vertical field of view. The study evaluates an independent Rust transcription
of the shader against the packed image. It approximates sky, direct light,
lamp falloff, moisture and occlusion. It omits native fog, exposure, motion,
audio and other scene shading. A 60 FPS sustained, four-player M5 Metal
voyage, native material assignment, and art approval remain separate checks.

## Binding and meaning

Read `pigments` with `wire::content::read`, magic `MILLm101`, limit 4,000,000
bytes. The pack is 3,822,880 bytes including the 8-byte magic and 32-byte
BLAKE3 trailer. The returned 3,822,840 bytes are one tightly packed
**layer-major** 320 × 320 × 7 `Rgba8Unorm` array. Each layer holds all nine
square levels in order, with sides 320, 160, 80, 40, 20, 10, 5, 2, 1.
Bind the D2 array view at 106 and a linear min/mag/mipmap, repeat U/V
sampler at 107 in the material group. Never apply an sRGB decode to the
multipliers. Texture alpha encodes water uptake. It has no transparency role.

| ID | Surface | Array index | Primary repeat in metres | Filtered lookups |
|---|---|---|---|---|
| 0 or unknown | Plain paint | — | — | 0 |
| 1 | Folded bedrock | 0 | 3.2 and 4.9 oblique, 3.87 on top | 2 |
| 2 | Poured concrete or lime render | 1 | 3.2 × 3.2 | 2 |
| 3 | Coursed masonry with lime wash | 2 and 1 | 3.6 × 2.4 | 2 |
| 4 | Long timber | 3 | 2.56 × 1.28 | 1 |
| 5 | Sawn end | 4 | 0.54 × 0.54 | 1 |
| 6 | Clay yard and shingle | 5 | 2.56 × 2.56 | 2 |
| 7 | Woven cloth | 6 | 0.72 × 0.72 | 1 |
| 8 | Upright timber | 3 | 1.28 × 2.56 | 1 |

Use `#import "pigments.wgsl"::pigment_surface` to load
[the helper](../../assets/pigments.wgsl) and call it from uniform fragment flow.
Pass a constant unsigned ID per triangle, position in metres, unit
normal, linear base RGB, linear light
tint, contact occlusion, dampness and wear. All three scalar controls are
zero when absent and one at full strength. The return value includes the
light tint once. The lighting owner supplies sky, sun and local lamps.
Reserve IDs explicitly at mesh construction. Never infer them from colour.
Use stable rest coordinates on moving objects to avoid sliding detail.

The presentation owner supplies site moisture, actual contact and wear.
The helper has no clock, coordinates of named places or knowledge of the
camera. Salt follows the edge of supplied moisture. Existing board shapes,
stone silhouettes and local creases remain the geometry owner's job. On
box surfaces the shader projects onto the dominant plane. Top grain runs
along X for ID 4 and Z for ID 8. Slanted members may need coordinates
expressed in a frame aligned with the timber. A smooth change in scale
varies block lengths and knot spacing without another texture lookup.
Only bedrock blends two cuts across changes in orientation.

The ancient works and natural outcrops share ID 1. Give the cap its own
paint and let sheltered faces keep dampness. The study uses `#b8a26e` on
the cap and `#746445` on the cut, converted to linear paint. This keeps
the large shapes legible even when the texture reaches its final mip.
Use ID 3 for jointed village walls. The world compiler owns differences
in geography, stone layout, exposure and paint between expeditions.
The bank stays fixed while the projected cuts follow each new surface.

## Sources and rejection checks

- [Sedimentary beds and differential erosion](https://home.nps.gov/subjects/geology/gri-glossary-of-geologic-terms.htm)
  informed the hard ledges, fractured planes and recessed soft seams. A
  broken facet and a chipped 300 mm course both leave a porous recess.
- [Dorsey, Pedersen and Hanrahan](https://graphics.stanford.edu/papers/flow/)
  informed the relation between water paths, absorption and deposits.
  Downward strokes originate in porous cuts. Lichen lobes prefer the
  same sites. The [NPS description of efflorescence](https://www.nps.gov/articles/this-masonry-is-for-the-bees.htm)
  informed the pale evaporation front. These are approximations to
  historical weathering. A test seals the sources under identical rain.
- [Liu et al.](https://www.cs.cornell.edu/projects/wood/) informed the
  common earlywood and latewood response, bent fibres and radial cut.
  The two cuts are independent 2D studies. They approximate wood anatomy
  without aligning individual rings around a particular log.
- [Irawan's study of woven cloth](https://ecommons.cornell.edu/handle/1813/8331)
  informed the over-under yarn model. Here 96 bundles per repeat exaggerate
  a reversing 2/2 twill. The broken sun is quantised to loom picks.
- [GPU Gems 2 on tile filtering](https://developer.nvidia.com/gpugems/gpugems2/part-ii-shading-lighting-and-shadows/chapter-12-tile-based-texture-mapping)
  and the [WGSL gradient overload](https://www.w3.org/TR/WGSL/#texturesamplegrad)
  informed the use of unwrapped gradients before selecting a layer.
  Each mip averages full-resolution linear texels directly, including the
  last odd-sized step. Independent array layers prevent neighbour bleed.
- [Quilez on biplanar mapping](https://www.patreon.com/inigoquilez/posts/biplanar-texture-44186600)
  informed the two cuts on bedrock. Rank two oblique wall projections
  and a horizontal one by projected area. Fade out a cut before exchanging
  it and its gradients. The 1° normal sweep checks the retained area.

The compiler compares the wrap jump in all four channels with the 99th
percentile interior jump on each axis. It rejects outliers above 1.65 times
that reference, clipping in 0.5% or more of the pixels, lost porosity
and shifted colour.
Relative linear luminance RMS must stay within 0.10–0.40 at full size and
above 0.045 at 40 × 40. Tests also cross both periodic axes and all four
corners, compare grain direction, bound contrast throughout the mip chain
and check the layer order, size and digest. Over a 12 m run with a 6 mm
footprint, shift by each of the two primary periods. The normalised
correlation of the linear luminance residuals must stay below 0.55 in
magnitude. Repeating embroidery and small end caps are exempt. The
bedrock test checks wall and cap orientations. It also rejects regular
bands if any horizontal rhythm of 4–17 cycles across the unprojected
tile accounts for 4% or more of the luminance variance. These numerical
checks cannot choose a beautiful result.
