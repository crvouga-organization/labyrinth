# Compile once, play from a verified release

A normal checkout already contains the district packs under `content/current`.
Cargo embeds those bytes. The native game can also load a compatible unpacked
release from `LAB_CONTENT`. Neither path runs the compiler. A missing, damaged
or incompatible bank fails explicitly. Use trusted archives and verify their
SHA-256 from the release channel before extracting them. Checksums detect
damage. They do not authenticate the author.

## Work on one domain

From the repository root, use Python 3.11 or newer and the pinned Rust toolchain.

```sh
python3 tools/content.py list
python3 tools/content.py check
python3 tools/content.py bake houses
python3 tools/content.py bake houses --rebuild
cargo test --locked -p houses
cargo run --locked -p houses -- 0 1 2 3
python3 tools/content.py bake basin
python3 tools/content.py test basin
python3 client/generators/gallery.py leafage 7143
python3 client/generators/gallery.py cumulus 913
python3 tools/studio.py entry 7
```

Change one [recipe](../client/generators/houses/recipe.json) or the sources
it names. For experiments pass `--out .local/experiment` to avoid touching the
baseline. Bake all domains to that directory first if previewing the complete
set. Compare representative cases and a failure in the actual game. Commit
the domain's pack and receipt with its changed inputs. Never patch the bytes.

Each `*/generators/NAME/recipe.json` selects one locked Cargo example with an
output path as the first argument followed by its optional `args` array.
Use a stable eight-byte format identifier and an independent domain version.
Own source globs, fixed seeds and parameters, units, acceptance fixtures,
quality budgets and a gallery in the same directory. Validate facts before
writing the payload. End it with the BLAKE3 checksum of the header and body.
The shared loader checks the format, byte limit and checksum before decoding.
Avoid dependency edges to generator code from the server or client. The
headless path may consume physical facts without loading presentation data.

The offline workflow runs each recipe's example tests. Use
`python3 tools/content.py test NAME` to run those fixtures in isolation.
The cache index keys the recipe, declared sources, toolchain, workspace
settings and the compiler's own locked dependency graph. Adding a networking
library or editing a gallery should not evict the terrain bank.
Objects key the exact output bytes by SHA-256. Hits
verify the object before use. Compilation writes to a private temporary
directory and replaces individual files atomically. Independent runners
can return their pack and receipt to an empty staging directory. One owner
assembles the release after verifying every pair. Supply `--cache DIR` to
reuse a local cache. Only restore trusted cache entries. No runtime network
fetch or fallback generation runs when an asset fails validation.

## Assemble and use an independent content snapshot

```sh
python3 tools/content.py release
# Substitute the printed content digest for ID.
(cd .local/releases && sha256sum -c labyrinth-ID.sha256)
unzip .local/releases/labyrinth-ID.zip -d .local/ID
python3 tools/content.py verify-release --out .local/ID
LAB_CONTENT="$PWD/.local/ID" cargo xtask play 7
```

The content digest names a complete immutable set. This takes no game version,
Git tag or branch. To roll back, select the previous directory and restart.
Reusing an optional label for different bytes is an error. Compatible data
can ship independently.
Changes to collision, layout, replay or saved identity require a coordinated
schema migration and matching authority before distribution.

GitHub's **Offline content** workflow fans out across domains on manual
dispatch or the weekly audit. Each runner checks its result against the
committed bank. One job reassembles and checks the downloadable ZIP and
digest. Keep artifacts local to the team until publication is authorized.
Ordinary PRs check receipts and fixtures without running the generators.
The nightly **Expedition** workflow tests the runtime reader, authority and
native clients. See [deployment access](deployment.md) for the hosted authority.

## Shared ground

The [catchment workshop](../wire/generators/basin/README.md) compiles a
384 × 544 metre region for each of 32 survey pages. A 32 metre halo
contributes runoff at the boundary. `wire::basin::sample` supplies moisture
and contributing area to the ground surface, blades and footstep mixer.
Only moisture and runoff are interpolated continuously. Collision uses the
exact two-metre samples and the same triangles as the rendered ground. A
release changing a height or seed cannot silently replace the server survey.
The detailed village and gate retain their half-metre sampling.

For a byte comparison, use `python3 tools/content.py bake basin --rebuild`.
In the native game, cross the low stretch from z = −232 m to −215 m,
turn aside toward the oak, and compare with the dry exposed crest. Inspect
the transition back into the fine meadow mesh in both directions. Keep
music, time of day and walking speed fixed when comparing steps.

## One survey, several consumers

A persistent room keeps its seed. The seed selects one of 32 compiled
physical pages by remainder. Each page combines [the enclosing labyrinth](../wire/generators/valley/README.md),
[land use](../wire/generators/haven/README.md), the catchment and
[the trunk inventory](../wire/generators/grove/README.md). To rebake
the same sources run `python3 tools/content.py bake`. The grove recipe
calls the land-use compiler on the same inputs so it can run independently.
All content review and generation tools stay outside the authority.

## Remaining migration

The full survey, fitting of plants to soil, detailed building lots and
other static meshes still include runtime work. Outside the baked grid
the terrain uses the original continuous model. The enclosing walls,
bank relief, ripeness, actual gate clearance and passage conditions feed
both physics and presentation. Preserve free roaming when baking further
tiles. Never quietly cap movement to fit a pack.

Retain live decisions, movement, weather, contact and consequences in play.
