# Compile once, play from a verified release

A normal checkout already contains the district packs under `content/current`.
Cargo embeds those bytes. The native game can also load a compatible unpacked
release from `LAB_CONTENT`. Neither path runs the compiler. A missing, damaged
or incompatible bank fails explicitly. Use trusted archives and verify their
SHA-256 from the release channel before extracting them. Checksums detect
damage. They do not authenticate the author.

## Work on one domain

From the repository root, use Python 3 and the pinned Rust toolchain.

```sh
python3 tools/content.py list
python3 tools/content.py check
python3 tools/content.py bake houses
python3 tools/content.py bake houses --rebuild
cargo test --locked -p houses
cargo run --locked -p houses -- 0 1 2 3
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

The cache index keys the recipe, declared sources, toolchain, workspace
manifest and lockfile. Objects key the exact output bytes by SHA-256. Hits
verify the object before use. Compilation writes to a private temporary
directory and replaces individual files atomically. Independent runners
can return their pack and receipt to an empty staging directory. One owner
assembles the release after verifying every pair. Supply `--cache DIR` to
reuse a local cache. Only restore trusted cache entries. No runtime network
fetch or fallback generation runs when an asset fails validation.

## Assemble and use a release

```sh
python3 tools/content.py release --version brook-1
(cd .local/releases && sha256sum -c labyrinth-brook-1.sha256)
unzip .local/releases/labyrinth-brook-1.zip -d .local/brook-1
python3 tools/content.py verify-release --out .local/brook-1
LAB_CONTENT="$PWD/.local/brook-1" cargo xtask play 7
```

The version names a complete immutable set. Keep old releases available.
To roll back, select the previous directory and restart. Reusing a name
for different bytes is an error. Compatible data may ship independently.
Changes to collision, layout, replay or saved identity require a coordinated
schema migration and matching authority before distribution.

GitHub's **Offline content** workflow fans out across domains on manual
dispatch or the weekly audit. Each runner checks its result against the
committed bank. One job reassembles and checks the downloadable ZIP and
digest. Keep artifacts local to the team until publication is authorized.
Ordinary PRs check receipts and fixtures without running the generators.
The nightly **Expedition** workflow tests the runtime reader, authority and
native clients. See [deployment access](deployment.md) for the hosted authority.

## Remaining migration

This first release covers the cottage fronts. The district still constructs
other static meshes, places plants and certifies new layouts in play.
Those are migration targets. Preserve free roaming while moving reusable
facts into bounded offline tiles. Never quietly cap movement to fit a pack.
Retain live decisions, movement, weather, contact and consequences in play.
