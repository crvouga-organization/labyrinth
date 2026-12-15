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

## One island, one identity

A persistent room keeps its full 64-bit world ID. `cargo xtask worlds`
lists the exact IDs in the installed release. The [registry recipe](../wire/generators/worlds/recipe.json)
selects a finite set to build. New-room selection draws from that set.
Supplying an unavailable ID fails with an explicit error. Page offsets
are private storage locations. Only the save reader for revisions before
12 decodes the former 32-page draw. Keep those historical IDs available
when assembling upgrades for existing rooms.

Change the explicit input list to exercise unseen IDs offline. Keep 0 and
32 and 1 and 33 in the regression group so modulo aliases become visible.
Collect the first failure before fitting another island. A failed candidate
must drive a rule or scale correction. Never quietly choose another seed.
The number of surveyed worlds in a release is limited by the pack budgets.
Admitting an identifier in the registry alone does not make it playable.

## From a coastline to a voyage

- Bake the island before roads. The inlet compiler simulates relief,
  inundation, drainage, soil and vegetation potential. It compares possible
  high ground and usable shorelines in the original geographic frame.
  The rigid boat transform preserves distances and true north.
- The [land reservation](../wire/generators/reserve/README.md) checks
  connected ground for five future rings, machinery, choices and a loaded
  return. The first playable district is a separate claim to test in motion.
- [The town](../wire/generators/town/README.md) grows from access to fish,
  arable ground, woodlots, mill power and trade. Each census records the
  population, stores, vacancies, reuse and travel. Its population is a
  historical model. The runtime follows a smaller number of individuals.
- The catchment compiler merges local supports and surveyed earthworks.
  `wire::basin::sample` supplies moisture and upstream area. Collision and
  rendering share exact two-metre triangle vertices and the half-metre
  settlement and central court. The seabed continues beyond the outer
  samples. A far view cannot add an unreachable scenic island.
- Habitat, walls, tracks, trunks, household lanes, ground cover, the
  estuary and house appearances depend on the upstream data. Mechanics,
  physical reactions, weather and resident decisions remain live.

Use `python3 tools/content.py list` to see the dependency order.
One isolated bake needs current installed prerequisites. The full explicit
`python3 tools/content.py bake` uses the cache between stages. Verify
receipts, replay a voyage, restore a checkpoint inside the works and
check the first puzzle from both sides before promoting changed geometry.

## Delivery

Produce fingerprints and candidate bytes in the offline jobs. Continuous
delivery of a changed spatial catalogue needs the same verified packs in
the desktop package and room authority. The join handshake compares the
spatial signatures before assigning a seat. Keep the earlier signed
package and room data for rollback. Only activate the desktop update at a
safe session boundary. A content archive alone cannot install an incompatible
geography into an older binary. Report build, delivery and actual client
activation separately.

Static placement still has to be decoded and uploaded. Keep that work
bounded by visible tiles and measure first turns and revisits on the
real player build. Outside review tools, no new world should be generated
on launch, join, restoration, first visibility or during a frame.
