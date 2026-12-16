# Labyrinth workshop

Bake the shared art once for a build. The .NET 10 workshop links the game's
geometry, tailoring, pose and contact synthesis code. It needs no Editor,
network, model service or island data. Run from the repository root.

```sh
out="$(mktemp -d)"
dotnet run --project tools/ingredients -c Release -- test
dotnet run --project tools/ingredients -c Release -- stage "$out/StreamingAssets" --cache "$out/cache" > "$out/receipt.json"
digest="$(python3 -c 'import json,sys; print(json.load(open(sys.argv[1]))["sha256"])' "$out/receipt.json")"
dotnet run --project tools/ingredients -c Release -- verify "$out/StreamingAssets" "$digest"
dotnet run --project tools/ingredients -c Release -- batch "$out/studies" 0,1,18446744073709551615 --variants 4 --grain 12 --cache "$out/cache"
```

`stage` uses the shipping recipe. It accepts an absolute StreamingAssets
directory containing other products. The `Ingredients` child must be absent.
The tool verifies a private sibling before renaming it into place. Failures
leave the previous build and every previously published cache entry intact.
`verify` accepts only the current shipping recipes. It checks every indexed
object and rejects missing, extra, oversized, linked or damaged files. For
installation and rollback, authenticate the expected digest through the
release before opening any files. The local command above checks a new bake.

`bake` accepts the same paths as `stage` plus optional `--seed`, `--variants`
and `--grain`. A study seed selects reusable art variations independently of
the island ID. Variant counts range from 1 to 8 and grain cycles from 4 to 32.
Crew identities, joinery, the paint palette and ship dimensions stay fixed.
`batch` accepts a new absolute output directory and one to eight distinct
unsigned 64-bit seeds in decimal order of interest. Each seed gets a receipt,
a standalone gallery and a package. The orthographic CPU thumbnails fit each
part separately. Crew use a standing pose with neutral facial attachments.
Audio controls stay silent until selected. This study cannot measure the
player's frame time, scene lighting, animated fit or live spatial mix.

## Receipts and provenance

All source art here is original work for [Labyrinth](https://github.com/crvouga-organization/labyrinth).
The checked-in C# and shader sources are the originals. The recipes use no
third-party meshes, textures, samples or model outputs. The game distributes
the compiled parts. No separate license to redistribute a source library is
conveyed by the receipt.

Successful commands emit a single JSON object. Stage and verify receipts
record the exact source hashes, per-family inputs and dependency lists,
host, tool version, byte counts, measured model bounds, triangles, texels,
audio peaks and RMS levels, budgets, working set, timings and a reproduction
command. The logical `Game/` sources are under `Assets/Labyrinth/`. The shader
comes from `Rendering/Resources/`. The logical `Recipes/` sources are under
this tool directory and its `Recipes/` child.

The private cache defaults to `.local/ingredients`. A platform directory
contains one immutable directory per recipe SHA-256. Each holds one
`<sha256>.ingredient`. Keys include normalized settings, the binary format,
runtime version, tool version, project definition and the actual embedded
generator and contract sources. A hit must pass filename, byte hash, family,
recipe, format, geometry and content checks. Concurrent writers must produce
identical bytes. A damaged cache fails closed. Use a clean cache for a new
independent bake and retain the damaged entry for diagnosis.

Publish a single verified package for every target of a release. Floating
point trigonometry and synthesis can differ across hosts. Preserve the
original package for rollback. Its SHA-256 covers the complete binary
`Ingredients/ingredients.index`, which binds every sorted family name to its
recipe SHA-256, payload SHA-256 and byte count. Build timings, hit counts,
galleries and source files stay outside StreamingAssets.

## Parts and frames

Mount with `Labyrinth.Art.IngredientLibrary.Open(read, digest)`. The read
callback receives paths relative to StreamingAssets. Bound the file read to
`IndexLimit` or `FamilyLimit` before allocating. Load the required families on
one loading thread and reuse the decoded data for the scene. Treat exposed
arrays as read-only. Use `Fleet(harbor)` for both vessels or `Load(family)`
followed by `Model(name)`, `Tile(name)` or `Sound(name)` for a single part.

| Family | Parts and placement |
| --- | --- |
| ashlar | `block-N` has a flat 0.295 m course, a centred bed and chipped arrises. Fit between surveyed joints. |
| bower | `near-N` and `far-N` share the same branch tip, key and one-metre crown radius. Scale from the measured stem. |
| cumulus | `clouds` stores combined mass, coarse cover and detail in linear RGB. The periodic folded octave uses 2.5 cycles per base cycle and the finest uses 6.1. Advect with the weather. |
| flagship | `schooner` group 0 moves to the surveyed berth. `launch` group 1 stays in boat space. Both retain the authority's absolute deck height. |
| glazes | `timber`, `stone` and `linen` are repeating linear tangent normals in RGB and roughness in A. One repeat spans a metre. |
| houses | `casement`, `shutter` and `loft` pivot at window centres. `awning`, `fishmonger` and `inn` hang from wall brackets. Local +Z faces out. |
| leafage | `frond-N` roots at the petiole. Increasing moisture lengthens the stem and leaf pairs. |
| people | `crew-0` through `crew-3` use Tailor and the matching individual body shape. Each vertex has one full-weight joint. Bounds describe joint-local positions. |
| pigments | `wetness` has 32 dry-to-wet samples per sRGB row. Rows follow tar, iron, pine, jade, gold, brass, copper, red, linen, hemp, teak, oak, pitch, umber and glow. |
| skerries | `outcrop-N` crosses local water level. The buried foot, undercut and crest share the same strike and bedding. |
| timbres | Twelve 48 kHz mono strikes cover five footings, bell, wheel, mechanism, latch, lift, discovery and banking. Live contacts still own timing, pressure, acoustics and selection. |

Coordinates are metres in X, Y up and Z. Vertex colour is sRGB. Textures
contain bottom-row-first RGBA bytes. PCM is signed 16-bit. Numeric fields
are little endian. The reader bounds allocations, rejects invalid indices,
bad normals, silent or clipped clips and unexpected trailing bytes. The bake
also checks both deck spans, mesh and colour-space budgets, posed garment
seams, crown tiers and cloud wrapping. These tests cover the reusable parts.
Placement, occupation, collision, animation and artistic review belong to the
assembled game.
