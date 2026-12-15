# Standing trees on a fishing island

The grove compiler owns the surviving stems and the pattern of growth on
each one. The input is the selected island's actual collision ground, runoff
survey, land use and standing stone. Use the matching compiled basin, haven,
millrace and valley. Rebuild the grove after changing any of them. A changed valley
moves the exclusion zones and casts a different shadow across the ground.

Run the workshop from the repository root. The scratch output leaves
the bundled collision bank alone.

```sh
export CARGO_BUILD_JOBS=1 RUST_TEST_THREADS=1
cargo test --locked -p wire --lib grove::
python3 tools/content.py test grove
python3 tools/content.py bake grove --out .local/grove/trial --rebuild
python3 tools/content.py check grove --out .local/grove/trial
cargo test --locked -p wire --example grove stand_survey -- --ignored --nocapture
python3 client/generators/leafage/check_models.py
```

Compare every installed ID, including consecutive and high-numbered islands.
The longer survey prints all pages, dry and productive woodland area,
species counts, recruits, busiest tile, mean water, incident light and
height. Once the integrator has assembled the matching packs, exercise
the actual walking and cargo routes, including the return and a checkpoint.
Check the exposed shore, the sheltered side of an old wall and the
woodland edge at walking height. Check both sides of each tile seam.

## Stand history

* Draw microsites in integer millimetres, right up to the 32 m tile edge.
  Respect working clearings and the full width of worn tracks. Exclude occupied land, wet
  banks, flooded soil and grades above 0.63 m/m. Require at least 0.48 m
  above the shared sea level and 0.18 m clearance at the four one-metre
  probes. Use the precise ground triangle under every foot.
* Sample the horizon in eight directions up to 32 m away on a 4 m grid
  that includes the measured tops of the stone. The south-west light and
  the prevailing wind weight different sectors. This approximates long-term
  exposure. The renderer still owns live lighting, motion and weather.
* Water retained in the soil, upslope runoff, scour, salt spray, light
  and grade affect survival. Mature colonists seed openings nearby.
  An 18-year age gap limits dispersal to established parents. Place older
  competitors first across the whole page. Roots must stay 4.3 m apart
  after encoding, including across seams. Shade from taller trees reduces
  growth and suppresses shoots on the crowded side.
* Four growth habits span the dry, wind-pruned and water-loving forms.
  The best rotation of a shared branching pattern approximates each tree's
  surviving shoots. Its real light, moisture and eight sector strengths
  inform the close detail. The outer silhouette, contacts and location
  stay attached to the same stem as detail changes.
* Reserve the outer leaf radius of each species plus 0.34 m of horizontal
  sway from the wind shader. All trunks, including mature oaks, must fit
  the compiled clearances. No root gets a guaranteed location.

The [passage search](passage.rs) prices trunk conflicts before travel
distance to the woodland, pasture, field and pond. A clear detour preserves
the entire stand. When every connection crosses a trunk, repeat competition
on the same microsites while protecting the passage. This keeps younger
trees dependent on a surviving parent. Later [succession](../../../client/generators/regrowth/README.md)
treats the accepted trunks as solid. A missing route on bare ground remains
a survey failure.

The first part of each connection follows the town's half-metre surface
from its public exit. Continue on the two-metre island survey only where
both grids meet at a reachable border vertex. Keep the same 0.5 m/m
grade limit on both grids and keep a half-metre body clear of stems
between samples. A bridge or pier can carry the walk above water.
The destination at the pond is a dry vertex beside flooded ground.
Where the growth centre is inaccessible, a forest or pasture visit must
reach connected ground above 80 percent cover spanning at least one
32 m tile in area. This is a grid survey. Check the trip in physics too.

The first 64 microsite tags per tile describe established growth. Where
the inner woodland lacks enough stems, tags 65–128 supply a later cohort
of four- and five-year seedlings in the interior only. They compete for
the remaining sunlight and space under the same dispersal and clearance
rules. Their arrival leaves every established root in place. Measure
density again after recruitment and reject an insufficient stand.

The former 32-page study expected more than one tree in four to be
younger than 44 years. The larger survey includes dense mature woodland.
For example, island 0 has 38 recruits among 515 stems. Replay establishment
in age order and require the same height and species for each tree.
At each young root, repeat the test without a seed-bearing parent,
leaving the neighbours' heights and shade intact. Separately remove the
light at that root. Either change must prevent recruitment. Require young
trees on each surveyed island and report the actual count.

The compiler rejects more than 42 trunks per tile. The inner forest
requires the largest of three lower bounds. Keep at least 350 stems,
one per 125 dry square metres and one per 60 productive square metres,
rounding up. Each two-metre sample contributes its area times the site's
survival weight to productive area. Across 38 installed worlds the reader
counts 31,187 trunks. The smallest stand totals 487 on island 12 and the
largest totals 1,194 on island 2. The busiest tile has 27 trunks.

## Humid woodland

The climate study preserves the entire grove bank, including all
positions, heights, microsites, trunk radii, species, branch records and
clearances. It moves no ground, road or wall. The [biome census](../biome/README.md)
supplies the regional climate. At mesh creation, humid conditions and the
woodland share lift the broadleaf shelves and deepen the shade. Pines keep
their original form. The 64 distant templates at each detail level share
the island's climate and are discarded on a world change.

Close foliage also uses rooting potential at the recorded position,
available water, incident light and the surviving buds. Folded leaves
replace terminal clusters. A mature, living fork can carry a rosette and
a trailing shoot attached to its actual branch chord. Length is constrained
by the ground below the attachment, reserving 2.65 m before the leaf tip
and wind. This is a vertical estimate at the anchor. Hanging foliage has
no additional collider. The existing wind and leaf materials handle motion.

The standalone mesh check above compares cool and humid versions of all
64 forms at all four detail levels. It checks identical trunk vertices,
unchanged pines, swept radius, finite geometry and no increase in triangles.
The original budgets remain 36, 280, 1,768 and 6,500 triangles. This is a
geometry check. Review visibility on sloping ground, detail transitions
in motion and sustained frame time on the target laptop separately.

## MILLg002

The 2,000,000-byte limit includes the eight-byte header and BLAKE3
trailer. A little-endian u32 directory holds cumulative record counts,
starting at zero, for 36 × 36 tiles per installed ID. X increases first.
The south-west corner is (−576, −576) m and the north-east corner is
(576, 576) m. Empty tiles can be tested without unpacking a stem.

Each 12-byte record starts with little-endian u16 local x, local z and
height in millimetres. A one-byte microsite tag follows. Zero is reserved. Five bytes encode age in four-year steps and rotation
in eighth-turns, light and available water in four bits each, a six-bit
model key and two-bit sweep, then eight two-bit branch strengths. The
decoder combines the tag and 16-bit page/tile index with those five bytes
in the existing appearance seed. Collision and art still receive the
same `region::Tree`. Use the matching client and authority for this revision.

## Methods

[Deussen and colleagues, 1998](https://www.graphics.stanford.edu/papers/ecosys/econofig.pdf)
informed the separation of simple competing plants from shared detailed
models. [Cordonnier and colleagues, 2017](https://www.cs.purdue.edu/cgvlab/www/resources/papers/Cordonnier-ACM_Trans_Graph-2017-Authoring_Landscapes_by_Combining_Ecosystem_and_Terrain_Erosion_.pdf)
informed the joint use of slope, soil and incident light. The discrete
opening directions simplify the competition for growing space described
by [Runions, Lane and Prusinkiewicz, 2007](https://www.algorithmicbotany.org/papers/colonization.egwnp2007.pdf).
All shapes, coefficients, palettes and textures are original.
