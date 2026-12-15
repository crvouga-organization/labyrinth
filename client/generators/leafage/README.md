# Boughs, crowns and a broken leaf edge

The [grove](../../../wire/generators/grove/README.md) chooses the age,
species, orientation and branching pattern at each surveyed root.
The tree builder keeps 64 normalized forms across four species and two
life stages. The two distant levels can share mesh handles. Their models
use a base pivot, unit height, a positive Bevy Y rotation and the measured
tree height as uniform scale. Close trees use the same model coordinates
before adding individual forks, fluted roots, fronds and fallen leaves on
the actual ground. The old oak keeps its wider collision radius.
Only that fixed tree needs a stone survey when its mesh is built. Where
a wall limits growth, the flared trunk stays put and the outer growth
shortens progressively towards that face. The roots follow the new ground
contacts. Ordinary trees reserve their full radius during the grove bake.

```sh
export CARGO_BUILD_JOBS=1 RUST_TEST_THREADS=1
python3 client/generators/leafage/check_models.py
python3 tools/content.py test leafage
python3 tools/content.py bake leafage --out .local/grove/trial --rebuild
python3 tools/content.py check leafage --out .local/grove/trial
python3 client/generators/gallery.py leafage 7143
```

The mesh check runs the woodland fixtures against the same lab-paint
buffers the game uploads, using the small geometry crate and no GPU.
It exercises all forms and eight rotations. The triangle ceilings are
36, 280, 1,768 and 6,500 from distant to landmark detail. Also review
the actual native route at normal speed. Walk past a wind-exposed pine
and look back. Compare the brook-side willows with the drier oak and
birch stands, including both changes of detail. Check low branches,
shadow, trunk contact and the transparency of the crown against the sky.
Mesh counts alone cannot verify the Metal frame budget or motion.

## Leaf pigment

The Labyrinth team authored the repeating tile from curved shoots and
twelve staggered blades per shoot. Each blade starts on the supporting
curve and turns with its tangent. Two differently lit halves meet along a
midrib. Strokes wrap onto the opposite edge. The workshop gallery in
`.local/leafage/7143.html` compares 104, 148 and 172 shoots. The first
shoots have identical placement across the batch. The diagnostic colours
are separate from the game's bark and foliage palettes.

MILLl001 stays at 699,090 bytes, including its header, ten packed RG8
levels from 512² to 1², and BLAKE3. Red carries coverage and green
carries fold light. The compiler rejects coverage outside 44–82%.
Fixtures test the wrapped edge, repeatability and the coverage of the
last level. The renderer uploads the precompiled data unchanged.

[GPU Gems 3, chapter 16](https://developer.nvidia.com/gpugems/gpugems3/part-iii-rendering/chapter-16-vegetation-procedural-animation-and-shading-crysis)
informed the separation of bough bending from tip flutter. The existing
wind shader uses the meadow gust phase. Only foliage gets the leaf
wash, with the same resting coordinates through a gust. The shadow map
still uses the coarse silhouette. The fitted growth pattern is compiled
offline. Expanding it into mesh buffers remains client work at mesh
creation, with individual ground fitting confined to close detail.
