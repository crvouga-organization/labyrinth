# A first creative change

Use The Legend of Zelda: Twilight Princess as the sole minimum for graphics,
animation, sound design, music and overall fidelity. Keep all work original.
Immersion comes first. Treat visuals and movement, sound and music, and NPC
quality as equal contributors. Read [art direction](../docs/art.md) and
[review criteria](../docs/review.md). The examples below are technical studies.
Protect the common palette and mix. Never adjust global exposure for one piece.

## Paint and import the village cloth

Work from the repository root in your assigned worktree. The working example
is `client/assets/packs/brook/flight/`. Play and validation use the checked-in
binary. Only cloth authors need the authoring environment. The commands below
use uv, Python 3.11 and system Cairo. Initial setup needs a wheel cache or
network. Blender may report that optional Draco compression is unavailable.
Our files are uncompressed. Verify the GLB with the next command.

```sh
python3 tools/art.py
python3 tools/studio.py entry 7
mkdir -p .local/review/before
cp .local/photos/7-entry-*.png .local/review/before/
uv venv --python 3.11 .local/blender
uv pip install --python .local/blender/bin/python bpy==4.3.0 numpy==1.26.4 cairosvg==2.8.2
# Edit the original cloth.svg in the assigned pack, then rebuild its model
.local/blender/bin/python client/assets/packs/brook/flight/bake.py
python3 tools/art.py
python3 tools/test_art.py
python3 tools/studio.py entry 7
```

Review both 1280 × 720 frames at player distance. Left cloth falls in shade,
right catches sun, lantern light tests the reverse value relationship. The
wall, pottery and residents give scale. Use `python3 tools/studio.py film 7 day`
to review beside a second player and with the live score. Watch the hem on a
turn, listen for continuity and check the matching return. Keep local media
under .local. On supported desktops use Play Labyrinth for free movement.
Linux studio creates a private display. Requires Vulkan, Xwayland, Weston with
GL and FFmpeg. On Ubuntu missing Weston and desktop libraries unpack under
.local. First native compile takes longer. No sudo. For a graphical session
on other platforms use `cargo xtask still 7 entry day` and repeat with night.

## New pack

Copy the directory into your own namespace and use its lowercase dotted ID.
Keep the author, source files, rights and bake recipe accurate. Choose a free
anchor. The origin is at the suspension bar, centre top. Placements use metres,
+X right, +Y up, +Z toward the mill. One applied mesh, one two-sided material,
embedded PNG up to 1024 px, 4096 triangles and 1 MiB per model. Attach only
wind or still. Keep 2.15 m clear under the lowest point. The checker rejects
unbound clips and colliders. Interactive objects belong to the gameplay and
physics owners. No central manifest or Rust edit for another hanging piece.

A new GLB or asset.json restarts the development client after validation.
Editing an SVG alone has no runtime effect. Check the actual image after
baking and commit source, recipe, manifest and GLB together. Do not commit
review evidence or virtual environments. No pack code runs during play or CI.
