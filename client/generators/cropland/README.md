# Fields and pond margins

The cropland workshop reads the same Haven farm stop and pond surface as
the authority. It fits the cropped beds, the working sheaf and bank plants
to the support triangles in `wire::region`. Every root starts 45 mm below
the interpolated ground. The existing wind material keeps these roots fixed.
None of these plants add collision or change the value of a harvest.

The inner grain follows a close drill, with a turning strip before the
outer vegetable and russet beds. Spacing, bend and leaf direction use
independent draws. Retained water and soil fertility affect height and
survival. Wear from settlement and traffic suppresses shoots in the same
places that a walker sees worn ground. The 18 pairs of stems beside the miller's stop
use matching permanent stubble. Only the standing crop there belongs to
`Thing::Harvest`. Elsewhere the paired grain stems are a visual approximation
of a much denser planted bed.

Water panels follow the survey diagonal at two metre spacing. Their
four corner colours encode measured depth. Cattails grow in clumps rooted
from 15 cm below to 28 cm above that surface. A wet, lightly travelled bank
supports taller, more frequent groups. Their green blades and cylindrical
brown heads use their own shapes.

## Reproduction

Run the offline workshop with all prerequisite packs current.

```sh
cargo test --locked -p lab-paint --example cropland -- --nocapture
python3 tools/content.py bake cropland
python3 tools/content.py check
cargo test --locked -p client harvest_faces_outward_and_leaves_the_approach_clear
```

The `MILLf002` recipe shares 286 indexed models across the installed world IDs. Of
these, 256 are the combinations of the four pond corner colours. Each
29-byte fit stores a model index, a position, a horizontal basis, a height
and a tint. On load the client expands the selected world's fits with one
kit. The two banks of the farm lane, pond edge and removable sheaf each
get their own bounds. Include the full wind excursion in each box. A player
looking across the pond can leave the whole field outside the view, even
when the intervening land fills the screen. Test the fitted surfaces at
walking height and in reverse. The pond panels and floating cargo share
`Site::pond_stage`. The bed clips the water. Soil saturation extends beyond it.

In the 38-island catalogue fixed vertex counts span 51,398 to 57,146.
The 18 removable placements use 450 vertices per island.
The catalogue has a 4 MB ceiling. A world has at most 60,000 fixed vertices
and 486 removable ones. The fixture checks the support, traffic, stubble,
approach, wind attachments, repeatability and malformed pages. Compare
`python3 tools/studio.py farm 0` and `python3 tools/studio.py pond 0` on
the same build and light and repeat on consecutive IDs and distant pages.
Review the wind, the lane and a cut in motion on foot.

## Methods

The University of Minnesota's [spring wheat guide](https://extension.umn.edu/agriculture/crop-production/small-grains/spring-wheat-growth-and-development-guide)
informed the main stem, secondary tiller and upper leaf. The
[NC State broadleaf cattail description](https://plants.ces.ncsu.edu/plants/typha-latifolia/common-name/broadleaf-cattail/)
informed the separate basal leaves and head. The wind weights follow Kurt
Pelzer's [vertex animation in GPU Gems, chapter 7](https://developer.nvidia.com/gpugems/gpugems/part-i-natural-effects/chapter-7-rendering-countless-blades-waving-grass).
The geometry and colours are original. No source art is copied.
