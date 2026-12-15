# Colour and relief from field scans

Run from the worktree root. Play, the server, CI smoke and normal builds
use the 15,728,520-byte precompiled bank. Install the tools below only
for a source change or an independent bake.

```sh
uv venv --python 3.11 .local/scans
uv pip install --python .local/scans/bin/python -r client/generators/glazes/requirements.txt
.local/scans/bin/python client/generators/glazes/compile.py --fetch
python3 tools/content.py bake glazes
python3 tools/content.py check
```

Use `LAB_SCAN_PYTHON` for another pinned environment. Raw files live
under `~/.cache/labyrinth-art/sources/polyhaven` or `LAB_SCAN_CACHE`.
Only the explicit fetch restores missing files. When a hash fails,
inspect the origin before replacing anything. No keys or accounts.

## Source and treatment

[sources.json](sources.json) records the original [Poly Haven](https://polyhaven.com/license)
CC0 1.0 asset page, source URLs and SHA-256 for all thirty 2048-square
inputs. The materials are Mossy Stone Wall, Mossy Sandstone, Mossy Rock,
Cliff Side, Forest Floor, Stony Dirt Path, Grassy Cobblestone,
Old Planks 02, Pine Bark and Damaged Plaster. They are available for
redistribution and adaptation. Keep this attribution with the work.
No source image or other library material goes into a player package.

The offline pass preserves high-contrast fissures and grain while washing
out the finest digital noise. It expresses colour as deviations from the
survey paint. A paired image retains signed OpenGL tangent relief, roughness
and local occlusion. Each layer has nine box-filtered mips. Let the average
normal flatten at a distance to prevent the grain from shimmering on a walk.
The shader samples one colour page and, within 58 m, one relief page.
Stone, timber, mineral salts and plaster have different scales and uptake.
The surface tag is constant per triangle. Wetness and contact vary across it.

Compare daylight and lantern market, the mill bridge, forest trunks, the
approach ridge and the nearest course. Keep seed and camera unchanged.
Check that diagonal sunlight moves across relief, an upright post has
vertical grain and a repeated stain does not disclose the size of the tile.
Look both at rest and while walking. Test authored hue and readability
beside a moving resident before increasing contrast. Reproduce with the
native `cargo xtask still 0 market day` command. All studies require
creative review.
