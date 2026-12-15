# Light through the cloud deck

The district sky and the moving shade on the ground share one weather map.
Thresholding a warped, periodic field of value noise and cellular lobes sets
the area covered by cloud. Five samples toward the district sun approximate
how much light reaches each point. The red channel stores density, green
stores illumination. The compiler prefilters both into ten RG8 mip levels.
The 512² bank is 699,090 bytes including its header and BLAKE3 digest.

```sh
python3 client/generators/gallery.py cumulus 913
cargo test --locked -p wire --example cumulus
python3 tools/content.py bake cumulus --rebuild
python3 tools/content.py check cumulus
python3 tools/studio.py edge 7
```

Open `.local/cumulus/913.html` for 25%, 40% and 62% coverage at a fixed seed.
The middle panel matches the [recipe](recipe.json). The compiler accepts
15–72% coverage, verifies the measured area to one percentage point, and
requires shaded cloud. The gallery shows the field in diagnostic colors.
Compare the actual sky from the orchard and the road, then walk under the
shade. Inspect both horizons for tiling and the zenith for stretched detail.
Keep the distant wall legible as a silhouette.

Andrew Schneider and Nathan Vos's work on [cloudscapes](https://www.schneidervfx.com/)
informed the use of broad weather, cellular detail and illumination from
a common density field. The implementation here is original. It bakes a
single layer for the district's light direction. At runtime the layer
drifts with the world clock. It cannot show flight through volumetric clouds
or changes in their vertical structure.
