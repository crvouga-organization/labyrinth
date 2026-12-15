# Meadow and terrace ground

The offline compiler fits the outer survey to the same 2 m triangles that
support a traveller. Each page reads the basin, grove, town, land use and
works. Tree heights attenuate light under neighbouring canopies. Wall heights
darken the foot of the stone. These shade estimates, runoff and old wheel
tracks affect the soil palette and the chances of a tuft taking root. Water,
steep rock, cultivated plots and the labyrinth clear the appropriate plants.
The fine harbor and gate surveys own their interiors. The coast paint from
the harbor survey still takes precedence at the join.

## Iterate independently

Run the following in an ordinary checkout with current prerequisite packs.
The first three commands require neither Bevy nor a window.

```sh
python3 tools/content.py test meadow
python3 tools/content.py bake meadow --out .local/meadow
python3 client/generators/meadow/gallery.py content/current/meadow.pack .local/meadow/meadow.pack
```

Open `.local/review/meadow.html` locally. Compare every physical page at
the same scale. Switch between soil, shade, wear and surviving tufts. Page
numbers are the expedition seed modulo the number of physical pages. The
gallery shows the underlying observations and excludes the harbor's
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

One 32 m tile stores 17 × 17 shared-edge RGB samples, with four bits each
for exposure to wear and shade. A 16-bit record per cell selects a stamp
and its surviving roots. Empty cells identify terrain owned by another
survey, submerged ground, paving or rock. The format constants and validation
are in `client/src/wild/atlas.rs`. The loader validates the stamp library and
tile directory once. Only visible distance bands expand the selected tufts
into meshes and place roots against the authority surface. A separated pair
of starting clumps and their first two blades survive into middle
distance. Wind remains live in world space.

Keep the ordinary bank under 24 MB and the worst possible bank below
30 MB. The compiler checks the hard size limit. A high-detail tile carries
at most 15,000 grass triangles, including flowers and gravel.

Run the extended survey independently of the routine build.

```sh
cargo test --release --locked -p client wild:: -- --ignored --test-threads=1 --nocapture
```

This checks visible cell coverage on every page and clearance of surviving
roots from water, the fine surveys and the ancient works. It drives a cold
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
