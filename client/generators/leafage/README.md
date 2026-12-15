# A broken canopy edge

The Labyrinth team authored this tile for the crowns at the village edge.
The recipe fixes the seed and the number of overlapping shoots. Each shoot
contributes a stem and eleven pointed leaves with a midrib and two differently
lit halves. Strokes wrap onto the opposite edge. Neither external source art
nor an editor is needed.

```sh
python3 client/generators/gallery.py leafage 7143
cargo test --locked -p wire --example leafage
python3 tools/content.py bake leafage --rebuild
python3 tools/content.py check leafage
cargo test --locked -p client woodland
python3 tools/studio.py edge 7
```

The [recipe](recipe.json) ships 148 shoots. Open `.local/leafage/7143.html`
to compare 104, 148 and 172 shoots with identical branch placement up to
the shared count. The gallery uses a diagnostic palette. Use `edge`,
`market`, `road` and `oak` for the decision in day and lantern light,
including the walk beneath a tree. Reject visible stripes, glitter at a
distance, or a moving pattern that slides over the branches.

The 699,090 byte bank includes the header, ten tightly packed RG8 levels
from 512² to 1², and BLAKE3. Red holds coverage and green carries fold
light. The compiler rejects coverage below 44% or at least 83% to keep
openings in the crowns. A test exercises a wrapped leaf and the mean
coverage at the last level. Ordinary builds only upload the baked bytes.

[GPU Gems 3, chapter 16](https://developer.nvidia.com/gpugems/gpugems3/part-iii-rendering/chapter-16-vegetation-procedural-animation-and-shading-crysis)
informed the split between bough bending and tip flutter. The renderer uses
the same gust phase as the meadow and two projections of the same wash
at roughly 4.1 and 6.8 metres per repeat. Interpolating the actual bend lets
the shader recover each leaf's resting coordinates. Only tree crowns receive
the wash. The shadow map still uses the coarse silhouette. The existing tree
meshes remain a separate migration to the offline pipeline.
