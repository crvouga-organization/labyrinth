# The quay and wave-cut shelf

The still surface is `wire::harbor::SEA` in metres. Each physical page
uses `wire::region::sea_depth` over the compiled basin, including the
harbor and land-use corrections. The berth and the start of the vessel's
approach set the extent of the one-metre sampling. The rest of the
shore uses the two-metre contact grid. The common port survey owns the
half-metre slates. Elsewhere the corresponding page records only the
shingle pigments between 0.8 m below and 2.1 m above the tide.

The compiler keeps both ends of every changing depth cell. It stitches
successive rows through constant-depth stretches, storing one bit per
triangle and sharing vertices across every join. The outer corners lie
4,096 m from the origin along each axis, behind the moving sky shell.
The existing hull, pier, tower, Tideglass and clasps are shared across
the bank. The client expands only the selected water page at district
load. The complete pack must fit in 8,000,000 bytes, each page in 18,000
vertices and 1,150,000 bytes of uploaded geometry.

The red vertex channel encodes shoaling from the deep bed to still water,
quantized to eight bits. Green limits displacement according to the longest
incident cell span. Waves lose energy near the beach. Faces spanning
more than two metres carry no vertical displacement or depth gradient.
The fragment shader projects the pixel footprint onto the mean plane
to filter moving chop and the sky reflection. The last breaking crests
track depth contours. These are visual approximations. Contact and the
deck stay at the authority's elevations.

[Mark Finch's water study](https://developer.nvidia.com/gpugems/gpugems/part-i-natural-effects/chapter-1-effective-water-simulation-physical-models)
informed the split between resolved swells and finer surface detail.
[Asirvatham and Hoppe's geometry clipmaps](https://developer.nvidia.com/gpugems/gpugems2/part-i-geometric-complexity/chapter-2-terrain-rendering-using-gpu-based-geometry)
informed continuous seams between resolutions. Here the geometry stays
fixed to the bathymetry. All geometry, palettes and shaders are original.

## Reproduce

With current town, basin and haven banks, run the following from the root.

```sh
cargo test --locked --release -j1 -p lab-paint --example harbor -- --test-threads=1
python3 tools/content.py bake harbor --out .local/harbor
python3 tools/content.py bake harbor --out .local/harbor --rebuild
```

The compiler reports the smallest, median and largest page. Tests walk
every page in order and reject duplicated layouts, exposed interior
edges, incorrect water levels, damaged strips and a clipped approach.
Compare consecutive seeds from the moving deck, at the pier, on a
detour along either coast and overhead. Match lighting, resolution and
camera positions. Inspect the horizon when turning back towards the
lighthouse. Reject stretched streaks, detached surf and bare sky below
the horizon. Check motion and sustained frame times in native gameplay.
