# Meadow and terrace ground

The offline compiler fits the outer survey to the same 2 m triangles that
support a traveller. Each page reads the basin, grove, town, land use and
works. Tree heights attenuate light under neighbouring canopies. Wall heights
darken the foot of the stone. These shade estimates, runoff and old wheel
tracks affect the soil palette and the chances of a tuft taking root. Water,
steep rock, cultivated plots and the labyrinth clear the appropriate plants.
The harbor’s fine survey owns its ground triangles. Plant masks remain
independent so blades can root in the final earth beside doorways and the
stream. Regrowth and meadow share `yards.rs` to reserve working space, the
reach of branches, active garden beds, foundations, crossings and the
waterwheel. Vacant plots admit wild plants again. The gate survey keeps its
own planting. Harbor pigment takes precedence at the join.

## Iterate independently

Run the following in an ordinary checkout with current prerequisite packs.
The first three commands require neither Bevy nor a window.

```sh
python3 tools/content.py test meadow
python3 tools/content.py bake meadow --out .local/meadow
python3 client/generators/meadow/gallery.py content/current/meadow.pack .local/meadow/meadow.pack
```

Open `.local/review/meadow.html` locally. Compare every physical page at
the same scale. Switch between soil, shade, wear and surviving tufts. Rows
match exact expedition seeds across catalogs. A missing world is labelled
in place. For older `MILLm001` packs only, slot numbers identify the original
worlds. The gallery shows the underlying observations and excludes the harbor's
higher-resolution pigment overlay. Counted sites include gravel. The darkest
ocean tiles do not carry a ground block. The compiler reports the least,
median and most populated pages. Check the worst beside an ordinary one.

For independent shape studies, pass a different final argument. This changes
the tuft library and keeps the survey and its contacts fixed. Change the
recipe when adopting a new source seed. Keep all world pages.

```sh
mkdir -p .local/another
cargo run --locked -p lab-paint --example meadow -- .local/another/meadow.pack 842
python3 client/generators/meadow/gallery.py .local/meadow/meadow.pack .local/another/meadow.pack
```

For native play, rebuild the bank in the owning worktree. Verify the receipt,
check the decoder and run at eye level.

```sh
python3 tools/content.py bake meadow
python3 tools/content.py bake meadow --rebuild
python3 tools/content.py check meadow
cargo test --locked -p client wild::
cargo xtask play 7
```

Watch the wake from the arriving deck. Look down at the first dry shore,
turn toward the village and leave the footpath. Check a ridge overlooking
the stepped works and an abrupt return to dense forest. Keep the same
seed and time of day across a comparison. Reject cut-off coastlines,
floating plants, repeating square patterns, bright edges in shade, visible
soil gaps and stems pushing through paved passages. Keep physical contact
and wind visible in motion with the live mix. Visual approval is human.

## Budgets and ownership

Each `MILLm002` world stores a lossless palette of RGB samples, with
four bits each for wear and shade. The compiler assigns indices on first
use in survey order. A 32 m tile references 17 × 17 samples at two bytes
each. A 16-bit record per cell selects a stamp and its surviving roots.
Each block takes 1,090 bytes, down from 1,668, plus the shared palette.
No expansion runs on load. Empty cells may identify submerged ground, paving,
rock or other surveys. Never infer coarse ground ownership from the presence
of roots. The format constants and validation
are in `client/geometry/src/meadow.rs`. The compiler checks every pigment
reference. The loader validates the stamp library, world identities and
tile directory once. Only visible distance bands expand the selected tufts
into meshes and place roots against the authority surface. A separated pair
of starting clumps and their first two blades survive into middle
distance. Wind remains live in world space.

Keep the ordinary bank under 24 MB and the worst possible bank below
30 MB. The compiler checks the complete bank including palettes and stops
if any world needs more than 65,536 distinct samples. A high-detail tile carries
at most 15,000 grass triangles, including flowers and gravel.

Run the extended survey independently of the routine build.

```sh
cargo test --release --locked -p client wild:: -- --ignored --test-threads=1 --nocapture
```

This checks visible cell coverage on every page and clearance of surviving
roots from water, the fine surveys and the moving machinery. Moss and
grasses can return to abandoned courts. The same check drives a cold
start, crossing, reversal and a woodland detour through the Bevy asset queue.
Each publishing cycle permits 2 MiB of mesh payload and 160 entity changes.
The test completes worker jobs before each publication, so the number of
cycles measures scheduling pressure. A separate CPU survey times the
assembly of the near meshes. Neither test submits GPU work or certifies
60 FPS. Collect the optimized four-player trip
on the M5 MacBook Air separately. With `LAB_FRAME_COST=1`, a settled
stream reports uploaded mesh payload, peak upload per update, shared tree
instances, retained bytes and cache hits. Actual GPU memory, process memory
and presentation intervals require the native performance capture.

This study uses the approach to approximate instancing and ecological
competition in [Deussen and colleagues](https://www.graphics.stanford.edu/papers/ecosys/).
[Kurt Pelzer's vegetation study](https://developer.nvidia.com/gpugems/gpugems/part-i-natural-effects/chapter-7-rendering-countless-blades-waving-grass)
informs distance thinning and anchored wind. The tuft geometry, pigments,
masks and seed library are original to Labyrinth.
