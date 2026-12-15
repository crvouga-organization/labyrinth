# A first creative change

Use The Legend of Zelda: Twilight Princess as the sole minimum for graphics,
animation, sound design, music and overall fidelity. Keep all work original.
Immersion comes first. Treat visuals and movement, sound and music, and NPC
quality as equal contributors. Read [art direction](../docs/art.md) and
[review criteria](../docs/review.md). The examples below are technical studies.
Protect the common palette and mix. Never adjust global exposure for one piece.

## Generate an elevation

For a change to the houses, start in the [offline workshop](generators/houses/README.md).
Use the same seed in two checkouts. Inspect the fitted openings in game on the
return as well as from above. For acting or sound, compare `python3 tools/studio.py
film 7 watch` and the `interrupt` variation. Keep footsteps, wingbeats and
machinery attached to the world events that caused them.

## Shape wind and light

Compare [tree crowns](generators/leafage/README.md) and the
[cloud deck](generators/cumulus/README.md) from the village edge and from
under the branches. Keep the sky and cast shade on one moving map.
Check the market at eye level for low branches hiding residents.

## Derive ground effects

Use `wire::basin::island_soil(seed, x, z)` for the island soil. A damp hollow should
change the surface, the height of the plants and the attack of a shoe in the
same place. Use `wire::region::height` for support. Keep contact with timber
and stone distinct. For new environmental facts follow the [offline
survey](../wire/generators/basin/README.md). Check the least flattering edge
of the grid, a high ID from `wire::worlds::installed()` and the reference walk.
Evaluate unseen IDs through the desktop seed picker as well as the shared
compiler. Guests load the authority’s chart before play. Reject a missing ID
in a running room without altering the chart.

## Review the trip through the hillside

Use `cargo xtask still 7 inner2 day` to reach the midpoint of the unlocked
passage with ordinary inputs. Compare `inner1`, `inner2` and `inner3` on
consecutive worlds and the worst examples. These views divide the walk
from the pressure gate to the waterworks by distance. Keep the walker's
gaze. Compare both visibility levels on the return and check the full
motion and sound before judging the result. A recognizable patch of
growth should reflect the ground, shadow and water that sustain it.

For a comparable view during movement, run `cargo xtask still 7 walk2020 day`.
Replace the number after `walk` with a tick on the ordinary input replay.
Keep the pose and light fixed across builds. Use the measured position
and yaw when comparing against a crew run, since its join time differs.
A still photograph does not measure frame pace, audio or playability.

## Paint and import the village cloth

Work from the repository root in your assigned worktree. The working example
is `client/assets/packs/brook/flight/`. Play and validation use the checked-in
binary. Only cloth authors need the authoring environment. The commands below
use uv, Python 3.11 and system Cairo. Initial setup needs a wheel cache or
network. Skip the two uv commands if this worktree already has the environment.
The bake exports an uncompressed GLB and records the SHA-256 hashes of the
sources and result in `bake.json`. Validation checks those hashes without Blender.

```sh
python3 tools/art.py
python3 tools/studio.py cloth 7
mkdir -p .local/review/before
cp .local/photos/7-cloth-*.png .local/review/before/
uv venv --python 3.11 .local/blender
uv pip install --python .local/blender/bin/python bpy==4.3.0 numpy==1.26.4 cairosvg==2.8.2
# Edit the original cloth.svg in the assigned pack, then rebuild its model
.local/blender/bin/python client/assets/packs/brook/flight/bake.py
python3 tools/art.py
python3 tools/test_art.py
python3 tools/studio.py cloth 7
```

Compare both 1280 × 720 frames in `.local/photos/` against the saved pair.
The cloth view looks downhill from the market toward the lower bridge.
Check the bird against the folds in sun, shade and lantern light. The right
banner can remain brighter under both lights. Check that the silhouette reads
from farther away with `python3 tools/studio.py market 7`.
Use `python3 tools/studio.py film 7 day`
to review beside a second player and with the live score. Watch the hem on a
turn, listen for continuity and check the matching return. Keep local media
under .local. On supported desktops use Play Labyrinth for free movement.
Linux studio creates a private display. Requires Vulkan, Xwayland, Weston with
GL and FFmpeg. On Ubuntu missing Weston and desktop libraries unpack under
.local. First native compile takes longer. No sudo. For a graphical session
on other platforms use `cargo xtask still 7 cloth day` and repeat with night.

## New pack

Copy the directory into your own namespace and use its lowercase dotted ID.
Keep the author, source files, rights and bake recipe accurate. Choose a free
anchor. The origin is at the suspension bar, centre top. Placements use metres
relative to the lower lane at `wire::VILLAGE_Z`, +X right, +Y up, +Z toward the
mill. One applied mesh, one two-sided material,
embedded PNG up to 1024 px, 4096 triangles and 1 MiB per model. Attach only
wind or still. Keep 2.15 m clear under the lowest point. The checker rejects
unbound clips and colliders. Interactive objects belong to the gameplay and
physics owners. No central manifest or Rust edit for another hanging piece.

A new GLB or asset.json restarts the development client after validation.
Editing an SVG alone has no runtime effect. List every input in the manifest's
`sources` and the recipe's `sources`. If the checker reports a stale bake, run
the pack's bake command above and validate again. Inspect the in-game result
and commit source, recipe, manifest, `bake.json` and GLB together. Do not commit
review evidence or virtual environments. No pack code runs during play or CI.
